using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Linq;
using System.Reflection;

static partial class Integration
{
    static async Task MiddleProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        bool motion=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        int samples=0,over=0,below=0,errors=0,stuck=0,resumed=0,fades=0;
        double jump=0;
        var windows=CurrentWindows(main);
        static Border Badge(Window n)=>(Border)Get(n,"choiceFeedback");
        static double[] Snapshot(Window n){
            var plate=Badge(n);
            var shape=(ScaleTransform)Get(n,"choiceScale");
            var face=(Grid)Get(n,"choiceDetail");
            return [shape.ScaleX,shape.ScaleY,face.Opacity,plate.Opacity,plate.RenderTransform.Value.M11];
        }
        void Click(Window n,bool slim){
            var before=Snapshot(n);
            var end=Get(n,"end");
            Call(n,"ShowChoiceFeedback",slim);n.UpdateLayout();
            var after=Snapshot(n);
            if(motion)jump=Math.Max(jump,before.Zip(after,(x,y)=>Math.Abs(x-y)).Max());
            if(!end.Equals(Get(n,"end"))||Badge(n).IsHitTestVisible||Badge(n).Focusable)errors++;
        }
        foreach(bool pill in new[]{true,false}){
            stage("peek",pill,true);
            await Task.Delay(118);
            var watch=System.Diagnostics.Stopwatch.StartNew();
            foreach(var n in windows){Call(n,"ShowChoiceFeedback",false);n.UpdateLayout();}
            for(int i=0;i<20;i++){
                await Task.Delay(11);
                foreach(var n in windows){
                    var z=Snapshot(n);
                    if(z[4]>1.002)over++;
                    if(z[4]<.982)below++;
                    if(z[3]<1&&z[3]>.01)fades++;
                    if(z[0]<.45||z[0]>1.092||z[1]<.152||z[1]>1.088||z[4]<.82||z[4]>1.075)errors++;
                    samples++;
                }
            }
            await Task.Delay(Math.Max(0,538-(int)watch.ElapsedMilliseconds));
            foreach(var n in windows){if(Badge(n).Opacity>.02&&Badge(n).Opacity<.99)resumed++;Click(n,true);}
            int j=0;
            foreach(int pause in new[]{23,45,91,54,72,119,84,91,36,98,143,66}){
                await Task.Delay(pause);
                foreach(var n in windows){
                    var z=Snapshot(n);
                    if(z[1]<.15||z[1]>1.108||z[3]<.04||z[4]<.84||z[4]>1.08)errors++;
                    Click(n,j%2==1);
                }
                j++;
            }
            await Task.Delay(317);
            foreach(var n in windows){
                var s=Snapshot(n);
                if(Math.Abs(s[0]-.58)>.001||Math.Abs(s[1]-.24)>.001||s[2]>.002||s[3]<.99||Math.Abs(s[4]-1)>.001)stuck++;
            }
            await Task.Delay(391);
            foreach(var n in windows){
                if(Badge(n).Visibility!=Visibility.Collapsed||Badge(n).Opacity>.002)stuck++;
                Call(n,"ShowChoiceFeedback",false);Call(n,"HideChoiceFeedback");
                if(Badge(n).Visibility!=Visibility.Collapsed||Badge(n).Opacity>.002)stuck++;
            }
        }
        Log(FormattableString.Invariant($"MIDDLE frames={samples} open={below} crest={over} fades={fades} restored={resumed} step={jump:F6} errors={errors} residue={stuck}"));
        Yes(samples>=40&&errors==0&&stuck==0,"stationary non-interactive preview and clean acknowledgement");
        Yes(!motion||below>0&&over>0&&fades>0&&resumed>0,"the miniature shell lifts, settles, and fades");
        Yes(jump<.0001,"a repeated middle click inherits the complete visible state");
    }
}
