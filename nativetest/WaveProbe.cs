using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using System.Linq;

static partial class Integration
{
    static async Task WaveProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var peers=CurrentWindows(main);
        var player=Enum.Parse(main.GetType().GetNestedType("HoverView",BindingFlags.NonPublic)!,"Player");
        bool moving=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        var band=new HashSet<double>();
        double jump=0,renew=0,floor=20,ceiling=0,settled=0,drift=0;
        int samples=0,rests=0,bad=0;
        static double[] Values(Window n){
            var p=(StackPanel)Get(n,"wavePanel");
            return p.Children.OfType<Border>().Select(b=>p.RenderTransform.Value.M22*b.Height*b.RenderTransform.Value.M22).ToArray();
        }
        static double Gap(double[] v,double[] previous)=>v.Zip(previous,(x,y)=>Math.Abs(x-y)).Max();
        void Check(Window n){
            var h=Values(n);samples+=h.Length;
            floor=Math.Min(floor,h.Min());ceiling=Math.Max(ceiling,h.Max());
            if(h.Length!=5||h.Any(d=>!double.IsFinite(d)))bad++;
            band.Add(Math.Round(h[2],2));
        }
        foreach(bool floating in new[]{true,false}){
            stage("duet",floating,true);
            foreach(var n in peers){
                set(n,"peek",true);set(n,"hoverView",player);Call(n,"Draw",false,false);n.UpdateLayout();
            }
            await Task.Delay(412);
            bool playing=true;
            foreach(int pause in new[]{273,340,26,52,68,39,181,83,28,56,95,182,252,317}){
                playing=!playing;
                foreach(var n in peers){
                    var old=Values(n);
                    var next=Activator.CreateInstance(a.GetType("Island.MediaInfo")!,"远山来信","岛屿电台",playing,
                        TimeSpan.FromSeconds(95),TimeSpan.FromSeconds(237),true,true,true,CoverScene(false))!;
                    Call(n,"Music",next);n.UpdateLayout();
                    jump=Math.Max(jump,Gap(old,Values(n)));Check(n);
                }
                for(int j=0;j<4;j++){
                    await Task.Delay(Math.Max(5,pause/4));
                    foreach(var n in peers)Check(n);
                }
                if(!playing&&pause>=230){
                    foreach(var n in peers){settled=Math.Max(settled,Values(n).Max(d=>Math.Abs(d-4)));rests++;}
                }
                if(playing&&pause>=200){
                    foreach(var n in peers){
                        var orig=Values(n);Call(n,"Draw",true,false);n.UpdateLayout();
                        renew=Math.Max(renew,Gap(orig,Values(n)));
                    }
                }
            }
            for(int i=0;i<18;i++){
                await Task.Delay(27);
                foreach(var n in peers){Check(n);drift=Math.Max(drift,Gap(Values(main),Values(n)));}
            }
        }
        Log(FormattableString.Invariant($"WAVE sample={samples} rest={rests} min={floor:F2} max={ceiling:F2} jump={jump:F3} restart={renew:F3} unique={band.Count} phaseDifference={drift:F3} terminal={settled:F4} broken={bad}"));
        Yes(samples>=840&&bad==0&&settled<.01,"five live strokes and exact paused depth");
        Yes(!moving||jump<.03&&renew<.03,"pause, play and redraw preserve instantaneous height");
        Yes(!moving||floor>=3.97&&ceiling<=18.1&&band.Count>36&&drift<1.5,"all waves stay in range with closely matched phase");
    }
}
