using System;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

static partial class Integration
{
    static async Task QuickExchangeProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)return;
        int jumps=0,count=0,invalid=0,ghost=0;
        double peak=0,low=1;
        foreach(bool pill in new[]{true,false})foreach(string kind in new[]{"calm","sky","duet","work"}){
            stage(kind,pill,true);await RenderTurn(main,80);
            int j=0;
            foreach(int ms in new[]{51,72,116,39,62,44,15,113,174,415}){
                bool enter=(++j&1)==1;
                foreach(var n in CurrentWindows(main)){
                    var page=(Border)Get(n,"page");var departing=(Border)Get(n,"outgoing");
                    // These overviews have a single visible text run. Preserve
                    // the two measured levels, including overlap of the parents.
                    double a0=page.Opacity,b0=departing.Child==null?0:departing.Opacity;
                    set(n,"peek",enter);Call(n,"Draw",true,false);n.UpdateLayout();
                    if(departing.Child==null){invalid++;continue;}
                    double error=Math.Max(Math.Abs(departing.Opacity-a0),Math.Abs(page.Opacity-b0));
                    if(error>.005)jumps++;
                    peak=Math.Max(peak,error);count++;
                    low=Math.Min(low,Math.Max(departing.Opacity,page.Opacity));
                    if(departing.IsHitTestVisible||!page.IsHitTestVisible)ghost++;
                }
                await RenderTurn(main,ms);
            }
            foreach(var n in CurrentWindows(main)){
                var page=(Border)Get(n,"page");var departing=(Border)Get(n,"outgoing");
                if(departing.Child!=null||page.Opacity!=1||page.HasAnimatedProperties)ghost++;
            }
        }
        Log($"CROSS steps={count} doublePaint={jumps} peak={peak:F4} floor={low:F3} invalid={invalid} residue={ghost}");
        Yes(count>0&&invalid==0&&jumps==0&&low>.78,"rapid reversal preserves both visible opacity levels before the next tick");
        Yes(ghost==0,"only the new page accepts hits and the old tree is released");
    }
}
