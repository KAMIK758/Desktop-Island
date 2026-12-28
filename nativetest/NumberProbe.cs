using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using System.Linq;

static partial class Integration
{
    static async Task NumberProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var roll=main.GetType().GetMethod("RollDirection",BindingFlags.Static|BindingFlags.NonPublic)!;
        int sign=0,late=0,broken=0,extra=0,final=0,frames=0,simultaneous=0,worst=0;
        bool moving=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        foreach(var (left,right,way) in new[]{("01:00","00:59",-1),("1:00:00","59:59",-1),
            ("5 小时剩余 10%","5 小时剩余 9.9%",-1),("本周剩余 9.9%","本周剩余 10%",1),
            ("本周剩余 12.99%","本周剩余 13.0%",1),("本周剩余 99%","本周剩余 100%",1),
            ("-10°C","−9°C",1),("-9°C","-10°C",-1),("−0.8°C","-1°C",-1)}){
            if((int)roll.Invoke(null,[left,right])! !=way)sign++;
        }
        static IEnumerable<AutomationPeer> Peers(AutomationPeer root){
            yield return root;
            var kids=root.GetChildren();
            if(kids!=null)foreach(var kid in kids)foreach(var item in Peers(kid))yield return item;
        }
        var peers=CurrentWindows(main);
        stage("duet",true,true);
        await Task.Delay(360);
        TextBlock Label(Window n)=>(TextBlock)Get(n,"musicQuotaText");
        static Canvas Strip(TextBlock t)=>(Canvas)((Grid)t.Parent).Children[1];
        const int w=380,h=62;
        static byte[] Paint(Window n){
            var t=(TextBlock)Get(n,"musicQuotaText");var board=(Grid)t.Parent;
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen()){
                var bounds=board.TransformToAncestor((Visual)n.Content).TransformBounds(new Rect(board.RenderSize));
                dc.DrawRectangle(new VisualBrush((Visual)n.Content){ViewboxUnits=BrushMappingMode.Absolute,
                    Viewbox=bounds,Stretch=Stretch.Fill},null,new Rect(w-bounds.Width*2,0,bounds.Width*2,bounds.Height*2));
            }
            var map=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);map.Render(v);
            var buf=new byte[w*h*4];map.CopyPixels(buf,w*4,0);
            int columns=Enumerable.Range(0,w).Count(x=>Enumerable.Range(0,h).Any(y=>buf[(y*w+x)*4+1]>200));
            if(columns<85)throw new InvalidOperationException("quota raster incomplete: "+columns);
            return buf;
        }
        double delta=0,stable=0;
        void Change(Window n,string value,bool compare){
            var label=Label(n);
            var old=compare?Paint(n):null;
            Call(n,"SetNumber",label,"quota","5 小时剩余 "+value+"%");
            n.UpdateLayout();
            var layer=Strip(label);
            if(label.Clip==null||layer.Children.Count==0)late++;
            worst=Math.Max(worst,layer.Children.Count);
            if(old!=null){
                var shot=Paint(n);double change=0;
                for(int i=1;i<shot.Length;i+=4)change+=Math.Abs(shot[i]-old[i]);
                var insertion=label.ContentStart.GetInsertionPosition(System.Windows.Documents.LogicalDirection.Forward);
                double X(int index)=>w-2*label.ActualWidth+
                    2*insertion.GetPositionAtOffset(index)!.GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward).Left;
                double unchanging=0;
                double x0=X(label.Text.Length-2)-1,x1=X(label.Text.Length-1)+1;
                for(int i=1;i<shot.Length;i+=4){
                    int x=i/4%w;
                    if(x<x0||x>x1)unchanging+=Math.Abs(shot[i]-old[i]);
                }
                stable=Math.Max(stable,unchanging/255);
                if(change/255>delta){
                    var encoder=new PngBitmapEncoder();
                    var proof=new byte[shot.Length*2];
                    Array.Copy(old,proof,old.Length);Array.Copy(shot,0,proof,old.Length,shot.Length);
                    encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w,h*2,96,96,PixelFormats.Pbgra32,null,proof,w*4)));
                    using var file=System.IO.File.Create(System.IO.Path.Combine(root,"counter.png"));
                    encoder.Save(file);
                }
                delta=Math.Max(delta,change/255);
                simultaneous++;
            }
            frames++;
        }
        foreach(var n in peers){Call(n,"SetNumber",Label(n),"quota","5 小时剩余 68%");n.UpdateLayout();}
        await Task.Delay(276);
        foreach(var (value,delay,compare) in new[]{("67",66,true),("66",51,true),("65",72,true),("66",65,true),
            ("67",301,true),("70",99,false),("69",267,false),("100",268,false),("99",295,false),
            ("10",270,false),("9.9",305,false),("10",270,false),("90",312,false),("89",272,false)}){
            foreach(var n in peers)Change(n,value,compare);
            await Task.Delay(32);
            foreach(var n in peers){
                var t=Label(n);
                if(t.Clip==null||Strip(t).Children.Count==0)broken++;
                if(value is "9.9" or "70" or "89" or "67"){
                    var root=UIElementAutomationPeer.CreatePeerForElement(n)!;
                    var visible=Peers(root).Where(x=>x.GetAutomationControlType()==AutomationControlType.Text)
                        .Select(x=>x.GetName()).ToList();
                    if(visible.Count(text=>text==t.Text)!=1||visible.Any(text=>text.Length==1&&char.IsAsciiDigit(text[0])))extra++;
                }
            }
            await Task.Delay(delay-32);
            if(delay>=255){
                foreach(var n in peers){
                    var label=Label(n);
                    if(label.Clip!=null||Strip(label).Children.Count!=0||label.Text!="5 小时剩余 "+value+"%")final++;
                }
            }
        }
        Log(FormattableString.Invariant($"NUMBERS values={frames} signErrors={sign} missingFirst={late} missingMid={broken} visiblePeers={extra} lateClear={final} restarts={simultaneous} worstInkPixels={delta:F1} outside={stable:F2} layerPeak={worst}"));
        Yes(sign==0,"signed decimals and percentage thresholds move in value order");
        Yes(!moving||late==0&&broken==0&&worst<=12,"changed columns are ready before paint, including decimal boundaries");
        Yes(!moving||delta<50&&stable<3,"redirecting one column preserves its visible fragments");
        Yes(extra==0&&final==0,"one accessible value, no leftover layers");
    }
}
