using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Bounds=System.Drawing.Rectangle;

namespace Island;
internal partial class Notch
{
    // Physical desktop coordinates stay signed. WPF coordinates inside the
    // island use logical units, including the two transparent side gutters.
    readonly record struct ScreenFit(Bounds Pixels,double Scale,double Capacity);
    static ScreenFit PlanDisplay(Bounds screen,Bounds work,uint dpi){
        double px=Math.Max(1u,dpi)/96d;
        int room=work.Bottom>screen.Top?Math.Min(screen.Bottom,work.Bottom)-screen.Top:screen.Height;
        // Keep native text size on short monitors. Long panels scroll in the
        // middle before reducing the whole UI, which is a last resort only.
        double scale=Math.Min(1,Math.Min(Math.Max(1,screen.Width-2)/(HostWidth*px),
                                            Math.Max(1,room-2)/(432*px)));
        double pitch=scale*px;
        int width=Math.Clamp((int)Math.Round(HostWidth*pitch),1,screen.Width);
        int natural=Math.Max(1,(int)Math.Round(HostHeight*pitch));
        int height=Math.Min(room,natural);
        var pixels=new Bounds(screen.Left+(screen.Width-width)/2,screen.Top,width,height);
        return new(pixels,scale,height==natural?HostHeight:height/pitch);
    }

    double surfaceScale=1,capacity=HostHeight;
    uint layoutDpi;
    bool remeasureQueued;
    bool ApplyViewport(Bounds bounds,Bounds work,uint dpi){
        var fit=PlanDisplay(bounds,work,dpi);
        if(!GetWindowRect(handle,out var old))return false;
        bool moved=false;
        var rect=fit.Pixels;
        bool resize=Math.Abs(old.Right-old.Left-rect.Width)>1||Math.Abs(old.Bottom-old.Top-rect.Height)>1||
            old.Right-old.Left>bounds.Width||old.Bottom-old.Top>rect.Height&&fit.Capacity<HostHeight;
        if(resize||old.Top!=rect.Top||Math.Abs((long)old.Left+old.Right-bounds.Left-bounds.Right)>1){
            int x=resize?rect.Left:bounds.Left+(bounds.Width-(old.Right-old.Left))/2;
            // SWP_NOOWNERZORDER | SWP_NOACTIVATE | SWP_NOZORDER. A display
            // event must never put a test window in front of the user.
            moved=SetWindowPos(handle,0,x,rect.Top,rect.Width,rect.Height,resize?0x214u:0x215u);
        }
        ProjectSurface(fit,dpi);
        return moved;
    }
    void ProjectSurface(ScreenFit fit,uint dpi){
        if(layoutDpi!=dpi||capacity!=fit.Capacity||surfaceScale!=fit.Scale){
            bool first=layoutDpi==0;
            layoutDpi=dpi;capacity=fit.Capacity;
            if(surfaceScale!=fit.Scale){
                surfaceScale=fit.Scale;
                if(surfaceScale<1){
                    var scale=new ScaleTransform(surfaceScale,surfaceScale);scale.Freeze();
                    surface.LayoutTransform=scale;
                    surface.Width=HostWidth;
                    surface.HorizontalAlignment=HorizontalAlignment.Center;
                }else{
                    surface.LayoutTransform=Transform.Identity;
                    surface.Width=double.NaN;
                    surface.HorizontalAlignment=HorizontalAlignment.Stretch;
                }
            }
            approach.Clear();
            if(!first||end.Width>0)QueueMeasure();
        }
    }
    void QueueMeasure(){
        if(remeasureQueued||closing)return;
        remeasureQueued=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{
            remeasureQueued=false;
            if(closing||leader.snipping||!initialized)return;
            UpdateDisplayNote();
            if(shape is Shape.Bar or Shape.Hidden||end.Width==0)return;
            // Reuse the live text boxes, scroll offsets, notification rows
            // and navigation state. No page swap for a DPI broadcast.
            page.Child?.InvalidateMeasure();
            MeasureIsland(false,false,0,true);
            PaintOutline(sampledPhase);
        });
    }
    Point ToSurface(Point p)=>surfaceScale==1?p:TranslatePoint(p,surface);
    bool InBridge(Point point,double width){
        var p=ToSurface(point);
        return p.Y>=0&&p.Y<CapsuleGap&&Math.Abs(p.X-surface.ActualWidth*.5)<width*.5;
    }
    // Most panels need no extra layout layer. If the body would push navigation
    // or a live notice off-screen, only the middle section gets a viewport.
    sealed record PanelScroll(View Tab);
    double retainedOffset;
    void RememberPanelViewport(){
        retainedOffset=0;
        if(shape!=Shape.Panel||view is not (View.Settings or View.Messages or View.Location or View.Wellness or View.QuietHours)||
           page.Child is not StackPanel p||p.Children.Count<3||
           p.Children[2] is not IslandList {Tag:PanelScroll marker} scroller||marker.Tab!=view)return;
        retainedOffset=scroller.ReadingPosition;
    }
    void FitPanel(double limit,Size free){
        if(shape!=Shape.Panel||page.Child is not StackPanel p||p.Children.Count<5)return;
        var middle=p.Children[2] as IslandList;
        bool wrapped=middle?.Tag is PanelScroll;
        var items=p.Children;
        double fixedSize=p.Margin.Top+p.Margin.Bottom+items[0].DesiredSize.Height+items[1].DesiredSize.Height+
            items[items.Count-2].DesiredSize.Height+items[items.Count-1].DesiredSize.Height;
        double space=Math.Max(80,limit-fixedSize-2);
        // These pages already have their own list. Give its rows the
        // available space and keep search, actions and the rail outside it.
        // Re-evaluate on growth as well so we restore the original limit.
        if(!wrapped&&items.Count==5&&items[2] is StackPanel pane&&
           view is View.History or View.Location or View.Shelf or View.Clipboard&&
           pane.Children.OfType<IslandList>().FirstOrDefault() is {} rows){
            double room=space-(pane.DesiredSize.Height-rows.DesiredSize.Height);
            if(room>=56&&rows.FitList(room)){
                pane.InvalidateMeasure();
                p.InvalidateMeasure();
                p.Measure(free);
            }
        }
        if(!wrapped&&p.DesiredSize.Height<=limit+.01)return;
        if(!wrapped){
            var body=Stack();body.Width=FullWidth;
            while(items.Count>4){
                var element=items[2];
                items.RemoveAt(2);
                body.Children.Add(element);
            }
            middle=Scroll(body,space);
            middle.Tag=new PanelScroll(view);middle.Focusable=false;
            middle.HorizontalContentAlignment=HorizontalAlignment.Left;
            middle.HorizontalAlignment=HorizontalAlignment.Left;
            middle.Width=FullWidth+10;middle.Margin=new Thickness(0,0,-10,0);
            items.Insert(2,middle);
            middle.RestorePosition(retainedOffset);
            retainedOffset=0;
        }else{
            middle!.MaxHeight=space;
            // Changing a child's maximum only invalidates the child for now.
            // The parent might still return the short display's cached height
            // until the next dispatcher turn. We need it for the outline now.
            p.InvalidateMeasure();
        }
        p.Measure(free);
    }
}
