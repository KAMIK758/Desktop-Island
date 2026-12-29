using System;
using System.Windows;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Collections.Generic;

static partial class Integration
{
    // Simulate a backlog on this isolated dispatcher *before* a completion
    // event. None of that time belongs to the new notification.
    static async Task FlashProbe(Window main,Action<string,bool,bool> stage){
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)return;
        var peers=CurrentWindows(main).Select(w=>(UIElement)Get(w,"glint")).ToArray();
        int bad=0;
        foreach(int lag in new[]{0,530,910,1470}){
            stage("calm",lag<900,true);
            await RenderTurn(main,195);
            System.Threading.Thread.Sleep(lag);
            var watch=Stopwatch.StartNew();
            Call(main,"Notify","Codex 任务完成","本机演示",4);
            foreach(var w in CurrentWindows(main))w.UpdateLayout();
            long entered=watch.ElapsedMilliseconds;
            var spans=peers.Select(_=>new List<long>()).ToArray();
            var beginnings=peers.Select(_=>new List<long>()).ToArray();
            long sampleMax=0,last=0;double early=0;
            while(watch.ElapsedMilliseconds<3670){
                long now=watch.ElapsedMilliseconds;
                sampleMax=Math.Max(sampleMax,now-last);last=now;
                if(now<110)early=Math.Max(early,peers.Max(p=>p.Opacity));
                for(int i=0;i<peers.Length;i++){
                    bool active=peers[i].Opacity>.58;
                    bool on=beginnings[i].Count>spans[i].Count;
                    if(active&&!on)beginnings[i].Add(now);
                    if(!active&&on)spans[i].Add(now-beginnings[i].Last());
                }
                await Task.Delay(13);
            }
            for(int i=0;i<peers.Length;i++){
                Log($"FLASH preEventMs={lag} monitor={i+1} prepare={entered} gapMax={sampleMax} early={early:F2} starts={string.Join(',',beginnings[i])} spans={string.Join(',',spans[i])}");
                if(early>.05||beginnings[i].Count!=2||spans[i].Count!=2||
                    beginnings[i][0]<150||beginnings[i][0]>440||spans[i].Any(v=>v<850)||
                    beginnings[i][1]-beginnings[i][0]<1600||peers[i].Opacity>.01)bad++;
            }
        }
        Yes(bad==0,"a late dispatcher turn before the event cannot steal time from either flash");
    }
}
