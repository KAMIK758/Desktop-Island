using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;

internal partial class Notch
{
    void QueueMotionPrimer(object sender,RoutedEventArgs e){
        Loaded-=QueueMotionPrimer;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,()=>{
            if(closing||opened||peek||!Animate||TryFindResource(typeof(System.Windows.Controls.Button)) is not Style style)return;
            // Resolve the shared template and common text/glyph metrics once,
            // before first interaction. No live commands or secondary windows.
            var key=new System.Windows.Controls.Button{Style=style,Content=Icon("\uE713",15),Width=28,Height=28};
            var row=Row(key,Space(4),Text("设置",14,White,true),Space(4),Icon("\uEA8F",15));
            System.Windows.Documents.TextElement.SetFontFamily(row,uiFamily);
            row.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            row.Arrange(new Rect(row.DesiredSize));
        });
    }
    // The same take-off and soft landing for small, secondary motions.
    // Transform the ink, never the control's layout, margins or hit target.
    static KeySpline Curve(double x1,double y1,double x2,double y2){
        var curve=new KeySpline(x1,y1,x2,y2);curve.Freeze();return curve;
    }
    static readonly KeySpline Catch=Curve(.21,.52,.24,1),
        Float=Curve(.25,.05,.26,1),Land=Curve(.3,0,.27,1),
        Dissolve=Curve(.31,0,.33,1),ExitCurve=Curve(.36,0,.79,.57);
    static KeyTime AtMs(double ms)=>KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms));
    static DoubleAnimationUsingKeyFrames Travel(double from,double to,double ms,KeySpline curve,
                                                double rebound=0,double delay=0){
        var frames=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,TimeSpan.Zero));
        if(delay>0)frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,AtMs(delay)));
        if(Math.Abs(rebound)>.00001){
            frames.KeyFrames.Add(new SplineDoubleKeyFrame(to+rebound,AtMs(delay+ms*.69),curve));
            frames.KeyFrames.Add(new SplineDoubleKeyFrame(to,AtMs(delay+ms),Land));
        }else frames.KeyFrames.Add(new SplineDoubleKeyFrame(to,AtMs(delay+ms),curve));
        return frames;
    }
    // A new animation normally has no value until the next tick. Prime
    // t=0 synchronously so the final brush or scale never appears before
    // the first sample, even on a freshly measured visual.
    internal static void BeginCue(IAnimatable target,DependencyProperty key,AnimationTimeline path,double elapsed=0){
        var clock=path.CreateClock();
        target.ApplyAnimationClock(key,clock,HandoffBehavior.SnapshotAndReplace);
        StartCue(clock,TimeSpan.FromMilliseconds(elapsed));
    }
    static void StartCue(AnimationClock clock,TimeSpan offset){
        // Prime the first pixel immediately. The last render tick may predate
        // this event by an entire layout pass (or a long idle interval). Anchor
        // the same offset at the next tick so none of that delay ages this cue.
        var control=clock.Controller!;
        control.SeekAlignedToLastTick(offset,TimeSeekOrigin.BeginTime);
        control.Seek(offset,TimeSeekOrigin.BeginTime);
    }
    static void ScaleCue(ScaleTransform transform,double from,double to,double rebound,int ms,double delay=0){
        transform.ScaleX=transform.ScaleY=to;
        var arc=Travel(from,to,ms,Float,rebound,delay).CreateClock();
        transform.ApplyAnimationClock(ScaleTransform.ScaleXProperty,arc);
        transform.ApplyAnimationClock(ScaleTransform.ScaleYProperty,arc);
        StartCue(arc,TimeSpan.Zero);
    }
    static void Arrival(FrameworkElement ink,double y,int duration,double alpha=.35,double delay=0,double x=0){
        if(!Animate)return;
        var offset=new TranslateTransform();
        ink.RenderTransform=offset;
        if(y!=0)BeginCue(offset,TranslateTransform.YProperty,Travel(y,0,duration,Float,-.05*y,delay));
        if(x!=0)BeginCue(offset,TranslateTransform.XProperty,Travel(x,0,duration,Float,-.042*x,delay));
        BeginCue(ink,OpacityProperty,Travel(alpha,1,duration*.78,Dissolve,0,delay));
    }
}
