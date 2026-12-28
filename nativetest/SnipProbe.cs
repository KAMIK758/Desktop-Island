using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

static partial class Integration
{
    // Fake only the Windows launcher and the lifetime of the external overlay.
    // No real hotkey, screen capture, desktop pixels or clipboard access here.
    static async Task SnipProbe(Window main,Assembly assembly){
        await Task.Delay(210);
        var prefs=Get(main,"prefs");
        var peers=((System.Collections.IEnumerable)Get(main,"members")).Cast<Window>().ToArray();
        void Pref(string name,object? v)=>prefs.GetType().GetProperty(name)!.SetValue(prefs,v);
        void Set(Window n,string key,object value)=>n.GetType().GetField(key,Access)!.SetValue(n,value);
        object New(string name,params object?[] values)=>Activator.CreateInstance(assembly.GetType("Island."+name,true)!,values)!;
        var city=((Array)assembly.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        var weather=New("Reading",city,DateTimeOffset.Now,2,-16,true);
        var idle=New("CodexState",true,"本周剩余 84%","","暂无任务",Array.Empty<string>(),true);
        var away=New("CodexState",false,"","","",Array.Empty<string>(),false);
        var song=New("MediaInfo","星光下的旅程","示例歌手",true,TimeSpan.FromSeconds(53),TimeSpan.FromSeconds(239),true,true,true,null);
        var failures=new List<string>();
        void Verify(bool value,string label){Log((value?"OK ":"FAIL ")+label);if(!value)failures.Add(label);}
        foreach(var n in peers){
            n.Resources.MergedDictionaries.Clear();
            n.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Island;component/Theme.xaml",UriKind.Relative)});
            var page=(Border)Get(n,"page");var shell=(Grid)Get(n,"shell");
            int dpi=(int)Math.Round(VisualTreeHelper.GetDpi(n).PixelsPerInchX);
            Rect Box(FrameworkElement element)=>element.TransformToAncestor(n).TransformBounds(new Rect(element.RenderSize));
            Button? Find()=>Nodes(page).OfType<Button>().SingleOrDefault(b=>AutomationProperties.GetAutomationId(b)=="RegionSnip");
            void Draw(){Call(n,"Draw",false,false);n.UpdateLayout();}
            void Prepare(bool signedIn,bool play,bool valid){
                Pref("Place",valid?city:null);Pref("Cached",valid?weather:null);
                Set(n,"agent",signedIn?idle:away);
                n.GetType().GetField("media",Access)!.SetValue(n,play?song:null);
                Set(n,"desktop",Enum.Parse(assembly.GetType("Island.Desktop")!,"Normal"));
                Set(n,"peek",true);Draw();
            }
            foreach(bool floating in new[]{true,false}){
                Pref("Floating",floating);
                string id=(floating?"capsule":"waterfall")+"-"+dpi;
                foreach(var item in new[]{(true,true,true),(true,false,true),(false,false,true),(false,false,false),(true,false,false)}){
                    var (open,play,valid)=item;
                    Prepare(open,play,valid);
                    var button=Find();
                    string key=id+"-"+(play?"music":open?"codex":"weather")+(valid?"":"-offline");
                    Verify(button!=null,key+" has snip button");
                    var water=(Panel)Get(n,"water");
                    Verify(Nodes(water).OfType<Button>().All(b=>b.ToolTip==null||!ToolTipService.GetIsEnabled(b)),key+" water buttons do not show text popups");
                    if(button==null)continue;
                    var bound=Box(button);
                    var center=Middle(bound);
                    bool Hit(Point p)=>n.InputHitTest(p) is DependencyObject obj&&(obj==button||button.IsAncestorOf(obj))&&(bool)Call(n,"OverInteractiveArea",p)!;
                    Verify(AutomationProperties.GetName(button)=="Windows 截图工具"&&button.ToolTip==null&&!ToolTipService.GetIsEnabled(button)&&bound.Width>=29&&bound.Height>=26,key+" accessible Windows snipping button without tip");
                    Verify(Hit(center)&&Hit(center+new Vector(-12,0))&&Hit(center+new Vector(12,0))&&Hit(center+new Vector(0,-10))&&Hit(center+new Vector(0,10)),key+" padded hit area");
                    Verify(Box(page).Contains(bound)&&Math.Abs(Box(page).Right-bound.Right-20)<2,key+" aligned to preview's right inset");
                    if(valid){
                        var temp=Nodes(page).OfType<TextBlock>().Single(t=>t.Text=="-16°C");var bounds=Box(temp);
                        Log($"TEMP {key} x={bounds.Left:F2} to edge={Box(page).Right-bounds.Right:F2} gap={bound.Left-bounds.Right:F2} height={Box(page).Height:F2}");
                        Verify(bound.Left-bounds.Right>=6&&bound.Left-bounds.Right<19&&Math.Abs(Middle(bounds).Y-center.Y)<1.65,key+" temperature shifted left beside screenshot");
                    }
                    if(!play||floating)DropImage(n,key);
                }
                Set(n,"peek",false);Draw();Verify(Find()==null,id+" ordinary mode has no screenshot hit region");
                Call(n,"Open",Enum.Parse(assembly.GetType("Island.View")!,"Home"));Draw();
                Verify(Find()==null,id+" expanded view keeps weather controls");
                Call(n,"Collapse");Draw();
            }
            Pref("Floating",true);Prepare(true,false,true);
            if(Find() is {} trigger){
                Yes(assembly.GetType("Island.SnipSurface")==null&&assembly.GetType("Island.RegionSnip")==null,
                    "no private snipping surface, screen capture or private clipboard pipeline");
                int calls=0;
                var gate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                bool external=true;
                Set(main,"snipOverlayTest",new Func<bool>(()=>external));
                Set(main,"snipTest",new Func<Uri,string,Task<bool>>((uri,family)=>{
                    calls++;
                    Verify(uri.OriginalString=="ms-screenclip:"&&family=="Microsoft.ScreenSketch_8wekyb3d8bbwe",
                        dpi+" directly targets Windows screen snipping without file, callback or app picker");
                    Verify(peers.All(p=>!p.IsVisible),dpi+" every island hidden before capture");
                    return gate.Task;
                }));
                trigger.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(90);
                trigger.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Verify(calls==1&&peers.All(p=>!p.IsVisible),dpi+" one snip at a time");
                gate.SetResult(true);
                await Task.Delay(240);
                Verify(peers.All(p=>!p.IsVisible),dpi+" stay hidden while Windows is choosing a region");
                external=false;
                await Task.Delay(33);external=true;
                await Task.Delay(135);
                Verify(peers.All(p=>!p.IsVisible),dpi+" no flash during a transient monitor hand-off");
                external=false;
                await Task.Delay(330);
                Verify(peers.All(p=>p.IsVisible&&!(bool)Get(p,"opened")&&!(bool)Get(p,"peek")),dpi+" cancellation or completion restores both collapsed islands");
            }
        }
        if(failures.Count>0)throw new Exception(string.Join(" / ",failures.Distinct().Take(4)));
        var guard=assembly.GetType("Island.SnipWatch",true)!;
        object NewWatch()=>Activator.CreateInstance(guard,true)!;
        bool Wait(object watch,long now,bool showing)=>(bool)guard.GetMethod("Wait",Access)!.Invoke(watch,new object[]{now,showing})!;
        var slow=NewWatch();
        Yes(Wait(slow,0,false)&&Wait(slow,1650,false)&&Wait(slow,2820,true),"cold launch allowed before first overlay");
        Yes(Wait(slow,24990,true)&&Wait(slow,81000,true),"long user selection is not a fixed hide timer");
        Yes(Wait(slow,81055,false)&&Wait(slow,81112,true),"transient gap does not flash the island");
        Yes(Wait(slow,81164,false)&&!Wait(slow,81390,false),"overlay dismissal releases island");
        var missing=NewWatch();
        Yes(Wait(missing,0,false)&&!Wait(missing,9000,false),"no indefinite hiding if a protocol handler returns with no overlay");
        var failure=peers[0];
        Set(failure,"peek",true);
        Call(failure,"Draw",false,false);failure.UpdateLayout();
        var originalButton=Nodes((Border)Get(failure,"page")).OfType<Button>().Single(b=>AutomationProperties.GetAutomationId(b)=="RegionSnip");
        Set(main,"snipTest",new Func<Uri,string,Task<bool>>((_,_)=>Task.FromResult(false)));
        originalButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(200);
        Yes(peers.All(p=>p.IsVisible)&&!(bool)Get(main,"snipping"),"launch failure restores all islands and unlocks capture");
        // Sample the same time curve independently of the test machine's
        // actual refresh rate. Lagged frames must not cause a hard launch.
        var axis=assembly.GetType("Island.Notch+SpringAxis",true)!;
        foreach(var (start,finish,run,peak,bounce) in new[]{
            (0d,100d,300d,.636,3.2),(352d,43d,322d,.568,4.35),(-9d,30d,365d,.555,2.45)}){
            var spring=Activator.CreateInstance(axis,start,finish,run,peak,bounce,0d)!;
            double At(double t)=>(double)axis.GetMethod("At")!.Invoke(spring,new object[]{t})!;
            double first=Math.Abs((At(1d/20)-start)/(finish-start));
            double turn=At(peak);
            double spread=Enumerable.Range(1,120).Max(i=>Math.Abs(At(i/120d)-At((i-1)/120d)))/Math.Abs(finish-start);
            Yes(first<.04&&spread<.028,$"gentle takeoff {first:P2} and bounded frame step {spread:P2} at {run} ms");
            Yes(At(0)==start&&At(1)==finish&&Math.Abs(Math.Abs(turn-finish)-bounce)<.001,
                $"single rebound keeps target excursion {bounce} and exact endpoints");
        }
    }
}
