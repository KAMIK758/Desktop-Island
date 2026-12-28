using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;

internal partial class Notch
{
    Border? choiceFeedback;
    bool? choiceFeedbackSlim;
    int choiceFeedbackId;
    readonly ScaleTransform choiceScale=new();
    readonly Grid choiceDetail=new();

    Border CreateChoiceFeedback(){
        bool contrast=SystemParameters.HighContrast;
        Brush detail=contrast?SystemColors.WindowBrush:Ink;
        choiceDetail.Children.Add(Row(
            new Border{Width=8,Height=8,CornerRadius=new(4),Background=detail},
            Space(5),new Border{Width=18,Height=3,CornerRadius=new(2),Background=detail}));
        choiceDetail.HorizontalAlignment=HorizontalAlignment.Center;
        var glyph=new Border{
            Width=48,Height=18,CornerRadius=new(9),Child=choiceDetail,
            Background=contrast?SystemColors.WindowTextBrush:Mint,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
            RenderTransformOrigin=new(.5,.5),RenderTransform=choiceScale
        };
        var badge=new Border{
            Width=76,Height=40,CornerRadius=new(14),Child=glyph,Opacity=0,
            Background=contrast?SystemColors.WindowBrush:B("#F21B1D22"),
            BorderBrush=contrast?SystemColors.WindowTextBrush:B("#554D6662"),BorderThickness=new(1),
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
            RenderTransformOrigin=new(.5,.5),RenderTransform=choicePlate,
            IsHitTestVisible=false,Focusable=false
        };
        // Share the island's clip and offset, outside the measured preview rows.
        shell.Children.Add(badge);
        return badge;
    }

    // One short cue, clocked in milliseconds. The shell and its miniature
    // content are separate so a second click can turn the inner shape back
    // without bouncing the surrounding badge all over again.
    static readonly DependencyProperty ChoiceTime=DependencyProperty.Register("ChoiceTime",typeof(double),
        typeof(Notch),new PropertyMetadata(0d,(d,e)=>((Notch)d).SampleChoice((double)e.NewValue)));
    readonly ScaleTransform choicePlate=new();
    SpringAxis choiceWide,choiceTall,choiceDepth;
    double choiceTime,choiceAlpha;
    bool movingChoice;
    const int CueDuration=632;

    void ShowChoiceFeedback(bool slim){
        var badge=choiceFeedback??=CreateChoiceFeedback();
        int id=++choiceFeedbackId;
        bool repeat=choiceFeedbackSlim.HasValue;
        double wide=repeat?choiceScale.ScaleX:slim?1:.58;
        double tall=repeat?choiceScale.ScaleY:slim?1:.24;
        double vx=repeat?choiceWide.Speed(choiceTime/238):0;
        double vy=repeat?choiceTall.Speed(choiceTime/216):0;
        double zoom=repeat?choicePlate.ScaleX:.91;
        double speed=repeat?choiceDepth.Speed(choiceTime/229):0;
        if(repeat&&choiceTime>454){
            double t=(choiceTime-454)/(CueDuration-454);
            speed-=.048*76*30*t*t*(1-t)*(1-t)/(CueDuration-454);
        }
        choiceAlpha=repeat?badge.Opacity:0;
        choiceFeedbackSlim=slim;
        badge.Visibility=Visibility.Visible;
        movingChoice=Animate;
        choiceWide=new(wide*48,(slim?.58:1)*48,238,.64,.72,vx);
        choiceTall=new(tall*18,(slim?.24:1)*18,216,.625,.58,vy);
        choiceDepth=new(zoom*76,76,229,.62,repeat?.63:1.34,speed);
        var timing=new DoubleAnimation(0,CueDuration,TimeSpan.FromMilliseconds(CueDuration)){
            FillBehavior=FillBehavior.HoldEnd
        };
        timing.Completed+=(_,_)=>{if(id==choiceFeedbackId)HideChoiceFeedback();};
        BeginAnimation(ChoiceTime,timing,HandoffBehavior.SnapshotAndReplace);
        SampleChoice(0);
    }

    void SampleChoice(double ms){
        if(choiceFeedbackSlim==null||choiceFeedback==null)return;
        choiceTime=ms;
        double t=movingChoice?ms:320;
        double exit=Soften((t-454)/(CueDuration-454));
        double zoom=choiceDepth.At(t/229)/76-.048*exit;
        choicePlate.ScaleX=choicePlate.ScaleY=zoom;
        choiceScale.ScaleX=Math.Clamp(choiceWide.At(t/238)/48,.50,1.065);
        choiceScale.ScaleY=Math.Clamp(choiceTall.At(t/216)/18,.173,1.063);
        // The internal mark is visible only once it fits inside the shape.
        // Basing its alpha on height also makes a reversal symmetric.
        choiceDetail.Opacity=Ease((choiceScale.ScaleY-.38)/.55);
        choiceFeedback.Opacity=(choiceAlpha+(1-choiceAlpha)*Ease(t/89))*(1-exit);
    }

    void HideChoiceFeedback(){
        if(choiceFeedback==null||!choiceFeedbackSlim.HasValue)return;
        choiceFeedbackId++;
        choiceFeedbackSlim=null;
        choiceFeedback.Visibility=Visibility.Collapsed;
        BeginAnimation(ChoiceTime,null);
        choiceFeedback.Opacity=0;
        choicePlate.ScaleX=choicePlate.ScaleY=1;
        choiceTime=0;
    }
}
