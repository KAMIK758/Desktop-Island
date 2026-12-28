using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Collections.Generic;

static partial class Integration
{
    static async Task ParcelProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)return;
        int runs=0,early=0,wrong=0,stale=0;
        double lead=0,miss=0;
        var files=(List<string>)Member(Get(main,"shelf"),"Files");
        var views=CurrentWindows(main);
        var shelf=Enum.Parse(a.GetType("Island.View")!,"Shelf");
        var tools=Enum.Parse(a.GetType("Island.View")!,"Tools");
        foreach(bool pill in new[]{true,false})foreach(int count in new[]{1,8,13}){
            stage("calm",pill,true);
            files.Clear();
            foreach(var n in views){
                set(n,"opened",true);set(n,"peek",false);set(n,"view",shelf);set(n,"receivingDrop",true);
                Call(n,"Draw",false,false);n.UpdateLayout();
            }
            await RenderTurn(main,74);
            // Paths in the isolated report directory, no OS drag session,
            // file creation or modification of an actual shelf.
            for(int i=0;i<count;i++)files.Add(Path.Combine(root,$"本地样例-{i}.txt"));
            var results=new List<(Window n,Point point)>();
            var starts=new List<Point>();
            foreach(var n in views){
                set(n,"receivingDrop",false);Call(n,"Draw",true,false);n.UpdateLayout();
                var frame=(Grid)Get(n,"frame");
                var pt=new Point(frame.ActualWidth*.5+(count==1?46:-68),count==8?13:76);
                starts.Add(pt);Call(n,"FlyToShelf",pt);
            }
            await main.Dispatcher.InvokeAsync(()=>{
                for(int j=0;j<views.Length;j++){
                    var n=views[j];
                    var layer=(Canvas)Get(n,"dropFlight");var mark=(FrameworkElement)layer.Children[0];
                    var offset=((TransformGroup)mark.RenderTransform).Children.OfType<TranslateTransform>().Single();
                    Point point=new(offset.X+15.5,offset.Y+15.5);
                    Point finish=new((double)offset.GetAnimationBaseValue(TranslateTransform.XProperty)+15.5,
                        (double)offset.GetAnimationBaseValue(TranslateTransform.YProperty)+15.5);
                    double error=(point-starts[j]).Length;
                    if(error>3||mark.Opacity<.95||mark.RenderTransform.Value.M11<.78)early++;
                    lead=Math.Max(lead,error);
                    results.Add((n,finish));
                    if(layer.IsHitTestVisible)stale++;
                    runs++;
                }
            },DispatcherPriority.Loaded);
            if(count==13)foreach(var n in views){set(n,"view",tools);Call(n,"Draw",true,false);n.UpdateLayout();}
            await RenderTurn(main,578);
            foreach(var (n,finish) in results){
                if(Get(n,"dropFlight")!=null)stale++;
                if(count==13)continue;
                var badge=(TextBlock)Get(n,"shelfBadge");
                Point end=badge.TranslatePoint(new Point(badge.ActualWidth*.5,badge.ActualHeight*.5),(Grid)Get(n,"frame"));
                double error=(finish-end).Length;
                if(error>.9)wrong++;
                miss=Math.Max(error,miss);
                Log($"SHELF count={count} planned={finish} actual={end} distance={error:F2}");
            }
        }
        files.Clear();
        Log($"PARCEL flights={runs} early={early} jump={lead:F3} wrong={wrong} miss={miss:F3} residues={stale}");
        Yes(runs>0&&early+wrong==0,"start at the pointer and land at the final moving shelf badge");
        Yes(stale==0,"decorations ignore hits and are removed at rest or when the page changes");
    }
}
