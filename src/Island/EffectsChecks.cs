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
        static IEnumerable<string> VisibleLines(DependencyObject node){
            if(node is System.Windows.Controls.TextBlock line)yield return line.Text;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                foreach(var label in VisibleLines(VisualTreeHelper.GetChild(node,i)))yield return label;
        }
        bool Leads(string first,string earlier)=>Every(n=>{
            var lines=VisibleLines(n.notices).ToList();
            return lines.IndexOf(first)>=0&&lines.IndexOf(first)<lines.IndexOf(earlier);
        });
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
        Assert(ColorIs(LightKind.Timer),"New countdown takes over an older reminder");
        logic.Chat("QQ · 测试","测试",Now);Redraw();hues.Add(glint.HueColor);
        Assert(ColorIs(LightKind.Notification),"New chat takes over an older countdown");
        logic.Clear();ApplyCodex(work);Redraw();hues.Add(glint.HueColor);
        ApplyCodex(idle);Notify("普通通知","提示",2);Redraw();
        Assert(ColorIs(LightKind.Off),"Ordinary notification has no completion pulses");
        logic.Clear();
        Notify("微信 · 测试","提示",0);Notify("Codex 任务完成","示例任务",4);Redraw();
        Assert(ColorIs(LightKind.Completed)&&logic.CompletionUntil>Now&&Leads("Codex 任务完成","测试"),
            "Newest completion immediately leads active WeChat on both displays");
        Assert(Logic.CompletionMs==3600,"Two slower pulses occupy 3.6 seconds");
        var blueEnd=logic.CompletionUntil;
        Notify("QQ · 测试二","提示",0);Redraw();
        Assert(ColorIs(LightKind.Notification)&&Leads("测试二","Codex 任务完成"),"A later QQ card takes over blue immediately");
        Acknowledge(ChatApp.QQ);Redraw();
        Assert(ColorIs(LightKind.Completed)&&logic.CompletionUntil==blueEnd,"Quick acknowledgement keeps the same blue deadline");
        logic.Expire(Now+1800);Redraw();
        Assert(ColorIs(LightKind.Completed),"Second half of the signal is still reserved");
        logic.Expire(Now+4200);Redraw();
        Assert(ColorIs(LightKind.Notification)&&logic.CompletionUntil==0,"Earlier chat returns after the newer completion card");
        logic.Expire(Now+5100);Redraw();
        Assert(logic.Pending.Contains(ChatApp.WeChat)&&ColorIs(LightKind.Notification),"Unread marker survives a newer event");
        ApplyCodex(waiting);Redraw();
        Assert(ColorIs(LightKind.Waiting),"New orange prompt takes over an unread chat");
        logic.Expire(Now+4100);Redraw();
        Assert(ColorIs(LightKind.Waiting),"Newer unresolved prompt stays orange after the card closes");
        ApplyCodex(idle);Redraw();
        Assert(ColorIs(LightKind.Notification),"Older unread indicator resumes after input clears");
        Notify("Codex 任务完成","示例任务",4);Redraw();
        Assert(ColorIs(LightKind.Completed),"Pending chat never delays a new pair of flashes");
        logic.Expire(Now+5100);Redraw();Acknowledge(ChatApp.WeChat);Redraw();
        Assert(ColorIs(LightKind.Off)&&logic.CompletionUntil==0,"Reading a chat never replays expired blue");
        foreach(bool capsule in new[]{false,true}){
            prefs.Floating=capsule;
            logic.Clear();
            var instant=Now;
            logic.Chat("QQ · 前一条","正文",instant);logic.PauseChats(true,instant);
            logic.Notify("倒计时结束","",3,instant);Redraw();
            Assert(ColorIs(LightKind.Timer)&&Leads("倒计时结束","前一条"),"Same tick timer overtakes paused QQ, capsule="+capsule);
            logic.Remind(BreakType.Water,instant);Redraw();
            Assert(ColorIs(LightKind.Wellness)&&Leads("休息一下，喝点水","倒计时结束"),"New water reminder overtakes timer");
            logic.Chat("QQ · 前一条","第二条",instant);Redraw();
            Assert(ColorIs(LightKind.Notification)&&logic.Message?.Count==2&&Leads("前一条","休息一下，喝点水"),"Real merged chat becomes newest");
            var old=logic.Chat("微信 · 有新消息","",instant,generic:true);
            logic.Notify("Codex 任务完成","完成",4,instant);
            logic.Chat("微信 · 补充","正文",instant,replace:old);Redraw();
            Assert(ColorIs(LightKind.Completed)&&Leads("Codex 任务完成","补充"),"Late chat details keep original priority");
            logic.Expire(instant+4400);Redraw();
            Assert(ColorIs(LightKind.Notification)&&logic.Paused,"Paused chat restored on expiry");
            logic.Opened(ChatApp.QQ);logic.Opened(ChatApp.WeChat);Redraw();
            Assert(ColorIs(LightKind.Wellness),"Resume latest remaining wellness reminder");
            logic.Expire(instant+9500);Redraw();
            Assert(ColorIs(LightKind.Off),"No stale priority after all cards expire");
        }
        logic.Clear();Notify("倒计时结束","",3);Notify("Codex 任务完成","示例任务",4);Mute();Mute();Redraw();
        Assert(ColorIs(LightKind.Off)&&logic.CompletionUntil==0,"DND clears active flashes");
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
        Assert(Every(n=>n.musicQuotaText!=null&&(n.breathingLogo?.HasAnimatedProperties==true)==Animate)&&ColorIs(LightKind.Codex),"Music keeps task light and the visible ChatGPT icon breathes");
        if(Animate){
            peek=true;Draw();UpdateLayout();
            await Task.Delay(44);
            Assert(songLinks.Count==3&&songLinks.All(pair=>{
                var a=RelativeBox(pair.Before);var b=RelativeBox(pair.After);
                return Math.Abs(a.X-b.X)<.7&&Math.Abs(a.Y-b.Y)<.7&&Math.Abs(a.Height-b.Height)<.7;
            }),"Cover, track and waveform are aligned during the crossfade");
            Assert(songEntering.Count>0&&songLeaving.Count>0&&
                (songLeaving.All(e=>e.Opacity==0)||songEntering.All(e=>e.Opacity==0)),
                "Incoming and outgoing details never occupy the same frame");
            Collapse();await Task.Delay(390);
            Assert(songLinks.Count==0&&songEntering.Count==0&&songLeaving.Count==0&&songArranged==null&&
                musicQuotaText?.IsVisible==true&&musicQuotaText.Opacity==1,"No lingering motion transforms or hidden quota after collapse");
        }
        prefs.MusicQuota=false;Redraw();
        Assert(Every(n=>n.breathingLogo==null&&n.musicQuotaText==null)&&ColorIs(LightKind.Codex),"Music-only mode keeps task light without hidden breathing");
        prefs.MusicQuota=true;Redraw();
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
            Assert(outgoing.Opacity+page.Opacity>.46,"Text crossfade avoids an almost blank frame");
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
            var longFall=new SpringAxis(352,43,322,.568,4.35,0);
            double worstStep=Enumerable.Range(1,66).Max(i=>Math.Abs(longFall.At(i/66d)-longFall.At((i-1)/66d)));
            Assert(worstStep<15.5,$"Long collapse spreads travel across frames. Largest uniform step={worstStep:F2}");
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
