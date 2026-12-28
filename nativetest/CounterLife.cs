using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Linq;
using System.Diagnostics;

static partial class Integration
{
    static async Task CounterLife(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var peers=CurrentWindows(main);
        var begin=DateTimeOffset.Now.AddMinutes(-4);
        object Batch(int pct){
            var v=Activator.CreateInstance(a.GetType("Island.CodexState")!,true,"5 小时剩余 "+pct+"%","","正在执行",new[]{"核对对齐"},true)!;
            var activity=a.GetType("Island.CodexActivity")!;
            var data=Array.CreateInstance(activity,1);
            data.SetValue(Activator.CreateInstance(activity,"正在执行",begin),0);
            v.GetType().GetProperty("Activities",Access)!.SetValue(v,data);
            return v;
        }
        var expected=Batch(91);var update=Batch(90);
        int seen=0,turns=0,stuck=0,stale=0,left=0,abrupt=0;
        bool active=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        var weak=new List<WeakReference>();
        void Refresh(Window n,long elapsed){
            var prior=(TextBlock)Get(n,"musicQuotaText");
            weak.Add(new WeakReference(prior));
            bool masked=prior.Clip!=null;
            Call(n,"Draw",true,false);n.UpdateLayout();
            var fresh=(TextBlock)Get(n,"musicQuotaText");
            var layer=(Canvas)((Grid)fresh.Parent).Children[1];
            if(fresh.Text!="5 小时剩余 90%")stale++;
            if(elapsed<=125&&masked&&fresh.Clip==null)abrupt++;
            if(fresh.Clip!=null)seen++;
            if(elapsed>=278&&(fresh.Clip!=null||layer.Children.Count>0))stuck++;
            turns++;
        }
        double shift=0;
        foreach(bool pill in new[]{true,false}){
            stage("duet",pill,true);
            foreach(var n in peers){set(n,"agent",expected);Call(n,"Draw",false,false);n.UpdateLayout();}
            await Task.Delay(264);
            foreach(var n in peers){Call(n,"Agent",update);n.UpdateLayout();}
            var watch=Stopwatch.StartNew();
            for(int i=0;i<16;i++){
                await Task.Delay(24);
                foreach(var n in peers)Refresh(n,watch.ElapsedMilliseconds);
            }
            stage("work",pill,true);
            foreach(var n in peers){set(n,"agent",update);Call(n,"Draw",false,false);n.UpdateLayout();}
            await Task.Delay(346);
            foreach(var n in peers){
                var page=(FrameworkElement)Get(n,"page");
                TextBlock? clock=null;
                double origin=0,width=0;
                for(int s=1;s<60;s++){
                    Call(n,"UpdateClocks",begin.AddMinutes(4).AddSeconds(s));n.UpdateLayout();
                    clock??=Nodes(page).OfType<TextBlock>().Single(t=>t.Text=="04:01");
                    double x=clock.TranslatePoint(default,page).X;
                    if(s==1){origin=x;width=clock.ActualWidth;}
                    if(clock.Text!=$"04:{s:00}")stale++;
                    shift=Math.Max(shift,Math.Max(Math.Abs(origin-x),Math.Abs(width-clock.ActualWidth)));
                }
            }
        }
        stage("calm",true,true);await Task.Delay(591);
        for(int i=0;i<3;i++){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();await Task.Delay(68);}
        left=weak.Count(w=>w.IsAlive);
        Log(FormattableString.Invariant($"COUNTER LIFE redraw={turns} masked={seen} cut={abrupt} overtime={stuck} stale={stale} retained={left} clockShift={shift:F3}"));
        Yes(!active||seen>1&&abrupt==0&&stuck==0,"unchanged data cannot extend or cut off an active roll");
        Yes(stale==0&&left==0&&shift<.05,"current values remain stable and retired labels are released");
    }
}
