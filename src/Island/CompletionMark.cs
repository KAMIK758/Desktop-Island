using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Island;
internal partial class Notch
{
    const int TraceMs=248;
    static readonly DrawingImage DoneMark=MakeCheck();
    static DrawingImage MakeCheck(double elapsed=-1){
        var drawing=new DrawingGroup();
        var ink=new Pen(B("#79D6FF"),1.9){
            StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round
        };
        if(elapsed>=0){
            // The path is about 6.4 pen widths long. The empty interval
            // covers the whole path at t=0 and cannot repeat at the tip.
            var dash=new DashStyle(new double[]{8.3,8.3},0);
            ink.DashCap=PenLineCap.Round;
            ink.DashStyle=dash;
            BeginCue(dash,DashStyle.OffsetProperty,Travel(8.3,0,TraceMs,Curve(.33,.04,.56,1)),elapsed);
        }
        using(var dc=drawing.Open()){
            dc.DrawEllipse(B("#19394B"),null,new(8,8),8,8);
            dc.DrawGeometry(null,ink,Geometry.Parse("M3.9,8 L6.9,11 12.3,5.3"));
        }
        var img=new DrawingImage(drawing);
        if(elapsed<0)img.Freeze();
        return img;
    }
    DrawingImage FinishBadge(){
        // Redrawing a card on another display or at another DPI must
        // resume the same confirmation, never start a third pulse.
        long elapsed=Now-checkAt;
        return Animate&&checkAt>0&&elapsed>=0&&elapsed<TraceMs&&logic.TaskDone?.Order==checkOrder?
            MakeCheck(elapsed):DoneMark;
    }
    Image? taskMark;
    long checkAt,checkOrder;
    DispatcherTimer? checkmarkClock;
    const int CheckmarkMs=1260;

    // The card covers the summary for 4 s. Begin on the card after pulse 2
    // and carry just the remaining confirmation into a visible summary.
    Image CompletionBadge()=>new(){Width=16,Height=16,IsHitTestVisible=false,
        Source=logic.CompletionUntil<=Now?FinishBadge():ChatGptMark};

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
        ScaleCue(scale,done?.67:.82,1,done?.078:.033,done?266:208);
    }
}
