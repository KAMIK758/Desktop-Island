using System.Windows;
using System.Windows.Media;

namespace Island;
internal partial class Notch
{
    async Task CheckEffects(CodexState work,MediaInfo song,Action<string> log){
        void Assert(bool ok,string what){if(!ok)throw new Exception(what);log("OK "+what);}
        void Redraw()=>Each(n=>{n.Draw(false);n.UpdateLayout();});
        bool Every(Func<Notch,bool> test)=>members.All(test);
        bool ColorIs(LightKind k)=>Every(n=>n.glint.Kind==k);
        Assert(edgeWatch.Interval.TotalMilliseconds==25&&tick.Interval.TotalMilliseconds==400&&hover.Interval.TotalMilliseconds==100,
            "Fixed 25 ms edge, 400 ms maintenance and 100 ms hover");
        var idle=work with{Status="暂无任务",Titles=[]};
        var waiting=work with{Status=CodexState.InputStatus};
        logic.Clear();prefs.Floating=true;
        Each(n=>{n.desktop=Desktop.Normal;n.peek=false;n.opened=false;n.Music(null);});
        ApplyCodex(work);Redraw();
        await Task.Delay(130);
        Assert(ColorIs(LightKind.Codex)&&Every(n=>(n.breathingLogo?.HasAnimatedProperties==true)==Animate),"Work enables breathing on visible icons");
        if(Animate){
            var values=new List<double>();
            for(int n=0;n<9;n++){values.Add(breathingLogo!.Opacity);await Task.Delay(96);}
            Assert(values.Max()-values.Min()>.025&&values.Min()>=.67&&values.Max()<=1,"Breathing cycle varies gently");
            Assert(Every(n=>Math.Abs(n.breathingLogo!.Opacity-breathingLogo!.Opacity)<.035),"Both screens breathe in phase");
        }
        ApplyCodex(waiting);Redraw();
        Assert(ColorIs(LightKind.Waiting)&&logic.Status?.Title==WaitTitle&&Every(n=>n.breathingLogo==null),"Input request switches to orange and stops breathing");
        var reminder=logic.Status;
        ApplyCodex(waiting with{Quota="剩余 80%"});
        Assert(ReferenceEquals(reminder,logic.Status),"Quota change never repeats input prompt");
        logic.Expire(Now+4100);Redraw();
        Assert(ColorIs(LightKind.Waiting)&&shape==Shape.Compact,"Orange remains after prompt timeout");
        var hues=new HashSet<Color>{glint.HueColor};
        logic.Remind(BreakType.Stretch,Now);Redraw();hues.Add(glint.HueColor);
        Assert(ColorIs(LightKind.Wellness),"Stretch warm yellow");
        logic.DismissBreak(BreakType.Stretch);logic.Remind(BreakType.Water,Now);Redraw();
        Assert(ColorIs(LightKind.Wellness),"Water warm yellow");
        Notify("倒计时结束","",3);Redraw();hues.Add(glint.HueColor);
        Assert(ColorIs(LightKind.Timer),"Countdown coral above reminders");
        logic.Chat("QQ · 测试","测试",Now);Redraw();hues.Add(glint.HueColor);
        Assert(ColorIs(LightKind.Notification),"Chat green overrides countdown and waiting");
        logic.Clear();ApplyCodex(work);Redraw();hues.Add(glint.HueColor);
        ApplyCodex(idle);Notify("普通通知","提示",2);Redraw();
        Assert(ColorIs(LightKind.Off),"Ordinary notification has no completion pulses");
        logic.Clear();
        Notify("微信 · 测试","提示",0);Notify("Codex 已回复","示例任务",4);Redraw();
        Assert(ColorIs(LightKind.Notification)&&logic.CompletionUntil==0&&logic.CompletionDueBy>Now,"Green holds both flashes until the rim is free");
        logic.Expire(Now+5100);Redraw();
        Assert(ColorIs(LightKind.Notification)&&logic.TaskDone==null,"Pending chat protects a deferred blue signal after the reply card");
        Acknowledge(ChatApp.WeChat);Redraw();
        Assert(ColorIs(LightKind.Completed)&&logic.CompletionDueBy==0&&logic.CompletionUntil>Now,"Acknowledge starts a shared two-flash sequence");
        Assert(Logic.CompletionMs==3600,"Two slower pulses occupy 3.6 seconds");
        logic.Expire(Now+1800);Redraw();
        Assert(ColorIs(LightKind.Completed),"Second half of the signal is still reserved");
        logic.Expire(Now+Logic.CompletionMs+100);Redraw();
        Assert(ColorIs(LightKind.Off)&&logic.CompletionUntil==0,"Deferred finish cannot repeat");
        logic.Clear();Notify("微信 · 测试","提示",0);Notify("Codex 已回复","示例任务",4);
        logic.Expire(Now+31000);Acknowledge(ChatApp.WeChat);Redraw();
        Assert(ColorIs(LightKind.Off)&&logic.CompletionDueBy==0,"No late pulse beyond the 30-second window");
        logic.Clear();Notify("倒计时结束","",3);Notify("Codex 已回复","示例任务",4);Mute();Mute();Redraw();
        Assert(ColorIs(LightKind.Off)&&logic.CompletionDueBy==0,"DND clears deferred flashes");
        logic.Clear();
        Notify("Codex 任务完成","测试",4);Redraw();hues.Add(glint.HueColor);
        Assert(ColorIs(LightKind.Completed)&&Every(n=>!n.glint.Moving)&&hues.Count==6,"Six distinct hues and static completion path");
        Assert(Every(n=>n.glint.CoreWidth>=2.9),"Wider blue rim on each screen");
        if(Animate){
            int peaks=0;bool bright=false;
            long since=0;
            var spans=new List<long>();
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while(watch.ElapsedMilliseconds<Logic.CompletionMs+50){
                bool lit=glint.Opacity>.58;
                if(lit&&!bright){peaks++;since=watch.ElapsedMilliseconds;}
                if(!lit&&bright)spans.Add(watch.ElapsedMilliseconds-since);
                bright=lit;
                await Task.Delay(22);
            }
            Assert(peaks==2&&!bright,"Completion flashes exactly twice, peaks="+peaks);
            Assert(spans.Count==2&&spans.All(m=>m>=850),"Sustained bright times in ms: "+string.Join(", ",spans));
        }
        logic.Expire(logic.CompletionUntil+1);Redraw();
        Assert(ColorIs(LightKind.Off)&&logic.TaskDone!=null,"Only the completion card remains after two pulses");
        logic.Clear();Redraw();
        ApplyCodex(waiting);ApplyCodex(work);Redraw();
        Assert(logic.Status==null&&ColorIs(LightKind.Codex),"Reply immediately dismisses stale input prompt");
        Each(n=>n.Music(song));Redraw();
        Assert(Every(n=>n.breathingLogo==null)&&ColorIs(LightKind.Codex),"Music keeps task light without hidden breathing");
        ApplyCodex(waiting);logic.Expire(Now+5000);Redraw();
        Assert(ColorIs(LightKind.Waiting)&&mode==Mode.Music,"Waiting remains visible over music");
        Mute();Redraw();Assert(ColorIs(LightKind.Off)&&Every(n=>!n.glint.Moving),"Do not disturb clears waiting effect");
        Mute();ApplyCodex(idle);
        Each(n=>n.Music(null));Redraw();
        if(Animate){
            ApplyCodex(idle with {Running=false});
            Assert(Every(n=>n.outgoing.Child!=null&&!n.outgoing.IsHitTestVisible),"Codex to weather has a non-interactive fade layer");
            await Task.Delay(55);
            Assert(outgoing.Opacity<1&&page.Opacity<1,"Old and new text have separate opacity curves");
            Each(n=>n.Music(song));
            await Task.Delay(290);
            Assert(Every(n=>n.outgoing.Child==null&&n.page.Opacity==1&&n.currentOutline==n.end),"Interrupted switch releases layers and settles");
            Each(n=>n.Music(null));Redraw();
            bool over=false;
            Open(View.Home);
            var samples=Enumerable.Range(0,201).Select(i=>SampleOutline(i/200d)).ToArray();
            Assert(samples.First()==start&&samples.Last()==end&&samples.All(x=>x.Round>=0&&x.Round<=1&&x.Visible==1),
                "Panel keeps a bounded outline and accurate endpoints");
            var apex=samples.Max(x=>x.Height);
            Assert(apex>end.Height&&apex<=end.Height+8.01&&samples.Count(x=>x.Height==apex)==1,"No clipped plateau on the spring");
            Assert(horizontal.Speed(0)==0&&vertical.Speed(0)==0&&vertical.Speed(1)==0,"Resting spring starts and ends with zero speed");
            for(int i=0;i<30;i++){await Task.Delay(14);over|=currentOutline.Height>end.Height+.05;}
            Assert(over&&currentOutline==end,"Small overshoot settles to exact home size");
            bool under=false;Collapse();
            for(int i=0;i<26;i++){await Task.Delay(14);under|=currentOutline.Height<end.Height-.05;}
            Assert(under&&currentOutline==end,"Collapse rebounds and settles");
            Open(View.Home);
            await Task.Delay(67);
            var reversing=currentOutline;
            var speed=vertical.Speed(sampledPhase);
            Collapse();
            Assert(start==reversing&&currentOutline==reversing&&speed>0&&vertical.Speed(0)>0,"Reversal inherits position and outward momentum");
            await Task.Delay(64);
            reversing=currentOutline;
            Open(View.Home);
            Assert(start==reversing&&currentOutline==reversing&&vertical.Speed(0)<0,"Second reversal continues the inward tangent");
            await Task.Delay(410);
            Assert(currentOutline==end&&page.Opacity==1&&pageOffset.Y==0&&outgoing.Child==null&&rimScale.ScaleX==1&&rimScale.ScaleY==1,
                "Rapid reversal restores crisp text and a neutral rim");
            Collapse();Redraw();
        }
        ApplyCodex(idle);Redraw();
        Assert(Every(n=>!n.glint.Moving&&n.breathingLogo==null&&n.outgoing.Child==null&&!n.page.HasAnimatedProperties),"Idle has no breathing, crossfade, or sweep");
    }
}
