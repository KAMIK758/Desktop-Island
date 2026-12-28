using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path=System.Windows.Shapes.Path;

namespace Island;

internal partial class Notch
{
    static double VisualTime=>Stopwatch.GetTimestamp()*(1000d/Stopwatch.Frequency);
    static double BreathingAt(double time){
        double phase=time%2940;
        return phase<1580?1-Soften(phase/1580):Soften((phase-1580)/1360);
    }

    sealed class Inhale(double stamp,double low,double high):DoubleAnimationBase
    {
        protected override Freezable CreateInstanceCore()=>new Inhale(stamp,low,high);
        protected override double GetCurrentValueCore(double origin,double destination,AnimationClock clock)=>
            low+(high-low)*BreathingAt(stamp+(clock.CurrentTime?.TotalMilliseconds??0));
    }

    // Opacity remains local to each icon. All the visible logos on this
    // dispatcher animate one scale, with no references back to a window.
    sealed class PulseScale
    {
        public readonly ScaleTransform Scale;
        public int Users;
        public PulseScale(double epoch,double initial){
            Scale=new(initial,initial);
            var growth=new Inhale(epoch,.988,1.029){Duration=Duration.Forever}.CreateClock();
            Scale.ApplyAnimationClock(ScaleTransform.ScaleXProperty,growth);
            Scale.ApplyAnimationClock(ScaleTransform.ScaleYProperty,growth);
        }
    }
    PulseScale? sharedPulse;
    Image? breathingLogo;
    void EndBreathing(object sender,RoutedEventArgs e){if(sender==breathingLogo)StopBreathing();}
    void StopBreathing(){
        if(breathingLogo is not {} logo)return;
        breathingLogo=null;
        logo.Unloaded-=EndBreathing;
        double opacity=logo.Opacity;
        bool retained=!page.IsAncestorOf(logo)&&logo.IsLoaded;
        bool settle=!retained&&Animate&&logo.IsLoaded&&!agent.Working&&shape!=Shape.Hidden;
        logo.BeginAnimation(OpacityProperty,null);
        logo.Opacity=retained?opacity:1;
        if(settle)BeginCue(logo,OpacityProperty,Travel(opacity,1,151,Dissolve));
        if(logo.RenderTransform is ScaleTransform scale){
            double size=scale.ScaleX;
            if(leader.sharedPulse is {} group&&ReferenceEquals(scale,group.Scale)&&--group.Users==0){
                leader.sharedPulse=null;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
            }
            if(settle||retained){
                var finish=new ScaleTransform(retained?size:1,retained?size:1);
                logo.RenderTransform=finish;
                if(settle)ScaleCue(finish,size,1,0,158);
            }else logo.RenderTransform=Transform.Identity;
        }
    }
    void BindBreathing(Image logo){
        StopBreathing();
        if(!Animate||!agent.Working||logic.Quiet||shape==Shape.Hidden)return;
        if(logo.Source==DoneMark)logo.Source=ChatGptMark;
        breathingLogo=logo;
        // Set the initial pose before attaching WPF clocks. A quota refresh
        // during the quiet part of the cycle must not flash fully white.
        double epoch=VisualTime,phase=BreathingAt(epoch);
        double size=.988+.041*phase;
        var group=leader.sharedPulse??=new PulseScale(epoch,size);
        group.Users++;
        logo.RenderTransformOrigin=new(.5,.5);
        logo.RenderTransform=group.Scale;
        logo.Opacity=.714+.286*phase;
        logo.BeginAnimation(OpacityProperty,new Inhale(epoch,.714,1){Duration=Duration.Forever});
        logo.Unloaded+=EndBreathing;
    }

    void RefreshWaitingMarker(){
        var dot=WaitingMarker;
        bool slim=shape==Shape.Bar;
        dot.Width=dot.Height=slim?4:8;
        dot.Margin=new Thickness(0,slim?1:6,slim?25:30,0);
        bool visible=agent.NeedsInput&&!logic.Quiet&&shape!=Shape.Hidden;
        if(visible==(dot.Visibility==Visibility.Visible))return;
        dot.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
        dot.BeginAnimation(OpacityProperty,null);
        dot.Opacity=1;
        dot.RenderTransform=Transform.Identity;
        if(!visible||!Animate)return;
        double start=slim?.78:.52;
        var lift=new ScaleTransform(start,start);
        dot.RenderTransformOrigin=new(.5,.5);dot.RenderTransform=lift;
        var show=Travel(start,1,267,Land,slim?.038:.092);
        show.FillBehavior=FillBehavior.HoldEnd;
        lift.BeginAnimation(ScaleTransform.ScaleXProperty,show);
        show.Completed+=(_,_)=>{
            if(dot.RenderTransform==lift)dot.RenderTransform=Transform.Identity;
        };
        lift.BeginAnimation(ScaleTransform.ScaleYProperty,show);
        BeginCue(dot,OpacityProperty,Travel(.52,1,136,Dissolve));
    }

    static readonly DoubleCollection ArcPattern=ProgressPattern();
    static DoubleCollection ProgressPattern(){
        var pattern=new DoubleCollection{12,36};pattern.Freeze();return pattern;
    }
    static FrameworkElement TaskProgress(){
        var grid=new Grid{Width=16,Height=16,VerticalAlignment=VerticalAlignment.Center};
        grid.Children.Add(new Ellipse{Stroke=B("#31544E"),StrokeThickness=2});
        // Fixed geometry. Only move the dash and angle, so the text layout
        // does not depend on the length of the moving arc.
        const double period=1410;
        double phase=VisualTime%period;
        var rot=new RotateTransform(Animate?phase*360/period:0);
        var arc=new Path{Data=WeatherGlyph("M8,1 A7,7 0 1 1 7.999,1"),Stroke=Mint,StrokeThickness=2,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeDashCap=PenLineCap.Round,
            StrokeDashArray=ArcPattern,StrokeDashOffset=6.5,Width=16,Height=16,
            RenderTransformOrigin=new(.5,.5),RenderTransform=rot};
        grid.Children.Add(arc);
        if(Animate){
            grid.Loaded+=(_,_)=>{
                var delay=TimeSpan.FromMilliseconds(-(VisualTime%period));
                var spin=new DoubleAnimation(0,360,TimeSpan.FromMilliseconds(period)){
                    RepeatBehavior=RepeatBehavior.Forever,BeginTime=delay};
                var length=new DoubleAnimationUsingKeyFrames{RepeatBehavior=RepeatBehavior.Forever,BeginTime=delay};
                length.KeyFrames.Add(new DiscreteDoubleKeyFrame(8.45,TimeSpan.Zero));
                length.KeyFrames.Add(new SplineDoubleKeyFrame(4.4,AtMs(586),Curve(.39,0,.39,1)));
                length.KeyFrames.Add(new SplineDoubleKeyFrame(8.45,AtMs(period),Curve(.42,0,.52,1)));
                rot.BeginAnimation(RotateTransform.AngleProperty,spin);
                arc.BeginAnimation(Path.StrokeDashOffsetProperty,length);
            };
            grid.Unloaded+=(_,_)=>{
                rot.BeginAnimation(RotateTransform.AngleProperty,null);
                arc.BeginAnimation(Path.StrokeDashOffsetProperty,null);
            };
        }
        return grid;
    }
}
