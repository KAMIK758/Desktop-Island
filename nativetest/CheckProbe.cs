using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

static partial class Integration
{
    // Only render the 16 DIP indicator into a detached target. No desktop,
    // task contents or application screenshot is used here.
    static Task CheckProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)return Task.CompletedTask;
        var logic=Get(main,"logic");
        int samples=0,bad=0;
        int Ink(ImageSource source){
            var drawing=new DrawingVisual();
            using(var dc=drawing.RenderOpen())dc.DrawImage(source,new Rect(0,0,16,16));
            var bmp=new RenderTargetBitmap(96,96,576,576,PixelFormats.Pbgra32);
            var bytes=new byte[96*96*4];bmp.Render(drawing);bmp.CopyPixels(bytes,384,0);
            int ink=0;
            for(int i=1;i<bytes.Length;i+=4)if(bytes[i]>=162)ink++;
            return ink;
        }
        foreach(bool pill in new[]{true,false}){
            stage("calm",pill,true);
            long now=Environment.TickCount64;
            Call(logic,"Notify","Codex 任务完成","本地演示",4,now-3350);
            foreach(var n in CurrentWindows(main)){Call(n,"Draw",true,true);n.UpdateLayout();}
            Call(logic,"Expire",now+278);
            foreach(var n in CurrentWindows(main)){
                var values=new List<int>();
                foreach(int age in new[]{0,40,80,120,168,220,285,360}){
                    set(n,"checkAt",Environment.TickCount64-age);
                    var badge=(Image)Call(n,"CompletionBadge")!;
                    values.Add(Ink(badge.Source));samples++;
                }
                Log($"TICK pill={pill} growth={string.Join(",",values)}");
                if(values.Last()<250||values[0]>values.Last()*.23||values.Distinct().Count()<4||
                   values.Zip(values.Skip(1),(x,y)=>y+4<x).Any(k=>k)||values[^1]!=values[^2])bad++;
            }
        }
        Log($"CHECK raster={samples} invalid={bad}");
        Yes(samples>0&&bad==0,"check is written once, grows monotonically and stays complete on rebuild");
        return Task.CompletedTask;
    }

    static async Task ReactionProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)return;
        int events=0,flash=0,stale=0;
        double worst=0,depth=0;
        foreach(bool pill in new[]{true,false}){
            stage("peek",pill,true);
            await RenderTurn(main,320);
            var targets=CurrentWindows(main).Select(n=>DescendantButtons(n).First(b=>AutomationProperties.GetAutomationId(b)=="RegionSnip")).ToArray();
            foreach(string eventName in new[]{"enter","down","up","leave","enter","down","leave","up"}){
                foreach(var b in targets){
                    var ink=(FrameworkElement)b.Content;
                    var pose=ink.RenderTransform.Value;
                    depth=Math.Max(depth,Math.Abs(1-pose.M11));
                    if(eventName is "enter" or "leave")b.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){
                        RoutedEvent=eventName=="enter"?Mouse.MouseEnterEvent:Mouse.MouseLeaveEvent,Source=b});
                    else b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                        RoutedEvent=eventName=="down"?UIElement.PreviewMouseLeftButtonDownEvent:UIElement.PreviewMouseLeftButtonUpEvent,Source=b});
                    var after=ink.RenderTransform.Value;
                    double change=Math.Abs(pose.OffsetY-after.OffsetY)+Math.Abs(pose.M11-after.M11)+Math.Abs(pose.M22-after.M22);
                    if(change>.002)flash++;
                    worst=Math.Max(worst,change);events++;
                }
                await RenderTurn(main,eventName=="down"?18:79);
            }
            await RenderTurn(main,295);
            foreach(var b in targets){
                var ink=(FrameworkElement)b.Content;
                if(!ink.RenderTransform.Value.IsIdentity||!b.RenderTransform.Value.IsIdentity)stale++;
            }
        }
        Log($"REACT retargets={events} flash={flash} peak={worst:F3} stale={stale} depth={depth:F3}");
        Yes(depth>.045&&events>0&&flash+stale==0,"quick press, interrupted hover and exit continue from the last visible state");
    }
}
