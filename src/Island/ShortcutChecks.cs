using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Island;

internal partial class Notch
{
    // Route isolated sample clicks through the real controls, never to a
    // native application or the user's media session.
    void CheckAppShortcuts(CodexState work,MediaInfo song,Action<string> log)
    {
        void Check(bool value,string msg){if(!value)throw new InvalidOperationException(msg);log("OK "+msg);}
        static IEnumerable<Button> Buttons(DependencyObject item){
            if(item is Button b)yield return b;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(item);i++)
                foreach(var child in Buttons(VisualTreeHelper.GetChild(item,i)))yield return child;
        }
        const string qq=@"C:\Sample\QQMusic.exe";
        const string appId="Sample.Package_abcdefghijklm!Player";
        Check(ShortcutPathMatches(null,@"C:\Sample\ChatGPT.exe",null)&&
            !ShortcutPathMatches(null,@"C:\Sample\resources\codex.exe",null),"ChatGPT desktop only, never its CLI");
        Check(ShortcutPathMatches("Tencent.QQMusic",qq,null)&&ShortcutPathMatches(qq,qq,null)&&
            !ShortcutPathMatches("QQMusic", @"C:\Sample\QQ.exe",null)&&
            !ShortcutPathMatches("QQMusic", @"C:\Sample\QQMusicHelper.exe",null)&&
            !ShortcutPathMatches(qq, @"C:\Other\QQMusic.exe",null),"Exact source match protects QQ Music routing");
        Check(ShortcutPathMatches(appId,@"C:\Sample\Player.exe",appId)&&
            !ShortcutPathMatches(appId,@"C:\Sample\Player.exe","Other.Package!Player"),"Packaged media app identity");
        foreach(var n in members.ToArray()){
            var calls=new List<string?>();
            n.testShortcut=calls.Add;
            void Redraw(){n.Draw(false);n.UpdateLayout();}
            Button Find(string label)=>Buttons(n.page).Single(b=>b.Tag is "AppShortcut"&&AutomationProperties.GetName(b)==label);
            Button Press(string? id,string where){
                Redraw();
                var b=Find(id==null?"打开 ChatGPT":"打开播放应用");
                var pt=b.TranslatePoint(new Point(b.ActualWidth/2,b.ActualHeight/2),n);
                var target=n.InputHitTest(pt) as DependencyObject;
                while(target!=null&&target is not Button)target=VisualTreeHelper.GetParent(target);
                Check(target==b&&n.OnIsland(pt)&&!b.Focusable,where+" icon hit, no focus");
                int before=calls.Count;
                var state=n.shape;
                b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(calls.Count==before+1&&calls[^1]==id&&n.shape==state,where+" routed once without expanding");
                return b;
            }
            n.desktop=Desktop.Normal;n.peek=false;n.Music(null);n.Agent(work);
            Press(null,"Compact ChatGPT");
            n.peek=true;
            Press(null,"Hover ChatGPT");
            n.Open(View.Home);
            Press(null,"Expanded ChatGPT");
            n.Collapse();
            n.Music(song with{SourceAppId=qq});
            Press(null,"Compact music quota");
            var old=Press(qq,"Compact cover");
            n.Music(song with{SourceAppId=appId});
            int previous=calls.Count;
            old.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(calls.Count==previous,"Ignore stale source after player change");
            n.peek=true;
            Press(appId,"Overview cover");
            Press(null,"Music with Codex");
            n.hoverView=HoverView.Player;
            Press(appId,"Player preview cover");
            n.Open(View.Home);
            Press(appId,"Expanded cover");
            n.Music(song with{SourceAppId=qq,Playing=false});
            Redraw();
            var row=Buttons(n.page).Single(b=>AutomationProperties.GetName(b)=="打开音乐播放器");
            Check(Buttons(row).Count()==1,"Paused song row retains its single internal button");
            previous=calls.Count;
            row.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(calls.Count==previous&&n.view==View.Player,"Paused row opens internal panel only");
            Press(qq,"Paused player cover");
            n.testShortcut=null;n.Collapse();n.Music(null);
        }
    }
}
