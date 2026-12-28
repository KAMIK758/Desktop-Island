using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Island;

internal sealed record InstalledChat(ChatApp Kind,string Path,ImageSource? Icon)
{
    internal static string Name(ChatApp app)=>app==ChatApp.QQ?"QQ":"微信";
    internal static bool IsProcess(ChatApp app,string name)=>app==ChatApp.WeChat?
        name.Equals("Weixin",StringComparison.OrdinalIgnoreCase)||name.Equals("WeChat",StringComparison.OrdinalIgnoreCase):
        name.Equals("QQ",StringComparison.OrdinalIgnoreCase)||name.Equals("QQNT",StringComparison.OrdinalIgnoreCase);

    static IEnumerable<string> Candidates(ChatApp app){
        string[] names=app==ChatApp.QQ?["QQ","QQNT"]:["Weixin","WeChat"];
        using var self=Process.GetCurrentProcess();
        foreach(var name in names){
            var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var proc in Process.GetProcessesByName(name)){
                using(proc)try{
                    if(proc.SessionId==self.SessionId&&proc.MainModule?.FileName is {} path)paths.Add(path);
                }catch{}
            }
            foreach(var path in paths)yield return path;
        }
        foreach(var name in names){
            foreach(string hive in new[]{@"HKEY_CURRENT_USER\Software",@"HKEY_LOCAL_MACHINE\Software",@"HKEY_LOCAL_MACHINE\Software\WOW6432Node"}){
                string? path=null,dir=null,displayIcon=null;
                try{
                    path=Registry.GetValue($@"{hive}\Microsoft\Windows\CurrentVersion\App Paths\{name}.exe","",null) as string;
                    dir=Registry.GetValue($@"{hive}\Tencent\{name}","InstallPath",null) as string;
                    // Installer-managed QQ can expose only the icon location while
                    // closed. Resolve the path, never execute this registry string.
                    if(hive.StartsWith("HKEY_LOCAL_MACHINE",StringComparison.Ordinal))
                        displayIcon=Registry.GetValue($@"{hive}\Microsoft\Windows\CurrentVersion\Uninstall\{name}","DisplayIcon",null) as string;
                }catch{}
                if(path!=null)yield return path.Trim('"');
                if(dir!=null)yield return System.IO.Path.Combine(dir,name+".exe");
                if(!string.IsNullOrWhiteSpace(displayIcon)){
                    int comma=displayIcon.LastIndexOf(',');
                    if(comma>0&&int.TryParse(displayIcon[(comma+1)..],out _))displayIcon=displayIcon[..comma];
                    // All candidates still pass Resolve's executable and publisher checks.
                    yield return displayIcon.Trim().Trim('"');
                }
            }
        }
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="PrivateExtractIconsW")]
    static extern uint Extract(string file,int index,int x,int y,out nint hIcon,out uint iconId,uint count,uint flags);
    [DllImport("user32.dll")]static extern bool DestroyIcon(nint h);
    internal static ImageSource? FileIcon(string file){
        nint native=0;
        try{
            if(Extract(file,0,64,64,out native,out _,1,0)!=1||native==0)return null;
            var result=Imaging.CreateBitmapSourceFromHIcon(native,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
            result.Freeze();return result;
        }catch{return null;}
        finally{if(native!=0)DestroyIcon(native);}
    }
    public static InstalledChat? Resolve(ChatApp app){
        try{
            foreach(var file in Candidates(app).Distinct(StringComparer.OrdinalIgnoreCase)){
                try{
                    if(!System.IO.Path.IsPathFullyQualified(file)||file.StartsWith(@"\\")||!File.Exists(file)||
                        !IsProcess(app,System.IO.Path.GetFileNameWithoutExtension(file))||
                        !System.IO.Path.GetExtension(file).Equals(".exe",StringComparison.OrdinalIgnoreCase))continue;
                    // X509CertificateLoader does not read embedded Authenticode signatures from PE images.
#pragma warning disable SYSLIB0057
                    using var cert=X509Certificate.CreateFromSignedFile(file);
#pragma warning restore SYSLIB0057
                    if(!cert.Subject.Contains("Tencent",StringComparison.OrdinalIgnoreCase))continue;
                    return new(app,file,FileIcon(file));
                }catch{}
            }
        }catch{}
        return null;
    }
    public bool Matches(uint id){
        try{
            using var p=Process.GetProcessById((int)id);
            return IsProcess(Kind,p.ProcessName)&&string.Equals(p.MainModule?.FileName,Path,StringComparison.OrdinalIgnoreCase);
        }catch{return false;}
    }
}
internal partial class Notch
{
    [DllImport("user32.dll")]static extern bool ShowWindowAsync(nint hwnd,int command);
    readonly Dictionary<ChatApp,InstalledChat> chatApps=new();
    readonly Dictionary<ChatApp,ImageSource> toastIcons=new();
    Task? loadingApps;
    int pendingMask;
    int PendingMask=>(logic.Pending.Contains(ChatApp.WeChat)?1:0)|(logic.Pending.Contains(ChatApp.QQ)?2:0);
    bool openingChat;
    Task LoadApps(){
        if(leader!=this)return leader.LoadApps();
        return loadingApps is {IsCompleted:false}?loadingApps:loadingApps=ResolveApps();
    }
    async Task ResolveApps(){
        var found=await Task.Run(()=>new[]{InstalledChat.Resolve(ChatApp.WeChat),InstalledChat.Resolve(ChatApp.QQ)});
        if(closing)return;
        foreach(var app in found)if(app!=null)chatApps[app.Kind]=app;
        Each(n=>{if(logic.HasChats||n.opened&&n.view==View.Messages)n.Draw(true,n.view!=View.Messages);});
    }
    void SyncMessagePause(){
        if(closing||test||leader!=this)return;
        // WPF does not always send MouseEnter when a transparent edge grows
        // under a stationary cursor. Hit-test the actual animated shape on each DPI.
        bool pause=false;
        if(logic.Message!=null){
            var cursor=System.Windows.Forms.Cursor.Position;
            var point=new Point(cursor.X,cursor.Y);
            pause=snipping||members.Any(n=>n.initialized&&!n.closing&&n.IsVisible&&n.notices.Child!=null&&
                n.OverInteractiveArea(n.PointFromScreen(point)));
        }
        if(pause==logic.Paused)return;
        logic.PauseChats(pause,Now);Schedule();
    }
    void CheckForegroundChat(nint hwnd){
        if(test||hwnd==0||closing||Own(hwnd)||!logic.HasChats&&!pendingFallback)return;
        GetWindowThreadProcessId(hwnd,out var pid);
        foreach(var app in chatApps.Values){
            if(!app.Matches(pid))continue;
            if(app.Kind==ChatApp.WeChat)CancelFallback();
            Acknowledge(app.Kind);
            return;
        }
    }
    void Acknowledge(ChatApp app){
        if(!logic.Opened(app))return;
        Each(n=>n.Draw(true,true));SyncMessagePause();Schedule();
    }
    // Use a known installed executable or bring its existing window forward.
    // No paths, protocols or command-line arguments come from incoming message text.
    static bool ForegroundChat(InstalledChat app){
        nint w=GetForegroundWindow();
        GetWindowThreadProcessId(w,out var pid);
        return w!=0&&!IsIconic(w)&&app.Matches(pid);
    }
    async Task<bool> BringChatForward(InstalledChat app){
        if(ForegroundChat(app))return true;
        nint w=GetTopWindow(0);
        for(int i=0;i<350&&w!=0;i++,w=GetWindow(w,2)){
            if(!IsWindowVisible(w)||Own(w)||(GetStyle(w,-20)&0x08000080)!=0)continue;
            GetWindowThreadProcessId(w,out var pid);
            if(!app.Matches(pid))continue;
            if(IsIconic(w)){
                ShowWindowAsync(w,9);
                for(int n=0;n<6&&IsIconic(w);n++)await Task.Delay(25);
            }else if(!GetWindowRect(w,out var bounds)||bounds.Bottom-bounds.Top<240)continue;
            if(closing)return false;
            SetForegroundWindow(w);
            if(ForegroundChat(app))return true;
            await Task.Delay(80);
            if(ForegroundChat(app))return true;
        }
        if(closing)return false;
        // Never spawn another login process when this client is already running.
        if(!TrayActivation.Exists(app))return Launch(app.Path);
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var stop=deadline.Token;
        try{return await Task.Run(()=>TrayActivation.Restore(app,stop),stop).WaitAsync(stop);}
        catch(OperationCanceledException){return false;}
    }
    async void OpenChat(ChatApp kind){
        if(test||leader.openingChat)return;
        leader.openingChat=true;
        try{
            if(!leader.chatApps.TryGetValue(kind,out var app)||!File.Exists(app.Path)){
                await LoadApps();leader.chatApps.TryGetValue(kind,out app);
            }
            if(app==null||!File.Exists(app.Path)){Notify("未找到"+InstalledChat.Name(kind)+"，请先启动应用","",1);return;}
            bool requested=await BringChatForward(app);
            if(opened&&!closing)CollapseCore(false);
            for(int i=0;i<(requested?24:1)&&!closing;i++){
                if(ForegroundChat(app)){leader.Acknowledge(kind);return;}
                await Task.Delay(125);
            }
            if(!closing)Notify("请从托盘打开"+InstalledChat.Name(kind),"",1);
        }catch{
            if(!closing)Notify("请从托盘打开"+InstalledChat.Name(kind),"",1);
        }finally{leader.openingChat=false;}
    }
    FrameworkElement ChatIcon(ChatApp app,int size){
        var image=leader.chatApps.GetValueOrDefault(app)?.Icon??leader.toastIcons.GetValueOrDefault(app);
        if(image!=null)return new Image{Width=size,Height=size,Source=image,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center};
        return Disc("\uE8BD",White,app==ChatApp.QQ?B("#2189DD"):B("#18AF66"),size);
    }
    int enteringApps;
    FrameworkElement PendingApps(bool preview=false){
        var row=Row();
        int hit=preview?32:23;
        foreach(var app in logic.Pending.Order()){
            if(row.Children.Count>0)row.Children.Add(Space(preview?6:3));
            var art=ChatIcon(app,preview?22:18);
            var icon=Btn(art,()=>OpenChat(app),null,"打开"+InstalledChat.Name(app),hit,hit);
            icon.ToolTip="左键打开，右键清除本应用的岛上提醒";
            WireChat(icon,app,false);
            // Only the artwork responds to a press in the enlarged preview target.
            row.Children.Add(React(icon,preview?art:null));
            if((enteringApps&(app==ChatApp.WeChat?1:2))!=0){
                if(art.RenderTransform is TransformGroup group&&group.Children[0] is ScaleTransform scale)
                    ScaleCue(scale,.79,1,.051,226);
                else MarkArrival(art);
                art.BeginAnimation(OpacityProperty,Travel(.4,1,145,Dissolve));
            }
        }
        return row;
    }
    Border? pendingHost;
    void AddPending(StackPanel p){
        pendingHost=new Border();
        p.Children.Add(pendingHost);
        RefreshPendingHost();
    }
    void RefreshPendingHost(){
        if(pendingHost==null)return;
        if(logic.Pending.Count==0){pendingHost.Child=null;return;}
        if(opened){pendingHost.Child=MarginOf(PendingApps(),10);return;}
        // Overlay the label and the icon group in one full-width cell. The
        // centerline must not change with the caption or number of pending apps.
        var label=Text("待查看",12,Grey);
        label.HorizontalAlignment=HorizontalAlignment.Left;
        pendingHost.Child=Stack(Divider(),new Grid{Children={label,Center(PendingApps(preview:true))}});
    }
    FrameworkElement MessageCard(ChatNotice m,double width){
        var label=m.Count>1?$"{m.AppName}  ·  {m.Count} 条":m.AppName;
        var title=Split(MarginOf(Text(m.Sender,14,White,true),0,0,8),Text(label,11.5,Grey));
        var inner=Stack(title);inner.Width=width-52;
        if(prefs.Body&&!string.IsNullOrWhiteSpace(m.Body)){
            var body=Text("",13.5,Grey);
            body.Text=m.Body;body.TextWrapping=TextWrapping.Wrap;body.LineHeight=20;
            body.TextTrimming=TextTrimming.None;
            inner.Children.Add(MarginOf(body,0,3));
        }
        var icon=ChatIcon(m.App,34);icon.VerticalAlignment=VerticalAlignment.Top;
        var b=Btn(Row(icon,Space(12),inner),()=>OpenChat(m.App),null,"打开"+m.AppName,width,double.NaN);
        b.Tag="LiveChatNotice";
        b.Padding=new Thickness(3,3,3,4);
        b.ToolTip=null;
        WireChat(b,m.App,true);
        return b;
    }
}
