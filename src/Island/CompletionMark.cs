using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Island;
internal partial class Notch
{
    static readonly DrawingImage DoneMark=MakeCheck();
    static DrawingImage MakeCheck(){
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open()){
            dc.DrawEllipse(B("#19394B"),null,new(8,8),8,8);
            dc.DrawGeometry(null,new Pen(B("#79D6FF"),1.9){
                StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round},
                Geometry.Parse("M3.9,8 L6.9,11 12.3,5.3"));
        }
        var img=new DrawingImage(drawing);img.Freeze();return img;
    }
    Image? taskMark;
    long checkAt,checkOrder;
    DispatcherTimer? checkmarkClock;
    const int CheckmarkMs=1260;

    // The card covers the summary for 4 s. Begin on the card after pulse 2
    // and carry just the remaining confirmation into a visible summary.
    Image CompletionBadge()=>new(){Width=16,Height=16,IsHitTestVisible=false,
        Source=logic.CompletionUntil<=Now?DoneMark:ChatGptMark};

    void SyncCheckmark(LightKind light){
        long now=Now;
        if(light==LightKind.Completed&&logic.TaskDone is {} active){
            checkAt=logic.CompletionUntil;
            checkOrder=active.Order;
        }else if(logic.Quiet||shape==Shape.Hidden||logic.Alerts&&logic.CurrentCard.Order!=checkOrder||
            light is LightKind.Waiting or LightKind.Codex||checkAt>now||now-checkAt>=CheckmarkMs){
            checkAt=0;
        }
        checkmarkClock?.Stop();
        bool show=checkAt!=0&&checkAt<=now;
        if(show){
            if(checkmarkClock==null){
                checkmarkClock=new DispatcherTimer(DispatcherPriority.Normal);
                checkmarkClock.Tick+=(_,_)=>{
                    checkmarkClock.Stop();
                    if(!closing)SyncCheckmark(CurrentLight());
                };
            }
            checkmarkClock.Interval=TimeSpan.FromMilliseconds(Math.Max(1,checkAt+CheckmarkMs-now));
            checkmarkClock.Start();
        }
        SwapMark(show);
    }
    void SwapMark(bool done){
        if(taskMark is not {} logo)return;
        ImageSource target=done?DoneMark:ChatGptMark;
        if(logo.Source==target)return;
        logo.Source=target;
        if(!Animate)return;
        var scale=new ScaleTransform();
        logo.RenderTransformOrigin=new(.5,.5);logo.RenderTransform=scale;
        var pulse=new DoubleAnimation(.72,1,TimeSpan.FromMilliseconds(228)){
            EasingFunction=new BackEase{Amplitude=.9,EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,pulse);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,pulse);
    }
}
