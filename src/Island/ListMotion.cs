using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Diagnostics;

namespace Island;
internal partial class Notch
{
    sealed partial class IslandList:ScrollViewer
    {
        // One notch of a physical WPF ScrollContentPresenter is 48 DIPs.
        // The wheel keeps that range while dragging, keys and panning
        // always go straight through to the native control.
        // One route per active list, not one WPF animation per wheel packet.
        // Keep the derivative between packets; a direction change always
        // starts at the position that is actually under the pointer.
        readonly struct Roll
        {
            readonly double origin,delta,ms,entry,bend;
            readonly long stamp;
            public Roll(double from,double to,double speed,bool fine,long now){
                origin=from;delta=to-from;stamp=now;
                double travel=Math.Abs(delta);
                ms=fine?Math.Min(54,15.5+3.2*Math.Sqrt(travel)):Math.Min(198,124+.475*travel);
                entry=Math.Clamp(speed*ms/(5*delta),0,.76);
                bend=Math.Min(.972,.512+.677*entry);
            }
            public (double y,double rate,bool done) At(long now){
                double t=Stopwatch.GetElapsedTime(stamp,now).TotalMilliseconds/ms;
                if(t>=1)return (origin+delta,0,true);
                double v=1-t;
                // Monotone fifth-order curve. Equal final handles give
                // both zero speed and zero acceleration at the end stop.
                double p=t*(5*entry*v*v*v*v+t*(10*bend*v*v*v+t*(10*v*v+t*(5*v+t))));
                double rate=5*v*v*(entry*v*v+t*(4*(bend-entry)*v+6*(1-bend)*t));
                return (origin+delta*p,rate*delta/ms,false);
            }
        }
        Roll roll;
        bool running;
        int sign;
        double destination;
        double? requestedOffset;
        // ScrollViewer posts offset requests. A second redraw in this same
        // dispatcher turn should not copy a transient zero from the new list.
        internal double ReadingPosition=>requestedOffset??VerticalOffset;
        double? preferredHeight;
        internal bool FitList(double room){
            preferredHeight??=MaxHeight;
            double height=Math.Min(preferredHeight.Value,room);
            if(Math.Abs(MaxHeight-height)<.01)return false;
            MaxHeight=height;
            return true;
        }
        internal void RestorePosition(double value){
            if(value<=0)return;
            requestedOffset=value;
            ScrollToVerticalOffset(value);
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,()=>requestedOffset=null);
        }
        public IslandList(){
            Loaded+=(_,_)=>UpdateEnds();
            Unloaded+=(_,_)=>{Cancel();ReleaseGrip();};
            IsKeyboardFocusWithinChanged+=(_,_)=>UpdateEnds();
            PreviewMouseDown+=(_,_)=>Cancel();
            PreviewKeyDown+=(_,_)=>Cancel();
            PreviewTouchDown+=(_,_)=>Cancel();
            PreviewStylusDown+=(_,_)=>Cancel();
        }
        void Submit(object? sender,EventArgs e){
            if(!running)return;
            if(!IsLoaded||ScrollableHeight<=0){Cancel();return;}
            var (position,_,done)=roll.At(Stopwatch.GetTimestamp());
            double y=Math.Clamp(position,0,ScrollableHeight);
            if(done||Math.Abs(y-VerticalOffset)>.025)ScrollToVerticalOffset(y);
            if(done||y!=position)Cancel();
        }
        void Cancel(){
            if(!running)return;
            running=false;
            CompositionTarget.Rendering-=Submit;
        }
        // A forecast may need a small automatic scroll on a shallow work
        // area. A real wheel gesture always starts from the visible offset.
        internal bool RevealTo(double requested){
            if(!IsLoaded||running&&sign!=0||IsMouseCaptureWithin||IsKeyboardFocusWithin)return false;
            double next=Math.Clamp(requested,0,ScrollableHeight);
            double from=VerticalOffset;
            Cancel();
            if(Math.Abs(from-next)<.3)return false;
            if(!Animate){ScrollToVerticalOffset(next);return false;}
            sign=0;destination=next;
            roll=new Roll(from,next,0,false,Stopwatch.GetTimestamp());
            running=true;
            CompositionTarget.Rendering+=Submit;
            return true;
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e){
            if(e.Handled)return;
            if(!Animate||!IsLoaded||e.Delta==0||Keyboard.Modifiers!=ModifierKeys.None||
               SystemParameters.WheelScrollLines==0||ScrollableHeight<=0||Mouse.Captured!=null||
               Mouse.LeftButton==MouseButtonState.Pressed){
                Cancel();base.OnMouseWheel(e);return;
            }
            e.Handled=true;
            var now=Stopwatch.GetTimestamp();
            int direction=Math.Sign(e.Delta);
            bool extend=running&&direction==sign;
            double from=VerticalOffset,rate=0;
            if(extend)(from,rate,_)=roll.At(now);
            from=Math.Clamp(from,0,ScrollableHeight);
            var next=Math.Clamp((extend?destination:from)-e.Delta*(48d/Mouse.MouseWheelDeltaForOneLine),0,ScrollableHeight);
            if(extend&&Math.Abs(next-destination)<.01)return;
            if(Math.Abs(next-from)<.025){Cancel();return;}
            sign=direction;destination=next;
            roll=new Roll(from,next,rate,Math.Abs((long)e.Delta)<60,now);
            if(running)return;
            running=true;
            CompositionTarget.Rendering+=Submit;
        }
    }
}
