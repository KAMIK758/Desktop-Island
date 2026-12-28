using System;
using System.Collections.Generic;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Linq;

static partial class Integration
{
    static async Task MediaLife(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var peers=CurrentWindows(main);
        var player=Enum.Parse(main.GetType().GetNestedType("HoverView",BindingFlags.NonPublic)!,"Player");
        var images=new[]{CoverScene(false),CoverScene(true)};
        int frames=0,retained=0,invalid=0,extra=0,peak=0,ends=0;
        var references=new List<WeakReference>();
        [MethodImpl(MethodImplOptions.NoInlining)]
        void Go(Window n,int i,int round){
            var page=(FrameworkElement)Get(n,"page");
            foreach(var letter in Nodes(page).OfType<TextBlock>().Where(t=>t.Text.StartsWith("样例")))references.Add(new(letter));
            string song="样例"+(i%3==1?new string('山',24):"新曲")+i;
            bool play=i%21 is not (11 or 12);
            Call(n,"ExpectTrack",((i+round)%5)<2?-1:1,"");
            void Push(ImageSource? art){
                var m=Activator.CreateInstance(a.GetType("Island.MediaInfo")!,song,"歌手"+i,play,TimeSpan.FromSeconds(i),
                    TimeSpan.FromSeconds(120+i),true,true,true,art)!;
                Call(n,"Music",m);n.UpdateLayout();frames++;
                int keys=DescendantButtons(page).Count(b=>AutomationProperties.GetName(b)=="打开播放应用");
                // The paused overview intentionally returns to Codex. The
                // dedicated player keeps the same shortcut while paused.
                if(keys!=(play||round%3!=0?1:0))extra++;
            }
            Push(images[i%2]);
            if(i%2==0)Push(images[(i+1)%2]);
            if(i%4==0)Push(null);
            if(i%5==0)Push(images[i%2]);
            var lanes=(IList)Get(n,"trackSlides");
            if(lanes.Count>3)invalid++;
            foreach(var item in lanes){
                var fields=(ITuple)item;
                var ghost=(Canvas)fields[2]!;
                references.Add(new(ghost));
                peak=Math.Max(peak,ghost.Children.Count);
                if(ghost.Children.OfType<FrameworkElement>().Any(b=>!double.IsFinite(b.Width)||b.Width<0))invalid++;
            }
        }
        foreach(int round in Enumerable.Range(0,6)){
            stage("duet",round%2==0,true);
            foreach(var n in peers){
                set(n,"peek",true);
                if(round%3!=0)set(n,"hoverView",player);
                Call(n,"Draw",false,false);n.UpdateLayout();
            }
            await Task.Delay(290);
            for(int i=0;i<48;i++){
                foreach(var n in peers)Go(n,i,round);
                if(round>0&&i%4!=1)await Task.Delay((i*19+round*3)%47+4);
            }
            await Task.Delay(466);
            foreach(var n in peers)if(((IList)Get(n,"trackSlides")).Count!=0)ends++;
            stage("calm",true,true);
            await Task.Delay(380);
            for(int k=0;k<3;k++){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();await Task.Delay(59);}
            var remain=references.Count(r=>r.IsAlive);
            Log($"BATCH {round} samples={references.Count} alive={remain}");
            if(round==5)retained=remain;
        }
        Log($"MEDIA updates={frames} references={references.Count} retained={retained} perLanePeak={peak} limits={invalid} shortcuts={extra} unfinished={ends}");
        Yes(frames>=500&&extra==0&&invalid==0&&peak<=12&&ends==0,"two source events and three lanes stay bounded on reversal");
        Yes(retained==0,"old song layers and text are released");
    }
}
