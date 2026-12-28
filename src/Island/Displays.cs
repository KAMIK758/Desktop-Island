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
    void QueueDisplays()
    {
        if(closing)return;
        if(displayTimer==null){
            displayTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(270)};
            displayTimer.Tick+=(_,_)=>{displayTimer.Stop();SyncDisplays(true);};
        }
        displayTimer.Stop();displayTimer.Start();
    }
    void SyncDisplays(bool force)
    {
        if(leader!=this||closing||snipping)return;
        var screens=Forms.Screen.AllScreens.OrderByDescending(d=>d.Primary).ThenBy(d=>d.DeviceName).ToArray();
        if(screens.Length==0)return;
        var signature=string.Join("|",screens.Select(s=>$"{s.DeviceName}:{s.Bounds}:{s.WorkingArea}:{s.Primary}"));
        if(!force&&topology==signature&&screens.Length==members.Count)return;
        if(members.Any(n=>n.dragging||n.modal)){QueueDisplays();return;}
        topology=signature;
        display=screens[0];
        foreach(var old in members.Skip(1).ToArray()){
            if(!screens.Skip(1).Any(s=>s.DeviceName==old.display?.DeviceName))old.Close();
        }
        AlignWindow();
        foreach(var screen in screens.Skip(1)){
            var other=members.Skip(1).FirstOrDefault(m=>m.display?.DeviceName==screen.DeviceName);
            if(other==null){
                other=new Notch(test,false,this,screen);
                if(screenCheck)other.Opacity=0;
                members.Add(other);
                other.Show();
            }
            other.display=screen;
            other.AlignWindow();
        }
        RefreshRoute();
        Each(n=>{n.Draw(false);n.Ui(n.AlignWindow);});
    }
    void AlignWindow()
    {
        if(aligning||handle==0||display==null||closing)return;
        aligning=true;
        try{
            var bounds=display.Bounds;
            // Move the HWND first. PerMonitorV2 scales the WPF visual tree. Read back the
            // actual pixel width after WM_DPICHANGED to avoid double-scaling and rounding drift.
            for(int pass=0;pass<2;pass++){
                if(!GetWindowRect(handle,out var w))return;
                int width=w.Right-w.Left;
                if(width<=0)width=(int)Math.Round(Width*VisualTreeHelper.GetDpi(this).DpiScaleX);
                int x=bounds.Left+(bounds.Width-width)/2;
                if(w.Left==x&&w.Top==bounds.Top)break;
                SetWindowPos(handle,test?-2:-1,x,bounds.Top,0,0,0x11);
            }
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
