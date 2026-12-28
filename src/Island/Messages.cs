using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Forms=System.Windows.Forms;

namespace Island;
internal partial class Notch
{
    const string TipTitle="微信提醒未开启";
    int shellMessage, pendingGeneration;
    bool shellListening,pendingFallback;
    long lastNative=-10000,lastFallback=-10000,nextHookCheck;
    string lastSignal="";
    Notice? fallbackNotice;
    WinEvent? bannerCallback;
    readonly Dictionary<uint,nint> bannerHooks=new();
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]static extern int RegisterWindowMessage(string text);
    [DllImport("user32.dll")]static extern bool RegisterShellHookWindow(nint hwnd);
    [DllImport("user32.dll")]static extern bool DeregisterShellHookWindow(nint hwnd);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    bool CanFallback=>prefs.MessagesEnabled&&prefs.WeChatFallback&&!prefs.Dnd&&!closing;
    async Task OfferMessages(){
        await Task.Delay(2400);
        if(closing||prefs.MessagesEnabled||prefs.Dnd||members.Any(n=>n.opened||n.desktop==Desktop.Full))return;
        prefs.MessageTipSeen=true;Save();
        Notify(TipTitle,"点击配置消息同步",2);
    }
    void SetupFallback(){
        if((test&&!screenCheck)||leader!=this)return;
        if(!CanFallback){StopFallback();return;}
        if(!shellListening){
            shellMessage=RegisterWindowMessage("SHELLHOOK");
            shellListening=shellMessage!=0&&RegisterShellHookWindow(handle);
        }
        ScanWeChat();
    }
    void StopFallback(){
        CancelFallback();
        if(shellListening)DeregisterShellHookWindow(handle);
        shellListening=false;
        foreach(var hookId in bannerHooks.Values)UnhookWinEvent(hookId);
        bannerHooks.Clear();
    }
    void ScanWeChat(){
        nextHookCheck=Now+12000;
        if(!CanFallback||(test&&!screenCheck))return;
        // WINEVENT_OUTOFCONTEXT. Only watch window-show events from local Weixin/WeChat.
        // No window text, accessibility contents, message databases or screenshots are read.
        bannerCallback??=(_,_,hwnd,obj,child,_,_)=>{
            if(!test&&obj==0&&child==0&&CanFallback)Ui(()=>WechatSignal(hwnd,true));
        };
        var active=new HashSet<uint>();
        try{
            using var self=Process.GetCurrentProcess();
            foreach(var name in new[]{"Weixin","WeChat"})
            foreach(var p in Process.GetProcessesByName(name)){
                using(p){
                    try{if(p.SessionId==self.SessionId)active.Add((uint)p.Id);}catch{}
                }
            }
            foreach(var id in bannerHooks.Keys.Where(id=>!active.Contains(id)).ToArray()){
                UnhookWinEvent(bannerHooks[id]);bannerHooks.Remove(id);
            }
            foreach(var id in active){
                if(bannerHooks.ContainsKey(id))continue;
                var hookId=SetWinEventHook(0x8002,0x8002,0,bannerCallback,id,0,2);
                if(hookId!=0)bannerHooks.Add(id,hookId);
            }
        }catch{}
    }
    static bool BannerCandidate(string cls,long flags,double width,double height,double right,double bottom,double top){
        if(cls is "WeChatNewMessageWnd" or "WeChatToastWnd" or "NewMsgWnd")return true;
        bool qt=cls.StartsWith("Qt",StringComparison.Ordinal)&&cls.Contains("QWindow",StringComparison.Ordinal);
        if(!qt || cls.Contains("Popup",StringComparison.OrdinalIgnoreCase)||cls.Contains("Tooltip",StringComparison.OrdinalIgnoreCase))return false;
        // A floating utility menu or conversation window is not a new-message banner.
        return (flags&0x08000008)!=0&&width is >=208 and <=520&&height is >=48 and <=220
            &&width>height*1.55 && right is >=-24 and <=80 && (bottom is >=-24 and <=128||top is >=-24 and <=80);
    }
    void WechatSignal(nint hwnd,bool banner){
        if(!CanFallback||hwnd==0||hwnd==GetForegroundWindow())return;
        try{
            GetWindowThreadProcessId(hwnd,out var pid);
            if(pid==0)return;
            using var proc=Process.GetProcessById((int)pid);
            if(proc.ProcessName is not ("Weixin" or "WeChat"))return;
            if(banner){
                if(!IsWindowVisible(hwnd)||!GetWindowRect(hwnd,out var r))return;
                var cls=new StringBuilder(120);GetClassName(hwnd,cls,cls.Capacity);
                var work=Forms.Screen.FromHandle(hwnd).WorkingArea;
                var factor=Math.Max(1,GetDpiForWindow(hwnd)/96d);
                if(!BannerCandidate(cls.ToString(),(long)GetStyle(hwnd,-20),(r.Right-r.Left)/factor,
                    (r.Bottom-r.Top)/factor,(work.Right-r.Right)/factor,(work.Bottom-r.Bottom)/factor,(r.Top-work.Top)/factor))return;
            }
            _=QueueFallback(banner);
        }catch{}
    }
    void CancelFallback(){pendingGeneration++;pendingFallback=false;}
    async Task QueueFallback(bool banner){
        if(!CanFallback||pendingFallback||Now-lastNative<3800||Now-lastFallback<6500)return;
        int gen=++pendingGeneration;pendingFallback=true;
        await Task.Delay(1250);
        if(gen!=pendingGeneration)return;
        pendingFallback=false;
        if(!CanFallback||Now-lastNative<3800||logic.Message!=null)return;
        lastFallback=Now;
        lastSignal=(banner?"微信弹窗":"微信任务栏闪烁")+$"  ·  {DateTime.Now:HH:mm}";
        messageIcon=null;
        logic.Notify("微信 · 有新提醒","请打开微信查看",0,Now);
        fallbackNotice=logic.Message;
        ShowNotices();
    }
    void ReceiveMessage(string title,string body){
        if(!prefs.MessagesEnabled||prefs.Dnd||closing)return;
        if(bridge.LastMessageSource=="微信"||title.StartsWith("微信",StringComparison.Ordinal)){
            CancelFallback();lastNative=Now;
            lastSignal=$"微信系统通知  ·  {DateTime.Now:HH:mm}";
            if(fallbackNotice==logic.Message)logic.Message=null;
            fallbackNotice=null;
        }
        messageIcon=bridge.LastMessageIcon;
        Notify(title,prefs.Body?body:"",0);
    }
    void UpdateMessages(){
        leader.CancelFallback();
        bridge.SetQuiet(prefs.Dnd||!prefs.MessagesEnabled);
        leader.SetupFallback();
        logic.Message=null;
        Save();Each(n=>n.Draw());
    }
    async void EnableMessages(){
        if(test||modal)return;
        modal=true;
        try{
            prefs.MessagesEnabled=true;prefs.MessageTipSeen=true;
            if(bridge.NotificationStatus!="已授权"&&!bridge.NotificationStatus.StartsWith("已拒绝"))
                await bridge.EnableNotificationsAsync();
            UpdateMessages();
        }finally{modal=false;}
    }
    TextBlock? receiveText,watchText;
    string diagnostic="";
    void RefreshMessageStatus(){
        var state=bridge.NotificationStatus+"-"+prefs.MessagesEnabled;
        if(diagnostic!=state){Draw(false);return;}
        if(receiveText==null||watchText==null)return;
        receiveText.Text=!prefs.MessagesEnabled?"同步已关闭，点击上方按钮开启。":prefs.Dnd?"勿扰已开启，提醒已暂停。":bridge.NotificationDetail;
        watchText.Text=leader.lastSignal!=""?"最近收到  "+leader.lastSignal:
            !prefs.MessagesEnabled?"开启后仅处理新提醒，不补发历史。":
            !prefs.WeChatFallback?"微信兼容提醒已关闭":
            leader.bannerHooks.Count>0?"已检测到微信  ·  等待新提醒":
            leader.shellListening?"等待微信启动或任务栏提醒":"暂未检测到微信提醒通道";
    }
    FrameworkElement MessagesPage()
    {
        diagnostic=bridge.NotificationStatus+"-"+prefs.MessagesEnabled;
        bool enabled=prefs.MessagesEnabled;
        var granted=bridge.NotificationStatus=="已授权";
        var denied=bridge.NotificationStatus.StartsWith("已拒绝");
        Grid LineItem(string title,string action,Action act,bool on=false)=>
            MarginOf(Split(Text(title),Btn(Text(action,12,on?Mint:White),act,on?Selection:Muted,title)),0,2,0,4);
        receiveText=Text("",12,Mint,false,325);watchText=Text("",12,Grey,false,325);
        var p=Stack(LineItem("消息同步",enabled?"已开启 · 关闭":"开启同步",()=>{
                if(!enabled)EnableMessages();
                else{prefs.MessagesEnabled=false;UpdateMessages();}
            },enabled),
            LineItem("Windows 通知访问",granted?"已授权 · 管理":denied?"已拒绝 · 去设置":"申请授权",()=>{
                if(granted||denied)Launch("ms-settings:privacy-notifications");
                else EnableMessages();
            },granted),
            LineItem("微信兼容提醒",prefs.WeChatFallback?"已开启":"已关闭",()=>{prefs.WeChatFallback=!prefs.WeChatFallback;UpdateMessages();},prefs.WeChatFallback),
            LineItem("显示消息正文",prefs.Body?"完整模式":"仅标题",()=>{prefs.Body=!prefs.Body;UpdateMessages();},prefs.Body),
            MarginOf(Box(Stack(receiveText,Space(0,4),watchText)),0,5,0,8));
        var note=Text("",12,Grey);note.TextWrapping=TextWrapping.Wrap;note.LineHeight=18;
        note.Text="系统通知可显示正文。兼容提醒只识别微信闪烁或弹窗，不读取聊天内容。共享屏幕时可开启勿扰。";
        p.Children.Add(note);
        p.Children.Add(MarginOf(Split(Btn(Text("系统通知设置",12),()=>Launch("ms-settings:notifications"),Muted),
            Btn(Text(prefs.Dnd?"关闭勿扰":enabled?"测试岛上提醒":"开启同步",12,Mint),()=>{
                if(prefs.Dnd){Mute();return;}
                if(!prefs.MessagesEnabled){EnableMessages();return;}
                Collapse();leader.messageIcon=null;Notify("微信 · 本地测试","仅测试显示，未向微信发送消息。",0);
            },Selection)),0,8));
        RefreshMessageStatus();
        return p;
    }
}
