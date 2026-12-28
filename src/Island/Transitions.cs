using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Media;

namespace Island;

internal partial class Notch
{
    Image? breathingLogo;
    void StopBreathing(){
        if(breathingLogo is not {} logo)return;
        breathingLogo=null;
        logo.BeginAnimation(OpacityProperty,null);
    }
    void BindBreathing(Image logo){
        StopBreathing();
        if(!Animate||!agent.Working||logic.Quiet||shape==Shape.Hidden)return;
        breathingLogo=logo;
        // A slightly longer exhalation, with a common phase across relayouts.
        var pulse=new DoubleAnimationUsingKeyFrames{
            BeginTime=TimeSpan.FromMilliseconds(-(Now%2900)),
            RepeatBehavior=RepeatBehavior.Forever
        };
        pulse.KeyFrames.Add(new DiscreteDoubleKeyFrame(1,TimeSpan.Zero));
        pulse.KeyFrames.Add(new SplineDoubleKeyFrame(.69,AtMs(1560),Curve(.39,0,.56,1)));
        pulse.KeyFrames.Add(new SplineDoubleKeyFrame(1,AtMs(2900),Curve(.4,0,.51,1)));
        logo.BeginAnimation(OpacityProperty,pulse);
        logo.Unloaded+=(_,_)=>{if(breathingLogo==logo)StopBreathing();};
    }

