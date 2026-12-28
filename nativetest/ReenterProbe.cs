using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

static partial class Integration
{
    static async Task ReenterProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)return;
        int count=0,jump=0,jerk=0,empty=0,ghost=0,missing=0;
        double peak=0,dv=0;
        var logic=Get(main,"logic");var peers=CurrentWindows(main);
        void View(Window n,string name,bool animate){
            set(n,"desktop",Enum.Parse(a.GetType("Island.Desktop")!,name));
            Call(n,"Draw",animate,false);n.UpdateLayout();
        }
        foreach(bool pill in new[]{true,false})foreach(string mode in new[]{"calm","sky","duet"}){
            stage(mode,pill,true);await RenderTurn(main,70);
            foreach(var n in peers){
                var frame=(Grid)Get(n,"frame");
                var content=(FrameworkElement)Get(n,"content");
                var page=(Border)Get(n,"page");
                double Alpha()=>frame.Opacity*content.Opacity*page.Opacity;
                double Sample(double t)=>(double)Member(Call(n,"SampleOutline",t)!,"Visible");
                double Rate(double t)=>(Sample(t+.00001)-Sample(t))/.00001/(int)Get(n,"motionMs");
                foreach(string modeName in new[]{"Full","Moving"}){
                    foreach(double at in new[]{.14,.27,.39,.52,.66,.79,.9}){
                        View(n,"Normal",false);
                        View(n,modeName,true);
                        Call(n,"PaintOutline",at);
                        if(frame.IsHitTestVisible)ghost++;
                        double before=Alpha(),velocity=Rate(at);
                        View(n,"Normal",true);
                        if(!frame.IsHitTestVisible||page.Child==null)empty++;
                        double delta=Math.Abs(Alpha()-before);
                        if(delta>.015)jump++;
                        peak=Math.Max(peak,delta);
                        double v=Math.Abs(Rate(0)-velocity);
                        dv=Math.Max(v,dv);
                        if(v>.00002)jerk++;
                        for(int j=0;j<=75;j++){
                            double opacity=Sample(j/75d);
                            if(!double.IsFinite(opacity)||opacity<0||opacity>1)empty++;
                        }
                        count++;
                    }
                }
                View(n,"Full",false);
            }
            Call(main,"ReceiveMessage","微信 · 本地样例","只在提醒阶段展示");
            await RenderTurn(main,337);
            foreach(var n in peers){
                if(Get(n,"shape").ToString()!="Alerts"||!Nodes((Border)Get(n,"notices")).OfType<TextBlock>().Any(t=>t.Text=="只在提醒阶段展示"))missing++;
            }
            Call(logic,"Clear");Call(main,"ShowNotices");await RenderTurn(main,303);
            foreach(var n in peers){
                if(((Border)Get(n,"notices")).Child!=null||((Border)Get(n,"page")).Child!=null||
                    ((Border)Get(n,"outgoing")).Child!=null||((Grid)Get(n,"frame")).IsVisible)ghost++;
            }
        }
        Log($"REENTRY reversals={count} discontinuous={jump} peak={peak:F4} lostVelocity={jerk} dv={dv:F7} empty={empty} missing={missing} ghosts={ghost}");
        Yes(count>0&&jump+jerk==0,"interrupted fullscreen retains the visible alpha and its direction of movement");
        Yes(empty+missing+ghost==0,"bounded fade, events still visible in fullscreen, hidden layer releases labels and hit targets");
    }
}
