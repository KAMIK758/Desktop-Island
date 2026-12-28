using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Expression=System.Linq.Expressions.Expression;
using System.Reflection;
using System.Text.Json;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

static partial class Integration
{
    readonly record struct PulseSample(double Ms,double X,double Y,double Progress,double Ink);
    readonly record struct MotionStats(int Cycle,int Dpi,bool Pill,string Scene,string Gesture,
        double Build,double First,double Ten,double Ninety,double Arrival,double Done,
        int Ticks,int Changes,double Median,double Tail,double Pause,double Leap,double Beyond,
        double MinInk,long BuildKB,long UIKB,int Collections);
    static double Quantile(IEnumerable<double> data,double q){
        var values=data.Order().ToArray();
        if(values.Length==0)return 0;
        double u=(values.Length-1)*q;int l=(int)u;
        return Math.Round(values[l]+(u-l)*(values[(int)Math.Ceiling(u)]-values[l]),3);
    }
    // A sampling delegate avoids reflection and geometry bounds queries in the
    // frame loop. RenderingTime identifies a WPF render opportunity, not a scanout.
    static Func<double> ObserveScalar(Window n,string field,string? component=null){
        var o=Expression.Field(Expression.Constant(n,n.GetType()),n.GetType().GetField(field,Access)!);
        Expression value=component==null?o:Expression.Property(o,component);
        return Expression.Lambda<Func<double>>(Expression.Convert(value,typeof(double))).Compile();
    }
    static async Task Rhythm(Window main,Assembly a,string kind){
        await RenderTurn(main,300);
        var peers=CurrentWindows(main);
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast){
            Log("Reduced motion policy active. No dynamic rates measured.");return;
        }
        Yes(peers.All(n=>n.Opacity==0&&(nint)Get(n,"handle")!=GetForegroundWindow()),"no visible or focused capture");
        int rounds=kind switch{"--rhythm-sample"=>1,"--rhythm-bench"=>4,"--rhythm-long"=>16,_=>throw new ArgumentException(kind)};
        var prefs=Get(main,"prefs");
        var results=new List<MotionStats>();
        var traces=new List<PulseSample[]>();
        var clock=Stopwatch.StartNew();
        object New(string type,params object?[] values)=>Activator.CreateInstance(a.GetType("Island."+type)!,values)!;
        void Pref(string name,object value)=>prefs.GetType().GetProperty(name,Access)!.SetValue(prefs,value);
        void Set(Window w,string name,object? value)=>w.GetType().GetField(name,Access)!.SetValue(w,value);
        var city=((Array)a.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        Pref("Place",city);Pref("Cached",New("Reading",city,DateTimeOffset.Now,61,-6,true));
        Pref("SmartDisplays",false);Pref("MusicQuota",true);
        Call(main,"InstallHourlyFixture");
        var busy=New("CodexState",true,"5 小时剩余 86%","","正在执行",new[]{"展开后的屏幕适配"},true);
        busy.GetType().GetProperty("WeekQuota",Access)!.SetValue(busy,"本周剩余 68%");
        var idle=New("CodexState",false,"","","",Array.Empty<string>(),false);
        var song=New("MediaInfo","远山来信","岛屿电台",true,TimeSpan.FromSeconds(93),TimeSpan.FromSeconds(228),true,true,true,CoverScene(false));
        var home=Enum.Parse(a.GetType("Island.View")!,"Home");
        var settings=Enum.Parse(a.GetType("Island.View")!,"Settings");
        foreach(var peer in peers){
            peer.Resources.MergedDictionaries.Clear();
            peer.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Island;component/Theme.xaml",UriKind.Relative)});
        }
        for(int round=0;round<rounds;round++){
            foreach(var n in (round%2==0?peers:peers.Reverse().ToArray())){
                int dpi=(int)VisualTreeHelper.GetDpi(n).PixelsPerInchX;
                var page=(Border)Get(n,"page");var outgoing=(Border)Get(n,"outgoing");
                var width=ObserveScalar(n,"currentOutline","Width");var height=ObserveScalar(n,"currentOutline","Height");
                var progress=ObserveScalar(n,"sampledPhase");
                var target=ObserveScalar(n,"end","Height");var targetWidth=ObserveScalar(n,"end","Width");
                var points=new List<PulseSample>(240);
                var watch=new Stopwatch();
                foreach(bool pill in new[]{true,false}){
                    Pref("Floating",pill);
                    foreach(string scene in new[]{"duet","task","sky"}){
                        foreach(var other in peers){
                            Call(other,"Collapse");
                            Set(other,"agent",scene=="sky"?idle:busy);Set(other,"media",scene=="duet"?song:null);
                            Call(other,"Draw",false,false);other.UpdateLayout();
                        }
                        await Task.Delay(145);
                        async Task Run(string gesture,Action fire){
                            points.Clear();
                            double ax=width(),ay=height();
                            TimeSpan prev=TimeSpan.MinValue;
                            void Sample(object? sender,EventArgs args){
                                if(args is not RenderingEventArgs e||e.RenderingTime==prev)return;
                                prev=e.RenderingTime;
                                points.Add(new(watch.Elapsed.TotalMilliseconds,width(),height(),progress(),
                                    page.Opacity+(outgoing.Child==null?0:outgoing.Opacity)));
                            }
                            CompositionTarget.Rendering+=Sample;
                            int collections=GC.CollectionCount(0);
                            long alloc=GC.GetAllocatedBytesForCurrentThread();
                            watch.Restart();
                            double build;long buildAllocation;double x,y;
                            try{
                                fire();
                                build=watch.Elapsed.TotalMilliseconds;
                                buildAllocation=GC.GetAllocatedBytesForCurrentThread()-alloc;
                                x=targetWidth();y=target();
                                await Task.Delay(444);
                            }finally{CompositionTarget.Rendering-=Sample;}
                            long spent=GC.GetAllocatedBytesForCurrentThread()-alloc;
                            double travel=Math.Max(Math.Abs(ax-x),Math.Abs(ay-y));
                            double Change(PulseSample p)=>Math.Max(Math.Abs(p.X-ax),Math.Abs(p.Y-ay));
                            var active=points.TakeWhile(z=>z.Progress<1).ToArray();
                            bool incomplete=Math.Abs(x-width())>.02||Math.Abs(y-height())>.02||progress()<1||outgoing.Child!=null;
                            if(incomplete||travel<.25||active.Length<4){
                                var late=points.ToArray();
                                double captured=watch.Elapsed.TotalMilliseconds;
                                var detail=$"{scene} {gesture} {dpi} frames={late.Length}/{active.Length} delta={travel} target={x},{y} current={width()},{height()} f={progress()}";
                                File.WriteAllText(Path.Combine(root,"interrupted.json"),JsonSerializer.Serialize(new{round,scene,gesture,dpi,pill,build,captured,late}));
                                // Preserve the original 444 ms deadline. Record whether
                                // the same window recovered without any further input.
                                await Task.Delay(600);
                                Log($"FOLLOW after={watch.Elapsed.TotalMilliseconds:F2} settled={progress()==1&&outgoing.Child==null&&Math.Abs(x-width())<=.02&&Math.Abs(y-height())<=.02}");
                                throw new Exception((incomplete?"Unsettled ":"Empty motion ")+detail);
                            }
                            var gaps=active.Skip(1).Zip(active,(p,q)=>p.Ms-q.Ms).ToArray();
                            double first=active.FirstOrDefault(p=>Change(p)>=.25).Ms;
                            double At(double part)=>points.FirstOrDefault(p=>Change(p)>=part*travel).Ms;
                            double done=points.FirstOrDefault(p=>p.Progress>=1).Ms;
                            double leap=0,lastX=ax,lastY=ay;
                            int changes=0;
                            foreach(var s in active){
                                double d=Math.Max(Math.Abs(s.X-lastX),Math.Abs(s.Y-lastY));
                                if(d>.0001)changes++;
                                leap=Math.Max(leap,d);lastX=s.X;lastY=s.Y;
                            }
                            double beyond=active.Max(p=>(p.Y-y)*Math.Sign(y-ay));
                            results.Add(new(round,dpi,pill,scene,gesture,build,first,At(.1),At(.9),At(.996),done,active.Length,changes,
                                Quantile(gaps,.5),Quantile(gaps,.95),gaps.Max(),leap,beyond,active.Min(p=>p.Ink),
                                buildAllocation/1024,spent/1024,GC.CollectionCount(0)-collections));
                            if(round==0)traces.Add(points.ToArray());
                        }
                        await Run("peek",()=>{Set(n,"peek",true);Call(n,"Draw",true,false);});
                        await Run("open",()=>Call(n,"Open",home));
                        await Run("close",()=>Call(n,"Collapse"));
                        await Run("settings",()=>Call(n,"Open",settings));
                        await Run("return",()=>Call(n,"Collapse"));
                    }
                }
            }
            Log($"RHYTHM cycle={round+1} elapsed={clock.Elapsed.TotalSeconds:F1}s moves={results.Count} build={Quantile(results.Select(x=>x.Build),.5)} first={Quantile(results.Select(x=>x.First),.5)} late={Quantile(results.Select(x=>x.First),.95)}");
            File.WriteAllText(Path.Combine(root,"measure.json"),JsonSerializer.Serialize(results));
            if(round==0)File.WriteAllText(Path.Combine(root,"traces.json"),JsonSerializer.Serialize(traces));
        }
        foreach(var group in results.GroupBy(x=>x.Gesture)){
            Log($"RANGE {group.Key} n={group.Count()} first={Quantile(group.Select(x=>x.First),.5)} first95={Quantile(group.Select(x=>x.First),.95)} step={Quantile(group.Select(x=>x.Leap),.5)} tail={Quantile(group.Select(x=>x.Tail),.5)}");
        }
        Yes(results.Count==rounds*peers.Length*30,"all mixed-mode motions measured");
        Yes(results.All(v=>v.Ticks>=4&&v.Changes>=3&&v.First>0&&v.Ninety>=v.First),"start and progress recorded");
    }
}
