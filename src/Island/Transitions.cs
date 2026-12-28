using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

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
            AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever
        };
        Timeline.SetDesiredFrameRate(pulse,20);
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
    void StopContentFade(){
        ++fadeId;
        outgoing.BeginAnimation(OpacityProperty,null);
        page.BeginAnimation(OpacityProperty,null);
        outgoing.Child=null;
        outgoing.Visibility=Visibility.Collapsed;
    }
    void PrepareContentFade(Shape previous,bool motion){
        bool overview=shape==Shape.Compact||
            shape==Shape.Peek&&lastHover==HoverView.Overview&&hoverView==HoverView.Overview||
            shape==Shape.Panel&&lastView==View.Home&&view==View.Home;
        bool change=previous==shape&&overview&&lastMode!=mode&&!logic.Alerts;
        lastMode=mode;lastView=view;lastHover=hoverView;
        if(outgoing.Child!=null)StopContentFade();
        if(!change||!motion||!Animate||!page.IsLoaded||page.ActualWidth<=0||page.Child==null)return;
        int id=++fadeId;
        var child=page.Child;
        var origin=page.TranslatePoint(new Point(),shell);
        outgoing.Margin=new Thickness(0,Math.Max(0,origin.Y),0,0);
        outgoing.Width=page.ActualWidth;
        outgoing.Height=page.ActualHeight;
        page.Child=null;
        outgoing.Child=child;outgoing.Visibility=Visibility.Visible;
        var fadeOut=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(95));
        var fadeIn=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        fadeIn.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,TimeSpan.Zero));
        fadeIn.KeyFrames.Add(new LinearDoubleKeyFrame(.08,TimeSpan.FromMilliseconds(64)));
        fadeIn.KeyFrames.Add(new LinearDoubleKeyFrame(1,TimeSpan.FromMilliseconds(195)));
        fadeIn.Completed+=(_,_)=>{if(fadeId==id)StopContentFade();};
        outgoing.BeginAnimation(OpacityProperty,fadeOut);
        page.BeginAnimation(OpacityProperty,fadeIn);
    }
}
