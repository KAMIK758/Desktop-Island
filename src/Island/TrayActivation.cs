using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Microsoft.Win32;

namespace Island;

// Prefer a visible client or the client's own notification area entry. Launching
// the executable again may start a second login process when a client is hidden.
internal static class TrayActivation
{
    [StructLayout(LayoutKind.Sequential)]
    struct Identifier { public int Size;public nint Window;public uint Id;public Guid Guid; }
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds { public int Left,Top,Right,Bottom; }
    [DllImport("shell32.dll",ExactSpelling=true)]static extern int Shell_NotifyIconGetRect(ref Identifier key,out Bounds r);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern nint FindWindow(string name,string? caption);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern nint FindWindowEx(nint parent,nint after,string? name,string? caption);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(nint w,out uint pid);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(nint w);
    [DllImport("user32.dll")]static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]static extern nint SetThreadDpiAwarenessContext(nint context);
    delegate bool Enumerate(nint w,nint data);
    [DllImport("user32.dll")]static extern bool EnumWindows(Enumerate callback,nint data);

    static HashSet<uint> Running(InstalledChat app){
        var ids=new HashSet<uint>();
        using var self=Process.GetCurrentProcess();
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(app.Path))){
            using(p)try{
                if(p.SessionId==self.SessionId)ids.Add((uint)p.Id);
            }catch{}
        }
        return ids;
    }
    public static bool Exists(InstalledChat app)=>Running(app).Count>0;
    static bool HasRect(Identifier key,out System.Windows.Point pt){
        bool ok=Shell_NotifyIconGetRect(ref key,out var r)==0&&r.Right>r.Left&&r.Bottom>r.Top;
        pt=new((r.Left+r.Right)*.5,(r.Top+r.Bottom)*.5);return ok;
    }
    static Identifier? Locate(InstalledChat app){
        var running=Running(app);
        if(running.Count==0)return null;
        var uids=new HashSet<uint>{app.Kind==ChatApp.QQ?3u:0u};
        int size=Marshal.SizeOf<Identifier>();
        try{
            // Require a callback window owned by this client even for registry matches.
            using var root=Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
            if(root!=null)foreach(var name in root.GetSubKeyNames()){
                using var key=root.OpenSubKey(name);
                if(!string.Equals(key?.GetValue("ExecutablePath") as string,app.Path,StringComparison.OrdinalIgnoreCase))continue;
                if(key!.GetValue("UID") is int k)uids.Add(unchecked((uint)k));
            }
        }catch{}
        Identifier? match=null;
        bool Check(nint w,nint data){
            GetWindowThreadProcessId(w,out var pid);
            if(running.Contains(pid))foreach(uint id in uids){
                var key=new Identifier{Window=w,Size=size,Id=id};
                if(!HasRect(key,out _)||!app.Matches(pid))continue;
                match=key;return false;
            }
            return true;
        }
        EnumWindows(Check,0);
        nint after=0;
        for(int i=0;i<2048&&match==null;i++){
            after=FindWindowEx(-3,after,null,null);if(after==0)break;
            Check(after,0);
        }
        return match;
    }
    static AutomationElement? ButtonAt(nint area,System.Windows.Point pt){
        if(area==0||!IsWindowVisible(area))return null;
        var buttons=AutomationElement.FromHandle(area).FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ClassNameProperty,"SystemTray.NormalButton"));
        foreach(AutomationElement b in buttons){
            if(b.Current.IsEnabled&&!b.Current.IsOffscreen&&b.Current.BoundingRectangle.Contains(pt))return b;
        }
        return null;
    }
    static bool Invoke(AutomationElement? button){
        if(button==null||!button.TryGetCurrentPattern(InvokePattern.Pattern,out object pattern))return false;
        ((InvokePattern)pattern).Invoke();return true;
    }
    static bool IsChevron(AutomationElement b)=>b.Current.Name is "显示隐藏的图标" or "显示隐藏图标" or
        "Show hidden icons" or "Show hidden icons." or "顯示隱藏的圖示" or "隐藏图标";
    static nint Overflow()=>FindWindow("TopLevelWindowForOverflowXamlIsland",null);
    // Runs on a worker MTA. Keep the same physical coordinate system throughout
    // the transaction, including while the overflow animation is in progress.
    public static bool Restore(InstalledChat app,CancellationToken stop){
        bool expanded=false,activated=false;
        var previous=SetThreadDpiAwarenessContext(-4);
        void Wait(int ms){if(stop.WaitHandle.WaitOne(ms))stop.ThrowIfCancellationRequested();}
        AutomationElement? arrow=null;
        try{
            var tray=FindWindow("Shell_TrayWnd",null);
            if(tray==0||Locate(app) is not {} key||!HasRect(key,out var pt))return false;
            GetWindowThreadProcessId(tray,out var explorerId);
            using(var explorer=Process.GetProcessById((int)explorerId))
                if(!explorer.ProcessName.Equals("explorer",StringComparison.OrdinalIgnoreCase))return false;
            var item=ButtonAt(tray,pt);
            if(item!=null&&IsChevron(item)){
                arrow=item;
                if(!IsWindowVisible(Overflow())){
                    stop.ThrowIfCancellationRequested();
                    if(!Invoke(arrow))return false;
                    expanded=true;
                    Wait(350);
                }
                item=null;
            }
            // Never click a coordinate. Re-resolve the shell element after overflow reflow.
            for(int retry=0;retry<5;retry++){
                stop.ThrowIfCancellationRequested();
                var overflow=Overflow();
                if(HasRect(key,out pt)){
                    item=ButtonAt(overflow,pt)??ButtonAt(tray,pt);
                    if(item!=null&&!IsChevron(item)&&item.Current.ProcessId==explorerId&&
                        HasRect(key,out var check)&&item.Current.BoundingRectangle.Contains(check)){
                        if(key.Window!=0){
                            GetWindowThreadProcessId(key.Window,out var owner);
                            if(!app.Matches(owner))return false;
                        }
                        GetWindowThreadProcessId(GetForegroundWindow(),out var front);
                        if(app.Matches(front)){activated=true;return true;}
                        stop.ThrowIfCancellationRequested();
                        if(!Invoke(item))return false;
                        for(int i=0;i<18;i++){
                            Wait(55);
                            GetWindowThreadProcessId(GetForegroundWindow(),out var active);
                            if(app.Matches(active)){activated=true;return true;}
                        }
                        return false;
                    }
                }
                Wait(75);
            }
        }catch{}
        finally{
            // Explorer dismisses its flyout when the client takes focus.
            // Toggling the chevron during that animation would take focus back.
            if(expanded&&!activated&&IsWindowVisible(Overflow())&&GetForegroundWindow()==Overflow())
                try{Invoke(arrow);}catch{}
            if(previous!=0)SetThreadDpiAwarenessContext(previous);
        }
        return false;
    }
}