    // Only the previous overview may fade out. Never retain message cards,
    // clipboard entries or interactive tools, even during rapid switches.
    readonly Border outgoing=new(){
        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,
        IsHitTestVisible=false,Focusable=false,Visibility=Visibility.Collapsed
    };
    Mode lastMode;
    string? lastSong;
    View lastView;
    HoverView lastHover;
    int fadeId;
    readonly TranslateTransform pageOffset=new();
    readonly TranslateTransform exitOffset=new();
    void StopContentFade(){
        ++fadeId;
        ReleaseSongLinks();
        outgoing.BeginAnimation(OpacityProperty,null);
        page.BeginAnimation(OpacityProperty,null);
        pageOffset.BeginAnimation(TranslateTransform.YProperty,null);
        exitOffset.BeginAnimation(TranslateTransform.YProperty,null);
        outgoing.Child=null;
        outgoing.Visibility=Visibility.Collapsed;
    }
    void PrepareContentFade(Shape previous,bool motion){
        static bool Overview(Shape s,View v,HoverView hover)=>
            s==Shape.Compact||s==Shape.Peek&&hover==HoverView.Overview||s==Shape.Panel&&v==View.Home;
        bool wasSummary=Overview(previous,lastView,lastHover);
        bool willSummarize=Overview(shape,view,hoverView);
        bool continuing=lastMode==Mode.Music&&mode==Mode.Music&&lastSong==media?.Title;
        bool newSong=shape==Shape.Compact&&mode==Mode.Music&&lastSong!=media?.Title;
        lastSong=mode==Mode.Music?media?.Title:null;
        bool swapping=previous==shape&&wasSummary&&willSummarize&&(lastMode!=mode||newSong);
        bool resizing=previous!=shape&&willSummarize&&(wasSummary||previous==Shape.Bar);
        lastMode=mode;lastView=view;lastHover=hoverView;
        bool fade=(swapping||resizing)&&!logic.Alerts&&notices.Child==null&&
            motion&&Animate&&page.IsLoaded&&frame.Visibility==Visibility.Visible;
        // When the pointer reverses mid-fade, carry over the visible fraction
        // instead of starting another fade from an almost invisible page.
        var oldAlpha=page.Opacity;
        double returned=outgoing.Child==null?0:Math.Min(1-oldAlpha,outgoing.Opacity);
        var origin=fade&&page.Child!=null?page.TranslatePoint(new Point(),shell):default;
        var sources=fade&&resizing&&wasSummary&&continuing?CaptureSong():null;
        if(outgoing.Child!=null||page.HasAnimatedProperties)StopContentFade();
        if(!fade){
            if(!wasSummary&&willSummarize&&previous!=shape&&motion&&Animate&&page.IsLoaded){
                page.BeginAnimation(OpacityProperty,Travel(.46,1,149,Dissolve));
                pageOffset.BeginAnimation(TranslateTransform.YProperty,SettleOffset(shape==Shape.Compact?3:-4,173));
            }
            return;
        }
        int id=++fadeId;
        bool opening=shape==Shape.Panel||shape==Shape.Peek&&previous!=Shape.Panel;
        int duration=swapping?180:opening?190:167;
        int cross=swapping?124:114;
        // A compact line and the overview occupy different baselines. Wait
        // for the widening mask before revealing the new text, then cross
        // quickly. On return, release the wide text before its ends clip.
        bool exchange=sources==null&&((previous==Shape.Compact&&shape==Shape.Peek)||
            (previous==Shape.Peek&&shape==Shape.Compact));
        double center=opening?90:52;
        if(wasSummary&&page.Child is {} child&&page.ActualWidth>0){
            outgoing.Margin=new Thickness(0,Math.Max(0,origin.Y),0,0);
            outgoing.Width=page.ActualWidth;outgoing.Height=page.ActualHeight;
            page.Child=null;
            outgoing.Child=child;outgoing.Visibility=Visibility.Visible;
            var fadeOut=new DoubleAnimationUsingKeyFrames();
            fadeOut.KeyFrames.Add(new DiscreteDoubleKeyFrame(oldAlpha,TimeSpan.Zero));
            if(exchange){
                fadeOut.KeyFrames.Add(new SplineDoubleKeyFrame(.86*oldAlpha,AtMs(center-24),
                    Curve(.4,0,.77,opening?.38:.74)));
                fadeOut.KeyFrames.Add(new SplineDoubleKeyFrame(0,AtMs(center+26),Curve(.3,.10,.58,1)));
            }else{
                fadeOut.KeyFrames.Add(new SplineDoubleKeyFrame(.505*oldAlpha,AtMs(cross*.5),Curve(.38,0,.67,.51)));
                fadeOut.KeyFrames.Add(new SplineDoubleKeyFrame(0,AtMs(cross),Curve(.33,.49,.58,1)));
            }
            outgoing.BeginAnimation(OpacityProperty,fadeOut);
            if(resizing&&sources==null)exitOffset.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(0,opening?2.5:-4,TimeSpan.FromMilliseconds(110)){
                    EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}});
        }
        // The two curves overlap through their midpoint. Text stays at
        // its native DPI while the first few pixels follow the moving edge.
        var fadeIn=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        fadeIn.KeyFrames.Add(new DiscreteDoubleKeyFrame(returned,TimeSpan.Zero));
        double Blend(double part)=>returned+(1-returned)*part;
        if(exchange){
            fadeIn.KeyFrames.Add(new DiscreteDoubleKeyFrame(returned,AtMs(center-26)));
            fadeIn.KeyFrames.Add(new SplineDoubleKeyFrame(Blend(.86),AtMs(center+24),Curve(.42,0,.70,.90)));
            fadeIn.KeyFrames.Add(new SplineDoubleKeyFrame(1,AtMs(duration),Curve(.19,opening?.59:.71,.55,1)));
        }else{
            fadeIn.KeyFrames.Add(new SplineDoubleKeyFrame(Blend(.555),AtMs(cross*.5),Curve(.35,0,.67,.54)));
            fadeIn.KeyFrames.Add(new SplineDoubleKeyFrame(Blend(.985),AtMs(cross),Curve(.32,.58,.57,.96)));
            fadeIn.KeyFrames.Add(new SplineDoubleKeyFrame(1,AtMs(duration),Curve(.22,.74,.6,1)));
        }
        fadeIn.Completed+=(_,_)=>{if(fadeId==id)StopContentFade();};
        page.BeginAnimation(OpacityProperty,fadeIn);
        if(sources!=null)LinkSong(sources,duration);
        else if(resizing)pageOffset.BeginAnimation(TranslateTransform.YProperty,SettleOffset(opening?-6:4,duration));
    }
    static DoubleAnimationUsingKeyFrames SettleOffset(double distance,int ms)=>
        Travel(distance,0,ms,Float,-distance*.058);
}
