using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;

static partial class Integration
{
    // Snipping and incoming messages are local fixtures. No screen capture,
    // clipboard operation, input gesture, message send or outside app.
    static async Task MonitorHandoff(Window main,Window[] peers,Assembly a){
        var t=main.GetType();var prefs=Get(main,"prefs");var logic=Get(main,"logic");
        void Put(string key,object value)=>t.GetField(key,Access)!.SetValue(main,value);
        void Pref(string name,object value)=>prefs.GetType().GetProperty(name)!.SetValue(prefs,value);
        var screens=peers.Select(w=>(Forms.Screen)Get(w,"display")).ToArray();
        var single=new[]{screens[^1]};
        void Apply(Forms.Screen[] list)=>Call(main,"ApplyDisplays",(object)list);
        string Device(Window w)=>((Forms.Screen)Get(w,"display")).DeviceName;
        bool AtHome(){
            var group=CurrentWindows(main);
            return group.Length==screens.Length&&Device(main)==screens[0].DeviceName&&group.All(x=>{
                var box=HostBox(x);var b=((Forms.Screen)Get(x,"display")).Bounds;
                return x.IsVisible&&x.Opacity==0&&box.Top==b.Top&&Math.Abs(box.Left+box.Right-b.Left-b.Right)<=2&&
                    Math.Abs(VisualTreeHelper.GetDpi(x).PixelsPerInchX-WindowDpi((nint)Get(x,"handle")))<.2;
            });
        }
        void Refresh(){foreach(var w in CurrentWindows(main)){Call(w,"Draw",false,false);w.UpdateLayout();}}
        int errors=0;
        void Check(bool ok,string label){if(ok)Log("OK "+label);else{Log("FAIL "+label);errors++;}}
        void Single(){Apply(single);Refresh();}
        Pref("Floating",true);Pref("SmartDisplays",true);Pref("MessagesEnabled",true);Pref("Body",true);
        if(screens.Length>1){
            Call(logic,"Clear");Call(main,"ReceiveMessage","微信 · 演示联系人","模拟显示器切换");
            Call(main,"RouteDetails",peers[^1]);Refresh();
            bool Detail(Window w)=>Nodes((Border)Get(w,"notices")).OfType<TextBlock>().Any(x=>x.Text.Contains("模拟显示器切换"));
            Check(Detail(peers[^1])&&!Detail(main),"only selected display holds the sample body");
            var initial=logic.GetType().GetProperty("Message",Access)!.GetValue(logic);
            Apply(single);await RenderTurn(main,80);
            Check(Detail(main)&&CurrentWindows(main).Length==1,"single monitor owns full details after removal");
            Apply(screens);await RenderTurn(main,100);
            Check(CurrentWindows(main).Count(Detail)==1&&ReferenceEquals(logic.GetType().GetProperty("Message",Access)!.GetValue(logic),initial),
                "restore without duplicate notice or deadline reset");
            Call(main,"RouteDetails",CurrentWindows(main)[^1]);await RenderTurn(main);
            Check(!Detail(main)&&Detail(CurrentWindows(main)[^1]),"reconnected peer can own the detail view");
            Call(logic,"Clear");Pref("SmartDisplays",false);Refresh();
        }
        foreach(string flag in new[]{"modal","dragging","receivingDrop","scrubbing"}){
            Single();
            Put(flag,true);
            try{
                for(int i=0;i<17;i++)Call(main,"QueueDisplays");
                // Test both short operations and operations outlasting the
                // 245 ms settling scan (a file picker can be open for minutes).
                await RenderTurn(main,flag=="modal"?622:flag=="dragging"?396:78);
                Check(CurrentWindows(main).Length==1,"defer first scan during "+flag);
            }finally{Put(flag,false);}
            var wait=System.Diagnostics.Stopwatch.StartNew();
            do{await RenderTurn(main,28);}while(!AtHome()&&wait.ElapsedMilliseconds<480);
            Log($"REJOIN {flag} ms={wait.ElapsedMilliseconds} count={CurrentWindows(main).Length} target={Device(main)}");
            Check(AtHome(),"pending scan applies after "+flag);
        }
        bool visible=false;
        int calls=0,shown=0,misplaced=0;
        main.IsVisibleChanged+=(_,e)=>{
            if(e.NewValue is not true)return;
            shown++;
            var box=HostBox(main);var b=screens[0].Bounds;
            if(Device(main)!=screens[0].DeviceName||box.Top!=b.Top||Math.Abs(box.Left+box.Right-b.Left-b.Right)>2)misplaced++;
        };
        Put("snipOverlayTest",new Func<bool>(()=>visible));
        foreach(bool success in new[]{true,false}){
            Single();await RenderTurn(main);
            var gate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            visible=true;
            Put("snipTest",new Func<Uri,string,Task<bool>>((_,_)=>{calls++;return gate.Task;}));
            Put("peek",true);Refresh();
            Call(main,"BeginSnip");
            await RenderTurn(main,100);
            Check(!main.IsVisible&&(bool)Get(main,"snipping"),"hidden for simulated snip "+success);
            for(int i=0;i<7;i++)Call(main,"QueueDisplays");
            await RenderTurn(main,355);
            Check(CurrentWindows(main).Length==1&&!main.IsVisible,"no peer during selection "+success);
            visible=false;gate.SetResult(success);
            await RenderTurn(main,370);
            Check(AtHome()&&!(bool)Get(main,"snipping")&&CurrentWindows(main).All(w=>!(bool)Get(w,"peek")),"resolve live outputs before restore "+success);
            Apply(screens);Call(logic,"Clear");Refresh();
        }
        Check(calls==2&&shown==2&&misplaced==0,"no frame shown on a stale output, misplaced="+misplaced);
        Yes(errors==0,"display handoff failures="+errors);
    }
}
