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
    readonly DispatcherTimer hover=new(){Interval=TimeSpan.FromMilliseconds(100)};
    readonly DispatcherTimer expiry=new();
    static long Now=>Environment.TickCount64;
    static readonly string[] Keys={"Ctrl + Alt + D","Ctrl + Alt + I","Ctrl + Alt + M","关闭"};
    void StartHost()
    {
        handle=new WindowInteropHelper(this).Handle;
        SetStyle(handle,-20,GetStyle(handle,-20)|0x08000080);
        HwndSource.FromHwnd(handle)?.AddHook(WndProc);
        // DpiChanged is a routed event. A child joining the live visual
        // tree must not re-enumerate the desktop or snap the parent back.
        DpiChanged+=(_,e)=>{
            if(ReferenceEquals(e.OriginalSource,this)&&e.NewDpi.PixelsPerInchX!=layoutDpi)DpiSettled();
        };
        if(test&&!screenCheck)SetWindowPos(handle,-2,-9000,-9000,0,0,0x11);
        else { display??=Forms.Screen.PrimaryScreen; SetPosition();Ui(SetPosition); }
        initialized=true;
        if(leader!=this){Draw(false);return;}
        if(test&&screenCheck)SyncDisplays(true);
        if(test&&!hostCheck)return;
        moveHook=(_,evt,_,_,_,_,_)=>{
            Each(n=>{n.moving=evt==10;n.PollDesktop();});
        };
        if(!test)hook=SetWinEventHook(10,11,0,moveHook,0,0,2);
        if(!test){StartDesktopEvents();_ = LoadApps();}
        ConfigureHotkey();
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("打开灵动岛",null,(_,_)=>AtMouse().Open(View.Home));
        quietItem=new Forms.ToolStripMenuItem("勿扰模式",null,(_,_)=>Mute()) {Checked=prefs.Dnd};
        menu.Items.Add(quietItem);
        var timed=new Forms.ToolStripMenuItem("定时勿扰");
        foreach(int duration in new[]{15,30,60})timed.DropDownItems.Add(duration==60?"1 小时":$"{duration} 分钟",null,(_,_)=>SetQuiet(true,duration));
        menu.Items.Add(timed);
        menu.Items.Add("最近通知",null,(_,_)=>AtMouse().Open(View.History));
        menu.Items.Add("微信与 QQ 通知",null,(_,_)=>AtMouse().Open(View.Messages));
        menu.Items.Add("设置",null,(_,_)=>AtMouse().Open(View.Settings));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出灵动岛",null,(_,_)=>Close());
        tray=new Forms.NotifyIcon {Text=prefs.Dnd?"灵动岛 · 勿扰已开启":"灵动岛",Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Application,ContextMenuStrip=menu,Visible=!test};
        tray.MouseClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left)AtMouse().Open(View.Home);};
        bridge.MusicChanged+=m=>Each(n=>n.Music(m));
        bridge.Message+=ReceiveMessage;
        bridge.SystemNotice+=s=>Notify(s,"",1);
        ConnectCodex(codex);
        if(!test){SyncDisplays(true);Each(n=>n.PollDesktop());SetupFallback();}
        Draw(false);
        tick.Start();
        bridge.SetQuiet(prefs.Dnd||!prefs.MessagesEnabled);
        bridge.Start(!test);
        if(!test)StartPrivacy();
        codex.SetQuiet(prefs.Dnd);
        codex.Start();
        _=CheckStartup();
        if(prefs.Place!=null)_=RefreshWeather();
        if(!test&&!prefs.MessagesEnabled&&!prefs.MessageTipSeen&&!prefs.Dnd)_=OfferMessages();
    }
    void ConnectCodex(CodexSource source){
        // The UI dispatcher can be behind the reader. An old queued result
        // must not flash after a profile change, including A -> B -> A.
        source.Changed+=s=>Ui(()=>{
            if(ReferenceEquals(s.Scope,source.CurrentScope))ApplyCodex(s);
        });
        source.Completed+=s=>{
            var scope=source.CurrentScope;
            Ui(()=>{
                if(scope!=null&&ReferenceEquals(scope,source.CurrentScope)&&ReferenceEquals(scope,agent.Scope))
                    Notify(Logic.CompletionTitle,s,4);
            });
        };
    }
    void Ui(Action work){if(!closing)Dispatcher.BeginInvoke(()=>{if(!closing)work();});}
    void StopHost()
    {
        closing=true;
        ReleaseFrameTiming();
        selection?.Cancel();
        captureMonitor?.Dispose();water.Stop();
        hourlyDelay?.Stop();
        checkmarkClock?.Stop();
        EndTrackChange();
        ClearDropFlight();
        edgeWatch.Stop();
        StopContentFade();
        StopBreathing();
        glint.Stop();
        tick.Stop(); hover.Stop(); expiry.Stop();routeClock.Stop();
        if(leader!=this){leader.members.Remove(this);leader.SyncMessagePause();leader.UpdateEdgeWatch();return;}
        StopDesktopEvents();
        windowChoices.Clear();WatchWindowChoices();
        foreach(var child in members.ToArray())if(child!=this)child.Close();
        StopFallback();
        displayTimer?.Stop();
        if(hotOk)UnregisterHotKey(handle,721);
        if(hook!=0)UnhookWinEvent(hook);
        if(tray!=null){tray.Visible=false;tray.ContextMenuStrip?.Dispose();tray.Icon?.Dispose();tray.Dispose();}
        bridge.Dispose(); codex.Dispose(); weather.Dispose();
    }
    void ConfigureHotkey()
    {
        if(leader!=this){leader.ConfigureHotkey();return;}
        if(test)return;
        if(hotOk)UnregisterHotKey(handle,721);
        hotOk=prefs.Hotkey<3 && RegisterHotKey(handle,721,0x4003,"DIM"[prefs.Hotkey]);
    }
    static Point DesktopPoint(nint packed,System.Drawing.Rectangle bounds){
        // Native hit and wheel messages contain two 16-bit coordinates. Pick
        // the equivalent signed value nearest the receiving monitor, even on
        // desktops that extend past +/-32767 physical pixels.
        int x=bounds.Left+bounds.Width/2,y=bounds.Top+bounds.Height/2;
        return new Point(x+unchecked((short)((long)packed-x)),
                         y+unchecked((short)(((long)packed>>16)-y)));
    }
    nint WndProc(nint hwnd,int msg,nint wp,nint lp,ref bool handled)
    {
        if(msg==0x312 && wp==721){Mute();handled=true;}
        if(!test&&leader==this&&shellMessage!=0&&msg==shellMessage&&wp==0x8006)WechatSignal(lp,false);
        if(msg==0x2e0)DpiSettled();
        if(!test&&leader==this){
            bool reconnect=msg==0x219&&wp==7||msg==0x218&&wp==18;
            if(reconnect||msg is 0x7e or 0x1a)QueueDisplays();
            if(reconnect)captureMonitor?.Reconnect();
        }
        if(msg==0x21&&!opened){handled=true;return 3;}
        // A WS_EX_NOACTIVATE overlay may receive a native wheel message
        // before WPF has updated its mouse target, especially at the top gap.
        if(msg==0x84||msg==0x20A){
            var point=PointFromScreen(DesktopPoint(lp,display?.Bounds??default));
            if(msg==0x20A){
                handled=WheelAtPoint(unchecked((short)((long)wp>>16)),point);
                return 0;
            }
            if(!OverInteractiveArea(point)&&!InDropGap(point)){handled=true;return -1;}
        }
        return 0;
    }
    bool OnIsland(Point p){
        return frame.IsHitTestVisible&&frame.Visibility==Visibility.Visible&&frame.Clip.FillContains(TranslatePoint(p,frame));
    }
    void SetPosition()=>AlignWindow();
    Desktop Detect()=>InspectDesktop(out _);
    void PollDesktop()
    {
        if(!initialized||closing||leader.snipping||modal||dragging||receivingDrop)return;
        if(opened){
            bool pressed=MouseDownAnywhere();
            if(!outsideDown&&pressed&&!PanelBusy&&!PointerOnPanel())Collapse();
            if(opened&&HoverEnabled&&!leader.edgeWatch.IsEnabled){
                TrackPanelPointer(PointerOnPanel());
                leader.UpdateEdgeWatch();
            }
            outsideDown=pressed;
            if(opened)return;
        }
        var d=InspectDesktop(out var owner);
        if(d==desktop&&owner==maxOwner)return;
        bool keepPreview=d==Desktop.Slim&&desktop==Desktop.Slim&&peek&&owner.Valid;
        if(owner!=maxOwner)HideChoiceFeedback();
        desktop=d;maxOwner=owner;
        if(!keepPreview){peek=false;hover.Stop();leave.Stop();}
        Draw();
    }
    static bool MouseDownAnywhere()=>(GetAsyncKeyState(1)&0x8000)!=0||(GetAsyncKeyState(2)&0x8000)!=0;
    void PersistTimer(){prefs.SavedTimer=timer.Snapshot();Save();}
    void Mute()=>leader.SetQuiet(!prefs.Dnd,0);
    void EndTimedQuiet(DateTimeOffset now){
        if(prefs.EndQuietIfDue(now))SetQuiet(false,0);
    }
    void SetQuiet(bool enabled,int minutes)
    {
        if(leader!=this){leader.SetQuiet(enabled,minutes);return;}
        prefs.SetQuiet(enabled,minutes,DateTimeOffset.Now);
        logic.Quiet=prefs.Dnd;
        previewLightUntil=0;
        codex.SetQuiet(prefs.Dnd);
        CancelFallback();if(!test)SetupFallback();
        bridge.SetQuiet(prefs.Dnd||!prefs.MessagesEnabled);
        logic.Clear();Schedule();
        if(quietItem!=null)quietItem.Checked=prefs.Dnd;
        if(tray!=null)tray.Text=prefs.Dnd?"灵动岛 · 勿扰已开启":"灵动岛";
        Save();Each(n=>n.Draw());
    }
    void Save(){if((!test||sampleFile!=null)&&!prefs.Save(sampleFile)&&leader.tray!=null)leader.tray.Text="灵动岛 · 本次设置未能写入磁盘";}
    string startup="检查中";
    async Task CheckStartup(bool change=false)
    {
        if(leader!=this){await leader.CheckStartup(change);return;}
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
        Each(n=>{if(n.opened&&n.view==View.Settings)n.Draw();});
    }
    bool Launch(string path)
    {
        if(test)return File.Exists(path);
        try {Process.Start(new ProcessStartInfo(path){UseShellExecute=true});return true;}
        catch {return false;}
    }
}
