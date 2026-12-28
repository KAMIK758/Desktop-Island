using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Reflection;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

static partial class Integration
{
    // Local actions only. Neither clipboard history, app shortcuts nor a
    // system media session are connected to this fixture.
    static async Task InputLife(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var peers=CurrentWindows(main);
        var prefs=Get(main,"prefs");
        prefs.GetType().GetProperty("WheelReturn",Access)!.SetValue(prefs,false);
        prefs.GetType().GetProperty("Launch",Access)!.SetValue(prefs,Enumerable.Range(1,11).Select(i=>"例子"+i).ToList());
        var history=new List<(string tag,WeakReference old)>();
        int total=0,waiting=0,heldPeak=0,flows=0,hovering=0;
        var logic=Get(main,"logic");
        const int rounds=26;
        var choices=new[]{"Home","Tools","Settings","Clipboard","Shelf"};
        var order=new[]{"peek","player","apps","more","player","apps","Home","Tools","Clipboard","Shelf","Clipboard","Tools","Settings","close"};
        var tabs=choices.ToDictionary(k=>k,k=>Enum.Parse(a.GetType("Island.View")!,k));
        [MethodImpl(MethodImplOptions.NoInlining)]
        void Act(Window n,string which,string last){
            var page=(Border)Get(n,"page");
            if(page.Child is {} was)history.Add((last,new WeakReference(was)));
            if(which=="more"){
                var next=DescendantButtons(page).Single(b=>AutomationProperties.GetName(b)=="下一页");
                next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }else if(which=="player"||which=="apps"){
                Call(n,"SwitchHoverView",which=="player"?-120:120,new Point(n.Width*.5,27));
            }else if(which=="close"){
                Call(n,"Collapse");
            }else{
                set(n,"peek",which=="peek");set(n,"opened",which!="peek");
                set(n,"view",tabs[which=="peek"?"Home":which]);
                set(n,"clipboard",which=="Clipboard"?Enumerable.Repeat("模拟记录",9).ToArray():Array.Empty<string>());
                Call(n,"Draw",true,false);
            }
            n.UpdateLayout();
            if(which is "player" or "Tools" or "apps"){
                var key=DescendantButtons(page).FirstOrDefault(b=>b.IsEnabled&&b.IsVisible&&b.ActualWidth>10);
                if(key!=null){
                    key.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){
                        RoutedEvent=Mouse.MouseEnterEvent,Source=key});hovering++;
                }
            }
            if(which=="peek")Call(n,"ShowChoiceFeedback",true);
            total++;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        void Roll(Window n){
            var page=(Border)Get(n,"page");
            {
                var scroll=(ScrollViewer)((StackPanel)((StackPanel)page.Child).Children[2]).Children[0];
                if(!scroll.IsLoaded||scroll.ScrollableHeight<20)return;
                scroll.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,-120){
                    RoutedEvent=Mouse.MouseWheelEvent,Source=scroll});flows++;
                history.Add(("active-wheel",new WeakReference(scroll)));
            }

        }
        async Task Finish(int round){
            await Task.Delay(708);
            foreach(var n in peers){
                var owner=n.GetType();
                if(!Get(n,"currentOutline").Equals(Get(n,"end"))||((Border)Get(n,"outgoing")).Child!=null||
                    !((FrameworkElement)Get(n,"shell")).ClipToBounds||((FrameworkElement)Get(n,"page")).Clip!=null||
                    new[]{"footer","pageBoundary","navigationRail","previewLead","previewKeys","previewCaption","recordArranged","previewBody","favoriteCells","favoriteList"}
                        .Any(key=>owner.GetField(key,Access)?.GetValue(n)!=null))waiting++;
            }
            for(int k=0;k<3;k++){
                GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
                await Task.Delay(82);
            }
            var alive=history.Count(x=>x.old.IsAlive);
            heldPeak=Math.Max(heldPeak,alive);
            var names=string.Join(" ",history.Where(x=>x.old.IsAlive).GroupBy(t=>t.tag).Select(g=>$"{g.Key}:{g.Count()}"));
            Log($"INPUT round={round} events={total} recorded={history.Count} retained={alive} {names}");
        }
        for(int round=0;round<rounds;round++){
            stage("duet",round%2==0,true);
            string tag="begin";
            foreach(var key in order){
                foreach(var n in peers)Act(n,key,tag);
                if(key=="Shelf")Call(main,"Notify","演示提醒","",3);
                if(key=="Tools")Call(logic,"Clear");
                tag=key;await Task.Delay(14+(total*31+round*7)%47);
                if(key=="Clipboard")foreach(var n in peers)Roll(n);
            }
            if((round+1)%7==0||round==rounds-1)await Finish(round+1);
        }
        Log($"INPUT actions={total} wheel={flows} hover={hovering} delayed={waiting} heldPeak={heldPeak}");
        Yes(total==peers.Length*rounds*order.Length&&flows>40&&hovering>110,"combined gestures and page refreshes finish on every display");
        Yes(heldPeak==0&&waiting==0,"no detached buttons, scroll handlers, footer or menus survive the interaction run");
    }
}
