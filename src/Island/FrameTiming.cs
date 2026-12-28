using System.Diagnostics;
using System.Windows.Media;

namespace Island;
internal partial class Notch
{
    // Layout and the animation driver share a dispatcher. On a heavy layout
    // the clock's second tick can be several refresh intervals ahead of the
    // first visible contour. Track visual time separately, without a polling
    // timer or a target refresh rate.
    struct FrameTiming
    {
        double length,lead,previous,shown,typical,startup;
        bool started;
        public void Reset(double duration,double initial){
            length=duration;lead=initial;
            previous=shown=typical=startup=0;
            started=false;
        }
        public double Read(double phase,double elapsed){
            if(phase<=0||phase>=1||length<=0)return phase;
            double raw=length*phase;
            if(!started){
                started=true;previous=raw;
                shown=Math.Min(raw,lead);
                // If even the first tick was delivered late, a hot second
                // tick can exhaust the entire normal budget in one pass.
                // Reserve part of that start-up debt, then release it over
                // the forward stroke instead of jumping to the delay cap.
                startup=Math.Min(Math.Min(18,.075*length),.48*(raw-shown));
                return shown/length;
            }
            if(raw<=previous)return shown/length;
            double step=raw-previous;
            double late=previous-shown;
            previous=raw;
            // The normal cadence comes from the dispatcher itself. Cap just
            // an isolated missed tick, never force a slow panel to run faster.
            double allowance=Math.Max(1.25,elapsed+Math.Clamp(elapsed*.2,.35,typical>0?2.45:1.4));
            if(typical>0)allowance=Math.Min(allowance,typical*1.47);
            if(elapsed>2&&elapsed<50){
                if(typical==0&&Math.Abs(step-elapsed)<2.6)typical=step;
                else if(typical>0)
                    typical+=.21*(Math.Clamp(elapsed,.58*typical,typical*1.7)-typical);
            }
            // Spread the initial layout delay across the forward stroke.
            // Never speed up an already long frame to chase the clock.
            double rate=typical>0&&step>1.31*typical?.025:.146;
            double extra=Math.Min(late,step*Math.Clamp(late/Math.Max(45,length*.64-raw),0,rate));
            double next=shown+Math.Min(allowance,step+extra);
            // Repay any outstanding time smoothly in the low-speed part of
            // the stroke. Even after a stall the endpoint and duration agree.
            double reserve=startup*(1-Soften((phase-.2)/.53));
            double cap=(Math.Min(41,.16*length)+reserve)*(1-Soften((phase-.36)/.56));
            shown=Math.Clamp(next,Math.Max(shown,raw-cap),raw);
            return shown/length;
        }
    }
    FrameTiming frameTiming;
    long frameStamp;
    bool awaitingFirstRender;
    void BeginFrameTiming(double lead){
        frameTiming.Reset(motionMs,lead);
        frameStamp=0;
        if(awaitingFirstRender||closing)return;
        awaitingFirstRender=true;
        CompositionTarget.Rendering+=FirstContour;
    }
    void ReleaseFrameTiming(){
        if(!awaitingFirstRender)return;
        awaitingFirstRender=false;
        CompositionTarget.Rendering-=FirstContour;
    }
    void FirstContour(object? sender,EventArgs e){
        // The dependency property ticks *before* layout. Ignore layout cost
        // between that tick and the first actual render opportunity. Waiting
        // for every render here would add a permanent dispatcher callback.
        if(frameStamp==0&&!closing)return;
        ReleaseFrameTiming();
        frameStamp=Stopwatch.GetTimestamp();
    }
    void AdvanceOutline(double phase){
        long now=Stopwatch.GetTimestamp();
        double dt=frameStamp==0?0:(now-frameStamp)*1000d/Stopwatch.Frequency;
        frameStamp=now;
        PaintOutline(frameTiming.Read(phase,dt));
    }
}
