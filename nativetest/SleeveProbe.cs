using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;
using System.Threading.Tasks;
using System.Linq;
using System.IO;

static partial class Integration
{
    static async Task SleeveProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        // Constant green channel makes temporary holes and fading black
        // observable independently of the horizontal position of the seam.
        static ImageSource Solid(byte red,byte blue){
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen()){
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(red,240,blue)),null,new Rect(0,0,80,80));
            }
            var result=new RenderTargetBitmap(80,80,96,96,PixelFormats.Pbgra32);
            result.Render(v);result.Freeze();return result;
        }
        var aSide=Solid(250,153);var bSide=Solid(70,218);
        var peers=CurrentWindows(main);
        var player=Enum.Parse(main.GetType().GetNestedType("HoverView",BindingFlags.NonPublic)!,"Player");
        object Song(string title,ImageSource art)=>Activator.CreateInstance(a.GetType("Island.MediaInfo")!,title,"弦乐",
            true,TimeSpan.FromSeconds(1),TimeSpan.FromSeconds(84),true,true,true,art)!;
        const int W=106;
        var buffer=new byte[W*W*4];
        double Low(Window n){
            var key=DescendantButtons((FrameworkElement)Get(n,"page")).Single(b=>AutomationProperties.GetName(b)=="打开播放应用");
            var content=(FrameworkElement)n.Content;
            var box=key.TransformToAncestor(content).TransformBounds(new Rect(key.RenderSize));
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen()){
                dc.DrawRectangle(new VisualBrush(content){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=box,Stretch=Stretch.Fill},null,new Rect(0,0,W,W));
            }
            var bitmap=new RenderTargetBitmap(W,W,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);
            bitmap.CopyPixels(buffer,W*4,0);
            double sum=0;
            for(int y=6;y<100;y++)for(int x=10;x<96;x++)sum+=buffer[4*(y*W+x)+1];
            return sum/(94*86);
        }
        int samples=0;
        double rest=255,swap=255,late=255,rapid=255;
        stage("duet",true,true);
        foreach(var n in peers){
            set(n,"media",Song("A",aSide));set(n,"peek",true);set(n,"hoverView",player);
            Call(n,"Draw",false,false);n.UpdateLayout();
        }
        await Task.Delay(386);
        foreach(var n in peers)rest=Math.Min(rest,Low(n));
        int index=0;
        foreach(int duration in new[]{325,324,243,60,51,88,73,77,45,100,307}){
            index++;
            bool artwork=index==3;
            string title=artwork?"第2首":$"第{index}首";
            foreach(var n in peers){
                Call(n,"ExpectTrack",index%3==1?1:-1,"");
                Call(n,"Music",Song(title,index%2==1?bSide:aSide));n.UpdateLayout();
            }
            int count=duration>200?9:3;
            for(int frame=0;frame<count;frame++){
                await Task.Delay(frame==0?6:Math.Min(17,duration/count));
                foreach(var n in peers){
                    double mean=Low(n);samples++;
                    if(artwork)late=Math.Min(late,mean);
                    else if(index<3)swap=Math.Min(swap,mean);
                    else rapid=Math.Min(rapid,mean);
                }
            }
            if(duration>200)await Task.Delay(duration-132);
        }
        Log(FormattableString.Invariant($"SLEEVE samples={samples} baseline={rest:F1} switchMin={swap:F1} rapidMin={rapid:F1} artworkMin={late:F1}"));
        Yes(rest>=233&&late>=229,"late artwork retains background without a black flash");
        Yes(swap>rest*.9&&rapid>rest*.88,"cover remains a single rounded silhouette even on reversal");
    }
}
