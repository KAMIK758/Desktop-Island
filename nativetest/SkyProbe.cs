using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Reflection;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;

static partial class Integration
{
    static async Task SkyProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var peers=CurrentWindows(main);
        var prefs=Get(main,"prefs");
        bool active=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        var city=prefs.GetType().GetProperty("Place",Access)!.GetValue(prefs)!;
        static Canvas Sky(Window n)=>Nodes(Get(n,"page") as DependencyObject).OfType<Canvas>().First(c=>Equals(c.Tag,"WeatherMotion"));
        static (double X,double Y,double A)[] Drops(Window n)=>Sky(n).Children.OfType<Shape>()
            .Where(s=>s.RenderTransform is TranslateTransform&&(s is Ellipse{Width:<5}||s is System.Windows.Shapes.Path{Stroke:not null,Fill:null}))
            .Select(s=>(s.RenderTransform.Value.OffsetX,s.RenderTransform.Value.OffsetY,(s.Fill??s.Stroke).Opacity)).ToArray();
        static (double x,double y) Cloud(Window n){
            var path=Sky(n).Children.OfType<System.Windows.Shapes.Path>().FirstOrDefault(p=>p.Fill!=null&&p.RenderTransform is TranslateTransform);
            return path==null?(0,0):(path.RenderTransform.Value.OffsetX,path.RenderTransform.Value.OffsetY);
        }
        var scenes=new(int code,bool day)[]{(0,true),(1,true),(2,true),(3,true),(45,true),(51,true),(61,true),
            (0,false),(1,false),(2,false),(3,false),(48,false),(55,false),(63,false),
            (65,true),(71,true),(73,true),(75,true),(80,true),(85,true),(95,true),
            (67,false),(77,false),(81,false),(82,false),(86,false),(96,false),(99,false)};
        const int cell=104;
        var sheet=new RenderTargetBitmap(cell*7,cell*4,96,96,PixelFormats.Pbgra32);
        void Stamp(int index){
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen()){
                int x=index%7*cell,y=index/7*cell;
                dc.DrawRectangle(Brushes.Black,null,new Rect(x,y,cell,cell));
                var item=Sky(main);
                dc.DrawRectangle(new VisualBrush(item){ViewboxUnits=BrushMappingMode.Absolute,
                    Viewbox=new Rect(0,0,40,40),Stretch=Stretch.Fill},null,new Rect(x+12,y+12,80,80));
            }
            sheet.Render(v);
        }
        stage("sky",true,true);
        foreach(var n in peers){
            set(n,"opened",true);set(n,"view",Enum.Parse(a.GetType("Island.View")!,"Home"));
            Call(n,"Draw",false,false);n.UpdateLayout();
        }
        int gone=0,pieces=0,top=0,frames=0,samples=0,blind=0,escaped=0;
        double pose=0,cloud=0,drift=0,alpha=0;
        int idx=0;
        foreach(var (code,day) in scenes){
            var weather=Activator.CreateInstance(a.GetType("Island.Reading")!,city,DateTimeOffset.Now,code,17,day)!;
            prefs.GetType().GetProperty("Cached",Access)!.SetValue(prefs,weather);
            foreach(var n in peers){Call(n,"Draw",false,false);n.UpdateLayout();}
            await Task.Delay(226);
            Stamp(idx++);
            bool wet=code is >=51 and <95;
            for(int sample=0;sample<3;sample++){
                await Task.Delay(84);
                foreach(var n in peers){
                    var drops=wet?Drops(n):[];
                    var before=Cloud(n);
                    if(wet&&drops.Length<3)gone++;
                    if(wet&&drops.Sum(d=>d.A)<.45)blind++;
                    foreach(var d in drops)if(d.Y is <22 or >38.2||d.A is <0 or >1)escaped++;
                    frames++;
                    Call(n,"Draw",true,false);n.UpdateLayout();
                    var changed=wet?Drops(n):[];
                    var after=Cloud(n);
                    if(changed.Length!=drops.Length)gone++;
                    cloud=Math.Max(cloud,Math.Max(Math.Abs(before.x-after.x),Math.Abs(before.y-after.y)));
                    foreach(var (first,last) in drops.Zip(changed)){
                        pieces++;
                        if(last.Y<22&&last.A>.05)top++;
                        double jump=Math.Max(Math.Abs(first.X-last.X),Math.Abs(first.Y-last.Y));
                        pose=Math.Max(pose,jump*Math.Min(last.A,first.A));
                        alpha=Math.Max(alpha,Math.Abs(last.A-first.A));
                    }
                }
                if(wet){
                    await Task.Delay(29);
                    foreach(var n in peers)foreach(var pair in Drops(n).Zip(Drops(main))){
                        drift=Math.Max(drift,Math.Abs(pair.First.Y-pair.Second.Y)*Math.Min(pair.First.A,pair.Second.A));samples++;
                    }
                }
            }
        }
        using(var f=File.Create(System.IO.Path.Combine(root,"weather.png"))){
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(sheet));png.Save(f);
        }
        Log(FormattableString.Invariant($"SKY samples={frames} particles={pieces} phasePairs={samples} absent={gone} earlyTop={top} bounds={escaped} faint={blind} jump={pose:F3} cloudStep={cloud:F3} alpha={alpha:F3} sync={drift:F3}"));
        Yes(!active||pieces>176&&gone==0&&top==0&&escaped==0,"first paint and live frames stay beneath the cloud");
        Yes(!active||pose<1.8&&alpha<.34&&cloud<.19&&drift<1.30,"individual strokes resume near their previous positions on each monitor");
        Yes(!active||blind==0,"rain and snow remain recognizable throughout their cycles");
    }
}
