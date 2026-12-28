using System;
using System.Reflection;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;

static partial class Integration
{
    static async Task MonitorRoster(Window main,Window[] peers,Assembly assembly){
        // Reuse actual Windows monitors. Only the fixture's reported membership and
        // primary order change. The global desktop and physical outputs stay intact.
        var screens=peers.Select(n=>(Forms.Screen)Get(n,"display")).ToArray();
        var reverse=screens.Reverse().ToArray();
        var apply=main.GetType().GetMethod("ApplyDisplays",Access);
        Yes(apply!=null,"the display reconciler accepts live screens independently from the broadcast");
        void Apply(Forms.Screen[] current)=>apply!.Invoke(main,new object[]{current});
        void Flag(string key,bool on)=>main.GetType().GetField(key,Access)!.SetValue(main,on);
        var ids=peers.Select(w=>(nint)Get(w,"handle")).ToHashSet();
        var a=Get(main,"agent");var oldServices=new[]{"timer","shelf","bridge","logic","prefs","codex"}.ToDictionary(s=>s,s=>Get(main,s));
        var originalRoot=Get(main,"handle");
        Call(main,"Open",Enum.Parse(assembly.GetType("Island.View")!,"Settings"));
        Call(main,"Draw",false,false);
        await RenderTurn(main);
        var activePage=((Border)Get(main,"page")).Child;
        async Task Verify(Forms.Screen[] current,string label){
            await RenderTurn(main,95);
            var members=CurrentWindows(main);
            Yes(members.Length==current.Length&&members[0]==main&&Equals(originalRoot,Get(main,"handle")),label+" exactly one live owner per requested output");
            Yes(members.Select(w=>((Forms.Screen)Get(w,"display")).DeviceName).Order().SequenceEqual(current.Select(s=>s.DeviceName).Order()),
                label+" no lost or duplicate devices");
            Yes(ReferenceEquals(((Border)Get(main,"page")).Child,activePage)&&Get(main,"view").ToString()=="Settings",
                label+" initiating page still alive");
            var text=Nodes((Border)Get(main,"page")).OfType<TextBlock>().FirstOrDefault(t=>t.Text.Contains("本屏缩放"))?.Text;
            Yes(text!=null&&text.Contains($"已连接 {current.Length} 块屏幕")&&text.Contains((WindowDpi((nint)originalRoot)/96d).ToString("P0")),label+" correct count and live DPI");
            Yes(members.All(w=>oldServices.All(k=>ReferenceEquals(Get(w,k.Key),k.Value)))&&members.All(w=>Equals(Get(w,"agent"),a)),label+" shared services and current model");
            foreach(var win in members){
                var screen=(Forms.Screen)Get(win,"display");var b=screen.Bounds;
                var hwnd=(nint)Get(win,"handle");var r=HostBox(win);var dpi=WindowDpi(hwnd);
                Yes(win.Opacity==0&&GetForegroundWindow()!=hwnd&&win.IsVisible&&!((bool)Get(win,"closing"))&&
                    Forms.Screen.FromHandle(hwnd).DeviceName==screen.DeviceName&&
                    Math.Abs(VisualTreeHelper.GetDpi(win).PixelsPerInchX-dpi)<.3&&r.Top==b.Top&&
                    Math.Abs(r.Left+r.Right-b.Left-b.Right)<=2,label+" safe placement "+screen.DeviceName);
            }
        }
        Apply(Array.Empty<Forms.Screen>());
        Apply(new[]{screens[0],screens[0]});
        await Verify(screens,"transient invalid scan");
        if(peers.Length>1){
            // Complete role change first. Recycle the existing pair of windows.
            Apply(reverse);await Verify(reverse,"swapped primary");
            Yes(((Forms.Screen)Get(main,"display")).DeviceName==reverse[0].DeviceName&&
                CurrentWindows(main).All(w=>ids.Contains((nint)Get(w,"handle"))),"role change preserves window handles");
            Apply(screens);await Verify(screens,"restored primary");
            var one=new[]{screens[^1]};
            foreach(var key in new[]{"dragging","modal","receivingDrop","scrubbing","snipping"}){
                Flag(key,true);
                try{Apply(one);Yes(CurrentWindows(main).Length==screens.Length,"defer during "+key);}
                finally{Flag(key,false);}
            }
            Apply(one);
            await Verify(one,"old primary removed");
            Yes(peers.Skip(1).All(n=>(bool)Get(n,"closing")&&!n.IsVisible),"removed windows shut down cleanly");
            Apply(screens);await Verify(screens,"reconnected");
            var services=CurrentWindows(main);
            Apply(screens);
            Yes(CurrentWindows(main).SequenceEqual(services),"idempotent repeated connection");
            for(int i=0;i<5;i++){
                Apply(new[]{screens[i%2]});Apply(i%2==0?reverse:screens);
            }
            Apply(screens);await Verify(screens,"rapid replacement burst");
        }
        Call(main,"SyncDisplays",false);await Verify(screens,"rejoined native desktop");
        Call(main,"Collapse");
    }
}
