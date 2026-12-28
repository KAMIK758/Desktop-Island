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
    int shellMessage;
    volatile int pendingGeneration;
    readonly HashSet<nint> activeBanners=new();
    bool shellListening,pendingFallback;
    long lastNative=-10000,lastFallback=-10000,nextHookCheck;
    string lastSignal="";
    ChatNotice? fallbackNotice;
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
        // Observe only WeChat's window-show signal. An additional opt-in controls popup text.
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
        if(cls is "WeChatNewMessageWnd" or "WeChatToastWnd" or "NewMsgWnd")
            return width is >=160 and <=560&&height is >=38 and <=245&&width>height;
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
            if(banner)_=InspectBanner(hwnd,pid);
            else _=QueueFallback(false);
        }catch{}
    }
    void CancelFallback(){pendingGeneration++;pendingFallback=false;fallbackNotice=null;}
    static bool NoDetails(string value){
        var clean=value.Trim().TrimEnd('。','.','！','!');
        return clean is "" or "新消息" or "有新消息" or "你收到了一条消息" or "请打开微信查看"||
            System.Text.RegularExpressions.Regex.IsMatch(clean,@"^(你|您)?(有|收到|收到了)([0-9一二三四五六七八九十多]+条)?(新的?|未读)消息$");
    }
    async Task InspectBanner(nint hwnd,uint pid){
        if(!activeBanners.Add(hwnd))return;
        int generation=pendingGeneration;
        try{
            await Task.Delay(155);
            if(generation!=pendingGeneration||!CanFallback)return;
            var banner=IdentifyBanner(hwnd,pid);
            if(banner==null){
                await Task.Delay(180);
                if(generation!=pendingGeneration||!CanFallback)return;
                banner=IdentifyBanner(hwnd,pid);
            }
            if(banner==null)return;
            if(!chatApps.ContainsKey(ChatApp.WeChat))await LoadApps();
            if(generation!=pendingGeneration||!CanFallback)return;
            var result=CanReadBanner?await ReadBanner(banner,generation):null;
            if(generation!=pendingGeneration||!CanFallback||Now-lastNative<1000)return;
            if(result==null||!CanReadBanner){await QueueFallback(true);return;}
            var prior=fallbackNotice is {Generic:true}?fallbackNotice:null;
            fallbackNotice=logic.Chat(result.Title,result.Body,Now,replace:prior);
            lastFallback=Now;
            lastSignal=$"微信{result.Method}  ·  {DateTime.Now:HH:mm}";
            ShowNotices();
        }catch{if(generation==pendingGeneration)await QueueFallback(true);}
        finally{activeBanners.Remove(hwnd);}
    }
    async Task QueueFallback(bool banner){
        if(!CanFallback||pendingFallback||Now-lastNative<1800||Now-lastFallback<3000)return;
        int gen=pendingGeneration;pendingFallback=true;
        await Task.Delay(banner?480:1250);
        if(gen!=pendingGeneration)return;
        pendingFallback=false;
        if(!CanFallback||Now-lastNative<1800||Now-lastFallback<3000||logic.Messages.Any(m=>m.App==ChatApp.WeChat))return;
        lastFallback=Now;
        lastSignal=(banner?"微信弹窗 · 无可用正文":"微信闪烁 · 无可用正文")+$"  ·  {DateTime.Now:HH:mm}";
        fallbackNotice=logic.Chat("微信 · 有新消息",prefs.Body?"点击打开微信查看":"",Now,generic:true);
        ShowNotices();
    }
    void ReceiveMessage(string title,string body){
        if(!prefs.MessagesEnabled||prefs.Dnd||closing)return;
        var app=bridge.LastMessageSource=="微信"||title.StartsWith("微信",StringComparison.Ordinal)?ChatApp.WeChat:ChatApp.QQ;
        if(bridge.LastMessageIcon!=null)toastIcons[app]=bridge.LastMessageIcon;
        if(!test&&!chatApps.ContainsKey(app))_=LoadApps();
        bool generic=NoDetails(body);
        ChatNotice? replacement=null;
        if(app==ChatApp.WeChat){
            if(fallbackNotice is {} prior&&logic.Messages.Contains(prior)){
                if(!prior.Generic&&generic)return;
                if(prior.Generic||Now-lastFallback<2000&&(prior.Title==title||prior.Body==body||title=="微信"||prior.Title=="微信")){
                    if(!prior.Generic&&prior.Count>1){
                        // Keep the earlier texts in a merged card when the native copy arrives.
                        if(prior.LatestLength<prior.Body.Length)body+=prior.Body[prior.LatestLength..];
                    }
                    replacement=prior;
                }
            }
            if(!generic){CancelFallback();lastNative=Now;}
            lastSignal=$"微信系统通知{(generic?" · 无可用正文":"")}  ·  {DateTime.Now:HH:mm}";
        }else lastSignal=$"QQ 系统通知  ·  {DateTime.Now:HH:mm}";
        var chat=logic.Chat(title,prefs.Body?body:"",Now,generic,replace:replacement);
        if(app==ChatApp.WeChat&&generic){fallbackNotice=chat;lastFallback=Now;}
        ShowNotices();
    }
    void UpdateMessages(){
        leader.CancelFallback();
        bridge.SetQuiet(prefs.Dnd||!prefs.MessagesEnabled);
        leader.SetupFallback();
        logic.ClearChats();leader.Schedule();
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
            LineItem("微信弹窗文字",!prefs.Body?"需完整模式":!prefs.WeChatFallback?"需兼容提醒":prefs.BannerText?"本机识别已开":"开启本机识别",()=>{
                if(!prefs.Body||!prefs.WeChatFallback)return;
                prefs.BannerText=!prefs.BannerText;UpdateMessages();
            },prefs.BannerText&&prefs.Body&&prefs.WeChatFallback),
            MarginOf(Box(Stack(receiveText,Space(0,4),watchText)),0,5,0,8));
        var note=Text("",12,Grey);note.TextWrapping=TextWrapping.Wrap;note.LineHeight=18;
        note.Text="优先展示系统通知。弹窗文字仅在完整模式下读取微信新消息弹窗，可在本机识别画面，不保存。只有闪烁信号或微信隐藏正文时，仅能提示。";
        p.Children.Add(note);
        void Demo(ChatApp kind){
            if(prefs.Dnd){Mute();return;}
            if(!prefs.MessagesEnabled){EnableMessages();return;}
            var app=InstalledChat.Name(kind);
            Collapse();
            logic.Chat(app+" · 本地测试",prefs.Body?$"这是本机演示，点击可打开{app}。未向任何人发送消息。":"",Now,demo:true);
            ShowNotices();
        }
        Button TestButton(ChatApp app,string label)=>Btn(Row(ChatIcon(app,18),Space(6),Text(label,12,White)),
            ()=>Demo(app),Muted,label,106,33);
        var demo=enabled&&!prefs.Dnd?Row(TestButton(ChatApp.WeChat,"测试微信"),Space(6),TestButton(ChatApp.QQ,"测试 QQ")):
            Row(Btn(Text(prefs.Dnd?"关闭勿扰":"开启同步",12,Mint),()=>Demo(ChatApp.WeChat),Selection));
        p.Children.Add(MarginOf(Split(Btn(Text("系统通知设置",12,Grey),()=>Launch("ms-settings:notifications"),Muted,"系统通知设置",122,33),demo),0,8));
        RefreshMessageStatus();
        return p;
    }
}
