using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using Forms=System.Windows.Forms;

namespace Island;

internal partial class Notch
{
    // All windows live on one dispatcher. Only the primary owns services, storage and timers.
    readonly Notch leader;
    readonly List<Notch> members=new();
    Forms.Screen? display;
    DispatcherTimer? displayTimer;
    bool screenCheck,aligning;
    const double HostWidth=BodyLimit+2*124,HostHeight=576;
    long checkScreensAt;
    string topology="";
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")]static extern nint GetTopWindow(nint hwnd);
    [DllImport("user32.dll")]static extern nint GetWindow(nint hwnd,uint cmd);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(nint hwnd);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]static extern int GetCloak(nint hwnd,uint attr,out int cloaked,int size);
    void Each(Action<Notch> action)
    {
        foreach(var n in leader.members.ToArray())if(!n.closing)action(n);
    }
    Notch AtMouse(){
        var device=Forms.Screen.FromPoint(Forms.Cursor.Position).DeviceName;
        return leader.members.FirstOrDefault(n=>n.display?.DeviceName==device)??leader;
    }
    [DllImport("user32.dll")]static extern bool EnumDisplayMonitors(nint dc,nint clip,MonitorReader read,nint data);
    delegate bool MonitorReader(nint monitor,nint dc,ref Rect32 bounds,nint data);
    bool displayQueued,applyingDisplays,placementQueued;
    // Read the active desktop on this dispatcher instead of keeping the
    // Forms.AllScreens cache across dock, resume or remote-session switches.
    static Forms.Screen[] LiveScreens()
    {
        var screens=new List<Forms.Screen>();
        bool Read(nint monitor,nint dc,ref Rect32 bounds,nint data){
            try{
                if(bounds.Right<=bounds.Left||bounds.Bottom<=bounds.Top)return true;
                var center=new System.Drawing.Point(bounds.Left+(bounds.Right-bounds.Left)/2,bounds.Top+(bounds.Bottom-bounds.Top)/2);
                var s=Forms.Screen.FromPoint(center);
                var b=s.Bounds;
                if(b.Left!=bounds.Left||b.Top!=bounds.Top||b.Right!=bounds.Right||b.Bottom!=bounds.Bottom)return false;
                if(!screens.Any(d=>d.DeviceName==s.DeviceName))screens.Add(s);
                return true;
            }catch(Exception ex)when(ex is ExternalException or InvalidOperationException or ArgumentException){
                return false; // topology invalidated between enumeration and lookup
            }
        }
        if(!EnumDisplayMonitors(0,0,Read,0)||screens.Count(s=>s.Primary)!=1)return [];
        return screens.OrderByDescending(s=>s.Primary).ThenBy(s=>s.DeviceName,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    void SettleDisplays()
    {
        if(closing)return;
        if(displayTimer==null){
            displayTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(245)};
            displayTimer.Tick+=(_,_)=>{displayTimer.Stop();SyncDisplays(false);};
        }
        displayTimer.Stop();displayTimer.Start();
    }
    void QueueDisplays()
    {
        if(closing||leader!=this)return;
        // Start promptly even when the dock sends a long burst, then check
        // once after Windows has committed the final working areas and DPI.
        if(!displayQueued){
            displayQueued=true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{
                displayQueued=false;if(!closing)SyncDisplays(true);
            });
        }
        SettleDisplays();
    }
    void DpiSettled()
    {
        if(closing||placementQueued||test&&!screenCheck)return;
        placementQueued=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{
            placementQueued=false;
            if(closing||leader.snipping)return;
            if(test)AlignWindow();
            else leader.QueueDisplays();
        });
    }
    void SyncDisplays(bool force)
    {
        if(leader!=this||closing||snipping||applyingDisplays)return;
        // Retain the request, not a stale screen list, while a dialog or
        // drag owns the pointer. Re-read the desktop after interaction ends.
        // The same timer is used by real windows and the display fixtures.
        if(members.Any(n=>n.PanelBusy)){
            SettleDisplays();
            return;
        }
        var active=LiveScreens();
        if(active.Length==0){if(force)SettleDisplays();return;}
        ApplyDisplays(active);
    }
    void ApplyDisplays(Forms.Screen[] screens)
    {
        if(leader!=this||closing||snipping||applyingDisplays||screens.Length==0||
           screens.Select(s=>s.DeviceName).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=screens.Length)return;
        var signature=string.Join("|",screens.Select(s=>$"{s.DeviceName}:{s.Bounds}:{s.WorkingArea}"));
        // A DPI-only switch and a relocated layered HWND do not change the
        // device names or resolutions. Verify those even on a quiet desktop.
        if(topology==signature&&screens.Length==members.Count&&
           screens.All(s=>members.Any(n=>n.display?.DeviceName==s.DeviceName))){
            foreach(var n in members){
                // A reconnected display may reuse its previous name and bounds
                // but have a different native monitor handle.
                n.display=screens.First(s=>s.DeviceName==n.display!.DeviceName);
                n.AlignWindow();
            }
            return;
        }
        if(members.Any(n=>n.PanelBusy))return;
        applyingDisplays=true;
        try{
            var prior=members.ToDictionary(n=>n,n=>n.DetailHere);
            var spare=members.Skip(1).ToList();
            display=screens[0];
            foreach(var screen in screens.Skip(1)){
                var other=spare.FirstOrDefault(m=>m.display?.DeviceName==screen.DeviceName)
                    ??spare.FirstOrDefault(m=>!screens.Skip(1).Any(t=>t.DeviceName==m.display?.DeviceName));
                if(other==null){
                    other=new Notch(test,false,this,screen);
                    if(screenCheck)other.Opacity=0;
                    members.Add(other);
                    other.Show();
                }else{
                    spare.Remove(other);
                    other.display=screen;
                }
            }
            foreach(var old in spare)old.Close();
            topology=signature;
            if(detailOwner?.closing==true)detailOwner=this;
            Each(n=>n.AlignWindow());
            RefreshRoute();
            Each(n=>{
                if(n.end.Width<=0)n.Draw(false);
                else if(prior.TryGetValue(n,out var detailed)&&detailed!=n.DetailHere){
                    n.ReleaseHold();n.StopContentFade();
                    n.Draw(false,n.view!=View.History);
                }
                if(!test)n.PollDesktop();
            });
            UpdateEdgeWatch();
            SyncMessagePause();
        }finally{applyingDisplays=false;}
    }
    void AlignWindow()
    {
        if(aligning||handle==0||display==null||closing)return;
        aligning=true;
        try{
            var bounds=display.Bounds;
            // Never infer the intended bounds from the current HWND. A
            // monitor switch may temporarily feed a stale size back to WPF.
            // A move across screens delivers a new per-window DPI, so sample
            // again after SetWindowPos and bound synchronous correction.
            for(int pass=0;pass<3;pass++){
                uint dpi=GetDpiForWindow(handle);
                if(dpi==0||!ApplyViewport(bounds,display.WorkingArea,dpi))break;
            }
            UpdateDisplayNote();
        }finally{aligning=false;}
    }
    bool Own(nint hwnd)
    {
        foreach(var member in leader.members)if(member.handle==hwnd)return true;
        return false;
    }
    Desktop InspectDesktop(out WindowKey owner)
    {
        owner=default;
        var screen=display??Forms.Screen.PrimaryScreen;
        if(screen==null)return Desktop.Normal;
        if(moving&&(GetAsyncKeyState(1)&0x8000)!=0){
            if(screen.Bounds.Contains(Forms.Cursor.Position))return Desktop.Moving;
        }else moving=false;
        var b=screen.Bounds;
        var work=screen.WorkingArea;
        int mid=b.Left+b.Width/2;
        var top=GetForegroundWindow();
        var name=new StringBuilder(128);
        // A fullscreen film on one monitor remains fullscreen while another app has focus.
        var win=GetTopWindow(0);
        for(int i=0;i<300 && win!=0;i++,win=GetWindow(win,2)){
            if(Own(win)||!IsWindowVisible(win)||IsIconic(win))continue;
            if(!GetWindowRect(win,out var rect)||rect.Top>work.Top+12||rect.Bottom<work.Top+80||rect.Left>=mid+40||rect.Right<=mid-40)continue;
            if((GetStyle(win,-20)&0x08000080)!=0&&win!=top)continue;
            if(GetCloak(win,14,out var cloak,4)==0&&cloak!=0)continue;
            GetClassName(win,name,name.Capacity);
            if(name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "#32768" or "Windows.UI.Core.CoreWindow")continue;
            if(DwmGetWindowAttribute(win,9,out var r,16)!=0)r=rect;
            bool covers=r.Left<=b.Left+1&&r.Top<=b.Top+1&&r.Right>=b.Right-1&&r.Bottom>=b.Bottom-1;
            if(covers){
                bool full=!IsZoomed(win)||work.Height<b.Height-2||work.Width<b.Width-2;
                if(!full&&win==top){SHQueryUserNotificationState(out var state);full=state is 2 or 3 or 4;}
                if(full)return Desktop.Full;
            }
            if(r.Top>work.Top+3||r.Bottom<work.Top+work.Height/3)continue;
            bool maximized=IsZoomed(win);
            if(maximized||r.Bottom>=work.Bottom-5){
                // Keep the slim policy for tiled windows. A temporary override
                // requires a maximized or work-area-sized window on this display.
                if(r.Left<=mid&&r.Right>mid&&(maximized||
                    (r.Left<=work.Left+3&&r.Right>=work.Right-3&&r.Bottom>=work.Bottom-5)))
                    owner=WindowKey.Read(win);
                return Desktop.Slim;
            }
            if(r.Left<=mid&&r.Right>mid)return Desktop.Normal;
        }
        return Desktop.Normal;
    }
    void ShowNotices(){
        leader.RefreshRoute();
        Each(n=>{
            if(!test&&!n.opened)SetWindowPos(n.handle,-1,0,0,0,0,0x13);
            n.Draw(true,true);
        });
        leader.SyncMessagePause();leader.Schedule();
    }
}
