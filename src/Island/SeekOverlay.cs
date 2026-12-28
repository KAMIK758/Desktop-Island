using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;
internal partial class Notch
{
    // Rendering the pointer is independent of the time model. One short,
    // reversible clock controls focus. The cursor itself is never eased.
    sealed class SeekOverlay:Canvas
    {
        static readonly DependencyProperty CueTime=DependencyProperty.Register("CueTime",typeof(double),
            typeof(SeekOverlay),new PropertyMetadata(0d,(d,e)=>((SeekOverlay)d).Sample((double)e.NewValue)));
        readonly TranslateTransform position=new(),tip=new(),haloOffset=new();
        readonly ScaleTransform zoom=new(.62,.62),rail;
        readonly Border halo;
        readonly SolidColorBrush dotPaint=new(White.Color);
        public readonly Border Hint,Dot;
        public readonly TextBlock Label;
        int sequence,lastSecond=-1;
        double amount,velocity;
        bool focused,held,away;
        SpringAxis curve;

        public SeekOverlay(ScaleTransform scale,double height){
            IsHitTestVisible=false;
            rail=scale;
            Label=Center(Text("0:00",11.5,White,true));
            Hint=new Border{Background=B("#F729292F"),BorderBrush=B("#54545E"),BorderThickness=new(.7),
                CornerRadius=new(7),Width=65,Height=22,Child=Label,Visibility=Visibility.Collapsed,RenderTransform=tip};
            var group=new TransformGroup{Children={zoom,position}};
            Dot=new Border{Background=dotPaint,CornerRadius=new(6),Width=10,Height=10,Visibility=Visibility.Collapsed,
                RenderTransformOrigin=new(.5,.5),RenderTransform=group};
            halo=new Border{Width=20,Height=20,CornerRadius=new(10),Background=B("#4AFFBE93"),
                RenderTransform=haloOffset,Visibility=Visibility.Collapsed,Opacity=0};
            Children.Add(halo);Children.Add(Hint);Children.Add(Dot);
            SetTop(Hint,height*.5-31);SetTop(Dot,height*.5-5);SetTop(halo,height*.5-10);
            SetLeft(Hint,0);SetLeft(Dot,0);SetLeft(halo,0);
        }
        void Sample(double t){
            velocity=curve.Speed(t);
            Pose(Math.Clamp(curve.At(t)*.01,0,1.064));
        }
        void Pose(double level){
            amount=level;
            double alpha=Ease(level);
            tip.Y=(1-level)*3.7;
            Hint.Opacity=alpha;
            Dot.Opacity=alpha*(away?.61:1);
            rail.ScaleY=1+.72*level;
            zoom.ScaleX=zoom.ScaleY=.61+.39*level;
        }
        void Settle(){
            BeginAnimation(CueTime,null);
            velocity=0;Pose(focused?1:0);
            if(focused)return;
            Hint.Visibility=Dot.Visibility=halo.Visibility=Visibility.Collapsed;
            halo.BeginAnimation(OpacityProperty,null);halo.Opacity=0;
            held=away=false;lastSecond=-1;
            dotPaint.BeginAnimation(SolidColorBrush.ColorProperty,null);
            dotPaint.Color=White.Color;
        }
        public void FocusAtRail(bool enter,bool instant=false){
            if(enter==focused&&!instant)return;
            focused=enter;
            int key=++sequence;
            if(enter)Hint.Visibility=Dot.Visibility=halo.Visibility=Visibility.Visible;
            if(!Animate||instant){Settle();return;}
            int ms=enter?198:126;
            curve=new(amount*100,enter?100:0,ms,.678,enter?4.6:0,velocity);
            var clock=new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(ms)){FillBehavior=FillBehavior.HoldEnd};
            clock.Completed+=(_,_)=>{if(key==sequence)Settle();};
            BeginAnimation(CueTime,clock,HandoffBehavior.SnapshotAndReplace);
            Sample(0);
        }
        public void PointAt(double x,double width,TimeSpan time,bool down,bool cancel){
            double w=Hint.ActualWidth>1?Hint.ActualWidth:Hint.Width;
            tip.X=Math.Clamp(x-w*.5,0,Math.Max(0,width-w));
            position.X=x-(Dot.ActualWidth>1?Dot.ActualWidth:Dot.Width)*.5;
            haloOffset.X=x-halo.Width*.5;
            int second=(int)time.TotalSeconds;
            if(lastSecond!=second||cancel!=away){
                lastSecond=second;
                var value=cancel?"松开取消":Format(time);
                if(Label.Text!=value)Label.Text=value;
                Label.Foreground=cancel?Coral:White;
            }
            if(held==down&&away==cancel)return;
            held=down;away=cancel;
            double from=halo.Opacity;
            halo.Opacity=!down||cancel?0:1;
            halo.BeginAnimation(OpacityProperty,Animate?Travel(from,halo.Opacity,112,Dissolve):null);
            var old=dotPaint.Color;
            dotPaint.Color=cancel?Coral.Color:White.Color;
            dotPaint.BeginAnimation(SolidColorBrush.ColorProperty,Animate?new ColorAnimation(old,dotPaint.Color,
                TimeSpan.FromMilliseconds(92)){FillBehavior=FillBehavior.Stop}:null);
            Pose(amount);
        }
    }
    SeekOverlay? seekGuide;
}
