using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
namespace Island;
internal partial class Notch
{
    TextBlock? shelfBadge;
    Canvas? dropFlight;
    int flightToken;
    FrameworkElement DropTarget(){
        var icon=Disc("\uE8B7",Mint,B("#1A453F"),34);
        string sub=shelf.Files.Count==0?"只暂存路径，原文件留在原处":$"已暂存 {shelf.Files.Count} 项，重复文件会跳过";
        var face=Center(Row(icon,Space(12),Stack(Text("松开放入暂存",14,Mint,true),Space(0,4),Text(sub,12,Grey))));
        var target=Box(face,B("#0D2522"),15,19);
        target.MinHeight=83;
        target.BorderBrush=B("#346D61");target.BorderThickness=new(1);
        if(Animate){
            Arrival(icon,-7,235,.54,15);
            BeginCue(target,OpacityProperty,Travel(.26,1,158,Float));
        }
        return target;
    }
    void ClearDropFlight(){
        flightToken++;
        if(dropFlight!=null){frame.Children.Remove(dropFlight);dropFlight=null;}
        if(shelfBadge!=null)shelfBadge.ClearValue(RenderTransformProperty);
    }
    void FlyToShelf(Point origin){
        if(!Animate)return;
        var token=flightToken;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{
            if(token!=flightToken||closing||!opened||view!=View.Shelf||shelfBadge is not {} badge||
                !badge.IsLoaded||!page.IsAncestorOf(badge))return;
            Point endPoint=badge.TranslatePoint(new Point(badge.ActualWidth*.5,badge.ActualHeight*.5),frame);
            // The badge sits on a rail still following the moving bottom.
            // Solve for its resting centre in the same local coordinates.
            // On a tall incoming list the rail can travel over 130 DIPs.
            if(footer!=null&&navigationRail?.RenderTransform==footer&&navigationRail.IsAncestorOf(badge))
                endPoint.Offset(0,-footer.Y);
            var mark=Disc("\uE8A5",Mint,Selection,31);
            var scale=new ScaleTransform();
            var offset=new TranslateTransform(endPoint.X-15.5,endPoint.Y-15.5);
            mark.RenderTransformOrigin=new(.5,.5);
            mark.RenderTransform=new TransformGroup{Children={scale,offset}};
            dropFlight=new Canvas{IsHitTestVisible=false,Children={mark}};
            frame.Children.Insert(frame.Children.IndexOf(glimmer),dropFlight);
            const double duration=277;
            double dx=endPoint.X-origin.X,dy=endPoint.Y-origin.Y;
            double arc=Math.Clamp(Math.Sqrt(dx*dx+dy*dy)*.24,5,41);
            // A single quadratic path gives X and Y the same arc length
            // parameter. Bend sideways on a vertical drop near the top edge.
            var a=new Point(origin.X-15.5,origin.Y-15.5);
            var b=new Point(offset.X,offset.Y);
            double turn=Math.Clamp(Math.Abs(dy)/(Math.Abs(dx)+Math.Abs(dy)+1),0,1);
            var handle=new Point((a.X+b.X)*.5+(b.X>frame.ActualWidth*.5?-1:1)*arc*turn,
                Math.Max(-5,(a.Y+b.Y)*.5-arc*(1-turn)));
            var run=new PathFigure{StartPoint=a,Segments={new QuadraticBezierSegment(handle,b,true)}};
            var line=new PathGeometry([run]);line.Freeze();
            void Flight(DependencyProperty dp,PathAnimationSource axis)=>
                BeginCue(offset,dp,new DoubleAnimationUsingPath{
                    PathGeometry=line,Source=axis,Duration=TimeSpan.FromMilliseconds(duration),
                    AccelerationRatio=.34,DecelerationRatio=.43,FillBehavior=FillBehavior.Stop});
            Flight(TranslateTransform.XProperty,PathAnimationSource.X);
            Flight(TranslateTransform.YProperty,PathAnimationSource.Y);
            scale.ScaleX=scale.ScaleY=.27;
            var tuck=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            tuck.KeyFrames.Add(new DiscreteDoubleKeyFrame(.87,TimeSpan.Zero));
            tuck.KeyFrames.Add(new SplineDoubleKeyFrame(1.035,AtMs(71),Float));
            tuck.KeyFrames.Add(new SplineDoubleKeyFrame(.27,AtMs(duration),Curve(.4,0,.42,1)));
            BeginCue(scale,ScaleTransform.ScaleXProperty,tuck);
            BeginCue(scale,ScaleTransform.ScaleYProperty,tuck);
            mark.Opacity=0;
            BeginCue(mark,OpacityProperty,Travel(1,0,91,Dissolve,0,duration-80));
            var bounce=new ScaleTransform();
            badge.RenderTransformOrigin=new(.5,.5);badge.RenderTransform=bounce;
            var lift=new DoubleAnimationUsingKeyFrames{BeginTime=TimeSpan.FromMilliseconds(duration-52),
                FillBehavior=FillBehavior.Stop};
            lift.KeyFrames.Add(new SplineDoubleKeyFrame(1.17,AtMs(72),Float));
            lift.KeyFrames.Add(new SplineDoubleKeyFrame(.986,AtMs(172),Dissolve));
            lift.KeyFrames.Add(new SplineDoubleKeyFrame(1,AtMs(233),Land));
            bounce.BeginAnimation(ScaleTransform.ScaleXProperty,lift);
            var finish=lift.Clone();
            finish.Completed+=(_,_)=>{if(token==flightToken)ClearDropFlight();};
            bounce.BeginAnimation(ScaleTransform.ScaleYProperty,finish);
        });
    }
}
