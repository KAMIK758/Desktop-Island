using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace Island;
internal partial class Notch
{
    sealed class IslandList:ScrollViewer
    {
        // One notch of a physical WPF ScrollContentPresenter is 48 DIPs.
        // The wheel keeps that range while dragging, keys and panning
        // always go straight through to the native control.
        static readonly DependencyProperty PositionProperty=DependencyProperty.Register(
            "Position",typeof(double),typeof(IslandList),new PropertyMetadata(0d,
            (d,e)=>((IslandList)d).Place((double)e.NewValue)));
        bool running;
        int token,sign;
        double destination;
        public IslandList(){
            Unloaded+=(_,_)=>Cancel();
            PreviewMouseDown+=(_,_)=>Cancel();
            PreviewKeyDown+=(_,_)=>Cancel();
            PreviewTouchDown+=(_,_)=>Cancel();
            PreviewStylusDown+=(_,_)=>Cancel();
        }
        void Place(double position){
            if(!running||!IsLoaded)return;
            var y=Math.Clamp(position,0,ScrollableHeight);
            if(Math.Abs(y-VerticalOffset)>.04)ScrollToVerticalOffset(y);
        }
        void Cancel(){
            if(!running)return;
            running=false;token++;
            BeginAnimation(PositionProperty,null);
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e){
            if(e.Handled)return;
            if(!Animate||!IsLoaded||e.Delta==0||Keyboard.Modifiers!=ModifierKeys.None||
               ScrollableHeight<=0||Mouse.Captured!=null||Mouse.LeftButton==MouseButtonState.Pressed){
                Cancel();base.OnMouseWheel(e);return;
            }
            e.Handled=true;
            double from=VerticalOffset;
            int direction=Math.Sign(e.Delta);
            bool extend=running&&direction==sign;
            var next=Math.Clamp((extend?destination:from)-e.Delta*(48d/Mouse.MouseWheelDeltaForOneLine),0,ScrollableHeight);
            if(extend&&Math.Abs(next-destination)<.01)return;
            Cancel();
            double distance=Math.Abs(next-from);
            if(distance<.04)return;
            sign=direction;destination=next;
            int epoch=++token;
            var ms=Math.Abs((long)e.Delta)<60?85:Math.Min(203,129+.61*distance);
            var glide=Travel(from,next,ms,extend?Catch:Float);
            SetValue(PositionProperty,next);
            running=true;
            glide.Completed+=(_,_)=>{
                if(epoch!=token||!running)return;
                ScrollToVerticalOffset(Math.Clamp(next,0,ScrollableHeight));
                Cancel();
            };
            BeginAnimation(PositionProperty,glide,HandoffBehavior.SnapshotAndReplace);
        }
    }
}
