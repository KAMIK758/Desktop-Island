using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using D=System.Drawing;

static partial class Integration
{
    // Synthetic inputs and in-memory copy targets. Never read desktop pixels
    // or the actual clipboard in the regular regression suite.
    static async Task SnipProbe(Window main,Assembly assembly){
        await Task.Delay(210);
        var prefs=Get(main,"prefs");
        var peers=((System.Collections.IEnumerable)Get(main,"members")).Cast<Window>().ToArray();
        void Pref(string name,object? v)=>prefs.GetType().GetProperty(name)!.SetValue(prefs,v);
        void Set(Window n,string key,object value)=>n.GetType().GetField(key,Access)!.SetValue(n,value);
        object New(string name,params object?[] values)=>Activator.CreateInstance(assembly.GetType("Island."+name,true)!,values)!;
        object Static(string type,string key,params object[] args)=>assembly.GetType("Island."+type,true)!.GetMethod(key,BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static)!.Invoke(null,args)!;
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
                    Verify(AutomationProperties.GetName(button).Contains("截")&&button.ToolTip==null&&bound.Width>=29&&bound.Height>=26,key+" accessible button without tip");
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
                int calls=0;
                var gate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                Set(main,"snipTest",new Func<Task<bool>>(()=>{
                    calls++;
                    Verify(peers.All(p=>!p.IsVisible),dpi+" every island hidden before capture");
                    return gate.Task;
                }));
                trigger.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(90);
                trigger.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Verify(calls==1&&peers.All(p=>!p.IsVisible),dpi+" one snip at a time");
                gate.SetResult(false);
                await Task.Delay(330);
                Verify(peers.All(p=>p.IsVisible&&!(bool)Get(p,"opened")&&!(bool)Get(p,"peek")),dpi+" cancellation returns both collapsed islands");
            }
        }
        if(failures.Count>0)throw new Exception(string.Join(" / ",failures.Distinct().Take(4)));
        var extent=new D.Rectangle(-1920,0,3840,1080);
        D.Rectangle BoxAt(int x1,int y1,int x2,int y2)=>(D.Rectangle)Static("RegionSnip","Crop",extent,new D.Point(x1,y1),new D.Point(x2,y2));
        Yes(BoxAt(-1790,100,-1760,132)==new D.Rectangle(130,100,30,32),"negative screen origin to native bitmap coordinates");
        Yes(BoxAt(520,340,120,50)==new D.Rectangle(2040,50,400,290),"up-left drag");
        Yes(BoxAt(-115,611,283,95)==new D.Rectangle(1805,95,398,516),"cross-display selection without DPI multiplication");
        Yes(BoxAt(102,103,102,103).IsEmpty&&BoxAt(102,0,102,57).IsEmpty,"empty input cancels");
        Yes(BoxAt(-4000,-500,3000,3000)==new D.Rectangle(0,0,3840,1080),"limits pinned to screen bounds");
        var vertical=new D.Rectangle(-280,-1080,2200,2160);
        Yes((D.Rectangle)Static("RegionSnip","Crop",vertical,new D.Point(4,-15),new D.Point(-26,14))==new D.Rectangle(254,1065,30,29),"secondary above primary");
        using var pixelGrid=new D.Bitmap(58,37,D.Imaging.PixelFormat.Format32bppRgb);
        for(int y=0;y<pixelGrid.Height;y++)for(int x=0;x<pixelGrid.Width;x++)pixelGrid.SetPixel(x,y,D.Color.FromArgb(x+37,y+64,x+y+81));
        var rect=new D.Rectangle(4,2,31,17);
        var data=(DataObject)Static("RegionSnip","ImageData",pixelGrid,rect);
        var bmp=data.GetImage();
        Yes(bmp!=null&&bmp.PixelWidth==31&&bmp.PixelHeight==17,"bitmap paste payload has exact selected dimensions");
        var png=(System.IO.Stream)data.GetData("PNG",false)!;
        var decoded=BitmapFrame.Create(png,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        var rgba=new FormatConvertedBitmap(decoded,PixelFormats.Bgra32,null,0);
        var bytes=new byte[rect.Width*rect.Height*4];rgba.CopyPixels(bytes,rect.Width*4,0);
        bool exact=true;
        for(int y=0;y<rect.Height;y++)for(int x=0;x<rect.Width;x++){
            int p=4*(y*rect.Width+x);var col=pixelGrid.GetPixel(x+rect.X,y+rect.Y);
            exact&=bytes[p]==col.B&&bytes[p+1]==col.G&&bytes[p+2]==col.R&&bytes[p+3]==255;
        }
        Yes(exact,"PNG contains only selected pixels, no selection tint, no transparent black");
        Yes(!data.GetFileDropList().Cast<string>().Any(),"no temporary screenshot path");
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
