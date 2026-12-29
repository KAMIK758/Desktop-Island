using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Island;

// Isolated diagnostics. Never start the tray, change settings, read the clipboard or request location.
internal static class Checks
{
    public static int Run(Application app,string[] args)
    {
        string mode=args.FirstOrDefault()??"ui";
        bool restore=mode is "state-write" or "state-pause" or "state-resume" or "state-clear";
        if(!restore&&mode is not ("gestures" or "upgrade" or "windows" or "transport" or "lights" or "cover" or "release" or "ui" or "idle" or "hidden" or "stress" or "online" or "activity" or "codex" or "host" or "displays" or "dualidle" or "dualhidden"))return 2;
        var dir=Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,"reports",mode)).FullName;
        string log=Path.Combine(dir,"run.txt");
        File.WriteAllText(log,"");
        void Log(string s)=>File.AppendAllText(log,s+Environment.NewLine);
        void Fail(Exception e){Log(e.ToString());app.Shutdown(1);}
        app.DispatcherUnhandledException+=(_,e)=>{e.Handled=true;Fail(e.Exception);};
        try{
            var window=restore?Notch.StateProbe():new Notch(true,mode=="host");
            if(mode is "gestures" or "upgrade" or "windows" or "transport" or "lights" or "cover" or "displays" or "dualidle" or "dualhidden")window.PrepareDisplayCheck();
            window.Loaded+=async(_,_)=>{
                try {await window.Check(mode,dir,Log);Log("PASS");app.Shutdown(0);}
                catch(Exception e){Fail(e);}
            };
            return app.Run(window);
        }catch(Exception e){Log(e.ToString());return 1;}
    }
}
internal partial class Notch
{
    [DllImport("psapi.dll",SetLastError=true)]
    static extern bool GetProcessMemoryInfo(nint h,[In,Out]byte[] buf,int cb);
    static long PrivateWorkingSet(Process process)
    {
        // PROCESS_MEMORY_COUNTERS_EX2 on x64.
        byte[] b=new byte[96];b[0]=96;
        return GetProcessMemoryInfo(process.Handle,b,96)?BitConverter.ToInt64(b,80):-1;
    }
    internal async Task Check(string kind,string dir,Action<string> log)
    {
        await Task.Delay(100);
        log($"DPI={VisualTreeHelper.GetDpi(this).PixelsPerInchX} animation={Animate} processors={Environment.ProcessorCount}");
        if(kind.StartsWith("state-")){CheckRestore(kind,log);return;}
        var bj=WeatherService.Popular[0];
        prefs.Place=bj;prefs.Cached=new(bj,DateTimeOffset.Now,2,18,true);
        var sample=new CodexState(true,"本周剩余 72%","5 小时剩余 86%   ·   19:40 重置\n本周剩余 72%   ·   周五 18:00 重置","正在执行",["整理装配图纸与明细表","导出本周复习资料"],true);
        var music=new MediaInfo("远山来信","示例歌手",true,TimeSpan.FromSeconds(93),TimeSpan.FromSeconds(228),true,true,true,null);
        void Assert(bool yes,string title){if(!yes)throw new Exception(title);log("OK "+title);}
        if(kind=="gestures"){await CheckGestures(sample,music,dir,log);return;}
        if(kind=="upgrade"){await CheckUpgrade(sample,music,dir,log);return;}
        if(kind=="cover"){await CheckCover(log);return;}
        if(kind=="transport"){await CheckTransport(sample,music,log);return;}
        if(kind=="windows"){await CheckWindows(sample,log);return;}
        if(kind=="lights"){await CheckLights(sample,music,log);await CheckEffects(sample,music,log);return;}
        if(kind=="release"){await CheckRelease(sample,log);return;}
        if(kind=="displays"){await CheckDisplays(sample,music,log);return;}
        if(kind=="host"){
            await Task.Delay(1500);
            Draw(false);UpdateLayout();
            Assert(initialized&&handle!=0&&tray?.Icon!=null&&tick.IsEnabled,"Native host & tray creation");
            Assert(OnIsland(new Point(Width/2,6))&&!OnIsland(new Point(10,200))&&!OnIsland(new Point(Width/2,530)),"Opaque hit & transparent exclusion");
            Assert(agent.Running&&agent.Connected&&agent.Titles.Length>0&&agent.Quota.Contains('%'),"Current desktop task and account quota");
            log($"Native Codex working={agent.Working} light={glint.Kind}");
            Assert(!agent.Working||glint.Kind==LightKind.Codex,"Running desktop task light");
            bool handled=false;
            Assert(WndProc(handle,0x21,0,0,ref handled)==3&&handled,"Do not activate on hover");
            Open(View.Home);Draw(false);UpdateLayout();
            Assert(shape==Shape.Panel&&OnIsland(new Point(Width/2,65)),"Expanded hit target");
            foreach(var target in new[]{View.Shelf,View.Clipboard,View.Tools,View.Settings}){
                var panel=(System.Windows.Controls.StackPanel)page.Child;
                var nav=(System.Windows.Controls.StackPanel)panel.Children[panel.Children.Count-1];
                var controls=(System.Windows.Controls.StackPanel)((System.Windows.Controls.Grid)panel.Children[0]).Children[1];
                var button=(System.Windows.Controls.Button)(target==View.Settings?controls.Children[2]:nav.Children[2*(int)target]);
                button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Assert(view==target,"Button "+target);
            }
            Collapse();Draw(false);UpdateLayout();
            Assert(shape==Shape.Compact&&clipboard.Length==0,"Collapse");
            return;
        }
        if(kind=="online"){
            var results=await weather.Find("苏州");
            Assert(results.Length!=0,"Geocode");
            var w=await weather.Fetch(results[0]);
            Assert(w.Degrees is >-100 and <70,"Forecast");
            return;
        }
        if(kind!="ui"){
            using var process=Process.GetCurrentProcess();
            double WS()=>PrivateWorkingSet(process)/1048576.0;
            bridge.Start(false);
            if(kind is "codex" or "hidden" or "dualhidden")codex.Start();
            if(kind=="codex")codex.Changed+=s=>Ui(()=>Agent(s));
            tick.Start();
            if(screenCheck){SyncDisplays(true);await Task.Delay(750);log("screens="+members.Count);}
            Each(n=>{n.desktop=kind is "hidden" or "dualhidden"?Desktop.Full:Desktop.Normal;n.Draw(false);});
            await Task.Delay(4500);
            var start=process.TotalProcessorTime;
            var sw=Stopwatch.StartNew();
            var samples=new List<double>();
            log($"startPrivateMiB={WS():F2}");
            if(kind=="stress"){
                List<double> frames=new(),movingFrames=new();
                bool activeFrame=false;
                double last=0;
                void Frame(object? sender,EventArgs args){
                    double next=((RenderingEventArgs)args).RenderingTime.TotalMilliseconds;
                    bool active=currentOutline!=end;
                    if(last>0&&next>last){
                        frames.Add(next-last);
                        if(active&&activeFrame)movingFrames.Add(next-last);
                    }
                    activeFrame=active;last=next;
                }
                CompositionTarget.Rendering+=Frame;
                for(int i=0;i<100;i++){
                    Open(View.Home);await Task.Delay(245);Collapse();await Task.Delay(185);
                    if(i%10==9)samples.Add(WS());
                }
                CompositionTarget.Rendering-=Frame;
                frames.Sort();movingFrames.Sort();
                if(movingFrames.Count>0)log($"moving={movingFrames.Count} p95={movingFrames[(int)(movingFrames.Count*.95)]:F2} slow>33ms={movingFrames.Count(x=>x>33)}");
                log($"cycles=100 frames={frames.Count} <=33ms={frames.Count(x=>x<=33)*100.0/frames.Count:F1}% p95={(frames.Count==0?-1:frames[(int)(frames.Count*.95)]):F2}");
                await Task.Delay(2000);
            }else if(kind=="activity"){
                foreach(var phase in new[]{"codexIdle","codexRunning","music","notices"}){
                    if(phase=="codexIdle")Agent(sample with{Titles=[],Status="暂无任务"});
                    if(phase=="codexRunning")Agent(sample);
                    if(phase=="music")Music(music);
                    var cpu=process.TotalProcessorTime;
                    var clock=Stopwatch.StartNew();
                    for(int i=0;i<20;i++){
                        if(phase=="notices"){if(i%4==0)Notify("微信 · 小林","图纸已收到",0);if(i%5==1)Notify("已接通电源   72%","",1);}
                        await Task.Delay(1000);samples.Add(WS());
                    }
                    log($"{phase} seconds={clock.Elapsed.TotalSeconds:F1} cpu={(process.TotalProcessorTime-cpu).TotalSeconds/clock.Elapsed.TotalSeconds*100/Environment.ProcessorCount:F3}% privateMiB={samples.TakeLast(20).Average():F2}");
                }
            }else {
                double seconds=kind=="codex"?45:300;
                while(sw.Elapsed.TotalSeconds<seconds){await Task.Delay(1000);samples.Add(WS());if(samples.Count%60==0)log($"sample={samples.Count}");}
                if(kind=="codex")log($"running={agent.Running} connected={agent.Connected} titles={agent.Titles.Length} quota={agent.Quota.Contains('%')}");
            }
            log($"seconds={sw.Elapsed.TotalSeconds:F2} cpu={(process.TotalProcessorTime-start).TotalSeconds/sw.Elapsed.TotalSeconds*100/Environment.ProcessorCount:F3}% meanPrivateMiB={samples.Average():F2} peakPrivateMiB={samples.Max():F2} endPrivateMiB={WS():F2}");
            return;
        }
        async Task Snap(string name){
            Draw(false);content.BeginAnimation(OpacityProperty,null);UpdateLayout();await Task.Delay(60);UpdateLayout();
            double w=shell.ActualWidth,h=shell.ActualHeight;
            Assert(w<=Width+1&&h<=Height&&w>10&&h>3&&content.ActualHeight<=h+2&&content.ActualWidth<=w+1,name+$" {w:F0}x{h:F0}");
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(w*2),(int)Math.Ceiling(h*2),192,192,PixelFormats.Pbgra32);
            var dv=new DrawingVisual();
            using(var ctx=dv.RenderOpen()){
                ctx.DrawRectangle(new LinearGradientBrush(Color.FromRgb(127,167,208),Color.FromRgb(242,206,178),15),null,new Rect(0,0,w,h));
                var offset=shell.TranslatePoint(new Point(0,0),this);
                ctx.DrawRectangle(new VisualBrush((Visual)Content){Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(offset.X,offset.Y,w,h)},null,new Rect(0,0,w,h));
            }
            bitmap.Render(dv);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
            using var file=File.Create(Path.Combine(dir,name+".png"));png.Save(file);
        }
        CheckHourlyWeather(sample,music,log);
        Assert(mode==Mode.Weather,"Weather priority");await Snap("weather");
        peek=true;await Snap("preview");peek=false;
        Open(View.Home);await Snap("forecast");Collapse();
        var dual=sample with{Quota="5 小时剩余 86%",WeekQuota="本周剩余 72%",QuotaDetail="5 小时剩余 86% · 12/27 15:20 重置\n本周剩余 72% · 01/02 17:25 重置\n本地记录 · 11:15"};
        Agent(dual with{Status="暂无任务",Titles=[]});await Snap("quota-compact");
        Agent(sample with{Status="暂无任务",Titles=[],Quota="上次 · 本周剩余 72%"});await Snap("quota-last");
        Agent(dual);peek=true;await Snap("quota-peek");peek=false;
        Open(View.Home);await Snap("quota-open");Collapse();
        Agent(sample);Assert(mode==Mode.Codex,"Codex priority");await Snap("coding");
        peek=true;await Snap("combined-peek");
        Notify("微信 · 小林","收到",0);await Snap("combined-notice");
        Assert(shape==Shape.Peek&&notices.Child!=null,"Alert coexists with preview");logic.Clear();
        Open(View.Home);await Snap("tasks");
        Agent(sample with{Titles=Enumerable.Repeat("长任务列表",10).ToArray(),QuotaDetail=string.Join("\n",Enumerable.Repeat("额度详情",6))});
        Music(music with{Playing=false});prefs.Body=true;
        Notify("微信 · 小林",new string('好',80),0);Notify("已接通电源", "",1);Notify("Codex 任务完成","测试",4);
        await Snap("combined-full");logic.Clear();Music(null);Agent(sample);
        prefs.Cached=null;WeatherChanged();await Snap("unavailable");
        prefs.Place=null;WeatherChanged();await Snap("no-location");
        prefs.Place=bj;prefs.Cached=new(bj,DateTimeOffset.Now,2,18,true);WeatherChanged();Collapse();
        Music(music);Assert(mode==Mode.Music,"Music priority");await Snap("music");Open(View.Home);await Snap("player");
        Go(View.Tools);await Snap("tools");
        Go(View.Clipboard);clipboard=["设计图纸已导出","一条用于验证长文字自动省略并保留换行内容的虚拟记录\n第二行"];
        clipStatus="";await Snap("clipboard");
        Go(View.Shelf);Assert(clipboard.Length==0,"Clear clipboard view");await Snap("shelf");
        var a=System.IO.Path.Combine(dir,"示例图纸.txt");var b=System.IO.Path.Combine(dir,"说明书.txt");
        File.WriteAllText(a,"source");File.WriteAllText(b,"second");shelf.Add([a,b,a]);
        await Snap("shelf-full");shelf.Finish([a],DragDropEffects.None);Assert(shelf.Files.Count==2,"Cancel copy");
        shelf.Finish([a],DragDropEffects.Move);Assert(shelf.Files.Count==2,"Reject unconfirmed move");
        shelf.Finish([a],DragDropEffects.Copy);Assert(shelf.Files.Single()==b&&File.ReadAllText(a)=="source","Partial copy");
        Go(View.Settings);startup="已关闭";await Snap("settings");
        Go(View.Location);await Snap("location");Go(View.Messages);await Snap("messages");Collapse();
        Music(music with{Playing=false});Assert(mode==Mode.Codex,"Pause music");
        Agent(sample with{Running=false});Assert(mode==Mode.Weather,"Exit app");
        desktop=Desktop.Slim;await Snap("slim");
        desktop=Desktop.Full;Draw(false);Assert(shape==Shape.Hidden,"Fullscreen");
        Notify("微信 · 小林","图纸收到了，明天一起看。",0);Notify("已接通电源   72%","",1);
        await Snap("notices");Assert(shape==Shape.Alerts,"Fullscreen alert");
        logic.Expire(Now+2100);Assert(logic.Message!=null&&logic.Status==null,"Independent expiry");
        Mute();Notify("静音","",1);Mute();Assert(!logic.Alerts&&shape==Shape.Hidden,"DND no replay");
        var now=DateTimeOffset.Now;
        Assert(!prefs.Cached!.Fresh(WeatherService.Popular[1],now)&&!prefs.Cached.Fresh(bj,now.AddHours(2)),"Cache expiry & place");
        timer.Start(TimeSpan.FromSeconds(50),now);timer.Toggle(now.AddSeconds(10));Assert(timer.Display(now.AddMinutes(1))=="00:40","Pause");
        timer.Toggle(now.AddMinutes(1));Assert(timer.Elapsed(now.AddMinutes(2))&&!timer.Elapsed(now.AddMinutes(3)),"Sleep and dedup");
        timer.Start(TimeSpan.FromSeconds(1),now);timer.Stop();Assert(!timer.Active,"Cancel");
        Assert(Launch(Environment.ProcessPath!)&&!Launch("Z:\\missing\\not-an-app.exe"),"Shortcut check");
    }
}
