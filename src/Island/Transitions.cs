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
        var pulse=new DoubleAnimation(1,.68,TimeSpan.FromMilliseconds(1450)){
            EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},
            // Both displays and newly laid out logos share one breathing phase.
            BeginTime=TimeSpan.FromMilliseconds(-(Now%2900)),
            AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever
        };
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
        if(!fade)return;
        int id=++fadeId;
        bool opening=shape==Shape.Panel||shape==Shape.Peek&&previous!=Shape.Panel;
        int duration=swapping?178:opening?190:167;
        if(wasSummary&&page.Child is {} child&&page.ActualWidth>0){
            outgoing.Margin=new Thickness(0,Math.Max(0,origin.Y),0,0);
            outgoing.Width=page.ActualWidth;outgoing.Height=page.ActualHeight;
            page.Child=null;
            outgoing.Child=child;outgoing.Visibility=Visibility.Visible;
            var fadeOut=new DoubleAnimation(oldAlpha,0,TimeSpan.FromMilliseconds(swapping?115:105)){
                EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}
            };
            outgoing.BeginAnimation(OpacityProperty,fadeOut);
            if(resizing&&sources==null)exitOffset.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(0,opening?2.5:-4,TimeSpan.FromMilliseconds(110)){
                    EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}});
        }
        // The two curves overlap through their midpoint. Text stays at
        // its native DPI while the first few pixels follow the moving edge.
        var fadeIn=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        fadeIn.KeyFrames.Add(new DiscreteDoubleKeyFrame(returned,TimeSpan.Zero));
        fadeIn.KeyFrames.Add(new SplineDoubleKeyFrame(returned+(1-returned)*.46,
            TimeSpan.FromMilliseconds(swapping?57:52),new KeySpline(.36,0,.71,.59)));
        fadeIn.KeyFrames.Add(new SplineDoubleKeyFrame(1,TimeSpan.FromMilliseconds(duration),new KeySpline(.20,.64,.37,1)));
        fadeIn.Completed+=(_,_)=>{if(fadeId==id)StopContentFade();};
        page.BeginAnimation(OpacityProperty,fadeIn);
        if(sources!=null)LinkSong(sources,duration);
        else if(resizing)pageOffset.BeginAnimation(TranslateTransform.YProperty,SettleOffset(opening?-6:4,duration));
    }
    static DoubleAnimationUsingKeyFrames SettleOffset(double distance,int ms){
        var move=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        move.KeyFrames.Add(new DiscreteDoubleKeyFrame(distance,TimeSpan.Zero));
        move.KeyFrames.Add(new SplineDoubleKeyFrame(-distance*.07,TimeSpan.FromMilliseconds(ms*.68),new KeySpline(.28,.07,.30,1)));
        move.KeyFrames.Add(new SplineDoubleKeyFrame(0,TimeSpan.FromMilliseconds(ms),new KeySpline(.33,0,.32,1)));
        return move;
    }
}
