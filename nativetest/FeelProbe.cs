using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Animation;

// Runs against a published assembly, including an earlier build for comparison.
// All content is synthetic. Never touches media, devices, input or saved settings.
static partial class Integration
{
    static async Task FeelProbe(Window main,Assembly assembly){
        await Task.Delay(300);
        var peers=((IEnumerable)Get(main,"members")).Cast<Window>().ToArray();
        int issues=0;
        void Check(bool ok,string label){if(!ok)issues++;Log((ok?"OK ":"FAIL ")+label);}
        var axis=main.GetType().GetNestedType("SpringAxis",BindingFlags.NonPublic)!;
        object Create(double a,double b,double ms,double turn,double rebound,double velocity)=>
            Activator.CreateInstance(axis,a,b,ms,turn,rebound,velocity)!;
        const double pivot=.62;
        foreach(var (distance,rebound) in new[]{(24d,1.6),(162d,3.4),(356d,7.6),(481d,2.8)}){
            var arc=Create(32,32+distance,350,pivot,rebound,0);
            double Y(double t)=>(double)Call(arc,"At",t)!;
            const double delta=.0001;
            double Left(double x)=>(Y(x)-2*Y(x-delta)+Y(x-2*delta))/(delta*delta*distance);
            double Right(double x)=>(Y(x)-2*Y(x+delta)+Y(x+2*delta))/(delta*delta*distance);
            double a=Math.Abs(Left(pivot)-Right(pivot));
            double b=Math.Abs(Left(1));
            var pts=Enumerable.Range(0,1001).Select(t=>Y(t/1000d)).ToArray();
            Check(a<.13&&b<.06,$"Continuous curvature at first crest and rest: dx={distance} crest={a:F4} rest={b:F4}");
            Check(pts.Take(621).SequenceEqual(pts.Take(621).OrderBy(y=>y))&&
                pts.Skip(620).SequenceEqual(pts.Skip(620).OrderByDescending(y=>y))&&
                Math.Abs(pts.Max()-32-distance-rebound)<.001&&pts.Last()==32+distance,
                $"One clean rebound, no second wobble: dx={distance}");
            var step=pts.Zip(pts.Skip(1),(x,y)=>Math.Abs(x-y)).Max()*1000*pivot/distance;
            Check(step<1.91,$"Bounded peak speed: dx={distance} factor={step:F3}");
        }
        foreach(var speed in new[]{-2.8,-1.5,.8,2.8}){
            var turn=Create(207,speed>0?43:410,318,.64,2.6,speed);
            double V(double t)=>(double)Call(turn,"Speed",t)!;
            double X(double t)=>(double)Call(turn,"At",t)!;
            Check(Math.Abs(V(0)-speed)<.001&&Math.Abs((X(.000001)-X(0))/.000318-speed)<.002&&
                  Math.Abs(V(1))<.00001,"Inherit velocity on interruption "+speed);
            Check(Enumerable.Range(0,250).All(k=>Math.Abs(X(k/1000d)-207)<13||(X(k/1000d)-207)*speed<0),
                  "Outgoing overshoot remains bounded "+speed);
        }
        var rolling=main.GetType().GetMethod("RollDirection",BindingFlags.Static|BindingFlags.NonPublic);
        foreach(var (before,after,direction) in new[]{("01:00","00:59",-1),("5 小时剩余 90%","5 小时剩余 89%",-1),("-11°C","-10°C",1),("9","10",1)}){
            Check(rolling!=null&&(int)rolling.Invoke(null,[before,after])! ==direction,"All carried digits share a direction: "+before+" -> "+after);
        }
        var prefs=Get(main,"prefs");
        object New(string type,params object?[] v)=>Activator.CreateInstance(assembly.GetType("Island."+type)!,v)!;
        void Pref(string k,object v)=>prefs.GetType().GetProperty(k,Access)!.SetValue(prefs,v);
        var city=((Array)assembly.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        Pref("Place",city);Pref("Cached",New("Reading",city,DateTimeOffset.Now,63,14,true));Pref("Floating",true);
        var sample=New("CodexState",true,"本周剩余 74%","","正在执行",new[]{"核对每一帧的曲线"},true);
        object Track(bool playing)=>New("MediaInfo","窗外的光","示例歌手",playing,TimeSpan.FromSeconds(41),TimeSpan.FromSeconds(183),true,true,true,null);
        object View(string s)=>Enum.Parse(assembly.GetType("Island.View")!,s);
        bool moving=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        foreach(var win in peers){
            void Set(string key,object v)=>win.GetType().GetField(key,Access)!.SetValue(win,v);
            void Draw(bool animate=false){Call(win,"Draw",animate,false);win.UpdateLayout();}
            var label=VisualTreeHelper.GetDpi(win).PixelsPerInchX.ToString();
            Log("DISPLAY "+label);
            var page=(Border)Get(win,"page");
            Call(win,"Collapse");Call(win,"Agent",sample);Call(win,"Music",Track(true));Draw();
            Set("peek",true);Draw();await Task.Delay(90);
            var bar=(Border)Get(win,"progressFill");
            double Length()=>bar.Width*bar.RenderTransform.Value.M11;
            var length=Length();await Task.Delay(165);var distance=Length()-length;
            Check(!moving||distance>.19&&distance<1.3,$"Continuous playback between two 400ms maintenance ticks: {distance:F3} DIP");
            Check(!bar.HasAnimatedProperties,"Playback does not animate layout width");
            Set("scrubbing",true);Set("scrubFraction",.5);Call(win,"UpdateProgress");
            Check(Math.Abs(Length()-176)<.001,"Direct seek is not smoothed behind pointer");
            Set("scrubbing",false);Call(win,"UpdateProgress");
            Call(win,"Open",View("Home"));win.UpdateLayout();await Task.Delay(425);
            Check(!moving||Nodes(page).OfType<Canvas>().Any(c=>Equals(c.Tag,"WeatherMotion")&&
                c.Children.OfType<System.Windows.Shapes.Path>().Count(p=>p.RenderTransform is TranslateTransform transform&&transform.HasAnimatedProperties)>=4),
                "Rain has individual moving streaks");
            var fill=(Border)Get(win,"progressFill");
            Call(win,"Go",View("Tools"));win.UpdateLayout();await Task.Delay(60);
            var panel=(StackPanel)page.Child;
            var tabs=(StackPanel)panel.Children[panel.Children.Count-1];
            var marker=tabs.GetType().GetProperty("MarkerCenter",Access);
            double Left()=>marker==null?-1:(double)marker.GetValue(tabs)!;
            Check(!moving||Left()>42.5&&Left()<309.5,"Selection travels across tabs");
            Check(!moving||!fill.RenderTransform.HasAnimatedProperties,"Departed timeline has no playback clock");
            var where=Left();
            Call(win,"Go",View("Shelf"));win.UpdateLayout();
            panel=(StackPanel)page.Child;tabs=(StackPanel)panel.Children[panel.Children.Count-1];
            Check(!moving||marker!=null&&Math.Abs(Left()-where)<.5,"Interrupted tab starts from the visible position");
            await Task.Delay(345);
            Check(!moving||Math.Abs(Left()-131.5)<.01,"Tab settles above exact label center");
            Check(((Border)Get(win,"outgoing")).Child==null,"No old panel on tab switch");
            var button=Nodes(page).OfType<Button>().First(b=>b.IsEnabled&&b.Template?.FindName("over",b)!=null);
            var ink=(Border)button.Template.FindName("over",button);
            void Cross(bool enter)=>button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){
                RoutedEvent=enter?Mouse.MouseEnterEvent:Mouse.MouseLeaveEvent,Source=button});
            Cross(true);await Task.Delay(32);
            Check(!moving||ink.Background is SolidColorBrush brush&&brush.Opacity>0&&brush.Opacity<1,"Hover ink uses a smooth private brush");
            Cross(false);await Task.Delay(49);Cross(true);await Task.Delay(31);Cross(false);await Task.Delay(225);
            Check(ink.ReadLocalValue(Border.BackgroundProperty)==DependencyProperty.UnsetValue,"Hover ink returns to the shared style after interrupted exit");
            var scroll=(ScrollViewer)win.GetType().GetMethod("Scroll",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,[new Border{Height=1400,Width=240},112d])!;
            page.Child=scroll;win.UpdateLayout();await Task.Delay(53);
            Check(scroll.ScrollableHeight>1000,"Fixture is scrollable");
            void Wheel(int d)=>scroll.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,d){
                RoutedEvent=Mouse.MouseWheelEvent,Source=scroll});
            if(SystemParameters.WheelScrollLines>0&&Keyboard.Modifiers==ModifierKeys.None){
                // WPF's physical ScrollContentPresenter uses 48 DIPs per notch.
                double step=Math.Min(scroll.ScrollableHeight,48d);
                Wheel(-120);await Task.Delay(47);
                Log($"SCROLL first={scroll.VerticalOffset:f3}");
                Check(!moving||scroll.VerticalOffset>0&&scroll.VerticalOffset<step-.05,"Wheel moves without an abrupt full line jump");
                Wheel(-120);await Task.Delay(250);
                Log($"SCROLL two={scroll.VerticalOffset:f3}");
                Check(Math.Abs(scroll.VerticalOffset-Math.Min(2*step,scroll.ScrollableHeight))<.1,"Consecutive notches preserve native line distances");
                Wheel(120);await Task.Delay(42);double at=scroll.VerticalOffset;
                Wheel(-120);await Task.Delay(250);
                Check(!moving||Math.Abs(scroll.VerticalOffset-Math.Min(scroll.ScrollableHeight,at+step))<1,"Wheel reversal starts from the current offset");
                Wheel(120);await Task.Delay(32);
                scroll.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                    RoutedEvent=Mouse.PreviewMouseDownEvent,Source=scroll});
                await Task.Delay(42);at=scroll.VerticalOffset;await Task.Delay(220);
                Check(Math.Abs(scroll.VerticalOffset-at)<.1,"Pointer down cancels list physics");
            }
            Call(win,"Go",View("Player"));Draw();await Task.Delay(300);
            Border[] Bars()=>Nodes(page).OfType<Border>().Where(b=>Math.Abs(b.Width-2.6)<.001).ToArray();
            Check(Bars().Length==5,"Five live player bars");
            Call(win,"Music",Track(false));win.UpdateLayout();await Task.Delay(39);
            Check(!moving||Bars().Any(b=>b.RenderTransform is ScaleTransform t&&t.HasAnimatedProperties&&t.ScaleY>1),
                "Pausing lets the previous wave settle instead of disappearing");
            Check(!moving||Nodes(page).OfType<TextBlock>().Any(t=>t.Text=="\uE768"&&t.RenderTransform.HasAnimatedProperties),
                "Play symbol acknowledges a confirmed state change");
            await Task.Delay(270);
            Check(Bars().All(b=>Math.Abs(b.Height*b.RenderTransform.Value.M22-4)<.05),
                "No residual motion in a paused wave");
            Call(win,"Music",Track(true));win.UpdateLayout();await Task.Delay(260);
            Check(!moving||Bars().All(b=>b.RenderTransform is ScaleTransform t&&t.HasAnimatedProperties),
                "All bars resume on the shared clock");
            Call(win,"Collapse");Draw();
            Call(main,"Notify","倒计时结束","",3);win.UpdateLayout();await Task.Delay(37);
            var notices=(Border)Get(win,"notices");
            // The host stays legible while the incoming row fades. Inspect the
            // visible title and its ancestors, including the original host.
            double EntryAlpha(){
                var title=Nodes(notices).OfType<TextBlock>().Single(t=>t.Text=="倒计时结束");
                double alpha=1;
                for(DependencyObject? p=title;p!=null;p=VisualTreeHelper.GetParent(p)){
                    if(p is UIElement element)alpha*=element.Opacity;
                    if(p==notices)return alpha;
                }
                throw new InvalidOperationException("Detached notice title");
            }
            var entry=EntryAlpha();
            Log($"ENTRY host={notices.Opacity:F3} title={entry:F3}");
            Check(!moving||entry>.2&&entry<.999,"New notice eases into place");
            Check(notices.RenderTransform.Value.IsIdentity,"Card hit region never moves");
            await Task.Delay(245);
            Check(notices.Opacity==1&&EntryAlpha()==1,"Notice fully readable after short entry");
            Call(Get(win,"logic"),"Clear");Draw();
            Check(((FrameworkElement)Get(win,"Glass")).Effect==null,"No full floating window blur pass");
            Set("peek",true);Draw(true);await Task.Delay(50);
            for(int i=0;i<8;i++){
                var before=Get(win,"currentOutline");
                if((i%2)==0)Call(win,"Open",View("Home"));else Call(win,"Collapse");
                Check(before.Equals(Get(win,"currentOutline"))||!moving,"Immediate reversal has no stale geometry "+i);
                await Task.Delay(30+i*3);
            }
            await Task.Delay(445);
            Check(Get(win,"currentOutline").Equals(Get(win,"end"))&&((Border)Get(win,"outgoing")).Child==null&&
                page.Opacity==1&&page.RenderTransform.Value.IsIdentity,"Final stable geometry, one interactive page");
        }
        if(issues>0)throw new InvalidOperationException(issues+" motion checks failed");
    }
}
