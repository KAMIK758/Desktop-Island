using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class Integration
{
    static async Task RailRaster(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        int images=0,bleed=0,invalid=0,control=0;
        foreach(bool pill in new[]{false,true}){
            stage("calm",pill,true);
            foreach(var n in CurrentWindows(main)){
                set(n,"opened",true);
                set(n,"view",Enum.Parse(a.GetType("Island.View")!,"Shelf"));
                Call(n,"Draw",false,false);n.UpdateLayout();
                set(n,"view",Enum.Parse(a.GetType("Island.View")!,"Clipboard"));
                set(n,"clipboard",Enumerable.Repeat("模拟",9).ToArray());
                Call(n,"Draw",true,false);n.UpdateLayout();
                var surface=(FrameworkElement)n.Content;
                var nav=(StackPanel)Get(n,"navigationRail");
                var panel=(StackPanel)((Border)Get(n,"page")).Child;
                var body=(StackPanel)panel.Children[2];
                double extent=body.ActualHeight;
                body.Children.Clear();
                body.Children.Add(new Border{Height=extent,Background=Brushes.Magenta});
                body.BeginAnimation(UIElement.OpacityProperty,null);
                body.RenderTransform=Transform.Identity;
                var paint=n.GetType().GetMethod("PaintOutline",Access)!.CreateDelegate<Action<double>>(n);
                n.UpdateLayout();
                int Dots(Rect sample){
                    const int width=456,height=30;
                    var shot=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
                    var layer=new DrawingVisual();
                    using(var dc=layer.RenderOpen()){
                        var brush=new VisualBrush(surface){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=sample,Stretch=Stretch.Fill};
                        dc.DrawRectangle(brush,null,new Rect(0,0,width,height));
                    }
                    shot.Render(layer);
                    var bytes=new byte[height*width*4];
                    shot.CopyPixels(bytes,width*4,0);
                    int dots=0;
                    for(int j=0;j<bytes.Length;j+=4)if(bytes[j]>72&&bytes[j+1]<56&&bytes[j+2]>72)dots++;
                    return dots;
                }
                for(int i=1;i<=22;i++){
                    double t=.015*i;paint(t);
                    n.UpdateLayout();
                    if(n==main&&pill&&(i==1||i==12||i==21)){
                        var plate=new RenderTargetBitmap((int)(surface.ActualWidth*2),800,192,192,PixelFormats.Pbgra32);
                        plate.Render(surface);
                        var codec=new PngBitmapEncoder();codec.Frames.Add(BitmapFrame.Create(plate));
                        using var fo=System.IO.File.Create(System.IO.Path.Combine(root,"test-band-"+i+".png"));
                        codec.Save(fo);
                    }
                    double h=(double)Get(n,"currentOutline").GetType().GetProperty("Height",Access)!.GetValue(Get(n,"currentOutline"))!;
                    var p=nav.TranslatePoint(new Point(54,33),surface);
                    var bottom=((FrameworkElement)Get(n,"shell")).TranslatePoint(new Point(0,h-.45),surface);
                    if(bottom.Y<=p.Y){invalid++;continue;}
                    var r=new Rect(p.X,p.Y,235,bottom.Y-p.Y);
                    var leaking=Dots(r);
                    var target=Dots(new Rect(p.X,p.Y-81,235,16));
                    if(leaking>8)bleed++;
                    if(target>8200)control++;
                    if(target<=8200||leaking>8)Log($"sample {i} screen={n==main} plate={extent} y={p.Y:F2} h={h:F2} top={body.TranslatePoint(new Point(),surface).Y:F2} mark={target} exposed={leaking}");
                    images++;
                }
                set(n,"clipboard",Array.Empty<string>());Call(n,"Collapse");
                await Task.Delay(30);
            }
        }
        Log($"FOOTER samples={images} missing={invalid} positiveControls={control} bleed={bleed}");
        Yes(invalid==0&&control==images&&images>=44,"test plate reaches the moving rail at every sample");
        Yes(bleed==0,"no content below the rail, right down to the rounded edge");
    }

    static async Task TabProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var windows=CurrentWindows(main);
        var choices=new[]{"Home","Shelf","Clipboard","Tools"}.Select(t=>Enum.Parse(a.GetType("Island.View")!,t)).ToArray();
        int checks=0,changes=0,hops=0,escapes=0,hitProblems=0,restarts=0,cold=0;
        double jump=0,derivative=0,heightError=0,shapeGap=0,slowEnd=0,overrun=0;
        static double Read(object obj,string name,double fallback=0)=>
            (double?)obj.GetType().GetProperty(name,Access)?.GetValue(obj)??fallback;
        static StackPanel Nav(Window n)=>(StackPanel)Get(n,"navigationRail");
        static double Y(Window n)=>Nav(n).TranslatePoint(new Point(),(UIElement)Get(n,"shell")).Y;
        void Select(Window n,int i,bool move){
            set(n,"peek",false);set(n,"opened",true);set(n,"view",choices[i]);
            // The fixture supplies plain local labels. Never call the system clipboard.
            set(n,"clipboard",i==2?Enumerable.Repeat("一段测试文字",8).ToArray():Array.Empty<string>());
            Call(n,"Draw",move,false);n.UpdateLayout();
        }
        void CheckRail(Window n){
            var nav=Nav(n);
            var buttons=nav.Children.OfType<Button>().ToArray();
            var shell=(FrameworkElement)Get(n,"shell");
            double center=Read(nav,"MarkerCenter"),scale=Read(nav,"StretchX");
            double h=Read(Get(n,"currentOutline"),"Height");
            double foot=h-(Y(n)+nav.ActualHeight);
            heightError=Math.Max(heightError,Math.Abs(foot-16));
            overrun=Math.Max(overrun,Math.Max(42.5*scale-center,center+42.5*scale-352));
            if(foot<12||foot>20)escapes++;
            if(buttons.Length!=4||scale<.92||scale>1.34||!double.IsFinite(center)||
                ((Border)Get(n,"outgoing")).Child!=null)hitProblems++;
            for(int j=0;j<buttons.Length;j++){
                var b=buttons[j];
                var p=new Point(b.ActualWidth*.5,b.ActualHeight*.5);
                var bpos=b.TranslatePoint(p,nav);
                var hit=n.InputHitTest(b.TranslatePoint(p,n)) as DependencyObject;
                if(Math.Abs(bpos.X-42.5-89*j)>.65||Math.Abs(bpos.Y-16)>.65||
                   hit==null||hit!=b&&!b.IsAncestorOf(hit))hitProblems++;
                checks++;
            }
        }
        var moving=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        foreach(bool pill in new[]{false,true}){
            stage("work",pill,true);
            foreach(var n in windows)Select(n,0,false);
            await Task.Delay(80);
            foreach(var n in windows)CheckRail(n);
            int last=0;
            foreach(var (choice,delay) in new[]{(3,75),(1,56),(0,69),(3,105),(2,117),(1,32),(3,59),(0,29),(3,66),(1,60),(2,42),(0,61),(2,37),(3,90),(1,78),(0,137)}){
                foreach(var n in windows){
                    var nav=Nav(n);
                    double cx=Read(nav,"MarkerCenter"),sx=Read(nav,"StretchX"),v=Read(nav,"MarkerSpeed"),y=Y(n);
                    Select(n,choice,true);
                    var next=Nav(n);
                    if(moving){
                        jump=Math.Max(jump,Math.Abs(cx-Read(next,"MarkerCenter")));
                        shapeGap=Math.Max(shapeGap,Math.Abs(sx-Read(next,"StretchX")));
                        derivative=Math.Max(derivative,Math.Abs(v-Read(next,"MarkerSpeed")));
                        if(Math.Abs(v)>.01)changes++;
                        if(Math.Abs(Y(n)-y)>2.5)hops++;
                    }
                    CheckRail(n);
                }
                last=choice;
                await Task.Delay(delay);
                foreach(var n in windows)CheckRail(n);
            }
            await Task.Delay(350);
            foreach(var n in windows){
                var nav=Nav(n);
                if(Math.Abs(Read(nav,"MarkerCenter")-42.5-89*last)>.01||Math.Abs(Read(nav,"StretchX")-1)>.001)cold++;
                CheckRail(n);
                Select(n,3,true);
            }
            // Media/notice refreshes rebuild the panel while a tab is travelling.
            for(int k=0;k<6;k++){
                await Task.Delay(34);
                foreach(var n in windows){
                    Select(n,3,true);CheckRail(n);
                }
            }
            await Task.Delay(146);
            foreach(var n in windows){
                var nav=Nav(n);
                double residual=Math.Abs(Read(nav,"MarkerCenter")-309.5);
                slowEnd=Math.Max(slowEnd,residual);
                if(residual>.05||Math.Abs(Read(nav,"StretchX")-1)>.002)restarts++;
                CheckRail(n);Call(n,"Collapse");
            }
        }
        Log(FormattableString.Invariant($"TABS checks={checks} moving={moving} impulses={changes} heightHops={hops} outside={escapes} insetError={heightError:F3} hitMiss={hitProblems} centerStep={jump:F5} scaleStep={shapeGap:F5} velocityStep={derivative:F4} overrun={overrun:F2} stale={cold} restarts={restarts} residual={slowEnd:F2}"));
        Yes(checks>=310&&hops==0&&escapes==0,"nav row follows panel base through page height changes");
        Yes(hitProblems==0&&overrun<12,"clicks map to stationary labels and ink stays inside margins");
        Yes(jump<.01&&shapeGap<.001&&derivative<.001&&(!moving||changes>8),"marker retains position, deformation and velocity");
        Yes(cold==0&&restarts==0,"unrelated refreshes never extend the original flight");
    }
}
