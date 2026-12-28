using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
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
        public EdgeDrawing(Brush? fill,Pen? pen){
            if(pen?.CanFreeze==true)pen.Freeze();
            drawing=new(fill,pen,Geometry.Empty);
            IsHitTestVisible=false;Visibility=Visibility.Collapsed;
        }
        public Geometry Data {set=>drawing.Geometry=value;}
        protected override void OnRender(DrawingContext context)=>context.DrawDrawing(drawing);
    }
    readonly EdgeDrawing Glass=new(Ink,null){
        Effect=new DropShadowEffect{Color=Colors.Black,BlurRadius=8,ShadowDepth=2,Direction=270,Opacity=.27,RenderingBias=RenderingBias.Performance}};
    readonly EdgeDrawing glimmer=new(null,new Pen(new LinearGradientBrush(new GradientStopCollection{
            new(Color.FromArgb(66,244,249,255),0),new(Color.FromArgb(24,213,230,255),.22),
            new(Color.FromArgb(10,194,202,221),.76),new(Color.FromArgb(27,237,244,255),1)},78),1.5));
    void StyleCapsule(Geometry outline,double amount,double alpha,double height){
        bool visible=amount>.01&&height>=11&&alpha>.01&&!SystemParameters.HighContrast;
        Glass.Visibility=glimmer.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
        if(!visible)return;
        Glass.Opacity=amount*alpha;
        glimmer.Opacity=amount;
        Glass.Data=glimmer.Data=outline;
    }
    static T React<T>(T target)where T:FrameworkElement{
        var scale=new ScaleTransform();
        target.RenderTransformOrigin=new Point(.5,.5);target.RenderTransform=scale;
        void To(double size,int ms){
            if(!Animate)return;
            var animation=new DoubleAnimation(size,TimeSpan.FromMilliseconds(ms)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,animation);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,animation);
        }
        target.MouseEnter+=(_,_)=>To(1.075,155);
        target.MouseLeave+=(_,_)=>To(1,160);
        target.PreviewMouseLeftButtonDown+=(_,_)=>To(.905,75);
        target.PreviewMouseLeftButtonUp+=(_,_)=>To(target.IsMouseOver?1.075:1,175);
        target.LostMouseCapture+=(_,_)=>To(target.IsMouseOver?1.075:1,120);
        target.Unloaded+=(_,_)=>{
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        };
        return target;
    }
    static void WeatherMotion(Canvas canvas,Reading reading,Path? cloud){
        canvas.Tag="WeatherMotion";
        if(!Animate)return;
        var motions=new List<(Animatable Target,DependencyProperty Property,DoubleAnimation Clock)>();
        void Loop(Animatable target,DependencyProperty property,double low,double high,int ms,int offset=0,bool reverse=true){
            var item=new DoubleAnimation(low,high,TimeSpan.FromMilliseconds(ms)){
                AutoReverse=reverse,RepeatBehavior=RepeatBehavior.Forever,BeginTime=TimeSpan.FromMilliseconds(-offset)};
            if(reverse)item.EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut};
            motions.Add((target,property,item));
        }
        if(reading.Code<=2){
            var brush=new RadialGradientBrush(reading.Day?Color.FromArgb(175,255,197,74):Color.FromArgb(96,180,205,254),Colors.Transparent);
            var halo=new Ellipse{Width=40,Height=40,Fill=brush,IsHitTestVisible=false};
            if(cloud!=null)halo.Margin=new Thickness(-6,-6,0,0);
            canvas.Children.Insert(0,halo);
            Loop(brush,Brush.OpacityProperty,.24,.92,2100);
        }
        if(cloud!=null){
            var drift=cloud.RenderTransform as TranslateTransform??new TranslateTransform();
            cloud.RenderTransform=drift;
            Loop(drift,TranslateTransform.XProperty,-1.7,1.7,2700);
        }
        if(reading.Code is 71 or 73 or 75 or 77 or 85 or 86){
            for(int i=0;i<6;i++){
                double size=i%2==0?2.65:1.8;
                var offset=new TranslateTransform();
                var snow=new SolidColorBrush(Color.FromRgb(222,239,255));
                var flake=new Ellipse{Fill=snow,Width=size,Height=size,RenderTransform=offset,IsHitTestVisible=false};
                Canvas.SetLeft(flake,6+i*4.9);
                canvas.Children.Add(flake);
                int ms=1400+70*i;
                Loop(offset,TranslateTransform.YProperty,23.5,37.2,ms,i*573,false);
                Loop(offset,TranslateTransform.XProperty,-1.3,1.3,1260,i*370);
                Loop(snow,Brush.OpacityProperty,.08,.97,ms/2,i*573);
            }
        }
        canvas.Loaded+=(_,_)=>{foreach(var (obj,dp,clock) in motions)obj.BeginAnimation(dp,clock);};
        canvas.Unloaded+=(_,_)=>{foreach(var (obj,dp,_) in motions)obj.BeginAnimation(dp,null);};
    }
}
