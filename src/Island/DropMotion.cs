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
            var shift=new TranslateTransform();
            icon.RenderTransform=shift;
            shift.BeginAnimation(TranslateTransform.YProperty,SettleOffset(-8,235));
            target.BeginAnimation(OpacityProperty,new DoubleAnimation(.22,1,TimeSpan.FromMilliseconds(160)){
                EasingFunction=new SineEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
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
            var mark=Disc("\uE8A5",Mint,Selection,31);
            var scale=new ScaleTransform();
            var offset=new TranslateTransform(endPoint.X-15.5,endPoint.Y-15.5);
            mark.RenderTransformOrigin=new(.5,.5);
            mark.RenderTransform=new TransformGroup{Children={scale,offset}};
            dropFlight=new Canvas{IsHitTestVisible=false,Children={mark}};
            frame.Children.Insert(frame.Children.IndexOf(glimmer),dropFlight);
            double duration=277;
            DoubleAnimation Path(double from,double to)=>new(from,to,TimeSpan.FromMilliseconds(duration)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseInOut}};
            offset.BeginAnimation(TranslateTransform.XProperty,Path(origin.X-15.5,endPoint.X-15.5));
            offset.BeginAnimation(TranslateTransform.YProperty,Path(origin.Y-15.5,endPoint.Y-15.5));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,Path(1,.3));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,Path(1,.3));
            mark.BeginAnimation(OpacityProperty,new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(95)){
                BeginTime=TimeSpan.FromMilliseconds(duration-90)});
            var bounce=new ScaleTransform();
            badge.RenderTransformOrigin=new(.5,.5);badge.RenderTransform=bounce;
            var lift=new DoubleAnimationUsingKeyFrames{BeginTime=TimeSpan.FromMilliseconds(duration-52),
                FillBehavior=FillBehavior.Stop};
            lift.KeyFrames.Add(new SplineDoubleKeyFrame(1.2,TimeSpan.FromMilliseconds(78),new KeySpline(.25,0,.25,1)));
            lift.KeyFrames.Add(new SplineDoubleKeyFrame(1,TimeSpan.FromMilliseconds(233),new KeySpline(.28,0,.25,1)));
            bounce.BeginAnimation(ScaleTransform.ScaleXProperty,lift);
            var finish=lift.Clone();
            finish.Completed+=(_,_)=>{if(token==flightToken)ClearDropFlight();};
            bounce.BeginAnimation(ScaleTransform.ScaleYProperty,finish);
        });
    }
}
