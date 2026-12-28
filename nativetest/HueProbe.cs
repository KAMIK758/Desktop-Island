using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

static partial class Integration
{
    // A detached light exercises the original retained path and brush clocks
    // with synthesized notification kinds. It has no source of live messages.
    static FrameworkElement NewLight(Assembly a)=>(FrameworkElement)Activator.CreateInstance(a.GetType("Island.UnreadLight")!)!;
    static void Illuminate(FrameworkElement lamp,string kind,bool rounded,int level=1,bool moving=true,bool enter=false,
        double width=342,double height=49,long item=0,long until=0){
        var k=Enum.Parse(lamp.GetType().Assembly.GetType("Island.LightKind")!,kind);
        Call(lamp,"Configure",k,rounded,level,moving,14d,enter,item,false,until);
        if(kind=="Off")return;
        lamp.Measure(new Size(width,height));
        lamp.Arrange(new Rect(0,0,width,height));
        using var dc=new DrawingVisual().RenderOpen();
        Call(lamp,"OnRender",dc);
    }
    static async Task HueProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        int flash=0,swaps=0,skips=0,dark=0,bad=0,leaked=0;
        double diff=0,worst=1;
        foreach(bool pill in new[]{false,true}){
            var v=NewLight(a);
            Illuminate(v,"Codex",pill,enter:true);
            if(v.Opacity>.001)flash++;
            await RenderTurn(main,289);
            var clock=Get(v,"sweepClock");
            GradientStopCollection Band()=>(GradientStopCollection)Get(v,"liveBand");
            Color Core()=>Band()[0].Color;
            foreach(string next in new[]{"Waiting","Notification","Timer","Wellness","Codex","Waiting","Codex","Notification","Timer","Notification","Codex"}){
                var c=Core();
                Illuminate(v,next,pill);
                var b=Core();
                double delta=Math.Max(Math.Abs(c.R-b.R),Math.Max(Math.Abs(c.G-b.G),Math.Abs(c.B-b.B)));
                diff=Math.Max(diff,delta);
                if(delta>2)skips++;
                if(clock!=Get(v,"sweepClock"))bad++;
                swaps++;
                await RenderTurn(main,swaps%4==0?137:61);
            }
            await RenderTurn(main,310);
            if((bool)Member(v,"Blending")||Core()!=Color.FromArgb(245,233,219,255))bad++;
            foreach(int level in new[]{2,0,1}){
                Illuminate(v,"Codex",pill,level);
                await RenderTurn(main,29);
                worst=Math.Min(worst,v.Opacity);
                if(v.Opacity<.99)dark++;
                await RenderTurn(main,169);
            }
            Illuminate(v,"Off",pill);
            if(v.Visibility!=Visibility.Collapsed||v.HasAnimatedProperties||Get(v,"sweepClock")!=null)leaked++;
            Illuminate(v,"Notification",pill,moving:false);
            if(v.Opacity!=1||Get(v,"sweepClock")!=null)bad++;
            Illuminate(v,"Off",pill);
        }
        Log($"TINT swaps={swaps} enterFlash={flash} jump={skips} peakDelta={diff:F1} drop={dark} floor={worst:F3} wrong={bad} leaks={leaked}");
        Yes(flash+skips+dark==0,"no early flash, discontinuous colour or blackout during live preference changes");
        Yes(bad+leaked==0,"continuous sweep during a color change, exact final hue and no stopped clocks");
    }

    static async Task LightPathProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        int swaps=0,lost=0,seams=0,covered=0;
        double worst=0,maxShift=0,shadow=1;
        foreach(bool pill in new[]{true,false}){
            foreach(double h in new[]{41d,84,234}){
                var v=NewLight(a);
                void Frame(bool shape,double w,double ht)=>Illuminate(v,"Notification",shape,width:w,height:ht);
                Point Dot()=>(Point)Member(v,"SamplePoint");
                Frame(pill,362,h);
                await RenderTurn(main,187);
                var clock=(AnimationClock)Get(v,"sweepClock");
                double seconds=(double)Member(v,"SweepSeconds");
                foreach(double x in new[]{.37,.5,.65}){
                    // Seek close to the bottom segment, away from the one
                    // potential discontinuity (no top bar on a waterfall).
                    double distance=(double)Member(v,"PathLength");
                    double bottom=362-2*14-Math.Min(h,44);
                    double middle=(distance-(pill?bottom:0))*.5;
                    double fraction=(middle+bottom*(x-.5))/distance;
                    if(!pill)fraction=fraction*(1-.087)+.087*.5;
                    clock.Controller!.SeekAlignedToLastTick(TimeSpan.FromSeconds(seconds*fraction),TimeSeekOrigin.BeginTime);
                    Point begin=Dot();
                    if(begin.Y<h-4)continue;
                    covered++;
                    Frame(pill,371,h+2);Frame(pill,357,h+1);Frame(pill,362,h);
                    double error=(Dot()-begin).Length;
                    if(error>1.5)lost++;
                    worst=Math.Max(worst,error);swaps++;
                    await RenderTurn(main,187);
                    clock=(AnimationClock)Get(v,"sweepClock");
                    clock.Controller!.SeekAlignedToLastTick(TimeSpan.FromSeconds(seconds*fraction),TimeSeekOrigin.BeginTime);
                    begin=Dot();
                    Frame(!pill,362,h);
                    double shift=(Dot()-begin).Length;
                    if(shift>4)seams++;
                    maxShift=Math.Max(maxShift,shift);
                    await RenderTurn(main,24);
                    shadow=Math.Min(shadow,v.Opacity);
                    Frame(pill,362,h);
                    await RenderTurn(main,182);
                    clock=(AnimationClock)Get(v,"sweepClock");
                    seconds=(double)Member(v,"SweepSeconds");
                }
                Illuminate(v,"Off",pill);
            }
        }
        Log($"CONTINUITY swaps={swaps} bottom={covered} lost={lost} max={worst:F3} seams={seams} shift={maxShift:F3} opacity={shadow:F3}");
        Yes(covered>=14&&lost==0,"repeated synchronous resizes do not reset the glow to its initial point");
        Yes(seams==0&&shadow>.99,"preserve the bottom-edge point and intensity between capsule and waterfall");
    }
}
