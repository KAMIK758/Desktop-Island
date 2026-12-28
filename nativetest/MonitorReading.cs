using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Forms=System.Windows.Forms;
using Bounds=System.Drawing.Rectangle;

static partial class Integration
{
    static async Task MonitorReading(Window main,Window[] peers,Assembly a){
        var prefs=Get(main,"prefs");
        void Pref(string k,object value)=>prefs.GetType().GetProperty(k,Access)!.SetValue(prefs,value);
        Pref("MessagesEnabled",true);Pref("SmartDisplays",false);Pref("Body",true);
        var logic=Get(main,"logic");
        var screens=peers.Select(w=>(Forms.Screen)Get(w,"display")).ToArray();
        int fails=0;
        void Expect(bool ok,string info){Log((ok?"OK ":"FAIL ")+info);if(!ok)fails++;}
        void Draw(bool alerts=true){Call(main,"Draw",false,alerts);main.UpdateLayout();}
        string Example(string key)=>string.Join("\n",Enumerable.Range(1,28).Select(k=>$"{key} 第 {k} 行  阅读位置测试"));
        var messages=(Border)Get(main,"notices");
        ScrollViewer List()=>(ScrollViewer)messages.Child;
        TextBlock First()=>Nodes(messages).OfType<TextBlock>().First(t=>t.Text.Contains("阅读位置测试"));
        bool AnyBody()=>Nodes(messages).OfType<TextBlock>().Any(t=>t.Text.Contains("阅读位置测试"));
        void Hold(){
            var button=Nodes(messages).OfType<Button>().First(b=>b.Tag as string=="LiveChatNotice");
            button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=UIElement.MouseEnterEvent,Source=button});
        }
        async Task Offset(){
            List().ScrollToVerticalOffset(137);await RenderTurn(main,96);
            if(Math.Abs(List().VerticalOffset-137)>1)throw new Exception("fixture needs a long scrollable notification");
        }
        foreach(var screen in screens){
            var rest=screens.Where(x=>x!=screen);
            Call(main,"ApplyDisplays",(object)new[]{screen}.Concat(rest).ToArray());
            await RenderTurn(main,125);
            Call(main,"Collapse");Call(logic,"Clear");Draw(false);
            Call(main,"ReceiveMessage","微信 · 小岛",Example("A"));
            Call(main,"Open",Enum.Parse(a.GetType("Island.View")!,"Settings"));Draw(false);
            await RenderTurn(main,120);
            string key=screen.DeviceName+" ";
            Expect(First().Text.StartsWith('A'),key+"initial notification");
            await Offset();
            Draw();await RenderTurn(main,80);
            Expect(Math.Abs(List().VerticalOffset-137)<=1,key+"unchanged alert update retains offset "+List().VerticalOffset);
            await Offset();
            Draw(false);Draw(false);await RenderTurn(main,100);
            Expect(Math.Abs(List().VerticalOffset-137)<=1,key+"page redraws retain uninterrupted reading "+List().VerticalOffset);
            await Offset();Hold();
            var anchored=List();var card=First();
            foreach(int height in new[]{442,508,430,621}){
                var dpi=WindowDpi((nint)Get(main,"handle"));var rb=screen.Bounds;
                var b=new Bounds(rb.Left,rb.Top,rb.Width,(int)Math.Round(height*dpi/96d));
                Call(main,"ApplyViewport",b,b,dpi);await RenderTurn(main,100);
                Expect(Math.Abs(List().VerticalOffset-137)<=1&&List()==anchored&&First()==card,key+"same pointer target during work-area update "+height);
            }
            var reverse=screens.Reverse().ToArray();
            if(reverse[0]==screen)reverse=screens;
            Call(main,"ApplyDisplays",(object)reverse);
            await RenderTurn(main,165);
            Expect(Math.Abs(List().VerticalOffset-137)<=1&&List()==anchored&&First()==card,key+"native DPI change keeps the active item");
            Call(main,"ReceiveMessage","QQ · 小海",Example("B"));
            await RenderTurn(main,127);
            Expect(List()==anchored&&First()==card&&Math.Abs(List().VerticalOffset-137)<=1,key+"arrival does not replace hovered target");
            Call(main,"ReleaseHold");Draw();await RenderTurn(main,96);
            Expect(First().Text.StartsWith('B')&&List().VerticalOffset<1,key+"latest message first on release");
            await Offset();Hold();
            Pref("Body",false);Draw(false);await RenderTurn(main,95);
            Expect(!AnyBody()&&List().VerticalOffset<1,key+"hide message text even if a target was held");
            Call(main,"ReleaseHold");Pref("Body",true);
            Call(logic,"Clear");
            Call(main,"Collapse");Draw(false);
        }
        Call(main,"ApplyDisplays",(object)screens);
        Yes(fails==0,"notification reading issues="+fails);
    }
}
