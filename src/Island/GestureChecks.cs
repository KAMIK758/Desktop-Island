using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Island;

internal partial class Notch
{
    // Exercise rendered controls on each monitor without activating a real application.
    async Task CheckGestures(CodexState sample,MediaInfo music,string dir,Action<string> log){
        var failures=new List<string>();
        void Expect(bool ok,string name){
            log((ok?"OK ":"FAIL ")+name);
            if(!ok)failures.Add(name);
        }
        await Task.Delay(210);
        prefs.Body=prefs.Floating=true;
        var stamp=DateTimeOffset.Now;
        var idle=sample with{Status="暂无任务",Titles=[],Quota="上次 · 本周剩余 89%",
            QuotaDetail="本周剩余 89% · 01/03 11:10 重置\n上次记录 · 12/27 12:59 · 等待刷新",QuotaReset=stamp.AddDays(3)};
        var active=sample with{Titles=["核对零件尺寸"],Quota="5 小时剩余 87%",WeekQuota="本周剩余 54%",
            QuotaReset=stamp.AddHours(2),WeekReset=stamp.AddDays(2),Activities=[new("正在执行",stamp.AddMinutes(-15))]};
        music=music with{CanSeek=true,SourceAppId="Island.Test"};
        foreach(var n in members.ToArray()){
            log($"Display {n.display?.DeviceName} DPI={GetDpiForWindow(n.handle)}");
            void Redraw(){n.Draw(false);n.UpdateLayout();}
            bool Has(DependencyObject root,string value)=>TestTree(root).OfType<TextBlock>().Any(t=>t.Text.Contains(value));
            Button? ButtonNamed(string label)=>TestTree(n.page).OfType<Button>().FirstOrDefault(b=>AutomationProperties.GetName(b)==label);
            bool Wheel(int delta){var done=n.SwitchHoverView(delta,new Point(n.Width/2,35));n.UpdateLayout();return done;}
            void Shot(string id){
                n.UpdateLayout();
                double w=n.shell.ActualWidth,h=n.shell.ActualHeight+16;
                var origin=n.shell.TranslatePoint(default,n);
                var dv=new DrawingVisual();
                using(var dc=dv.RenderOpen()){
                    var bounds=new Rect(0,0,w,h);
                    dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(148,175,196),Color.FromRgb(241,199,170),26),null,bounds);
                    dc.DrawRectangle(new VisualBrush((Visual)n.Content){Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.Absolute,
                        Viewbox=new Rect(origin.X,origin.Y-7,w,h)},null,bounds);
                }
                var buffer=new RenderTargetBitmap((int)Math.Ceiling(w*2),(int)Math.Ceiling(h*2),192,192,PixelFormats.Pbgra32);
                buffer.Render(dv);
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(buffer));
                using var file=File.Create(System.IO.Path.Combine(dir,id+"-"+GetDpiForWindow(n.handle)+".png"));png.Save(file);
            }
            Logic logic=n.logic;
            logic.Clear();n.desktop=Desktop.Normal;n.Agent(idle);n.Music(music with{Playing=false});
            n.Open(View.Home);Redraw();
            Expect(Has(n.page,idle.Quota)&&!Has(n.page,"上次记录")&&!Has(n.page,"重置")&&!Has(n.page,"等待刷新"),
                "Idle panel hides the entire duplicate block");
            Shot("compact-panel");
            var title=TestTree(n.page).OfType<TextBlock>().First(t=>t.Text==n.TaskLabel);
            var pauseRow=ButtonNamed("打开音乐播放器")!;
            double gap=pauseRow.TranslatePoint(default,n.page).Y-title.TranslatePoint(default,n.page).Y-title.ActualHeight;
            Expect(gap>=0&&gap<20,"Removing the block leaves no empty gap");
            n.Agent(active);Redraw();
            var quota=TestTree(n.page).OfType<TextBlock>().First(t=>t.Text==active.Quota);
            Expect(quota.ToolTip!=null&&ButtonNamed("打开 ChatGPT")?.ToolTip!=null,"Quota and task details available on demand");
            var qt=(ToolTip)quota.ToolTip!;
            var tt=(ToolTip)ButtonNamed("打开 ChatGPT")!.ToolTip;
            qt.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.ToolTip.OpenedEvent));tt.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.ToolTip.OpenedEvent));
            Expect(Has((DependencyObject)qt.Content,"5 小时")&&Has((DependencyObject)qt.Content,"本周")&&
                Has((DependencyObject)qt.Content,"重置")&&!Has((DependencyObject)qt.Content,"记录"),"Quota tip exposes both periods and reset times without logs");
            Expect(Has((DependencyObject)tt.Content,"核对零件尺寸")&&Has((DependencyObject)tt.Content,"15分"),
                "Logo tip shows task with elapsed time");
            qt.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.ToolTip.ClosedEvent));tt.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.ToolTip.ClosedEvent));
            Expect(qt.Content==null&&tt.Content==null,"Tooltips discard detached text");
            n.Go(View.Settings);Redraw();
            n.approach.Clear();
            n.PassingAcross(new(10,1),100);n.PassingAcross(new(40,1),125);n.PassingAcross(new(80,1),149);
            Expect(n.PassingAcross(new(120,2),170),"Rapid top traversal is rejected");
            n.PassingAcross(new(124,1),198);n.PassingAcross(new(125,1),222);
            Expect(!n.PassingAcross(new(125,2),242),"Dwell after a fast approach is accepted");
            n.approach.Clear();n.PassingAcross(new(60,10),0);
            Expect(!n.PassingAcross(new(62,6),50),"Ordinary approach keeps original dwell");
            var wheelSetting=ButtonNamed("反向滚动返回概览");
            Expect(wheelSetting!=null&&n.shell.ActualHeight+8<=n.Height,"Optional reverse scroll fits settings");
            Expect(!n.prefs.WheelReturn,"Default retains direct wheel navigation");
            wheelSetting?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            n.Collapse();n.Music(music);Redraw();n.peek=true;Redraw();
            Expect(Wheel(-120)&&n.previewPlayer&&Wheel(120)&&n.hoverView==HoverView.Overview&&Wheel(95)&&n.hoverView==HoverView.Overview,
                "Opt-in reverse scroll stops on overview through inertia");
            await Task.Delay(215);
            Expect(Wheel(120)&&n.previewApps&&Wheel(-120)&&n.hoverView==HoverView.Overview,"Symmetric return after a fresh gesture");
            n.prefs.WheelReturn=false;n.Collapse();Redraw();
            var icon=ButtonNamed("打开 ChatGPT")!;
            icon.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                RoutedEvent=Mouse.PreviewMouseDownEvent,Source=icon});
            await Task.Delay(94);
            var glyphs=icon.Template.FindName("glyphs",icon) as ContentPresenter;
            Expect(icon.RenderTransform.Value.IsIdentity&&(!Animate||glyphs?.RenderTransform.Value.M11<.96&&glyphs.RenderTransform.Value.OffsetY>.7),"Icon press moves down without layout or target change");
            icon.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                RoutedEvent=Mouse.PreviewMouseUpEvent,Source=icon});
            await Task.Delay(260);
            Expect(icon.RenderTransform.Value.IsIdentity&&glyphs?.RenderTransform.Value.IsIdentity==true,"Icon releases cleanly");
            n.Agent(active with{Quota="5 小时剩余 86%"});n.UpdateLayout();await Task.Delay(37);
            Expect(!Animate||n.musicQuotaText?.Clip!=null,"Only changed quota digits roll in the steady summary");
            await Task.Delay(49);Shot("rolling");
            await Task.Delay(172);
            Expect(n.musicQuotaText?.Text=="5 小时剩余 86%"&&n.musicQuotaText.Clip==null,"No stale quota digits");
            n.Agent(active);Redraw();
            double Bounce()=>Enumerable.Range(0,101).Max(i=>n.SampleOutline(i*.01).Height)-n.end.Height;
            n.peek=true;n.Draw();n.UpdateLayout();
            double hoverBounce=Bounce();Redraw();n.Open(View.Home);
            double openBounce=Bounce();
            Expect(!Animate||hoverBounce>0&&hoverBounce<4&&openBounce>hoverBounce&&openBounce<=8.01,
                $"Gentle hover and stronger click overshoot {hoverBounce:F2} / {openBounce:F2}");
            n.Collapse();Redraw();n.peek=true;Redraw();
            Expect(Wheel(-120)&&n.previewPlayer,"Wheel down reaches player");
            await Task.Delay(27);
            Expect(!Animate||n.previewBody!.RenderTransform.Value.IsIdentity&&n.previewLead?.RenderTransform.Value.OffsetY>6,"Player slides up from below with stationary controls");
            await Task.Delay(310);
            var seek=n.seekSurface!;
            seek.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent,Source=seek});
            await Task.Delay(160);
            Expect(TestTree(seek).OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text.Contains(':')),"Timeline displays a local time hint on hover");
            n.scrubbing=true;n.scrubFraction=.62;
            var prev=ButtonNamed("上一曲")!;
            var anchor=prev.TranslatePoint(default,n);
            logic.Chat("QQ · 小林","图纸已收到",Now);
            n.Draw(true,true);n.UpdateLayout();
            var after=ButtonNamed("上一曲")!;
            Expect(n.scrubbing&&n.seekSurface==seek,"Incoming notice preserves the same scrub target");
            Expect(ReferenceEquals(prev,after)&&(anchor-after.TranslatePoint(default,n)).Length<1&&
                n.notices.TranslatePoint(default,n).Y>=anchor.Y+prev.ActualHeight-1&&Has(n.notices,"图纸已收到"),
                "Chat arrives below the original player controls");
            var commands=new List<TimeSpan>();n.testSeek=commands.Add;
            n.TrackPointer(music,new(176,8));
            Expect(n.seekLabel?.Text=="1:54"&&n.railScale?.ScaleY>1.6&&n.progressFill?.Width*n.elapsedScale?.ScaleX==176,"Hover magnifies the rail and shows exact time");
            await Task.Delay(360);Shot("player-notice");
            n.TrackPointer(music,new(350,-34));Shot("cancel-seek");
            Expect(n.seekAway&&n.seekLabel?.Text=="松开取消"&&n.seekHint!.TranslatePoint(default,seek).X+n.seekHint!.ActualWidth<=seek.ActualWidth+.01,
                "Drag-away label stays inside the island");
            await n.FinishScrub(music,new(350,-34));
            Expect(commands.Count==0&&!n.scrubbing&&n.seekHint!.Visibility==Visibility.Collapsed,"Vertical release cancels without seeking");
            n.scrubbing=true;n.TrackPointer(music,new(96,80));
            await n.FinishScrub(music,new(88,9));
            Expect(commands.Count==1&&Math.Abs(commands[0].TotalSeconds-57)<.2,"Returning to the rail commits exactly once");
            n.testSeek=null;logic.Clear();n.Draw(true,true);n.UpdateLayout();
            await Task.Delay(350);
            ButtonNamed("上一曲")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            n.Music(music with{Title="沿途的灯",Artist="示例乐队"});n.UpdateLayout();
            await Task.Delay(32);
            Expect(!Animate||n.songParts[Part.Title].RenderTransform.Value.OffsetX<0&&n.songParts[Part.Cover].RenderTransform.Value.OffsetX<0,
                "Previous song and artwork enter from the left together");
            bool Separated(){
                if(!Animate)return true;
                return n.trackSlides.Count==3&&n.trackSlides.All(s=>{
                    var old=s.Ghost.Children[0];
                    Rect Box(UIElement el)=>el.TransformToAncestor(s.Slot).TransformBounds(new Rect(el.RenderSize));
                    return !Box(old).IntersectsWith(Box(s.Live))||Math.Min(s.Live.Opacity,s.Ghost.Opacity)<.08;
                });
            }
            await Task.Delay(34);n.UpdateLayout();
            Expect(Separated(),"Moving titles, artist names and covers never superimpose");
            Shot("changing-track");
            await Task.Delay(215);
            ButtonNamed("下一曲")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            n.Music(music);n.UpdateLayout();await Task.Delay(32);
            Expect(!Animate||n.songParts[Part.Title].RenderTransform.Value.OffsetX>0&&n.songParts[Part.Cover].RenderTransform.Value.OffsetX>0,
                "Next song and artwork enter from the right together");
            await Task.Delay(52);n.UpdateLayout();Expect(Separated(),"Forward slide keeps old and new glyphs apart");
            await Task.Delay(216);
            Expect(Wheel(120)&&n.previewApps,"Wheel up reaches apps");
            await Task.Delay(24);
            Expect(!Animate||n.previewBody!.RenderTransform.Value.IsIdentity&&n.previewLead?.RenderTransform.Value.OffsetY< -6,"Apps slide down from above with stationary controls");
            Expect(Wheel(-5)&&n.previewApps,"An inertial tail cannot bounce back into the player");
            if(!n.previewApps)Wheel(120);
            var appButton=ButtonNamed("添加常用应用")!;
            logic.Chat("微信 · 测试","消息",Now);n.Draw(true,true);n.UpdateLayout();
            Expect(appButton==ButtonNamed("添加常用应用")&&n.notices.TranslatePoint(default,n).Y>appButton.TranslatePoint(default,n).Y,
                "A message cannot replace the add-app button");
            logic.Clear();n.Collapse();Redraw();n.Agent(active);Redraw();
            var oldQuota=n.musicQuotaText;
            var quotaOrigin=oldQuota!.TranslatePoint(default,n);
            n.Music(music with{Title=new string('长',59)});n.UpdateLayout();
            await Task.Delay(31);
            n.Music(music with{Title="雨夜"});n.UpdateLayout();
            Expect(oldQuota!=null&&oldQuota==n.musicQuotaText&&n.outgoing.Child==null,"Compact track swap keeps the quota in place");
            await Task.Delay(300);n.UpdateLayout();
            Expect(oldQuota==n.musicQuotaText&&(quotaOrigin-oldQuota!.TranslatePoint(default,n)).Length<.8&&n.trackSlides.Count==0,
                "Short and long titles keep exactly the same quota coordinates");
            Shot("music-stable");
            n.Music(null);n.Collapse();Redraw();
            await Task.Delay(105);
            var modeBefore=n.glint.SamplePoint;
            var originalClock=typeof(UnreadLight).GetField("sweepClock",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!;
            var sweep=originalClock.GetValue(n.glint);
            n.glint.Configure(LightKind.Timer,true,1,Animate,Shoulder,false);n.UpdateLayout();
            Expect(!Animate||n.glint.Blending&&(n.glint.SamplePoint-modeBefore).Length<6,
                "Changing hue keeps the exact position on the same track");
            await Task.Delay(14);
            Expect(!Animate||sweep!=null&&ReferenceEquals(sweep,originalClock.GetValue(n.glint)),"Tint crossfade never restarts the sweep");
            n.Agent(idle);logic.Notify("Codex 任务完成","示例",4,Now-3400);Redraw();
            await Task.Delay(255);logic.Expire(Now);n.Draw(true,true);n.UpdateLayout();
            await Task.Delay(414);logic.Expire(Now);n.Draw(true,true);n.UpdateLayout();
            await Task.Delay(175);
            var completedIcon=ButtonNamed("打开 ChatGPT")?.Content as Image;
            Expect(completedIcon!=null&&completedIcon.Source!=ChatGptMark,"Completion check appears after blue pulses");
            long deadline=n.checkAt+CheckmarkMs;
            Shot("finished");
            while(Now<deadline+450&&completedIcon?.Source!=ChatGptMark)await Task.Delay(18);
            log($"Check reset vs deadline {Now-deadline} ms, active={n.checkmarkClock?.IsEnabled}, interval={n.checkmarkClock?.Interval}, same={n.taskMark==completedIcon}");
            Expect(completedIcon?.Source==ChatGptMark&&Now-deadline is >=-55 and <180,"Check restores ChatGPT automatically at deadline");
            logic.Notify("Codex 任务完成","测试完成",4,Now-3530);Redraw();
            logic.Chat("QQ · 最新消息","提醒",Now);n.Draw(true,true);n.UpdateLayout();
            Expect(n.checkAt==0&&n.glint.Kind==LightKind.Notification,"A newer notice cancels a pending completion mark");
            logic.Clear();Redraw();
            n.Agent(idle with{Running=false});Redraw();
            prefs.Cached=prefs.Cached! with {Degrees=-13};Redraw();
            prefs.Cached=prefs.Cached! with {Degrees=-14};n.Draw();n.UpdateLayout();
            await Task.Delay(50);
            var temp=TestTree(n.page).OfType<TextBlock>().First(t=>t.Text=="-14°C");
            Expect(!Animate||temp.Clip!=null,"Temperature rolls at negative values");
            timer.Start(TimeSpan.FromMinutes(25),DateTimeOffset.Now);
            n.Open(View.Tools);Redraw();n.SetNumber(n.timeText!,"timer","24:59");n.UpdateLayout();
            await Task.Delay(47);
            Expect(!Animate||n.timeText?.Clip!=null,"Timer rolls across a minute boundary");
            await Task.Delay(198);
            Expect(n.timeText?.Clip==null&&n.timeText?.Text=="24:59","Timer stops at the new value");
            timer.Stop();
            n.Open(View.Shelf);Redraw();
            n.receivingDrop=true;n.Draw();n.UpdateLayout();
            Expect(Has(n.page,"松开")||Has(n.frame,"松开"),"File hover identifies an active drop zone");
            await Task.Delay(335);Shot("drop-zone");
            n.FinishFileHover(false);Redraw();
            Expect(n.view==View.Shelf&&n.opened&&!Has(n.page,"松开")&&shelf.Files.Count==0,"Cancelling an existing shelf hover returns to the shelf");
            var fixture=System.IO.Path.Combine(dir,"图纸示例.txt");
            File.WriteAllText(fixture,"fixture");
            n.receivingDrop=true;
            Expect(n.AcceptFiles([fixture,fixture],new(204,38))&&shelf.Files.Count==1,"One real file reference accepted, duplicate ignored");
            n.UpdateLayout();await Task.Delay(105);
            Expect(!Animate||n.dropFlight is {IsHitTestVisible:false}&&n.shelfBadge?.Text=="暂存 1","File flies toward the live shelf count only on accepting screen");
            Expect(members.Where(m=>m!=n).All(m=>m.dropFlight==null&&m.shelf.Files.Contains(fixture)),"Peer sees the new item without a second flight");
            await Task.Delay(194);
            Expect(!Animate||n.shelfBadge?.RenderTransform.Value.M11>1.02,"Shelf count responds on arrival");
            await Task.Delay(218);
            Expect(n.dropFlight==null&&n.shelfBadge?.RenderTransform.Value.IsIdentity==true,"No residual file overlay");
            n.AcceptFiles([fixture],new(210,24));n.UpdateLayout();await Task.Delay(34);
            Expect(n.dropFlight==null&&shelf.Files.Count==1,"Repeat drop never simulates an addition");
            shelf.Finish([fixture],DragDropEffects.Copy);n.RefreshShelf();
            Expect(shelf.Files.Count==0&&File.ReadAllText(fixture)=="fixture","Finishing a transfer keeps the original");
            n.Collapse();Redraw();
        }
        if(failures.Count>0)throw new InvalidOperationException($"{failures.Count} gesture checks failed");
    }
}
