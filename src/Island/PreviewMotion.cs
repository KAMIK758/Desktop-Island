using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;
internal partial class Notch
{
    // The wheel commits immediately. Never put the pause button, progress
    // bar, or an app launcher on a sliding parent, even for a single frame.
    readonly record struct Swipe(int Direction,bool Horizontal,double Weight,long Timestamp,RecordPose? Previous);
    Swipe? swipe;
    FrameworkElement? previewLead,previewCaption,previewKeys;
    T PreviewCaption<T>(T part) where T:FrameworkElement{
        if(shape==Shape.Peek)previewCaption=part;
        return part;
    }

    T PreviewHeading<T>(T part) where T:FrameworkElement{
        if(shape==Shape.Peek)previewLead=part;
        return part;
    }
    void StartSwipe(int direction,bool horizontal=false,bool record=false){
        if(!Animate){swipe=null;return;}
        long now=Stopwatch.GetTimestamp();
        double weight=1;
        if(swipe is {} previous){
            double elapsed=Stopwatch.GetElapsedTime(previous.Timestamp,now).TotalMilliseconds;
            // Avoid repeated dark flashes while moving through multiple pages.
            weight=.55+.45*Ease((elapsed-27)/159);
        }
        swipe=new Swipe(direction,horizontal,weight,now,record?ReadRecord():null);
    }
    void TurnFavoritePage(int step){
        favoritePage+=step;
        StartSwipe(step,true);
        Draw();
    }
    void PresentSwipe(){
        if(swipe is not {} turn||previewBody==null||!Animate)return;
        var elapsed=Stopwatch.GetElapsedTime(turn.Timestamp).TotalMilliseconds;
        if(elapsed>=258){swipe=null;return;}
        var body=previewBody;
        int direction=turn.Direction;
        bool pageTurn=turn.Horizontal;
        double force=turn.Weight;
        // A redraw during the transition follows the remaining curve only.
        DoubleAnimationUsingKeyFrames Warp(double from,double to,double length,double bounce=0,double delay=0){
            var route=Travel(from,to,length,Float,bounce,delay);
            route.BeginTime=TimeSpan.FromMilliseconds(-elapsed);
            return route;
        }
        void Move(FrameworkElement ink,double span,int length,int delay=0){
            if(elapsed>=length+delay||!ink.RenderTransform.Value.IsIdentity)return;
            var offset=new TranslateTransform();
            ink.RenderTransform=offset;
            span*=force;
            offset.BeginAnimation(pageTurn?TranslateTransform.XProperty:TranslateTransform.YProperty,
                Warp(span,0,length,-span*.039,delay));
        }
        if(!pageTurn){
            // A soft band reveals the new page in wheel direction. Only a
            // non-interactive heading has physical travel. No outgoing panel
            // or bitmap is held, and a short reverse gesture stays legible.
            if(previewLead!=null)Move(previewLead,-direction*15.5,215);
            if(turn.Previous is {} pose&&previewCaption!=null){
                // Let the song itself stay continuous. The new time readout
                // carries the vertical cue; the seek lane never leaves its slot.
                LinkRecord(turn,pose);
                if(seekMount!=null&&elapsed<144)seekMount.BeginAnimation(OpacityProperty,Warp(.28,1,144));
                force*=.49;
            }else if(previewCaption!=null)Move(previewCaption,-direction*9.5,207);
            if(previewKeys!=null&&elapsed<174)previewKeys.BeginAnimation(OpacityProperty,Warp(.59,1,166,0,8));
            const int duration=178;
            if(elapsed<duration){
                Color Light(double a)=>Color.FromArgb((byte)Math.Round(255*(1-a*force)),255,255,255);
                var offset=new TranslateTransform(0,direction*1.02);
                var mask=new LinearGradientBrush(new GradientStopCollection{
                    new(Colors.White,0),new(Light(.17),.29),new(Light(.38),.68),new(Light(.493),1)
                },new Point(0,direction>0?0:1),new Point(0,direction>0?1:0)){RelativeTransform=offset};
                var sweep=Warp(-direction*.344,direction*1.02,duration);
                sweep.Completed+=(_,_)=>{if(body.OpacityMask==mask)body.ClearValue(OpacityMaskProperty);};
                body.OpacityMask=mask;
                offset.BeginAnimation(TranslateTransform.YProperty,sweep);
            }
        }
        if(!previewApps||favoriteCells==null)return;
        int j=0;
        foreach(var button in favoriteCells.Children.OfType<Button>()){
            if(button.Content is not FrameworkElement tile)continue;
            int col=j%4,row=j/4;
            int delay=pageTurn?(direction>0?col:3-col)*8+row*7:6*col+row*14;
            Move(tile,direction*(pageTurn?10.5:-7.2),203,delay);
            if(elapsed<delay+143)tile.BeginAnimation(OpacityProperty,Warp(1-.43*force,1,143,0,delay));
            j++;
        }
    }
}
