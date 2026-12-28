using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

static partial class Integration
{
    // The probe observes property changes, not monitor scan-out. No timer forces
    // animation ticks and the ordinary probe has no rendering subscription.
    sealed class Samples{
        readonly List<double> gaps=new();
        double previous=-1;
        public void Start()=>previous=-1;
        public void Tick(){
            double now=Stopwatch.GetTimestamp()*1000d/Stopwatch.Frequency;
            if(previous>=0)gaps.Add(now-previous);
            previous=now;
        }
        public void Report(string name){
            gaps.Sort();
            if(gaps.Count<3)throw new Exception("Insufficient samples: "+name);
            double rate=1000/gaps.Average();
            Log(FormattableString.Invariant($"RATE {name} hz={rate:F2} gaps={gaps.Count} median={gaps[gaps.Count/2]:F2} p95={gaps[(int)(gaps.Count*.95)]:F2} long={gaps.Count(t=>t>25)} worst={gaps.Last():F2}"));
        }
    }

    static async Task CadenceProbe(Window main,Assembly assembly,bool verify,bool idle,bool compose=false){
        await Task.Delay(360);
        var peers=((System.Collections.IEnumerable)Get(main,"members")).Cast<Window>().ToArray();
        Log($"Displays={peers.Length} tier={RenderCapability.Tier>>16} animation={SystemParameters.ClientAreaAnimation}");
        object New(string name,params object?[] values)=>Activator.CreateInstance(assembly.GetType("Island."+name)!,values)!;
        object View(string name)=>Enum.Parse(assembly.GetType("Island.View")!,name);
        void Put(Window n,string name,object value)=>n.GetType().GetField(name,Access)!.SetValue(n,value);
        var prefs=Get(main,"prefs");
        void Pref(string name,object value)=>prefs.GetType().GetProperty(name)!.SetValue(prefs,value);
        const string song="远山来信",quota="5 小时剩余 86%",week="本周剩余 72%";
        object Work(string label=quota,string? secondary=week,bool running=true,bool connected=true,string status="正在执行"){
            var state=New("CodexState",running,label,label,status,idle?Array.Empty<string>():new[]{"整理装配图纸与明细表"},connected);
            state.GetType().GetProperty("WeekQuota",Access)!.SetValue(state,secondary);
            return state;
        }
        object Music(bool play=true,string name=song)=>New("MediaInfo",name,"示例歌手",play,
            TimeSpan.FromSeconds(93),TimeSpan.FromSeconds(228),true,true,true,null);
        IEnumerable<DependencyObject> Page(Window n)=>Nodes((DependencyObject)Get(n,"page"));
        bool Has(Window n,string text)=>Page(n).OfType<TextBlock>().Any(l=>l.Text==text);
        bool HasLogo(Window n)=>Page(n).OfType<System.Windows.Controls.Image>().Any(i=>AutomationProperties.GetName(i)=="ChatGPT");
        ScaleTransform Bar(Window n)=>Page(n).OfType<Border>().Where(b=>b.Width<4&&b.RenderTransform is ScaleTransform).Select(b=>(ScaleTransform)b.RenderTransform).First();
        void Preview(Window n){Put(n,"peek",true);Call(n,"Draw",true,false);}
        void OverviewSample(Window n,Grid frame,string label){
            // A guide crop of the island body ends at its transparent shoulder.
            // The neighbouring privacy button can extend 1 px into that strip.
            // Only exclude the sibling while rendering this isolated crop.
            var droplets=(UIElement)Get(n,"water");
            var before=droplets.Visibility;
            try{
                droplets.Visibility=Visibility.Hidden;
                Image(n,frame,label,false);
            }finally{droplets.Visibility=before;}
        }
        void Draw(Window n){Call(n,"Draw",false,false);n.UpdateLayout();}
        void CheckFit(Window n,string label){
            n.UpdateLayout();
            var text=Page(n).OfType<TextBlock>().Single(t=>t.Text==label);
            var bounds=text.TransformToAncestor(n).TransformBounds(new Rect(text.RenderSize));
            var shell=(Grid)Get(n,"shell");
            var copy=new TextBlock{Text=label,FontFamily=text.FontFamily,FontWeight=text.FontWeight,FontSize=text.FontSize};
            // Use the live font's digit alignment, kerning and DPI. Display
            // advances rounded per glyph can differ from Ideal by >2 DIP.
            TextOptions.SetTextFormattingMode(copy,TextOptions.GetTextFormattingMode(text));
            System.Windows.Documents.Typography.SetKerning(copy,System.Windows.Documents.Typography.GetKerning(text));
            System.Windows.Documents.Typography.SetNumeralAlignment(copy,System.Windows.Documents.Typography.GetNumeralAlignment(text));
            copy.UseLayoutRounding=text.UseLayoutRounding;
            VisualTreeHelper.SetRootDpi(copy,VisualTreeHelper.GetDpi(n));
            copy.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            Log(FormattableString.Invariant($"FIT dpi={VisualTreeHelper.GetDpi(n).PixelsPerInchX} box={bounds.Left:F2}..{bounds.Right:F2} actual={text.ActualWidth:F2} natural={copy.DesiredSize.Width:F2} ink={text.FontSize:F2} mode={TextOptions.GetTextFormattingMode(text)} shell={shell.ActualWidth:F2}x{shell.ActualHeight:F2} window={n.ActualWidth:F2}x{n.ActualHeight:F2}"));
            Yes(bounds.Left>=0&&bounds.Right<=n.ActualWidth&&text.ActualWidth>=copy.DesiredSize.Width-.5&&
                shell.ActualWidth<=n.ActualWidth+1&&shell.ActualHeight+10<n.ActualHeight,"Quota fits "+label);
        }
        var city=((Array)assembly.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        Pref("Place",city);Pref("Cached",New("Reading",city,DateTimeOffset.Now,2,18,true));Pref("Floating",true);
        var playing=Music();
        foreach(var n in peers){
            Call(n,"Agent",idle?Work(status:"暂无任务"):Work());
            if(!idle)Call(n,"Music",playing);
            Draw(n);
        }
        await Task.Delay(550);
        if(verify){
            foreach(bool floating in new[]{true,false}){
                Pref("Floating",floating);
                foreach(var n in peers){
                    string id=(floating?"capsule":"waterfall")+(n==main?"":"-secondary");
                    var shell=(Grid)Get(n,"shell");
                    Call(n,"Agent",Work());Call(n,"Music",playing);Draw(n);
                    Yes(Has(n,song)&&Has(n,quota)&&!Has(n,week)&&HasLogo(n),id+" compact shows music + primary quota and ChatGPT");
                    CheckFit(n,quota);
                    Yes(Page(n).OfType<Button>().Count(b=>Equals(b.Tag,"AppShortcut"))==2,"Separate media and ChatGPT shortcuts");
                    await Task.Delay(290);
                    OverviewSample(n,shell,"duet-"+id);
                    var bar=Bar(n);
                    Call(n,"Agent",Work("5 小时剩余 0%"));n.UpdateLayout();
                    Yes(Has(n,"5 小时剩余 0%")&&ReferenceEquals(bar,Bar(n)),"Live 0 percent without restarting wave");
                    Call(n,"Agent",Work(week,null));n.UpdateLayout();
                    Yes(Has(n,week)&&!Has(n,quota)&&ReferenceEquals(bar,Bar(n)),"Weekly-only fallback without restarting wave");
                    Call(n,"Agent",Work("额度暂不可用",null));n.UpdateLayout();
                    Yes(Has(n,song)&&!Has(n,"额度暂不可用")&&!HasLogo(n),"No empty quota field");
                    Call(n,"Agent",Work(week,null,false));n.UpdateLayout();
                    Yes(!HasLogo(n)&&!Has(n,week)&&Has(n,song),"App exit removes previous quota");
                    Call(n,"Agent",Work(week,null,true,false));n.UpdateLayout();
                    Yes(!HasLogo(n)&&!Has(n,week),"Disconnected data is not presented as current");
                    Call(n,"Agent",Work());n.UpdateLayout();
                    Yes(Has(n,quota)&&HasLogo(n),"Live reconnect restores quota");
                    Preview(n);await Task.Delay(425);
                    Yes(Has(n,quota)&&Has(n,week)&&Has(n,song)&&Has(n,"18°C"),"Hover displays both periods, music and weather");
                    CheckFit(n,quota);CheckFit(n,week);
                    OverviewSample(n,shell,"duet-hover-"+id);
                    Yes((bool)Call(n,"SwitchHoverView",-120,new Point(235,28))!&&Get(n,"hoverView").ToString()=="Player","Wheel down to player");
                    await Task.Delay(245);
                    Yes((bool)Call(n,"SwitchHoverView",120,new Point(235,28))!&&Get(n,"hoverView").ToString()=="Apps","Wheel up to favorites");
                    Call(n,"Collapse");Draw(n);
                    Call(n,"Music",Music(false));Draw(n);
                    Yes(!Has(n,song)&&Has(n,quota)&&HasLogo(n),"Pause restores Codex summary");
                    Call(n,"Music",playing);Draw(n);
                    Yes(Has(n,song)&&Has(n,quota),"Resume restores both");
                    Call(n,"Open",View("Settings"));Draw(n);
                    void Toggle(){
                        var b=Page(n).OfType<Button>().Single(b=>AutomationProperties.GetName(b)=="音乐与 Codex 共存");
                        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));n.UpdateLayout();
                    }
                    Toggle();
                    Yes(peers.Where(x=>x!=n).All(x=>Has(x,song)&&!HasLogo(x)),"Toggle updates other display immediately");
                    Call(n,"Collapse");Draw(n);
                    Yes(Has(n,song)&&!Has(n,quota)&&!HasLogo(n),"Optional music-only compact");
                    Preview(n);Draw(n);
                    Yes(Has(n,week)&&Has(n,quota)&&Has(n,song),"No impact on overview when disabled");
                    Call(n,"Open",View("Settings"));Draw(n);Toggle();Call(n,"Collapse");Draw(n);
                    Yes(Has(n,song)&&Has(n,quota)&&HasLogo(n),"Toggle restores co-existence");
                    var frame=(Grid)Get(n,"frame");
                    var desc=DependencyPropertyDescriptor.FromProperty(UIElement.ClipProperty,typeof(Grid))!;
                    bool swapping=false;double baseline=0,largest=0;
                    void Angle(object? sender,EventArgs args){
                        if(swapping)largest=Math.Max(largest,Math.Abs(frame.Clip.Bounds.Height-baseline));
                    }
                    desc.AddValueChanged(frame,Angle);
                    try{
                        Preview(n);
                        foreach(var delay in new[]{34,52,67,24,39,60}){
                            await Task.Delay(delay);
                            baseline=frame.Clip.Bounds.Height;swapping=true;
                            if((bool)Get(n,"opened"))Call(n,"Collapse");else Call(n,"Open",View("Home"));
                            swapping=false;
                        }
                        await Task.Delay(408);
                        Yes(largest<.01&&Get(n,"currentOutline").Equals(Get(n,"end"))&&
                            ((Border)Get(n,"outgoing")).Child==null&&Has(n,quota),
                            $"Rapid reversals do not paint stale endpoints or leave a duplicate. Max jump {largest:F3} DIP");
                    }finally{desc.RemoveValueChanged(frame,Angle);}
                }
            }
            return;
        }
        if(!idle){
            var watchers=peers.Select(n=>(n,bar:Bar(n),spot:(MatrixTransform)Get(Get(n,"glint"),"focalPoint"),wave:new Samples(),light:new Samples())).ToArray();
            var cpu=Process.GetCurrentProcess();
            var startCpu=cpu.TotalProcessorTime;var timer=Stopwatch.StartNew();
            foreach(var x in watchers){
                double y=x.bar.ScaleY;
                Matrix pos=x.spot.Matrix;
                x.bar.Changed+=(_,_)=>{if(x.bar.ScaleY!=y){y=x.bar.ScaleY;x.wave.Tick();}};
                x.spot.Changed+=(_,_)=>{if(x.spot.Matrix!=pos){pos=x.spot.Matrix;x.light.Tick();}};
            }
            await Task.Delay(2800);
            Log($"Steady CPU ms/s={(cpu.TotalProcessorTime-startCpu).TotalMilliseconds/timer.Elapsed.TotalSeconds:F2}");
            foreach(var x in watchers){
                string id=VisualTreeHelper.GetDpi(x.n).PixelsPerInchX.ToString("F0");
                x.wave.Report(id+" wave");x.light.Report(id+" light");
            }
        }else Log("Idle Codex with no media or running task");
        foreach(var n in peers){
            string id=VisualTreeHelper.GetDpi(n).PixelsPerInchX.ToString("F0");
            var prop=(DependencyProperty)n.GetType().GetField("PhaseProperty",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
            var frame=(Grid)Get(n,"frame");
            var desc=DependencyPropertyDescriptor.FromProperty(UIElement.ClipProperty,typeof(Grid))!;
            var samples=new Samples();bool active=false;double last;
            var page=(Border)Get(n,"page");var outgoing=(Border)Get(n,"outgoing");
            double floor=1;int fadeSamples=0;
            var watch=new Stopwatch();
            double initial=0,terminal=0,first=0,previous=0,worst=0,largest=0,oldHeight=0,near=0;
            int count=0;
            long allocated=GC.GetAllocatedBytesForCurrentThread();
            last=-1;
            void Watch(object? o,EventArgs e){
                double value=(double)n.GetValue(prop);
                if(!active||value<=0||value>=1||value==last)return;
                last=value;samples.Tick();
                double stamp=watch.Elapsed.TotalMilliseconds;
                double h=frame.Clip.Bounds.Height;
                if(count++==0)first=stamp;
                else worst=Math.Max(worst,stamp-previous);
                if(near==0&&Math.Abs(h-initial)>=Math.Abs(terminal-initial)*.9)near=stamp;
                largest=Math.Max(largest,Math.Abs(h-oldHeight));oldHeight=h;previous=stamp;
                if(outgoing.Child!=null&&outgoing.Visibility==Visibility.Visible){
                    floor=Math.Min(floor,page.Opacity+outgoing.Opacity);fadeSamples++;
                }
            }
            // The additional --compose pass measures distinct outline samples
            // just before WPF draws them. It does not measure DWM scan-out.
            var frames=new Samples();double startAt=0,ninety=0,prevH=0,prevAt=0,bigStep=0,longest=0;
            int sent=0;
            TimeSpan renderTime=TimeSpan.MinValue;
            void Submitting(object? o,EventArgs args){
                if(!active||args is not RenderingEventArgs e||e.RenderingTime==renderTime)return;
                renderTime=e.RenderingTime;
                var phase=(double)n.GetValue(prop);
                if(phase<=0||phase>=1)return;
                double stamp=watch.Elapsed.TotalMilliseconds,h=frame.Clip.Bounds.Height;
                if(startAt==0&&Math.Abs(h-initial)>=.25)startAt=stamp;
                if(ninety==0&&Math.Abs(h-initial)>=Math.Abs(terminal-initial)*.9)ninety=stamp;
                if(sent++>0)longest=Math.Max(longest,stamp-prevAt);
                bigStep=Math.Max(bigStep,Math.Abs(h-prevH));prevH=h;prevAt=stamp;
                frames.Tick();
            }
            desc.AddValueChanged(frame,Watch);
            async Task Move(string kind,Action change){
                initial=oldHeight=frame.Clip.Bounds.Height;
                count=0;first=previous=largest=worst=near=0;
                last=-1;samples.Start();active=true;
                if(compose){
                    sent=0;startAt=ninety=prevAt=bigStep=longest=0;prevH=initial;frames.Start();
                    CompositionTarget.Rendering+=Submitting;
                }
                watch.Restart();change();
                terminal=((Grid)Get(n,"shell")).Height;
                await Task.Delay(437);active=false;
                if(compose){
                    CompositionTarget.Rendering-=Submitting;
                    Log(FormattableString.Invariant($"SUBMIT {id} {kind} count={sent} first={startAt:F2} to90={ninety:F2} worst={longest:F2} leap={bigStep:F2}"));
                    Yes(startAt>0&&ninety>startAt&&sent>=5,"Nonempty presentation sequence "+kind);
                }
                if((double)n.GetValue(prop)!=1||count<2||Math.Abs(terminal-frame.Clip.Bounds.Height)>.01)throw new Exception("Did not settle "+kind);
                Log(FormattableString.Invariant($"TWEEN {id} {kind} count={count} first={first:F2} to90={near:F2} worst={worst:F2} leap={largest:F2}"));
            }
            for(int pass=0;pass<3;pass++){
                await Move("peek",()=>Preview(n));
                await Move("expand",()=>Call(n,"Open",View("Home")));
                await Move("collapse",()=>Call(n,"Collapse"));
                await Move("direct",()=>Call(n,"Open",View("Home")));
                await Move("close",()=>Call(n,"Collapse"));
            }
            desc.RemoveValueChanged(frame,Watch);
            samples.Report(id+" outline");
            if(compose)frames.Report(id+" submitted");
            Log(FormattableString.Invariant($"BLEND {id} min={floor:F3} samples={fadeSamples} uiKB={(GC.GetAllocatedBytesForCurrentThread()-allocated)/1024}"));
        }
    }
}
