using System;
using System.Collections.Generic;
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
    // The tray and every quota change belong to this test. No real account,
    // microphone, camera, location request or Explorer interaction is involved.
    static async Task LocationLifetime(Window window,Assembly assembly){
        await Task.Delay(450);
        var mock=new MockTray();
        AutomationProperties.SetAutomationId(mock,"TaskbarFrameRepeater");
        var host=new Window{Width=38,Height=48,Left=25,Top=95,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            Opacity=.001,AllowsTransparency=true,ShowInTaskbar=false,ShowActivated=false,IsHitTestVisible=false,Content=mock};
        var type=assembly.GetType("Island.LocationBadge",true)!;
        var arrow=new MockIcon("SystemTray.AccentText","正在使用位置"){Text="L"};
        var marker=new MockIcon("SystemTray.NormalButton","普通图标"){Text="X"};
        mock.Children.Add(arrow);
        host.Show();host.UpdateLayout();
        nint id=new WindowInteropHelper(host).Handle;
        int signals=0,reads=0;
        Func<nint> source=()=>{Interlocked.Increment(ref reads);return Volatile.Read(ref id);};
        using var watcher=(IDisposable)Activator.CreateInstance(type,Access,null,new object[]{(Action)(()=>Interlocked.Increment(ref signals)),source},null)!;
        bool Active()=>(bool)Member(watcher,"Active");
        async Task<bool> Until(Func<bool> done,int ms){
            var end=Environment.TickCount64+ms;
            while(!done()&&Environment.TickCount64<end)await Task.Delay(15);
            return done();
        }
        try{
            Yes(await Until(Active,3000),"Synthetic tray badge attached");
            var previous=Interlocked.Exchange(ref id,0);
            Call(watcher,"Reconnect");
            bool gone=await Until(()=>!Active(),700);
            Interlocked.Exchange(ref id,previous);
            Call(watcher,"Reconnect");
            Yes(await Until(Active,2700),"Reconnected tray relights an in-use badge");
            using var self=Process.GetCurrentProcess();
            int Handles(){self.Refresh();return self.HandleCount;}
            var counts=new List<int>();
            var state=assembly.GetType("Island.CodexState")!;
            var watch=Stopwatch.StartNew();
            for(int i=0;i<108;i++){
                if((i&1)==0)mock.Children.Add(marker);else mock.Children.Remove(marker);
                host.UpdateLayout();
                var sample=Activator.CreateInstance(state,true,"本周剩余 "+(95-i%80)+"%","","正在执行",new[]{"测试任务"},true)!;
                Call(window,"ApplyCodex",sample);
                await Task.Delay(950);
                counts.Add(Handles());
                if(i%10==7)Log($"LIFETIME step={i+1} handles={counts[^1]} reads={reads} signals={signals}");
            }
            int warm=counts.Skip(18).Take(15).Order().ElementAt(7);
            int endCount=counts.TakeLast(15).Order().ElementAt(7);
            Log($"LIFETIME duration_ms={watch.ElapsedMilliseconds} start={warm} end={endCount} delta={endCount-warm}");
            Yes(gone,"A removed taskbar clears an active indicator without waiting out the old lease");
            Yes(endCount-warm<60,"No sustained burst of retained handles during badge and UI churn");
            Yes(Active() && signals==3,"Unrelated icons never reactivate or duplicate the indicator");
            watcher.Dispose();
            await Task.Delay(350);
            int last=reads;
            Call(watcher,"Reconnect");
            await Task.Delay(1000);
            Yes(reads==last,"Disposed badge receives no further updates");
        }finally{host.Close();}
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
