using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

static partial class Integration
{
    // A synthetic UI Automation provider. All elements belong to the fixture.
    // Feed a system control through the shipping MTA reader, not directly into
    // the art. The five-second burst matches the observed Windows 11 timing.
    sealed class MockTray : StackPanel
    {
        sealed class Peer(MockTray owner):FrameworkElementAutomationPeer(owner)
        {
            protected override AutomationControlType GetAutomationControlTypeCore()=>AutomationControlType.Group;
            protected override string GetClassNameCore()=>"Tray";
        }
        protected override AutomationPeer OnCreateAutomationPeer()=>new Peer(this);
    }
    sealed class MockIcon(string type,string label):TextBlock
    {
        sealed class Peer(MockIcon owner,string type,string label):FrameworkElementAutomationPeer(owner)
        {
            protected override AutomationControlType GetAutomationControlTypeCore()=>AutomationControlType.Text;
            protected override string GetClassNameCore()=>type;
            protected override string GetNameCore()=>label;
            protected override string GetAutomationIdCore()=>"SystemTrayIcon";
        }
        protected override AutomationPeer OnCreateAutomationPeer()=>new Peer(this,type,label);
    }
    static async Task LocationReplay(Assembly a,Window[] peers,Action<int,bool> send){
        var clock=Stopwatch.StartNew();
        var mock=new MockTray();
        AutomationProperties.SetAutomationId(mock,"TaskbarFrameRepeater");
        var host=new Window{Width=38,Height=48,Left=25,Top=95,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            Opacity=.001,AllowsTransparency=true,ShowInTaskbar=false,ShowActivated=false,IsHitTestVisible=false,Content=mock};
        var type=a.GetType("Island.LocationBadge",true)!;
        var arrow=new MockIcon("SystemTray.AccentText","正在使用位置"){Text="L"};
        var other=new MockIcon("SystemTray.NormalButton","定位"){Text="X"};
        var recording=new MockIcon("SystemTray.AccentText","麦克风"){Text="M"};
        mock.Children.Add(other);mock.Children.Add(recording);
        host.Show();host.UpdateLayout();
        nint id=new WindowInteropHelper(host).Handle;
        int signals=0,reads=0;
        Func<nint> source=()=>{Interlocked.Increment(ref reads);return id;};
        using var watcher=(IDisposable)Activator.CreateInstance(type,Access,null,new object[]{(Action)(()=>Interlocked.Increment(ref signals)),source},null)!;
        bool Active()=>(bool)Member(watcher,"Active");
        Rect Icon(Window x)=>Region(Get(x,"water"),"LocationIcon");
        async Task WaitFor(Func<bool> done,string check,int ms=2900){
            var start=clock.ElapsedMilliseconds;
            while(!done()&&clock.ElapsedMilliseconds-start<ms)await Task.Delay(10);
            Log($"REPLAY {check} after={clock.ElapsedMilliseconds-start} read={reads} signal={signals}");
            Yes(done(),check);
        }
        try{
            send(3,false);await WaitFor(()=>reads>0,"probe attached");
            await Task.Delay(400);
            Yes(!Active()&&signals==0,"other app and microphone status are ignored");
            var started=clock.ElapsedMilliseconds;
            mock.Children.Add(arrow);host.UpdateLayout();
            await WaitFor(()=>Active()&&signals>0,"detected the privacy badge");
            send(7,true);
            await WaitFor(()=>peers.All(p=>Icon(p).Width>=15&&Math.Abs(Region(Get(p,"water"),"Near").Width-76)<.01),"expanded both indicators",650);
            bool steady=true;
            while(clock.ElapsedMilliseconds-started<4961){steady&=Active();await Task.Delay(32);}
            Yes(steady&&signals==1,"stable across consecutive in-use samples");
            mock.Children.Remove(arrow);host.UpdateLayout();
            await WaitFor(()=>!Active()&&signals>=2,"recognized end of location use",1250);
            send(3,true);
            await WaitFor(()=>peers.All(p=>Icon(p).IsEmpty&&Math.Abs(Region(Get(p,"water"),"Near").Width-54)<.01),"contracted to mic and camera",640);
            host.Close();id=0;Call(watcher,"Reconnect");
            await Task.Delay(215);
            Yes(!Active(),"shell teardown cannot relight the pointer");
        }finally{if(host.IsVisible)host.Close();}
    }
}
