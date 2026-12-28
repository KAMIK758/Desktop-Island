using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

static partial class Integration
{
    // Keep only weak references to content that has been replaced. A long
    // series exercises the first-frame hook and the deferred layout handler
    // as well as the visible transition. GC is requested only by this test.
    static async Task ChurnProbe(Window main,StormSetup options,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var peers=CurrentWindows(main);
        var records=new List<(string Action,WeakReference Old)>();
        var logic=Get(main,"logic");
        int jumps=0,total=0,leftovers=0,shortcuts=0,high=0;
        bool[] observed=new bool[peers.Length];
        [MethodImpl(MethodImplOptions.NoInlining)]
        void Redraw(Window n,bool hover,bool opened,object view,string action){
            var host=(Border)Get(n,"page");
            if(host.Child!=null)records.Add((action,new WeakReference(host.Child)));
            set(n,"peek",hover);set(n,"opened",opened);set(n,"view",view);
            var previous=Get(n,"currentOutline");
            Call(n,"Draw",true,false);
            if(!previous.Equals(Get(n,"currentOutline")))jumps++;
            n.UpdateLayout();
            if(((Border)Get(n,"outgoing")).IsHitTestVisible)shortcuts++;
            total++;
        }
        async Task CheckLife(int round){
            await Task.Delay(520);
            foreach(var n in peers){
                if(Get(n,"currentOutline").Equals(Get(n,"end"))&&
                    !(bool)Get(n,"awaitingFirstRender")&&((IList)Get(n,"songLinks")).Count==0&&
                    ((IList)Get(n,"revealing")).Count==0&&((IList)Get(n,"retiring")).Count==0&&
                    n.GetType().GetField("songArranged",Access)!.GetValue(n)==null&&
                    ((Border)Get(n,"outgoing")).Child==null&&((Border)Get(n,"page")).Opacity==1&&
                    ((FrameworkElement)Get(n,"shell")).ClipToBounds)
                    observed[Array.IndexOf(peers,n)]=true;
                else leftovers++;
            }
            await Task.Delay(248);
            for(int i=0;i<3;i++){
                GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
                await Task.Delay(85);
            }
            int held=records.Count(r=>r.Old.IsAlive);
            high=Math.Max(high,held);
            var names=string.Join(" ",records.Where(r=>r.Old.IsAlive).GroupBy(i=>i.Action).Select(g=>g.Key+"="+g.Count()));
            Log($"LIFE round={round} strokes={total} detached={records.Count} alive={held} {names}");
        }
        for(int round=0;round<options.Rounds;round++){
            stage(new[]{"duet","work","sky","calm","song"}[round%5],round%2==0,true);
            for(int step=0;step<5;step++){
                var sequence=new[]{
                    (true,false,options.Home,"hover"),
                    (false,true,options.Home,"open"),
                    (false,false,options.Home,"dismiss"),
                    (true,false,options.Home,"return"),
                    (false,true,options.Home,"expand"),
                    (false,true,options.Settings,"settings"),
                    (false,false,options.Home,"back")};
                foreach(var (peek,panel,page,name) in sequence){
                    foreach(var w in peers)Redraw(w,peek,panel,page,name);
                    await Task.Delay(17+(round*19+step*17+total*7)%77);
                }
            }
            Call(logic,"Clear");
            if(round%5==4||round==options.Rounds-1)await CheckLife(round+1);
        }
        Log($"BURST actions={total} reversalsSnapped={jumps} leftover={leftovers} ghostHits={shortcuts} retainedPeak={high}");
        Yes(total==peers.Length*options.Rounds*35&&observed.All(x=>x),"both displays finish the whole series");
        Yes(jumps==0&&leftovers==0&&shortcuts==0,"no flashback, old hit target, hook or partial geometry");
        Yes(high==0,"retired content is released after the transition");
    }
    readonly record struct StormSetup(object Home,object Settings,int Rounds);
}
