using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation.Peers;
using System.Collections.Generic;
using System.Windows.Media;

static partial class Integration
{
    static async Task LayerProbe(Window main,Assembly a,string job){
        await RenderTurn(main,250);
        var peers=CurrentWindows(main);
        var prefs=Get(main,"prefs");
        Yes(peers.All(n=>n.Opacity==0&&GetForegroundWindow()!=(nint)Get(n,"handle")),"hidden local fixtures");
        void Set(Window n,string key,object? value)=>n.GetType().GetField(key,Access)!.SetValue(n,value);
        void Pref(string name,object value)=>prefs.GetType().GetProperty(name,Access)!.SetValue(prefs,value);
        object New(string type,params object?[] args)=>Activator.CreateInstance(a.GetType("Island."+type,true)!,args)!;
        var city=((Array)a.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        Pref("Place",city);Pref("Cached",New("Reading",city,DateTimeOffset.Now,61,-6,true));
        Pref("MessagesEnabled",true);Pref("Body",true);Pref("SmartDisplays",false);Pref("MusicQuota",true);
        var weather=New("CodexState",false,"","","",Array.Empty<string>(),false);
        var task=New("CodexState",true,"本周剩余 68%","","正在执行",new[]{"调整海报字体"},true);
        var empty=New("CodexState",true,"本周剩余 68%","","暂无任务",Array.Empty<string>(),true);
        var song=New("MediaInfo","远山来信","岛屿电台",true,TimeSpan.FromSeconds(95),TimeSpan.FromSeconds(237),true,true,true,CoverScene(false));
        var view=Enum.Parse(a.GetType("Island.View")!,"Home");
        var setup=Enum.Parse(a.GetType("Island.View")!,"Settings");
        var slim=Enum.Parse(a.GetType("Island.Desktop")!,"Slim");
        var full=Enum.Parse(a.GetType("Island.Desktop")!,"Full");
        var normal=Enum.Parse(a.GetType("Island.Desktop")!,"Normal");
        var logic=Get(main,"logic");
        var proc=Process.GetCurrentProcess();
        foreach(var w in peers){
            w.Resources.MergedDictionaries.Clear();
            w.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Island;component/Theme.xaml",UriKind.Relative)});
        }
        void Stage(string key,bool pill,bool two){
            Pref("Floating",pill);
            Call(logic,"Clear");
            foreach(var n in peers){
                Call(n,"Collapse");
                bool visible=two||ReferenceEquals(n,main);
                Set(n,"desktop",visible?(key=="bar"?slim:normal):full);
                Set(n,"agent",key is "calm" or "bar" or "alerts"?empty:key is "sky" or "song"?weather:task);
                Set(n,"media",key is "duet" or "song" or "peek" or "panel" or "menu"?song:null);
                if(key=="peek")Set(n,"peek",true);
                if(visible&&n==main&&key is "panel" or "menu")Call(n,"Open",key=="panel"?view:setup);
                Call(n,"Draw",false,false);n.UpdateLayout();
            }
            if(key=="alerts")Call(main,"ReceiveMessage","微信 · 演示","合成消息");
        }
        if(job=="--rhythm-tabs"){
            await TabProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-rail-pixels"){
            await RailRaster(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-press"){
            await ControlProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-wheel"){
            await WheelProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-grip"){
            await GripProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-swipe"){
            await SwipeProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-middle"){
            await MiddleProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-tail"){
            await TailProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-input-life"){
            await InputLife(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-album"){
            await AlbumProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-scrub"){
            await ScrubProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-tempo"){
            await TempoProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-wave"){
            await WaveProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-songs"){
            await SongProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-sleeve"){
            await SleeveProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-media-life"){
            await MediaLife(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-numbers"){
            await NumberProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-codex"){
            await PulseProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-value-grid"){
            await ValueGrid(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-counter-life"){
            await CounterLife(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-weather"){
            await SkyProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-forecast"){
            await ForecastProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-forecast-fit"){
            await ForecastFit(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-rain"){
            await RainProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-forecast-resize"){
            await ForecastResize(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-water"){
            await LiquidProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-liquid"){
            await LiquidTransit(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-water-clock"){
            await WaterClockProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-water-edge"){
            await WaterEdgeProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-hue"){
            await HueProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-light-path"){
            await LightPathProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-notices"){
            await NoticeProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-onset"){
            await OnsetProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-check"){
            await CheckProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-reactions"){
            await ReactionProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-handoff"){
            await QuickExchangeProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-reentry"){
            await ReenterProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-parcel"){
            await ParcelProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-reuse"){
            await SharedProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-flashes"){
            await FlashProbe(main,Stage);return;
        }
        if(job=="--rhythm-wellness"){
            await WellnessProbe(main,a,Stage,Set);return;
        }
        if(job is "--rhythm-gallery" or "--rhythm-gallery-all" or "--rhythm-gallery-nav" or "--rhythm-gallery-swipe"){
            await Gallery(main,view,Stage,Set,job.EndsWith("-all"),job.EndsWith("-nav"),job.EndsWith("-swipe"));return;
        }
        if(job is "--rhythm-burst" or "--rhythm-soak"){
            await ChurnProbe(main,new StormSetup(view,setup,job=="--rhythm-burst"?10:60),Stage,Set);return;
        }
        if(job=="--rhythm-depth"){
            await DepthProbe(main,view,Stage,Set);return;
        }
        if(job=="--rhythm-crowded"){
            await CrowdedSummary(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-quota-ink"){
            await QuotaInkProbe(main,a,Stage,Set);return;
        }
        if(job=="--rhythm-clarity"){
            await ClarityProbe(main,Stage,Set);return;
        }
        if(job=="--rhythm-compact"){
            await SummaryProbe(main,Stage,Set);return;
        }
        if(job=="--rhythm-rows"){
            await RowProbe(main,view,Stage,Set);return;
        }
        if(job=="--rhythm-access"){
            static IEnumerable<AutomationPeer> Walk(AutomationPeer root){
                yield return root;
                var children=root.GetChildren();
                if(children!=null)foreach(var c in children)foreach(var child in Walk(c))yield return child;
            }
            var windows=CurrentWindows(main);
            Stage("duet",true,true);
            await RenderTurn(main,190);
            foreach(var n in windows){
                var root=UIElementAutomationPeer.CreatePeerForElement(n)!;
                var leaving=(Border)Get(n,"outgoing");
                var live=(Border)Get(n,"page");
                Yes(root.GetName()=="灵动岛","window has an accessible name");
                Set(n,"peek",true);Call(n,"Draw",true,false);n.UpdateLayout();
                await RenderTurn(n,372);
                Set(n,"peek",false);Set(n,"opened",true);Set(n,"view",view);Call(n,"Draw",true,false);n.UpdateLayout();
                var old=leaving.Child;
                Yes(old!=null&&!leaving.IsHitTestVisible,"old page in noninteractive layer");
                var peersNow=Walk(root).OfType<FrameworkElementAutomationPeer>().ToList();
                int stale=peersNow.Count(p=>p.Owner==old||old!.IsAncestorOf(p.Owner));
                int commands=peersNow.Count(p=>p.Owner is Button&&live.IsAncestorOf(p.Owner)&&!string.IsNullOrWhiteSpace(p.GetName()));
                Log($"OLD {stale} LIVEBUTTONS {commands} TOTAL {peersNow.Count}");
                Yes(commands>=8&&peersNow.Any(p=>p.Owner is Button&&p.GetName()=="暂存")
                    &&peersNow.Any(p=>p.Owner is Button&&p.GetName()=="设置"),"live commands stay accessible");
                Yes(peersNow.Any(p=>p.Owner is TextBlock&&p.GetName().Contains("远山来信")),"song text accessible");
                Yes(stale==0,"outgoing ink cannot be reached as a second set of controls");
                await RenderTurn(n,404);
                Set(n,"opened",false);Call(n,"Draw",true,false);n.UpdateLayout();
                Yes(leaving.Child!=null,"closing page starts a transition");
                var buttons=Walk(root).OfType<FrameworkElementAutomationPeer>().Where(p=>p.Owner is Button).ToArray();
                Yes(!buttons.Any(p=>leaving.IsAncestorOf(p.Owner)),"dismissed controls leave the automation tree at once");
                await RenderTurn(n,383);
                Yes(leaving.Child==null,"retired page released");
            }
            return;
        }
        if(job=="--rhythm-layout"){
            var panel=(FrameworkElement)Get(main,"shell");
            var nextPage=(Decorator)Get(main,"page");
            const int take=18;
            foreach(string key in new[]{"duet","sky","calm","work","duet"}){
                Stage(key,true,false);
                await RenderTurn(main,300);
                var stages=new double[2,take,8];
                var mark=new long[9];var allocs=new long[9];
                void Tick(int i){
                    allocs[i]=GC.GetAllocatedBytesForCurrentThread();
                    mark[i]=Stopwatch.GetTimestamp();
                }
                for(int r=0;r<take+2;r++){
                    for(int open=1;open>=0;open--){
                        Set(main,"peek",false);Set(main,"opened",open==1);Set(main,"view",key=="calm"?setup:view);
                        Tick(0);
                        Call(main,"Draw",true,false);
                        Tick(1);
                        var child=nextPage.Child;
                        if(child!=null)child.Arrange(new Rect(child.DesiredSize));
                        Tick(2);
                        var size=new Size(panel.Width,panel.Height);
                        panel.Measure(size);
                        Tick(3);
                        panel.Arrange(new Rect(size));
                        Tick(4);
                        main.UpdateLayout();Tick(5);
                        if(r>=2){
                            for(int j=0;j<5;j++)stages[open,r-2,j]=Stopwatch.GetElapsedTime(mark[j],mark[j+1]).TotalMilliseconds;
                            stages[open,r-2,5]=(allocs[2]-allocs[1])/1024d;
                            stages[open,r-2,6]=(allocs[5]-allocs[4])/1024d;
                            stages[open,r-2,7]=(allocs[5]-allocs[0])/1024d;
                        }
                        await Task.Delay(90);
                    }
                }
                for(int i=0;i<2;i++){
                    var values=Enumerable.Range(0,8).Select(j=>Enumerable.Range(0,take)
                        .Select(k=>stages[i,k,j]).Order().ElementAt(take/2));
                    Log("LAYOUT "+key+" "+(i==1?"open ":"close ")+string.Join(" ",values.Select(v=>v.ToString("F3",System.Globalization.CultureInfo.InvariantCulture))));
                }
            }
            Yes(true,"layout stages sampled, milliseconds then KiB");
            return;
        }
        if(job=="--rhythm-cost"){
            // No Rendering listener in this test. Attribute work only to the
            // two synthetic windows in the current process, not the display.
            foreach(string key in new[]{"calm","sky","bar","song","work","duet","peek","panel","menu","alerts","calm"}){
                Stage(key,true,true);
                await Task.Delay(510);
                long before=GC.GetAllocatedBytesForCurrentThread();
                var used=proc.TotalProcessorTime;
                long heap=GC.GetTotalAllocatedBytes(false);
                int gen=GC.CollectionCount(0);
                var watch=Stopwatch.StartNew();
                await Task.Delay(2680);
                double t=watch.Elapsed.TotalSeconds;
                double cpu=(proc.TotalProcessorTime-used).TotalMilliseconds/t;
                Log(FormattableString.Invariant($"IDLE {key} uiMiB={(GC.GetAllocatedBytesForCurrentThread()-before)/1048576d/t:F3} cpuMs={cpu:F2} allMiB={(GC.GetTotalAllocatedBytes(false)-heap)/1048576d/t:F3} g0={GC.CollectionCount(0)-gen}"));
            }
            Yes(true,"steady states observed without extra render subscriptions");
            return;
        }
        var paint=(Action<double>)main.GetType().GetMethod("PaintOutline",Access)!.CreateDelegate(typeof(Action<double>),main);
        double[] samples=Enumerable.Range(1,83).Select(i=>i/84d).ToArray();
        foreach(bool pill in new[]{true,false}){
            foreach(string key in new[]{"calm","work","duet","sky"}){
                Stage(key,pill,false);
                await RenderTurn(main,120);
                Set(main,"peek",true);Call(main,"Draw",true,false);main.UpdateLayout();
                for(int i=0;i<16;i++)paint(samples[i]);
                for(int rep=0;rep<3;rep++){
                    var start=GC.GetAllocatedBytesForCurrentThread();
                    long tick=Stopwatch.GetTimestamp();
                    foreach(var s in samples)paint(s);
                    double time=Stopwatch.GetElapsedTime(tick).TotalMicroseconds/samples.Length;
                    double bytes=(GC.GetAllocatedBytesForCurrentThread()-start)/(double)samples.Length;
                    Log(FormattableString.Invariant($"PAINT {key} pill={pill} seq={rep} us={time:F2} bytes={bytes:F2}"));
                }
                Call(main,"Draw",false,false);await RenderTurn(main,122);
                long sync=0;double draw=0,layout=0;
                for(int rep=0;rep<16;rep++){
                    bool expand=rep%2==0;
                    Set(main,"peek",false);Set(main,"opened",expand);Set(main,"view",key=="calm"?setup:view);
                    long alloc=GC.GetAllocatedBytesForCurrentThread();
                    long mark=Stopwatch.GetTimestamp();
                    Call(main,"Draw",true,false);
                    var now=Stopwatch.GetTimestamp();
                    main.UpdateLayout();
                    if(rep>1){
                        draw+=Stopwatch.GetElapsedTime(mark,now).TotalMilliseconds;
                        layout+=Stopwatch.GetElapsedTime(now).TotalMilliseconds;
                        sync+=GC.GetAllocatedBytesForCurrentThread()-alloc;
                    }
                    await RenderTurn(main,96);
                }
                Log(FormattableString.Invariant($"REBUILD {key} pill={pill} buildMs={draw/14:F3} measureMs={layout/14:F3} cpuKB={sync/14336d:F2}"));
            }
        }
        Yes(true,"sampled local paint and layout cost");
    }
}
