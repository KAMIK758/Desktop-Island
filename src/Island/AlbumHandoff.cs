using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;

internal partial class Notch
{
    // Between overview and player the song does not change. Match the cover,
    // caption and equalizer by their measured bounds. The other view may
    // already have a partially scaled cover when the user reverses.
    readonly record struct RecordPose(Rect Sleeve,Rect Caption,Rect Wave);
    EventHandler? recordArranged;
    FrameworkElement? AlbumInk=>songParts.TryGetValue(Part.Cover,out var box)?box.Parent as Grid:null;

    RecordPose? ReadRecord(){
        if(shape!=Shape.Peek||mode!=Mode.Music||previewCaption is not {} label||
           AlbumInk is not {ActualWidth:>0} sleeve||!page.IsAncestorOf(sleeve)||
           !songParts.TryGetValue(Part.Wave,out var wave)||!page.IsAncestorOf(label))return null;
        return new(RelativeBox(sleeve),RelativeBox(label),RelativeBox(wave));
    }
    void StopRecordLayout(){
        if(recordArranged==null)return;
        page.LayoutUpdated-=recordArranged;recordArranged=null;
    }
    void LinkRecord(Swipe turn,RecordPose pose){
        if(previewCaption is not {} label||AlbumInk is not {} sleeve||
           !songParts.TryGetValue(Part.Wave,out var wave))return;
        recordArranged=(_,_)=>
        {
            if(!page.IsAncestorOf(sleeve)||!page.IsAncestorOf(label)){
                StopRecordLayout();return;
            }
            if(!sleeve.IsArrangeValid||sleeve.ActualWidth<1||label.ActualHeight<1)return;
            StopRecordLayout();
            double elapsed=Stopwatch.GetElapsedTime(turn.Timestamp).TotalMilliseconds;
            const int span=224;
            if(elapsed>=span)return;
            void Glide(Animatable target,DependencyProperty key,double from,double to){
                if(Math.Abs(from-to)<.0001)return;
                target.SetValue(key,from);
                var path=Travel(from,to,span,Float,(to-from)*.028);
                path.BeginTime=TimeSpan.FromMilliseconds(-elapsed);
                path.FillBehavior=FillBehavior.HoldEnd;
                path.Completed+=(_,_)=>{
                    target.SetValue(key,to);
                    target.BeginAnimation(key,null);
                };
                target.BeginAnimation(key,path);
            }
            void Fit(FrameworkElement part,Rect source,Rect goal,double factor){
                var motion=new TransformGroup();
                var size=new ScaleTransform();var shift=new TranslateTransform();
                motion.Children.Add(size);motion.Children.Add(shift);
                part.RenderTransform=motion;
                Glide(size,ScaleTransform.ScaleXProperty,factor,1);
                Glide(size,ScaleTransform.ScaleYProperty,factor,1);
                Glide(shift,TranslateTransform.XProperty,source.X-goal.X,0);
                Glide(shift,TranslateTransform.YProperty,source.Y-goal.Y,0);
            }
            var target=RelativeBox(sleeve);
            var caption=RelativeBox(label);
            var equalizer=RelativeBox(wave);
            Fit(sleeve,pose.Sleeve,target,Math.Clamp(pose.Sleeve.Width/target.Width,.62,1.52));
            // Do not let a long name, scaled from the player font, reach the
            // wave on its way into the smaller overview.
            double space=Math.Max(1,equalizer.X-pose.Caption.X-8);
            double textScale=Math.Clamp(pose.Caption.Height/caption.Height,.79,1.17);
            textScale=Math.Min(textScale,space/Math.Max(1,caption.Width));
            Fit(label,pose.Caption,caption,textScale);
            Fit(wave,pose.Wave,equalizer,1);
        };
        page.LayoutUpdated+=recordArranged;
    }
}
