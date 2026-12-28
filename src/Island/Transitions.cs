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
        Timeline.SetDesiredFrameRate(pulse,60);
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
    View lastView;
    HoverView lastHover;
    int fadeId;
    readonly TranslateTransform pageOffset=new();
    readonly TranslateTransform exitOffset=new();
    void StopContentFade(){
        ++fadeId;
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
        bool swapping=previous==shape&&wasSummary&&willSummarize&&lastMode!=mode;
        bool resizing=previous!=shape&&willSummarize&&(wasSummary||previous==Shape.Bar);
        lastMode=mode;lastView=view;lastHover=hoverView;
        bool fade=(swapping||resizing)&&!logic.Alerts&&notices.Child==null&&
            motion&&Animate&&page.IsLoaded&&frame.Visibility==Visibility.Visible;
        var oldAlpha=page.Opacity;
        var origin=fade&&page.Child!=null?page.TranslatePoint(new Point(),shell):default;
        if(outgoing.Child!=null||page.HasAnimatedProperties)StopContentFade();
        if(!fade)return;
        int id=++fadeId;
        bool opening=shape==Shape.Panel||shape==Shape.Peek&&previous!=Shape.Panel;
        int duration=swapping?195:opening?183:155;
        if(wasSummary&&page.Child is {} child&&page.ActualWidth>0){
            outgoing.Margin=new Thickness(0,Math.Max(0,origin.Y),0,0);
            outgoing.Width=page.ActualWidth;outgoing.Height=page.ActualHeight;
            page.Child=null;
            outgoing.Child=child;outgoing.Visibility=Visibility.Visible;
            var fadeOut=new DoubleAnimation(oldAlpha,0,TimeSpan.FromMilliseconds(swapping?88:64)){
                EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}
            };
            outgoing.BeginAnimation(OpacityProperty,fadeOut);
            if(resizing)exitOffset.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(0,opening?3:-5,TimeSpan.FromMilliseconds(100)){
                    EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}});
        }
        // Let the silhouette lead. Keep text at its native DPI; only translate
        // it by a few DIPs and arrive at its exact layout position.
        var fadeIn=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        fadeIn.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,TimeSpan.Zero));
        if(resizing)fadeIn.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,TimeSpan.FromMilliseconds(39)));
        fadeIn.KeyFrames.Add(new LinearDoubleKeyFrame(swapping?.08:.045,TimeSpan.FromMilliseconds(swapping?64:56)));
        fadeIn.KeyFrames.Add(new SplineDoubleKeyFrame(1,TimeSpan.FromMilliseconds(duration),new KeySpline(.21,.15,.2,1)));
        fadeIn.Completed+=(_,_)=>{if(fadeId==id)StopContentFade();};
        page.BeginAnimation(OpacityProperty,fadeIn);
        if(resizing)pageOffset.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(opening?-6:4,0,TimeSpan.FromMilliseconds(duration)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }
}
