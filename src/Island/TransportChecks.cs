
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Island;

internal partial class Notch
{
    async Task CheckTransport(CodexState work,MediaInfo song,Action<string> log){
        static IEnumerable<DependencyObject> Tree(DependencyObject item){
            yield return item;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(item);i++)
                foreach(var node in Tree(VisualTreeHelper.GetChild(item,i)))yield return node;
        }
        void Check(bool value,string msg){if(!value)throw new InvalidOperationException(msg);log("OK "+msg);}
        await Task.Delay(450);
        var peers=members.ToArray();
        CheckAppShortcuts(work,song,log);
        foreach(var n in peers){
            log($"dpi={GetDpiForWindow(n.handle)}");
            var actions=new List<string>();
            n.testTransport=actions.Add;
            void Redraw(){n.Draw(false);n.UpdateLayout();}
            bool Wheel(int delta,UIElement? target=null){
                var e=new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta){
                    RoutedEvent=Mouse.PreviewMouseWheelEvent};
                (target??n.shell).RaiseEvent(e);
                n.UpdateLayout();
                return e.Handled;
            }
            IEnumerable<Button> Keys()=>Tree(n.page).OfType<Button>().Where(b=>b.Tag is not "AppShortcut");
            bool OnlySnip()=>Keys().ToArray() is [var snip]&&AutomationProperties.GetAutomationId(snip)=="RegionSnip"
                &&snip.IsEnabled&&!snip.Focusable&&snip.ToolTip==null;
            Button Key(string label)=>Keys().Single(b=>AutomationProperties.GetName(b)==label);
            void Press(string name)=>Key(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            bool Has(string text)=>Tree(n.page).OfType<TextBlock>().Any(t=>t.Text.Contains(text));
            bool PlayerPreview()=>n.peek&&n.previewPlayer&&!n.opened&&n.shape==Shape.Peek;
            n.desktop=Desktop.Normal;n.peek=true;n.Agent(work);n.Music(null);Redraw();
            Check(!Has("此窗口")&&!Has("中键切为")&&OnlySnip(),"Overview has only the weather-row snip control, no footer or player controls");
            Check(Wheel(120)&&n.previewApps&&Key("添加常用应用").IsEnabled&&!n.opened,"Wheel up works even without a player");
            var appsBody=n.page.Child;
            Check(Wheel(120)&&appsBody==n.page.Child,"Same direction does not cycle");
            Check(Wheel(-120)&&PlayerPreview()&&Has("未连接"),"Wheel down reports disconnected player");
            n.peek=false;Redraw();n.peek=true;
            n.Music(song);Redraw();
            Check(OnlySnip()&&Has(song.Title)&&Has(work.Quota)&&Has("18°C"),"Overview retains weather, snip and quota without transport row");
            Check(Wheel(-120)&&PlayerPreview()&&Has(song.Title)&&n.progressFill!=null,"Wheel down shows player with progress");
            Check(Keys().Count()==3&&Keys().All(b=>b.IsEnabled&&!b.Focusable),"Three available non-focusing controls");
            Check(peers.Where(p=>p!=n).All(p=>!p.previewPlayer),"Other monitors unaffected");
            Check(Wheel(-12)&&PlayerPreview(),"Ignore wheel inertia");
            Press("上一曲");Press("下一曲");Press("暂停");
            Check(PlayerPreview()&&actions.SequenceEqual(new[]{"prev","next","toggle"}),"Commands routed once without opening");
            n.Music(song with{Playing=false});n.UpdateLayout();
            Check(PlayerPreview()&&Key("播放").IsEnabled,"Pause keeps player open");
            Press("播放");
            Check(PlayerPreview()&&actions.SequenceEqual(new[]{"prev","next","toggle","toggle"}),"Resume without expanding");
            var originalKey=Key("播放");
            n.Agent(work with {Status="暂无任务",Titles=[]});
            Check(originalKey==Key("播放")&&n.glint.Kind!=LightKind.Codex,"Background task changes keep player controls stable");
            n.Agent(work);
            n.Music(song with{Title="新歌名",Artist="新歌手",Position=TimeSpan.Zero});Redraw();
            Check(Has("新歌名")&&Has("新歌手")&&PlayerPreview(),"New track updates in place");
            Check(Wheel(120)&&n.previewApps&&!n.opened&&!Has(work.Quota),"Wheel up goes directly to favorites");
            n.peek=false;Redraw();n.Music(song with{Playing=false});
            Check(!Wheel(120)&&!n.previewPlayer,"Wheel ignored before hover");
            n.peek=true;Redraw();
            Check(Wheel(-120)&&PlayerPreview()&&Key("播放").IsEnabled,"Wheel down reaches a paused session");
            n.Music(song with{CanPrevious=false,CanNext=false,CanToggle=false,Duration=TimeSpan.Zero});Redraw();
            Check(PlayerPreview()&&Keys().Count()==3&&Keys().All(b=>!b.IsEnabled)&&n.progressFill==null,
                "Missing capabilities dim controls and hide invalid progress");
            var guard=(Border)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(Key("暂停")));
            var click=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                RoutedEvent=MouseLeftButtonDownEvent};
            guard.RaiseEvent(click);
            Check(click.Handled&&PlayerPreview()&&actions.Count==4,"Inactive area never expands or sends a command");
            n.Music(null);Redraw();
            Check(PlayerPreview()&&Has("未连接")&&!Keys().Any(),"Disconnected player has no stale controls");
            n.peek=false;Redraw();n.peek=true;
            n.Music(song);Redraw();
            n.prefs.Body=true;
            logic.Chat("QQ · 测试",string.Join("\n",Enumerable.Range(1,60).Select(i=>"第 "+i+" 行内容")),Now);
            Redraw();
            var scroller=n.notices.Child as ScrollViewer??throw new InvalidOperationException("Missing notification");
            Check(scroller.ScrollableHeight>0&&!Wheel(-120,(UIElement)scroller.Content)&&!n.previewPlayer,"Long message keeps its scroll wheel");
            Check(Wheel(-120,n.page)&&PlayerPreview()&&n.notices.Child!=null,"Wheel above message list still switches");
            logic.Clear();n.peek=false;Redraw();
            n.peek=true;Redraw();
            Check(!n.previewPlayer&&Has(work.Quota)&&OnlySnip(),"New hover returns to overview with one snip button");
            n.prefs.Launch.AddRange(Enumerable.Range(1,10).Select(i=>@"Z:\IslandTest\应用"+i+".exe"));
            Check(Wheel(120)&&n.previewApps&&n.favoritePage==0,"Favorites with entries");
            Redraw();
            Check(Key("下一页").IsEnabled&&Keys().Count(b=>AutomationProperties.GetName(b).StartsWith("启动 "))==8,"Eight visible app tiles");
            Press("下一页");Redraw();
            Check(n.favoritePage==1&&Key("启动 应用9")!=null&&Key("上一页").IsEnabled,"Second page");
            Press("上一页");Redraw();
            Check(n.favoritePage==0,"First page");
            n.Music(null);n.Agent(work);n.UpdateLayout();
            Check(n.previewApps&&!n.opened&&Key("启动 应用1")!=null,"Media changes never interrupt app list");
            Press("管理常用应用");Redraw();
            Check(n.opened&&n.view==View.Tools&&Key("添加常用应用")!=null,"Open app editor");
            Press("下移 应用1");Redraw();
            Check(n.prefs.Launch[1].EndsWith("应用1.exe"),"Move shortcut down");
            Press("上移 应用1");Redraw();
            Check(n.prefs.Launch[0].EndsWith("应用1.exe"),"Move shortcut up");
            Press("移除 应用1");Redraw();
            var saved=System.Text.Json.JsonSerializer.Deserialize<Preferences>(System.Text.Json.JsonSerializer.Serialize(n.prefs))!;
            Check(saved.Launch.Count==9&&saved.Launch[0].EndsWith("应用2.exe")&&peers.All(p=>p.prefs.Launch.Count==9),"Remove and serialize shared shortcuts");
            n.prefs.Launch.Clear();
            n.AddFavorites([Environment.ProcessPath!,Environment.ProcessPath!,Environment.ProcessPath!+".txt"]);
            Check(n.prefs.Launch.Count==1&&n.prefs.Launch[0]==Environment.ProcessPath!,"Add existing EXE only once");
            n.UpdateLayout();
            Check(n.content.ActualHeight<=n.shell.ActualHeight+2,"Manager fits island");
            n.Collapse();n.peek=true;Redraw();Wheel(120);Redraw();
            Press("启动 "+System.IO.Path.GetFileNameWithoutExtension(Environment.ProcessPath!));
            Check(!n.opened&&!n.peek,"Launch callback collapses without starting real executables in tests");
            n.prefs.Launch.Clear();
            n.Open(View.Home);Redraw();
            Check(n.opened&&n.shape==Shape.Panel&&!Wheel(-120)&&!n.previewPlayer,"Expanded panel unaffected");
            var originalPlace=n.prefs.Place;
            int before=actions.Count;
            foreach(var source in new[]{"Codex","weather","no city"}){
                n.prefs.Place=source=="no city"?null:originalPlace;
                n.Agent(work with{Running=source=="Codex"});
                string title=source=="weather"?new string('歌',90):song.Title;
                n.Music(song with{Playing=false,Title=title});
                foreach(var (x,region) in new[]{(12d,"cover"),(43d,"title"),(FullWidth-3,"right edge")}){
                    n.Go(View.Home);Redraw();
                    var row=Key("打开音乐播放器");
                    var label=Tree(row).OfType<TextBlock>().Single(t=>t.Text==title);
                    Check(!Has("返回音乐")&&Math.Abs(row.ActualWidth-FullWidth)<1&&
                        label.ActualWidth<=FullWidth-33&&label.TextTrimming==TextTrimming.CharacterEllipsis,
                        source+" full-width paused row and bounded title");
                    var point=row.TranslatePoint(new Point(x,row.ActualHeight/2),n);
                    var target=n.InputHitTest(point) as DependencyObject;
                    while(target!=null&&target is not Button)target=VisualTreeHelper.GetParent(target);
                    Check(n.OnIsland(point)&&target==row,source+" row hit at "+region);
                    ((Button)target!).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Redraw();
                    Check(n.opened&&n.view==View.Player&&n.media?.Playing==false&&Key("播放").IsEnabled&&actions.Count==before,
                        source+" "+region+" opens player without playback");
                }
            }
            n.prefs.Place=originalPlace;
            n.Collapse();n.testTransport=null;
        }
    }
}
