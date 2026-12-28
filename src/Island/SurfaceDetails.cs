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
        internal readonly TranslateTransform Depth=new();
        static GeometryDrawing Band(string hex,double width){
            var pen=new Pen(B(hex),width){LineJoin=PenLineJoin.Round};
            pen.Freeze();
            return new GeometryDrawing(null,pen,Geometry.Empty);
        }
        public EdgeShadow(){
            bands=[Band("#06000000",14),Band("#0B000000",9),Band("#10000000",5),Band("#18000000",2)];
            IsHitTestVisible=false;
            Visibility=Visibility.Collapsed;
            RenderTransform=Depth;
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
            RadiusX=.32,RadiusY=.54,Center=new(.5,.81),GradientOrigin=new(.5,.81),
            RelativeTransform=highlightOffset
        };
        highlight=new EdgeDrawing(null,new Pen(silver,1.85){LineJoin=PenLineJoin.Round},true);
        frame.Children.Add(highlight);
    }
    double lightOrigin,lightAim,lightSource,lightSpeed,lightStartSpeed;
    void CarryHighlight(){
        bool lit=highlight.Visibility==Visibility.Visible&&highlight.Opacity>.001;
        bool towardRight=end.Height==start.Height?end.Width>=start.Width:end.Height>start.Height;
        lightAim=towardRight?.49:-.49;
        lightOrigin=lit?highlightOffset.X:-lightAim;
        lightSource=lit?highlight.Opacity:0;
        lightStartSpeed=lit?Math.Clamp(lightSpeed,-.011,.011):0;
    }
    void StyleCapsule(Geometry outline,double amount,double alpha,double height){
        bool visible=height>8&&alpha>.001&&!SystemParameters.HighContrast;
        bool round=visible&&amount>.001;
        var state=round?Visibility.Visible:Visibility.Collapsed;
        if(Glass.Visibility!=state)Glass.Visibility=glimmer.Visibility=state;
        if(round){
            double liftAmount=Contour.Lift(amount);
            double depth=(.27*amount+.73*liftAmount)*Ease((height-8)/15);
            double offset=liftAmount*(1.23+1.34*Ease((height-38)/256));
            if(Glass.Depth.Y!=offset)Glass.Depth.Y=offset;
            if(Glass.Opacity!=depth*alpha)Glass.Opacity=depth*alpha;
            if(glimmer.Opacity!=depth)glimmer.Opacity=depth;
            Glass.Data=glimmer.Data=outline;
        }
        double time=sampledPhase;
        const double portion=.86;
        bool active=visible&&(time>0||lightSource>0)&&time<portion&&Animate&&motionMs>0;
        if(!active){
            lightSpeed=0;
            if(highlight.Visibility!=Visibility.Collapsed)highlight.Visibility=Visibility.Collapsed;
            return;
        }
        // Continue from the current highlight on interruption. Its old
        // velocity is handed over for just the first part of the next arc.
        double u=time/portion,p=Ease(u);
        double ms=time*motionMs;
        double trail=1-Math.Min(1,ms/61);
        highlightOffset.X=lightOrigin+(lightAim-lightOrigin)*p+lightStartSpeed*ms*trail*trail*trail;
        lightSpeed=(lightAim-lightOrigin)*(6*u*(1-u))/(motionMs*portion)+
            lightStartSpeed*trail*trail*(4*trail-3);
        double power=Math.Min(1,(Math.Abs(end.Height-start.Height)+.45*Math.Abs(end.Width-start.Width))/95);
        double peak=power*(glint.Kind==LightKind.Off?.72:.32);
        const double crest=.448;
        highlight.Opacity=u<crest?lightSource+(peak-lightSource)*Ease(u/crest):
            peak*(1-Soften((u-crest)/(1-crest)));
        highlight.Data=outline;
        if(highlight.Visibility!=Visibility.Visible)highlight.Visibility=Visibility.Visible;
    }
    // Only the paint depresses. Scaling a Button also scales its hit path,
    // making a press near an edge cancel itself as the pointer stays still.
    static T React<T>(T target,FrameworkElement? artwork=null)where T:FrameworkElement{
        if(!Animate)return target;
        var scale=new ScaleTransform();
        var drop=new TranslateTransform();
        var group=new TransformGroup{Children={scale,drop}};
        void Bind(FrameworkElement ink){
            ink.RenderTransformOrigin=new Point(.5,.5);
            ink.RenderTransform=group;
            if(target is Button&&target!=ink)ink.IsHitTestVisible=false;
        }
        if(target is Button key&&artwork==null){
            // Keep the template's hit background and focus outline in place.
            // The icon itself may already be animated by the playback or
            // notification system, so use its template presenter as a carrier.
            key.Loaded+=(_,_)=>{
                if(key.Template?.FindName("glyphs",key) is ContentPresenter glyphs)Bind(glyphs);
            };
        }else Bind(artwork??target);

        bool down=false;
        long pressedAt=0;
        void To(double amount,int ms,bool spring=false,bool tap=false){
            if(!Animate)return;
            double weight=Math.Clamp(37/Math.Max(1,Math.Max(target.ActualWidth,target.ActualHeight)),.51,1);
            void Glide(Animatable transform,DependencyProperty key,double rest,double hover,double contact){
                double start=(double)transform.GetValue(key);
                double final=rest+weight*(amount>0?hover:amount<0?contact:0);
                transform.SetValue(key,final);
                DoubleAnimationUsingKeyFrames? shift=null;
                if(tap){
                    // Even a click released before the next composition pass
                    // gets one restrained touch, never a full second press.
                    double dip=rest+weight*contact*.66;
                    if((dip-start)*contact<0)dip=start;
                    double settle=final+(final-dip)*.102;
                    shift=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
                    shift.KeyFrames.Add(new DiscreteDoubleKeyFrame(start,TimeSpan.Zero));
                    shift.KeyFrames.Add(new SplineDoubleKeyFrame(dip,AtMs(39),Float));
                    shift.KeyFrames.Add(new SplineDoubleKeyFrame(settle,AtMs(157),Float));
                    shift.KeyFrames.Add(new SplineDoubleKeyFrame(final,AtMs(232),Land));
                }else if(Math.Abs(final-start)>.00001)
                    shift=Travel(start,final,ms,spring?Float:Catch,spring?(final-start)*.112:0);
                if(shift==null)transform.BeginAnimation(key,null);
                else BeginCue(transform,key,shift);
            }
            Glide(scale,ScaleTransform.ScaleXProperty,1,.064,-.071);
            Glide(scale,ScaleTransform.ScaleYProperty,1,.064,-.094);
            Glide(drop,TranslateTransform.YProperty,0,-.33,1.08);
        }
        void Press(){
            if(down||!target.IsEnabled)return;
            down=true;pressedAt=Environment.TickCount64;To(-1,78);
        }
        void Release(bool tap){
            if(!down)return;
            down=false;
            To(target.IsMouseOver?1:0,207,true,tap&&Environment.TickCount64-pressedAt<46);
        }
        void Clear(){
            down=false;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
            drop.BeginAnimation(TranslateTransform.YProperty,null);
            scale.ScaleX=scale.ScaleY=1;drop.Y=0;
        }
        target.MouseEnter+=(_,_)=>{if(!down&&target.IsEnabled)To(1,147);};
        target.MouseLeave+=(_,_)=>{bool pressed=down;down=false;To(0,pressed?196:157,pressed);};
        target.PreviewMouseLeftButtonDown+=(_,_)=>Press();
        target.PreviewMouseLeftButtonUp+=(_,_)=>Release(true);
        target.LostMouseCapture+=(_,_)=>Release(false);
        if(target is Button){
            target.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Space&&!e.IsRepeat)Press();};
            target.PreviewKeyUp+=(_,e)=>{if(e.Key==Key.Space)Release(true);};
            target.LostKeyboardFocus+=(_,_)=>Release(false);
            target.IsEnabledChanged+=(_,e)=>{if(e.NewValue is false)Clear();};
        }
        target.Unloaded+=(_,_)=>Clear();
        return target;
    }
}
