using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Windows.ApplicationModel;

namespace Island;
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var app=new Application { ShutdownMode=ShutdownMode.OnMainWindowClose };
        if(args.Length>0 && args[0]=="--island-test")return Checks.Run(app,args.Skip(1).ToArray());
        using var mutex=new Mutex(true,@"Local\DesktopIsland.107EA17C",out var first);
        if(!first)return 0;
        var main=new Notch(false);
        return app.Run(main);
    }
}
internal partial class Notch : Window
{
    [StructLayout(LayoutKind.Sequential)]struct Rect32 {public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")]static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]static extern bool GetWindowRect(nint hwnd,out Rect32 rect);
    [DllImport("user32.dll")]static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll")]static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(nint hwnd,StringBuilder buf,int size);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")]static extern bool RegisterHotKey(nint hwnd,int id,uint mod,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(nint hwnd,int id);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]static extern nint GetStyle(nint hwnd,int n);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]static extern nint SetStyle(nint hwnd,int n,nint value);
    [DllImport("user32.dll")]static extern bool SetWindowPos(nint hwnd,nint target,int x,int y,int cx,int cy,uint flags);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(nint hwnd,uint attr,out Rect32 rect,int size);
    [DllImport("shell32.dll")]static extern int SHQueryUserNotificationState(out int state);
    delegate void WinEvent(nint handle,uint evt,nint hwnd,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")]static extern nint SetWinEventHook(uint from,uint to,nint module,WinEvent callback,uint pid,uint thread,uint flags);
    [DllImport("user32.dll")]static extern bool UnhookWinEvent(nint hook);
    nint handle,hook,previous; WinEvent? moveHook;
    Forms.NotifyIcon? tray;
    Forms.ToolStripMenuItem? quietItem;
    bool hotOk, moving, initialized, closing, modal, outsideDown;
    readonly DispatcherTimer tick=new(){Interval=TimeSpan.FromMilliseconds(400)};
    readonly DispatcherTimer hover=new(){Interval=TimeSpan.FromMilliseconds(250)};
    readonly DispatcherTimer expiry=new();
    static long Now=>Environment.TickCount64;
    static readonly string[] Keys={"Ctrl + Alt + D","Ctrl + Alt + I","Ctrl + Alt + M","关闭"};
    void StartHost()
    {
        handle=new WindowInteropHelper(this).Handle;
        SetStyle(handle,-20,GetStyle(handle,-20)|0x80);
        HwndSource.FromHwnd(handle)?.AddHook(WndProc);
        if(test)SetWindowPos(handle,-2,-9000,-9000,0,0,0x11);else SetPosition();
        initialized=true;
        if(test&&!hostCheck)return;
        moveHook=(_,evt,_,_,_,_,_)=>{
            moving=evt==10;
            PollDesktop();
        };
        if(!test)hook=SetWinEventHook(10,11,0,moveHook,0,0,2);
        ConfigureHotkey();
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("打开灵动岛",null,(_,_)=>Open(View.Home));
        quietItem=new Forms.ToolStripMenuItem("勿扰模式",null,(_,_)=>Mute()) {Checked=prefs.Dnd};
        menu.Items.Add(quietItem);
        menu.Items.Add("设置",null,(_,_)=>Open(View.Settings));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出灵动岛",null,(_,_)=>Close());
        tray=new Forms.NotifyIcon {Text=prefs.Dnd?"灵动岛 · 勿扰已开启":"灵动岛",Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Application,ContextMenuStrip=menu,Visible=!test};
        tray.MouseClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left)Open(View.Home);};
        bridge.MusicChanged+=Music;
        bridge.Message+=(title,body)=>{messageIcon=bridge.LastMessageIcon;Notify(title,prefs.Body?body:"",0);};
        bridge.SystemNotice+=s=>Notify(s,"",1);
        codex.Changed+=s=>Ui(()=>Agent(s));
        codex.Completed+=s=>Ui(()=>Notify("Codex 任务完成",s,2));
        codex.Replied+=s=>Ui(()=>Notify("Codex 已回复",s,2));
        if(!test)PollDesktop();
        Draw(false);
        tick.Start();
        bridge.SetQuiet(prefs.Dnd||!prefs.MessagesEnabled);
        bridge.Start(!test);
        codex.Start();
        _=CheckStartup();
        if(prefs.Place!=null)_=RefreshWeather();
    }
    void Ui(Action work){if(!closing)Dispatcher.BeginInvoke(()=>{if(!closing)work();});}
    void StopHost()
    {
        closing=true;
        tick.Stop(); hover.Stop(); expiry.Stop();
        if(hotOk)UnregisterHotKey(handle,721);
        if(hook!=0)UnhookWinEvent(hook);
        if(tray!=null){tray.Visible=false;tray.ContextMenuStrip?.Dispose();tray.Icon?.Dispose();tray.Dispose();}
        bridge.Dispose(); codex.Dispose(); weather.Dispose();
    }
    void ConfigureHotkey()
    {
        if(test)return;
        if(hotOk)UnregisterHotKey(handle,721);
        hotOk=prefs.Hotkey<3 && RegisterHotKey(handle,721,0x4003,"DIM"[prefs.Hotkey]);
    }
    nint WndProc(nint hwnd,int msg,nint wp,nint lp,ref bool handled)
    {
        if(msg==0x312 && wp==721){Mute();handled=true;}
        if(!test&&(msg==0x7e || msg==0x2e0 || msg==0x1a))Ui(SetPosition);
        if(msg==0x21&&!opened){handled=true;return 3;}
        if(msg==0x84){
            var point=PointFromScreen(new Point(unchecked((short)(long)lp),unchecked((short)((long)lp>>16))));
            if(!OnIsland(point)){handled=true;return -1;}
        }
        return 0;
    }
    bool OnIsland(Point p){
        var xy=TranslatePoint(p,shell);
        return shell.Visibility==Visibility.Visible && shell.Clip?.FillContains(xy)==true;
    }
    void SetPosition()
    {
        var m=Forms.Screen.PrimaryScreen;
        if(m==null)return;
        var s=VisualTreeHelper.GetDpi(this);
        var x=m.Bounds.Left+(m.Bounds.Width-(int)Math.Round(Width*s.DpiScaleX))/2;
        SetWindowPos(handle,-1,x,m.Bounds.Top,0,0,0x11);
    }
    Desktop Detect()
    {
        if(moving&&(GetAsyncKeyState(1)&0x8000)!=0)return Desktop.Moving;
        moving=false;
        var win=GetForegroundWindow();
        if(win==handle||win==0)return desktop;
        var screen=Forms.Screen.PrimaryScreen;
        if(screen==null||Forms.Screen.FromHandle(win).DeviceName!=screen.DeviceName||IsIconic(win))return Desktop.Normal;
        var name=new StringBuilder(100);
        GetClassName(win,name,100);
        if(name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow" or "#32768")return Desktop.Normal;
        if(DwmGetWindowAttribute(win,9,out var r,16)!=0&&!GetWindowRect(win,out r))return Desktop.Normal;
        var b=screen.Bounds;
        var wa=screen.WorkingArea;
        bool covers=r.Left<=b.Left+1 && r.Top<=b.Top+1 && r.Right>=b.Right-1 && r.Bottom>=b.Bottom-1;
        SHQueryUserNotificationState(out var state);
        if(covers&&(!IsZoomed(win)||state is 2 or 3 or 4||wa.Height<b.Height-2))return Desktop.Full;
        if(IsZoomed(win)||(r.Top<=wa.Top+2 && r.Left<b.Left+b.Width/2+34 && r.Right>b.Left+b.Width/2-34 && r.Bottom>=wa.Top+wa.Height/3))return Desktop.Slim;
        return Desktop.Normal;
    }
    void PollDesktop()
    {
        if(!initialized||closing||modal||dragging)return;
        var d=Detect();
        if(opened){
            bool pressed=MouseDownAnywhere();
            if(!outsideDown&&pressed&&!OnIsland(Mouse.GetPosition(this)))Collapse();
            outsideDown=pressed;
            if(opened)return;
        }
        if(d!=desktop){
            desktop=d;peek=false;hover.Stop();Draw();
        }
    }
    static bool MouseDownAnywhere()=>(GetAsyncKeyState(1)&0x8000)!=0||(GetAsyncKeyState(2)&0x8000)!=0;
    void Mute()
    {
        logic.Quiet=prefs.Dnd=!prefs.Dnd;
        bridge.SetQuiet(prefs.Dnd||!prefs.MessagesEnabled);
        logic.Clear();
        if(quietItem!=null)quietItem.Checked=prefs.Dnd;
        if(tray!=null)tray.Text=prefs.Dnd?"灵动岛 · 勿扰已开启":"灵动岛";
        Save();Draw();
    }
    void Save(){if(!test&&!prefs.Save()&&tray!=null)tray.Text="灵动岛 · 本次设置未能写入磁盘";}
    string startup="检查中";
    async Task CheckStartup(bool change=false)
    {
        if(test)return;
        try {
            var item=await StartupTask.GetAsync("IslandStartup");
            var state=item.State;
            if(change){
                if(state==StartupTaskState.Enabled){item.Disable();state=item.State;}
                else if(state==StartupTaskState.Disabled)state=await item.RequestEnableAsync();
                else Launch("ms-settings:startupapps");
            }
            startup=state switch {StartupTaskState.Disabled=>"已关闭",StartupTaskState.Enabled=>"已开启",_=>"系统设置"};
        }catch{startup="需安装版";}
        if(opened&&view==View.Settings)Draw();
    }
    bool Launch(string path)
    {
        if(test)return File.Exists(path);
        try {Process.Start(new ProcessStartInfo(path){UseShellExecute=true});return true;}
        catch {return false;}
    }
}
