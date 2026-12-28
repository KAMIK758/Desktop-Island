using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using System.Collections.Generic;

static partial class Integration
{
    static async Task GripProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var make=main.GetType().GetMethod("Scroll",BindingFlags.Static|BindingFlags.NonPublic)!;
        bool motion=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        int bands=0,hidden=0,upper=0,lower=0,centers=0,edges=0,moved=0,stuck=0,tests=0;
        foreach(bool pill in new[]{false,true}){
            stage("work",pill,true);
            foreach(var n in CurrentWindows(main)){
                set(n,"view",Enum.Parse(a.GetType("Island.View")!,"Tools"));
                set(n,"opened",true);Call(n,"Draw",false,false);
                var block=new Border{Height=708,Width=190,Background=Brushes.Magenta};
                var list=(ScrollViewer)make.Invoke(null,new object[]{block,146d})!;
                list.Width=213;list.HorizontalAlignment=HorizontalAlignment.Center;
                ((Border)Get(n,"page")).Child=list;
                n.UpdateLayout();await RenderTurn(n,78);
                var presenter=(ScrollContentPresenter)list.Template.FindName("PART_ScrollContentPresenter",list)!;
                var bar=(ScrollBar)list.Template.FindName("PART_VerticalScrollBar",list)!;
                var track=(Track)bar.Template.FindName("PART_Track",bar)!;
                var thumb=track.Thumb;
                byte Sample(double y){
                    const int w=48,h=8;
                    var visual=new DrawingVisual();
                    using(var dc=visual.RenderOpen()){
                        var point=presenter.TranslatePoint(new Point(38,y),list);
                        var ink=new VisualBrush(list){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(point.X,point.Y,40,.52),Stretch=Stretch.Fill};
                        dc.DrawRectangle(ink,null,new Rect(0,0,w,h));
                    }
                    var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);
                    var pixels=new byte[4*h*w];bitmap.CopyPixels(pixels,4*w,0);
                    return pixels[4*(w*h/2+w/2)+2];
                }
                void Cross(bool enter)=>thumb.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){
                    RoutedEvent=enter?Mouse.MouseEnterEvent:Mouse.MouseLeaveEvent,Source=thumb});
                foreach(double fraction in new[]{0d,.33,1d}){
                    list.ScrollToVerticalOffset(list.ScrollableHeight*fraction);
                    await RenderTurn(n,66);
                    tests++;
                    foreach(double f in new[]{.06,.50,.94}){
                        var point=thumb.TranslatePoint(new Point(f*thumb.ActualWidth,thumb.ActualHeight*.5),n);
                        if(n.InputHitTest(point) is not DependencyObject hit||hit!=thumb&&!thumb.IsAncestorOf(hit)){
                            if(f==.5)centers++;else edges++;
                        }
                    }
                    double height=presenter.ActualHeight;
                    var top=Sample(.79);var mid=Sample(height*.5);var bottom=Sample(height-1.36);
                    if(mid<246)hidden++;
                    if(fraction>0&&top>=230||fraction==0&&top<249)upper++;
                    if(fraction<1&&bottom>=230||fraction==1&&bottom<249)lower++;
                    bands+=3;
                    Log(FormattableString.Invariant($"MASK offset={fraction:F2} width={thumb.ActualWidth:F1} height={height:F1} rgb={top}/{mid}/{bottom}"));
                }
                Cross(true);await Task.Delay(175);
                var art=thumb.Template?.FindName("grip",thumb) as Border;
                if(art?.RenderTransform.Value.M11>1.16)moved++;
                Cross(false);await Task.Delay(29);Cross(true);await Task.Delay(30);Cross(false);
                await Task.Delay(235);
                if(art!=null&&!art.RenderTransform.Value.IsIdentity||!thumb.RenderTransform.Value.IsIdentity)stuck++;
                block.Height=104;n.UpdateLayout();await RenderTurn(n,57);
                if(presenter.OpacityMask!=null||Sample(1)<246||bar.IsVisible)stuck++;
            }
        }
        Log($"GRIP positions={tests} strokes={bands} centerMiss={centers} edgeMiss={edges} upper={upper} lower={lower} middle={hidden} hover={moved} residue={stuck}");
        Yes(tests>=6&&edges==0&&centers==0,"transparent thumb margins are usable");
        Yes(!motion||upper==0&&lower==0&&hidden==0,"only an edge with more content is feathered");
        Yes((!motion||moved*3==tests)&&stuck==0,"grip grows from center without leftover stroke or mask");
    }
}
