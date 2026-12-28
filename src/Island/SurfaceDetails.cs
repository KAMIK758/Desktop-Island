using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path=System.Windows.Shapes.Path;
namespace Island;

internal partial class Notch
{
    // One retained drawing per edge. Replacing Shape.Data would invalidate
    // Measure on every frame, even though the outer layout never changes.
    sealed class EdgeDrawing : FrameworkElement
    {
        readonly GeometryDrawing drawing;
        public EdgeDrawing(Brush? fill,Pen? pen,bool mutable=false){
            if(!mutable&&pen?.CanFreeze==true)pen.Freeze();
            drawing=new(fill,pen,Geometry.Empty);
            IsHitTestVisible=false;Visibility=Visibility.Collapsed;
        }
        public Geometry Data {set=>drawing.Geometry=value;}
        protected override void OnRender(DrawingContext context)=>context.DrawDrawing(drawing);
    }
    // Only the silhouette is shaded. A DropShadowEffect here allocates an
    // intermediate surface as large as the transparent, high-DPI window.
    sealed class EdgeShadow : FrameworkElement
    {
        readonly GeometryDrawing[] bands;
        static GeometryDrawing Band(string hex,double width){
            var pen=new Pen(B(hex),width){LineJoin=PenLineJoin.Round};
            pen.Freeze();
            return new GeometryDrawing(null,pen,Geometry.Empty);
        }
        public EdgeShadow(){
            bands=[Band("#06000000",14),Band("#0B000000",9),Band("#10000000",5),Band("#18000000",2)];
            IsHitTestVisible=false;
            Visibility=Visibility.Collapsed;
            var offset=new TranslateTransform(0,1.55);offset.Freeze();RenderTransform=offset;
        }
        public Geometry Data {set{foreach(var band in bands)band.Geometry=value;}}
        protected override void OnRender(DrawingContext context){
            foreach(var band in bands)context.DrawDrawing(band);
        }
    }
    readonly EdgeShadow Glass=new();
    readonly EdgeDrawing glimmer=new(null,new Pen(new LinearGradientBrush(new GradientStopCollection{
            new(Color.FromArgb(66,244,249,255),0),new(Color.FromArgb(24,213,230,255),.22),
            new(Color.FromArgb(10,194,202,221),.76),new(Color.FromArgb(27,237,244,255),1)},78),1.5));
    readonly TranslateTransform highlightOffset=new();
    EdgeDrawing highlight=null!;
    void SetupHighlight(){
        // A single reflection moves with the material while it stretches.
        // It fades at both ends and never signals a notification.
        var silver=new RadialGradientBrush(new GradientStopCollection{
            new(Color.FromArgb(104,229,245,255),0),new(Color.FromArgb(45,208,232,251),.4),
            new(Color.FromArgb(0,189,214,246),1)}){
            RadiusX=.33,RadiusY=.72,Center=new(.5,.7),GradientOrigin=new(.5,.7),
            RelativeTransform=highlightOffset
        };
        highlight=new EdgeDrawing(null,new Pen(silver,1.9),true);
        frame.Children.Add(highlight);
    }
    void StyleCapsule(Geometry outline,double amount,double alpha,double height){
        bool visible=height>8&&alpha>.001&&!SystemParameters.HighContrast;
        bool round=visible&&amount>.001;
        var state=round?Visibility.Visible:Visibility.Collapsed;
        if(Glass.Visibility!=state)Glass.Visibility=glimmer.Visibility=state;
        if(round){
            var depth=amount*Ease((height-8)/15);
            if(Glass.Opacity!=depth*alpha)Glass.Opacity=depth*alpha;
            if(glimmer.Opacity!=depth)glimmer.Opacity=depth;
            Glass.Data=glimmer.Data=outline;
        }
        double time=sampledPhase;
        bool active=visible&&time>0&&time<.85&&Animate;
        if(!active){
            if(highlight.Visibility!=Visibility.Collapsed)highlight.Visibility=Visibility.Collapsed;
            return;
        }
        double p=Ease(time/.85);
        double direction=end.Height>=start.Height?1:-1;
        double power=Math.Min(1,(Math.Abs(end.Height-start.Height)+.45*Math.Abs(end.Width-start.Width))/95);
        highlightOffset.X=direction*(p-.5)*1.03;
        highlight.Opacity=4*p*(1-p)*power*(glint.Kind==LightKind.Off?.77:.33);
        highlight.Data=outline;
        if(highlight.Visibility!=Visibility.Visible)highlight.Visibility=Visibility.Visible;
    }
    static T React<T>(T target,FrameworkElement? artwork=null)where T:FrameworkElement{
        var scale=new ScaleTransform();
        var drop=new TranslateTransform();
        var group=new TransformGroup{Children={scale,drop}};
        var visual=artwork??target;
        visual.RenderTransformOrigin=new Point(.5,.5);visual.RenderTransform=group;
        bool down=false;
        void To(double size,double y,int ms,bool spring=false){
            if(!Animate)return;
            void Glide(Animatable transform,DependencyProperty key,double final){
                var start=(double)transform.GetValue(key);
                transform.SetValue(key,final);
                double amount=final-start;
                transform.BeginAnimation(key,Math.Abs(amount)<.0001?null:
                    Travel(start,final,ms,spring?Float:Catch,spring?amount*.128:0));
            }
            Glide(scale,ScaleTransform.ScaleXProperty,size);
            Glide(scale,ScaleTransform.ScaleYProperty,size-(y>0?.026:0));
            Glide(drop,TranslateTransform.YProperty,y);
        }
        void Release(){
            if(!down)return;
            down=false;To(target.IsMouseOver?1.068:1,0,218,true);
        }
        target.MouseEnter+=(_,_)=>{if(!down)To(1.068,0,156);};
        target.MouseLeave+=(_,_)=>{bool pressed=down;down=false;To(1,0,pressed?182:158,pressed);};
        target.PreviewMouseLeftButtonDown+=(_,_)=>{down=true;To(.923,1.22,78);};
        target.PreviewMouseLeftButtonUp+=(_,_)=>Release();
        target.LostMouseCapture+=(_,_)=>Release();
        target.Unloaded+=(_,_)=>{
            down=false;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
            drop.BeginAnimation(TranslateTransform.YProperty,null);
            scale.ScaleX=scale.ScaleY=1;drop.Y=0;
        };
        return target;
    }
    // Use a common epoch for each period. Opening a forecast or rebuilding a
    // row won't rewind the cloud, sun or precipitation on either monitor.
    static void WeatherMotion(Canvas canvas,Reading reading,Path? cloud){
        canvas.Tag="WeatherMotion";
        if(!Animate)return;
        var motions=new List<(Animatable Target,DependencyProperty Property,DoubleAnimation Clock,int Offset,int Period)>();
        void Loop(Animatable target,DependencyProperty property,double low,double high,int ms,int offset=0,bool reverse=true){
            var item=new DoubleAnimation(low,high,TimeSpan.FromMilliseconds(ms)){
                AutoReverse=reverse,RepeatBehavior=RepeatBehavior.Forever};
            if(reverse)item.EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut};
            motions.Add((target,property,item,offset,reverse?ms*2:ms));
        }
        if(reading.Code<=2){
            if(reading.Day&&reading.Code==0&&canvas.Children[0] is Path rays){
                var rotate=new RotateTransform(0,20,20);
                rays.RenderTransform=rotate;
                Loop(rotate,RotateTransform.AngleProperty,0,360,40200,0,false);
            }
            var brush=new RadialGradientBrush(reading.Day?Color.FromArgb(166,255,197,74):Color.FromArgb(108,180,205,254),Colors.Transparent);
            var halo=new Ellipse{Width=40,Height=40,Fill=brush,IsHitTestVisible=false};
            if(cloud!=null)halo.Margin=new Thickness(-6,-6,0,0);
            canvas.Children.Insert(0,halo);
            Loop(brush,Brush.OpacityProperty,.29,.94,2010);
            if(!reading.Day&&reading.Code==0){
                var pearl=new SolidColorBrush(Color.FromRgb(255,243,195));
                var star=new Path{Fill=pearl,Data=WeatherGlyph("M28,4 Q28.5,9.5 34,10 Q28.5,10.5 28,16 Q27.5,10.5 22,10 Q27.5,9.5 28,4 Z")};
                canvas.Children.Add(star);
                Loop(pearl,Brush.OpacityProperty,.30,.98,1550,786);
            }
        }
        if(cloud!=null){
            var drift=cloud.RenderTransform as TranslateTransform??new TranslateTransform();
            cloud.RenderTransform=drift;
            Loop(drift,TranslateTransform.XProperty,-1.65,1.65,2720);
            Loop(drift,TranslateTransform.YProperty,drift.Y-.47,drift.Y+.53,2140,530);
        }
        if(reading.Code is 45 or 48&&canvas.Children[canvas.Children.Count-1] is Path fog){
            var breeze=new TranslateTransform();fog.RenderTransform=breeze;
            Loop(breeze,TranslateTransform.XProperty,-2.15,2.15,2070,1130);
        }else if(reading.Code>=95&&canvas.Children[canvas.Children.Count-1] is Path bolt){
            // A quiet glint on the bolt, never a white flash on the window.
            var amber=new SolidColorBrush(Gold.Color);bolt.Fill=amber;
            Loop(amber,Brush.OpacityProperty,.61,1,970,320);
        }else if(reading.Code is 71 or 73 or 75 or 77 or 85 or 86){
            for(int i=0;i<6;i++){
                double size=i%2==0?2.8:1.85;
                var offset=new TranslateTransform();
                var snow=new SolidColorBrush(Color.FromRgb(222,239,255));
                var flake=new Ellipse{Fill=snow,Width=size,Height=size,RenderTransform=offset,IsHitTestVisible=false};
                Canvas.SetLeft(flake,6+i*4.9);canvas.Children.Add(flake);
                int ms=1460+76*i;
                Loop(offset,TranslateTransform.YProperty,23.7,37.1,ms,i*573,false);
                Loop(offset,TranslateTransform.XProperty,-1.6,1.6,1220+i*58,i*370);
                Loop(snow,Brush.OpacityProperty,0,.99,ms/2,i*573);
            }
        }else if(reading.Code>=51){
            bool heavy=reading.Code is 55 or 57 or 65 or 67 or 82;
            for(int i=0;i<(heavy?5:4);i++){
                var offset=new TranslateTransform();
                var mist=new SolidColorBrush(i%2==0?Blue.Color:Color.FromRgb(170,220,255));
                var drop=new Path{Stroke=mist,StrokeThickness=heavy?2.55:2.3,StrokeStartLineCap=PenLineCap.Round,
                    StrokeEndLineCap=PenLineCap.Round,Data=WeatherGlyph(i%2==0?"M0,0 L-1.8,4.1":"M0,0 L-1.5,3.3"),
                    RenderTransform=offset,IsHitTestVisible=false};
                Canvas.SetLeft(drop,11+i*(heavy?5.65:7.4));
                canvas.Children.Add(drop);
                int ms=(heavy?674:830)+i*26;
                Loop(offset,TranslateTransform.XProperty,1.3,-3.2,ms,279*i,false);
                Loop(offset,TranslateTransform.YProperty,24,35,ms,279*i,false);
                Loop(mist,Brush.OpacityProperty,0,1,ms/2,279*i);
            }
        }
        canvas.Loaded+=(_,_)=>{
            var now=Now;
            foreach(var (obj,dp,clock,offset,period) in motions){
                clock.BeginTime=TimeSpan.FromMilliseconds(-((now+offset)%period));
                obj.BeginAnimation(dp,clock);
            }
        };
        canvas.Unloaded+=(_,_)=>{foreach(var item in motions)item.Target.BeginAnimation(item.Property,null);};
    }
}
