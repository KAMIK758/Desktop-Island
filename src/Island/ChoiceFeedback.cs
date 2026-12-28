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
            IsHitTestVisible=false,Focusable=false
        };
        // Share the island's clip and offset, outside the measured preview rows.
        shell.Children.Add(badge);
        return badge;
    }

    void ShowChoiceFeedback(bool slim){
        var badge=choiceFeedback??=CreateChoiceFeedback();
        int id=++choiceFeedbackId;
        bool animate=Animate,repeat=choiceFeedbackSlim.HasValue;
        choiceFeedbackSlim=slim;
        badge.Visibility=Visibility.Visible;

        // Reverse from the current rendered position on a rapid second click.
        double fromX=repeat?choiceScale.ScaleX:slim?1:.58;
        double fromY=repeat?choiceScale.ScaleY:slim?1:.24;
        double fromDetail=repeat?choiceDetail.Opacity:slim?1:0;
        choiceScale.ScaleX=slim?.58:1;
        choiceScale.ScaleY=slim?.24:1;
        choiceDetail.Opacity=slim?0:1;
        DoubleAnimation? Morph(double from,int ms)=>animate
            ?new DoubleAnimation{From=from,Duration=TimeSpan.FromMilliseconds(ms),
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop}
            :null;
        choiceScale.BeginAnimation(ScaleTransform.ScaleXProperty,Morph(fromX,220));
        choiceScale.BeginAnimation(ScaleTransform.ScaleYProperty,Morph(fromY,195));
        choiceDetail.BeginAnimation(OpacityProperty,Morph(fromDetail,slim?85:200));

        var cue=new DoubleAnimationUsingKeyFrames{Duration=TimeSpan.FromMilliseconds(620),FillBehavior=FillBehavior.Stop};
        cue.KeyFrames.Add(new DiscreteDoubleKeyFrame(animate?badge.Opacity:1,TimeSpan.Zero));
        if(animate){
            cue.KeyFrames.Add(new LinearDoubleKeyFrame(1,TimeSpan.FromMilliseconds(65)));
            cue.KeyFrames.Add(new LinearDoubleKeyFrame(1,TimeSpan.FromMilliseconds(455)));
            cue.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.FromMilliseconds(620)));
        }
        cue.Completed+=(_,_)=>{if(id==choiceFeedbackId)HideChoiceFeedback();};
        badge.BeginAnimation(OpacityProperty,cue);
    }

    void HideChoiceFeedback(){
        if(choiceFeedback==null||!choiceFeedbackSlim.HasValue)return;
        choiceFeedbackId++;
        choiceFeedbackSlim=null;
        choiceFeedback.Visibility=Visibility.Collapsed;
        choiceFeedback.BeginAnimation(OpacityProperty,null);
        choiceScale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        choiceScale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        choiceDetail.BeginAnimation(OpacityProperty,null);
    }
}
