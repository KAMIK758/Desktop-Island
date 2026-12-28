namespace Island;

internal partial class Notch
{
    // Distances are DIPs and times are milliseconds. Each axis is sampled from
    // elapsed time, independent of monitor refresh rate and dropped frames.
    readonly struct SpringAxis
    {
        readonly double from,to,duration,turn,excursion,launch,brake,carry,carryMs;
        const double Recovery=.55;

        public SpringAxis(double from,double to,double duration,double peakFraction,
                          double overshoot,double speed){
            this.from=from;this.to=to;this.duration=duration;
            double distance=Math.Abs(to-from);
            excursion=distance<.2?0:Math.Min(.078,overshoot/distance);
            turn=excursion>0?Math.Clamp(peakFraction,.46,.76):1;
            // A smaller travel starts more briskly. On a longer stroke the
            // broad middle of the curve keeps individual frame steps small.
            // Early crests otherwise amplify acceleration by 1 / turn²,
            // especially on the short separation path of a device droplet.
            double launchLimit=1.60*turn*turn/(1+excursion);
            launch=excursion==0?.392:Math.Min(launchLimit,.634-.197*Ease((distance-24)/264));
            double relative=turn==1?0:turn/(1-turn);
            // Match the second derivative on both sides of the turnaround.
            // There is one crest, then a monotonic, zero-acceleration landing.
            brake=Recovery*relative*relative*excursion/(1+excursion);

            // Preserve the actual tangent, even on a sudden reversal. Limit
            // the time for which the old velocity acts, rather than clipping
            // it on the first frame. max(u*(1-u)^3) = 27/256.
            double room=Math.Min(Math.Min(10.2,1.4+distance*.25),speed<0?Math.Max(0,from*.21):10.2);
            carry=room<=.001?0:speed;
            carryMs=Math.Min(Math.Min(85,duration*.33),room*(256d/27)/Math.Max(.001,Math.Abs(carry)));
        }

        // Quintic Bezier with coincident handles at both ends. The two
        // interior controls specify acceleration in normalized coordinates.
        static double Arc(double t,double a,double b){
            double u=1-t;
            return t*t*(10*a*u*u*u+t*(10*(1-b)*u*u+t*(5*u+t)));
        }
        static double Rate(double t,double a,double b){
            double u=1-t;
            return 5*u*t*(4*a*u*u+6*(1-b-a)*u*t+4*b*t*t);
        }
        public double At(double t){
            if(t<=0)return from;
            if(t>=1||duration<=0)return to;
            double p=t<=turn?(1+excursion)*Arc(t/turn,launch,brake):
                1+excursion*(1-Arc((t-turn)/(1-turn),Recovery,0));
            double y=from+(to-from)*p;
            double ms=t*duration;
            if(carry==0||ms>=carryMs)return y;
            double r=1-ms/carryMs;
            return y+carry*ms*r*r*r;
        }
        public double Speed(double t){
            if(t>=1||duration==0)return 0;
            if(t<=0)return carry;
            double rate=t<=turn?(1+excursion)*Rate(t/turn,launch,brake)/turn:
                -excursion*Rate((t-turn)/(1-turn),Recovery,0)/(1-turn);
            double speed=(to-from)*rate/duration;
            double ms=t*duration;
            if(carry==0||ms>=carryMs)return speed;
            double r=1-ms/carryMs;
            return speed+carry*r*r*(4*r-3);
        }
    }

    static double Soften(double t){
        t=Math.Clamp(t,0,1);
        return t*t*t*(10+t*(6*t-15));
    }

    // Smoothstep with zero slope at both ends. The roundness and opacity
    // never overshoot, even while the shell continues past its resting size.
    static double Ease(double t){
        t=Math.Clamp(t,0,1);
        return t*t*(3-2*t);
    }
    SpringAxis horizontal,vertical;
    int motionMs;
    double sampledPhase=1;
    void PlanMotion(Outline from,Outline next,double vx,double vy){
        double dx=Math.Abs(next.Width-from.Width),dy=Math.Abs(next.Height-from.Height);
        bool reveal=from.Visible<.99||next.Visible<.99;
        bool stretch=dy>=14&&!reveal;
        bool grow=next.Height>from.Height;
        // Opening spreads first. On dismissal the lower edge draws up
        // a little before the sides follow it in.
        // A short hover and a full panel should feel connected, with the
        // same fast take-off and more settling time for a longer journey.
        double travel=Math.Sqrt(Math.Clamp(dy/260d,0,1));
        bool preview=shape==Shape.Peek;
        bool intentional=shape==Shape.Panel&&!receivingDrop;
        double openedMs=intentional?281+85*travel:preview?250+78*travel:241+74*travel;
        motionMs=reveal?(next.Visible==0?174:242):
            stretch?(int)Math.Round(grow?openedMs:236+83*travel):
            (int)Math.Round(189+71*Math.Sqrt(Math.Clamp(dx/190d,0,1)));
        double bounceX=reveal?0:Math.Min(dx*(stretch&&grow&&intentional?.047:.03),intentional?5.3:3.35);
        double bounceY=stretch?(grow?(intentional?Math.Min(7.6,dy*.071):Math.Min(3.38,dy*.041)):
            Math.Min(Math.Min(2.94,next.Height*.084),dy*.04)):0;
        if(reveal&&next.Visible==1)bounceY=Math.Min(2.7,dy*.034);
        horizontal=new(from.Width,next.Width,motionMs,stretch?(grow?.553:.678):.612,bounceX,vx);
        vertical=new(from.Height,next.Height,motionMs,grow?(intentional?.605:.635):.644,bounceY,vy);
    }
    Outline SampleOutline(double t){
        if(t<=0)return start;
        if(t>=1)return end;
        var curve=Soften(t/(start.Visible==end.Visible?.655:1));
        return new(Math.Clamp(horizontal.At(t),2*Shoulder+1,Width),
            Math.Clamp(vertical.At(t),0,Height-CapsuleGap),
            start.Round+(end.Round-start.Round)*curve,
            start.Visible+(end.Visible-start.Visible)*curve);
    }
}
