using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace Island;

// Windows 11 can display the location glyph for a one-shot fix without
// writing a matching ConsentStore event. Observe only the shell's system
// status badges. Never invoke an item or open the notification area.
internal sealed class LocationBadge : IDisposable
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern nint FindWindow(string name,string? caption);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern nint FindWindowEx(nint parent,nint after,string name,string? caption);
    static nint Host(){
        nint bar=FindWindow("Shell_TrayWnd",null);
        if(bar==0)return 0;
        var bridge=FindWindowEx(bar,0,"Windows.UI.Composition.DesktopWindowContentBridge",null);
        return bridge==0?bar:bridge;
    }
    static bool Label(string? s)=>s!=null&&(
        s.Contains("位置")||s.Contains("定位")||s.Contains("location",StringComparison.OrdinalIgnoreCase));
    internal static bool Matches(string cls,string id,bool offscreen,string? name,string? help)=>
        !offscreen&&id=="SystemTrayIcon"&&(cls is "SystemTray.AccentText" or "SystemTray.AccentButton")&&
        (Label(name)||Label(help));

    readonly Func<nint> host;
    readonly Action wake;
    readonly AutoResetEvent signal=new(false);
    volatile bool stopped;
    // A negative lease means this Explorer instance is not yet reachable.
    long expires=-1;
    internal bool Active=>Environment.TickCount64<Volatile.Read(ref expires);

    internal LocationBadge(Action wake):this(wake,Host){}
    internal LocationBadge(Action wake,Func<nint> host){
        this.wake=wake;this.host=host;
        // A slow or restarting Explorer cannot block the UI or other sensors.
        var thread=new Thread(Run){IsBackground=true,Name="Island.LocationBadge"};
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }
    void Signal(){
        try{signal.Set();}catch(ObjectDisposedException){}
    }
    internal void Reconnect()=>Signal();
    public void Dispose(){stopped=true;Signal();}

    void Run(){
        AutomationElement? area=null;
        nint hwnd=0;
        // A UIA subtree event subscription also makes WPF create automation
        // providers on unrelated redraws. On long-lived desktops their native
        // event handles can accumulate. Use a filtered pull on this thread only.
        try{
            // This filter runs before requesting labels. No app buttons, clock,
            // notification text or third-party tray icon names are collected.
            var icons=new AndCondition(
                new PropertyCondition(AutomationElement.AutomationIdProperty,"SystemTrayIcon"),
                new OrCondition(
                    new PropertyCondition(AutomationElement.ClassNameProperty,"SystemTray.AccentText"),
                    new PropertyCondition(AutomationElement.ClassNameProperty,"SystemTray.AccentButton")));
            var frame=new PropertyCondition(AutomationElement.AutomationIdProperty,"TaskbarFrameRepeater");
            var cache=new CacheRequest{AutomationElementMode=AutomationElementMode.None};
            foreach(var property in new[]{AutomationElement.ClassNameProperty,AutomationElement.AutomationIdProperty,
                AutomationElement.NameProperty,AutomationElement.HelpTextProperty,AutomationElement.IsOffscreenProperty})cache.Add(property);
            bool previous=false;
            long hold=0;
            while(!stopped){
                int delay=1100;
                try{
                    var next=host();
                    if(next!=hwnd||area==null){
                        area=null;
                        hwnd=next;
                        previous=false;
                        hold=0;
                        if(next==0){
                            bool lit=Active;
                            Volatile.Write(ref expires,-1);
                            if(lit&&!stopped)wake();
                            signal.WaitOne(delay);
                            continue;
                        }
                        var parent=AutomationElement.FromHandle(next);
                        area=parent.FindFirst(TreeScope.Descendants,frame)??parent;
                    }
                    bool on=false;
                    using(cache.Activate()){
                        foreach(AutomationElement item in area.FindAll(TreeScope.Descendants,icons)){
                            var v=item.Cached;
                            if(Matches(v.ClassName,v.AutomationId,v.IsOffscreen,v.Name,v.HelpText)){on=true;break;}
                        }
                    }
                    long now=Environment.TickCount64;
                    bool was=Active;
                    if(on&&!previous)hold=now+1200;
                    previous=on;
                    // A lease prevents a stalled shell from leaving the arrow
                    // permanently lit. New states wake the shared sensor loop.
                    Volatile.Write(ref expires,on?now+1800:hold);
                    if(was!=Active&&!stopped)wake();
                    delay=on?240:650;
                }catch(Exception){area=null;hwnd=0;}
                if(!stopped)signal.WaitOne(delay);
            }
        }finally{
            Volatile.Write(ref expires,-1);
            signal.Dispose();
        }
    }
}
