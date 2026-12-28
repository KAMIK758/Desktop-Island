using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Threading.Tasks;

static partial class Integration
{
    static void TimingProbe(Window n){
        var type=n.GetType().GetNestedType("FrameTiming",BindingFlags.NonPublic)!;
        var obj=Activator.CreateInstance(type)!;
        var reset=(Action<double,double>)type.GetMethod("Reset",Access)!.CreateDelegate(typeof(Action<double,double>),obj);
        var read=(Func<double,double,double>)type.GetMethod("Read",Access)!.CreateDelegate(typeof(Func<double,double,double>),obj);
        int checks=0,trajectories=0;
        double worst=0,normal=0,init=0,after=0;
        double maxLead=0,midpoint=0;
        int[] rates={24,30,40,48,50,60,72,75,90,100,120,144,165,180,210,240,300,360,480};
        foreach(var hz in rates)
        foreach(double duration in new[]{174d,199d,242d,285d,320d,358d,366d}){
            double frame=1000d/hz;
            foreach(string test in new[]{"normal","cold","late","miss","burst","stall","jitter","same","refresh"}){
                double raw=4.5,dt=frame,last=0;
                reset(duration,4.5);
                double p=read(raw/duration,0);
                if(Math.Abs(p*duration-4.5)>.01)throw new Exception("first visible sample");
                for(int i=1;raw<duration;i++){
                    dt=test=="refresh"&&i>=4?frame*1.7:frame;
                    double tick=dt;
                    if(test=="cold"&&i==1){tick+=20;dt*=.55;}
                    if(test=="late"&&i==2){tick+=12;dt*=.76;}
                    if(test=="miss"&&i==4){tick*=2;dt=tick;}
                    if(test=="burst"&&i==4){tick*=3;dt=tick;}
                    if(test=="stall"&&i==3){tick+=120;dt=tick;}
                    if(test=="jitter")dt*=1+Math.Sin(i*2.6)*.25;
                    if(test=="same"&&i%3==0){dt+=1.2;tick+=1.2;}
                    last=p;raw=Math.Min(duration,raw+tick);
                    p=read(raw/duration,dt);
                    if(p<last-.00001||p>raw/duration+.00001||p<0||!double.IsFinite(p))
                        throw new Exception($"nonmonotone {hz}/{test} {p} clock={raw/duration}");
                    if(raw==duration&&p!=1)throw new Exception("duration changed");
                    if(test=="normal")normal=Math.Max(normal,Math.Abs(raw-p*duration));
                    var lead=raw-duration*p;maxLead=Math.Max(maxLead,lead);
                    if(test=="cold"&&hz>=90&&duration>=285&&raw>=duration*.5)
                        midpoint=Math.Max(midpoint,lead);
                    if(i==1&&test=="cold"&&hz>=60){
                        init=Math.Max(init,tick-dt);
                        after=Math.Max(after,(p-last)*duration-dt);
                    }
                    if(test=="same"&&raw<duration&&p!=read(raw/duration,0))throw new Exception("repeated mark advanced twice");
                    if(test is "miss" or "late" or "jitter"&&hz>=60)
                        worst=Math.Max(worst,(p-last)*duration/frame);
                    checks++;
                }
                trajectories++;
            }
        }
        Log($"TIME rates={rates.Length} sweeps={trajectories} samples={checks} steadyDeviationMs={normal:F4} initialCatchupMs={init:F3} reducedMs={after:F3} bufferedMs={maxLead:F3} missedStep={worst:F3} midLag={midpoint:F3}");
        Yes(normal<.001,"uninterrupted frame cadence identical to master timeline");
        Yes(after<=1.55,"delayed second tick cannot cause a visible launch jump");
        Yes(midpoint<8.6,"recover most of a layout spike by mid-stroke");
        Yes(maxLead<42&&worst<2.19,"bounded recovery over simulated refresh rates");
    }
}
