using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

static partial class Integration
{
    static async Task WheelProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var screens=CurrentWindows(main);
        var make=main.GetType().GetMethod("Scroll",BindingFlags.Static|BindingFlags.NonPublic)!;
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast||SystemParameters.WheelScrollLines==0){
            Log("Wheel animation disabled by the system; retained native behavior.");return;
        }
        int frames=0,taps=0,moves=0,backward=0,clamps=0,loose=0;
        double lag=0,peak=0,drift=0,final=0;
        foreach(bool floating in new[]{false,true}){
            stage("work",floating,true);
            var lists=new List<ScrollViewer>();
            foreach(var n in screens){
                set(n,"view",Enum.Parse(a.GetType("Island.View")!,"Tools"));
                set(n,"opened",true);Call(n,"Draw",false,false);
                var rows=new StackPanel();
                for(int j=0;j<71;j++)rows.Children.Add(new Border{Height=38,Background=(j&1)==0?Brushes.SlateGray:Brushes.Navy,Child=new TextBlock{Text="样例 "+j}});
                var list=(ScrollViewer)make.Invoke(null,new object[]{rows,150d})!;
                list.Width=251;
                ((Border)Get(n,"page")).Child=list;lists.Add(list);
                n.UpdateLayout();
            }
            await RenderTurn(main,125);
            Yes(lists.All(s=>s.ScrollableHeight>2000),"long synthetic scroll fixtures");
            void Send(int delta){
                foreach(var s in lists){
                    var input=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta){RoutedEvent=Mouse.MouseWheelEvent,Source=s};
                    s.RaiseEvent(input);taps++;
                }
            }
            void Offset(double goal){
                foreach(var s in lists)final=Math.Max(final,Math.Abs(s.VerticalOffset-Math.Clamp(goal,0,s.ScrollableHeight)));
            }
            var before=new double[lists.Count];
            async Task Stream(int delta,int count,int perFrame){
                double unit=-delta*.4*perFrame;
                for(int k=0;k<lists.Count;k++)before[k]=lists[k].VerticalOffset;
                double entry=before[0];var sw=Stopwatch.StartNew();
                var tcs=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                int i=0;
                void Frame(object? sender,EventArgs e){
                    int cursor=i++;
                    if(cursor>=count){tcs.TrySetResult();return;}
                    if(Keyboard.Modifiers!=ModifierKeys.None||Mouse.Captured!=null){tcs.TrySetException(new InvalidOperationException("Fixture needs a neutral local modifier state."));return;}
                    for(int k=0;k<lists.Count;k++){
                        double at=lists[k].VerticalOffset;
                        double step=at-before[k];
                        if(Math.Abs(step)>.04)moves++;
                        if(step*unit<-.04)backward++;
                        if(at<0||at>lists[k].ScrollableHeight)clamps++;
                        if(Math.Abs(unit)<20)peak=Math.Max(peak,Math.Abs(step));
                        before[k]=at;
                    }
                    frames+=lists.Count;
                    for(int j=0;j<perFrame;j++)Send(delta);
                }
                CompositionTarget.Rendering+=Frame;
                try{await tcs.Task.WaitAsync(TimeSpan.FromSeconds(8));}
                finally{CompositionTarget.Rendering-=Frame;}
                double goal=entry+count*unit;
                double trailing=Math.Abs(goal-lists[0].VerticalOffset);
                if(Math.Abs(unit)<20)lag=Math.Max(lag,trailing/Math.Abs(goal-entry));
                Log(FormattableString.Invariant($"STREAM frames={count} ms={sw.Elapsed.TotalMilliseconds:F1} unit={unit:F2} landed={lists[0].VerticalOffset-entry:F2} target={goal-entry:F2} backlog={trailing:F2}"));
                await Task.Delay(282);Offset(goal);
            }
            // Many small deltas before a composition pass must not continually
            // restart an unpainted easing curve or lose a partial line.
            await Stream(-5,54,2);
            await Stream(-3,49,4);
            await Stream(4,52,3);
            double entry=lists[0].VerticalOffset;
            Send(-120);await Task.Delay(43);Send(-120);await Task.Delay(23);Send(-120);
            await Task.Delay(261);Offset(entry+144);
            Send(-120);await Task.Delay(69);var pivot=lists.Select(list=>list.VerticalOffset).ToArray();
            Send(120);await Task.Delay(267);
            for(int k=0;k<lists.Count;k++)final=Math.Max(final,Math.Abs(lists[k].VerticalOffset-(pivot[k]-48)));
            Send(-120);await Task.Delay(49);
            foreach(var s in lists)s.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                RoutedEvent=Mouse.PreviewMouseDownEvent,Source=s});
            await Task.Delay(39);var stop=lists.Select(s=>s.VerticalOffset).ToArray();
            await Task.Delay(209);
            for(int k=0;k<lists.Count;k++)drift=Math.Max(drift,Math.Abs(stop[k]-lists[k].VerticalOffset));
            Send(-16000);await Task.Delay(269);Offset(1e6);
            Send(16000);await Task.Delay(269);Offset(0);
            Send(-120);await Task.Delay(34);
            foreach(var n in screens){((Border)Get(n,"page")).Child=null;n.UpdateLayout();}
            await Task.Delay(108);
            foreach(var s in lists)if((bool)Get(s,"running")||s.IsLoaded)loose++;
        }
        Log(FormattableString.Invariant($"WHEEL deltas={taps} frames={frames} advanced={moves} reverse={backward} outside={clamps} tail={lag:P1} largestStep={peak:F2} drift={drift:F4} error={final:F4} retained={loose}"));
        Yes(lag<.32&&moves>frames*.66,"small deltas advance immediately without a long tail");
        Yes(backward==0&&clamps==0&&final<.1,"direction, end stops, and exact wheel distance");
        Yes(drift<.1&&loose==0,"a pointer press or a detached list stops the gesture");
    }
}
