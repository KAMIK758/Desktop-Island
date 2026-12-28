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
    static async Task MonitorScroll(Window main,Window[] peers,Assembly a){
        var errors=0;var logic=Get(main,"logic");
        var prefs=Get(main,"prefs");
        prefs.GetType().GetProperty("MessagesEnabled",Access)!.SetValue(prefs,true);
        void Check(bool ok,string s){Log((ok?"OK ":"FAIL ")+s);if(!ok)errors++;}
        foreach(var n in peers){
            var page=(Border)Get(n,"page");
            var target=((Forms.Screen)Get(n,"display")).Bounds;
            var dpi=WindowDpi((nint)Get(n,"handle"));
            void Area(int height){
                var area=new Bounds(target.Left,target.Top,target.Width,(int)Math.Round(height*dpi/96d));
                Call(n,"ApplyViewport",area,area,dpi);
            }
            var id=dpi+" ";
            object View(string name)=>Enum.Parse(a.GetType("Island.View")!,name);
            void Draw(){Call(n,"Draw",false,false);n.UpdateLayout();}
            ScrollViewer? BodyScroll()=>Nodes(page).OfType<ScrollViewer>().FirstOrDefault(s=>s.ScrollableHeight>2);
            void Fits(string step){
                var rail=(FrameworkElement)Get(n,"navigationRail");
                var frame=(FrameworkElement)Get(n,"frame");
                var foot=rail.TranslatePoint(new Point(rail.ActualWidth*.5,rail.ActualHeight),frame);
                var clip=frame.Clip.Bounds;
                Check(clip.Contains(foot),$"{id} {step} last row {foot} inside {clip}");
            }
            Area(434);await RenderTurn(n);
            Call(logic,"Clear");
            Call(main,"ReceiveMessage","微信 · 滚动测试","小屏内容");
            Call(n,"Open",View("Settings"));Draw();await RenderTurn(n,140);
            var scroller=BodyScroll()!;
            Check(scroller!=null,id+"overflowing settings receive a scrollbar");
            if(scroller==null)continue;
            var nav=(FrameworkElement)Get(n,"navigationRail");
            var home=nav.TranslatePoint(new Point(),n);
            var offset=Math.Min(scroller.ScrollableHeight,65);
            scroller.ScrollToVerticalOffset(offset);
            await RenderTurn(n,100);
            Check(scroller.VerticalOffset>12&&Math.Abs(nav.TranslatePoint(new Point(),n).Y-home.Y)<.1,id+"only panel body scrolls");
            Draw();await RenderTurn(n,110);
            var again=BodyScroll()!;
            Check(Math.Abs(again.VerticalOffset-offset)<1.2,id+"same settings page remains at "+offset+" after a value update, got "+again.VerticalOffset);
            again.ScrollToBottom();await RenderTurn(n,75);
            Call(n,"Draw",true,true);n.UpdateLayout();await RenderTurn(n,115);
            Check(BodyScroll()!.VerticalOffset>5,id+"notification refresh does not reset active scroll");
            Draw();Draw();await RenderTurn(n,120);
            Check(BodyScroll()!.VerticalOffset>5,id+"same-turn settings redraws retain viewport");
            Call(n,"Go",View("Messages"));Draw();await RenderTurn(n);
            Check(BodyScroll()==null||BodyScroll()!.VerticalOffset==0,id+"no offset leaks into another page");
            Call(n,"Go",View("Settings"));Draw();await RenderTurn(n);
            Check(BodyScroll()!.VerticalOffset==0,id+"return from another page begins at top");
            Area(585);await RenderTurn(n,160);
            Check(BodyScroll()==null,id+"scrolling no longer needed after returning to larger monitor");
            Fits("expand");
            Area(433);await RenderTurn(n,145);
            Check(BodyScroll()!=null,id+"physical window shrink reflows existing page");
            Fits("contract");
            foreach(int h in new[]{477,492,505,520,538,576,545,509,493,466,433,590}){
                Area(h);await RenderTurn(n,66);Fits("dynamic "+h);
            }
            Call(n,"Collapse");Call(logic,"Clear");Draw();Call(n,"AlignWindow");await RenderTurn(n);
        }
        Yes(errors==0,"retained scroll errors="+errors);
    }
}
