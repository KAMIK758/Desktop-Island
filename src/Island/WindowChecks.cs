using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Text.Json;
using Rect=System.Drawing.Rectangle;

namespace Island;
internal partial class Notch
{
    // Isolated fixtures only. No real app is resized or sent mouse events.
    async Task CheckWindows(CodexState sample,Action<string> log){
        void Assert(bool ok,string name){if(!ok)throw new InvalidOperationException(name);log("OK "+name);}
        void Update(){Each(n=>{n.PollDesktop();n.Draw(false);n.UpdateLayout();});}
        void Preview(Notch n,bool show){n.peek=show;n.Draw(false);n.UpdateLayout();}
        void Middle(Notch n,bool gap=false){
            var receiver=gap?(UIElement)n.edgeBridge:n.shell;
            receiver.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Middle){
                RoutedEvent=Mouse.PreviewMouseDownEvent});
            n.Draw(false);n.UpdateLayout();
        }
        var boxes=new List<Window>();
        Window Create(){
            var box=new Window{
                WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowActivated=false,
                ShowInTaskbar=false,Topmost=true,Width=440,Height=310,IsHitTestVisible=false,
                AllowsTransparency=true,Background=Brushes.Transparent,Opacity=0};
            box.Show();boxes.Add(box);
            var h=new WindowInteropHelper(box).Handle;
            SetStyle(h,-20,(GetStyle(h,-20)&~(nint)0x08000080)|(nint)0x20);
            return box;
        }
        async Task<nint> Position(Window box,Rect r){
            var h=new WindowInteropHelper(box).Handle;
            for(int i=0;i<2;i++)SetWindowPos(h,-1,r.Left,r.Top,r.Width,r.Height,0x10);
            await Task.Delay(110);
            Update();return h;
        }
        try{
            await Task.Delay(550);
            Each(n=>n.Agent(sample));
            prefs.Floating=true;prefs.MaxSlim=true;
            var original=JsonSerializer.Serialize(prefs);
            var a=Create();var b=Create();
            var monitors=members.ToArray();
            foreach(var n in monitors){
                var work=n.display!.WorkingArea;var bounds=n.display.Bounds;
                if(work==bounds)throw new InvalidOperationException("Test requires a reserved taskbar area");
                var h=await Position(a,work);
                var key=WindowKey.Read(h);
                log($"screen={n.display.DeviceName} dpi={GetDpiForWindow(n.handle)} mode={n.desktop} shape={n.shape}");
                Assert(n.maxOwner==key&&n.desktop==Desktop.Slim&&n.shape==Shape.Bar,"Maximized window detected per monitor");
                double x=n.ActualWidth/2;
                Point At(double dx,double y)=>new(x+dx,y);
                Assert(n.end.Height==7&&n.end.Width-2*Shoulder==70&&n.lift.Y==8,"Thicker seven DIP bar, same gap and width");
                Assert(n.InTopZone(At(0,0))&&n.InTopZone(At(34,7))&&!n.InTopZone(At(36,1))&&
                    !n.InTopZone(At(0,8))&&!n.InTopZone(At(0,15))&&!n.InTopZone(At(0,-1)),"Only extend upward across 8 DIP");
                Assert(!n.OverInteractiveArea(At(0,0))&&n.OverInteractiveArea(At(0,11))&&!n.OverInteractiveArea(At(0,16)),
                    "No early click capture, no area below the strip");
                var real=new System.Drawing.Point(bounds.Left+bounds.Width/2,bounds.Top);
                Assert(n.OverEdge(real)&&!n.OverEdge(new(real.X+70,real.Y)),"Screen coordinates include top pixel only above the bar");
                Assert(!n.InDropGap(At(0,0)),"No drop overlay before mouse down");
                SetDropButton(true);
                Assert(n.InDropGap(At(0,0))&&n.InDropGap(At(34,7))&&!n.InDropGap(At(36,0))&&!n.InDropGap(At(0,8))&&
                    !n.InDropGap(At(0,-1))&&!n.OverInteractiveArea(At(0,0)),"File gap reaches top only within bar width");
                SetDropButton(false);
                Middle(n);Assert(n.UseSlim&&windowChoices.Count==0,"Middle click ignored before preview");
                Preview(n,true);
                Assert(n.OverInteractiveArea(At(0,0))&&!n.OverInteractiveArea(At(36,0))&&n.shape==Shape.Peek,
                    "Bridge for middle click stays within initial width");
                var peekHeight=n.end.Height;
                Middle(n,true);
                Assert(!n.UseSlim&&n.peek&&windowChoices.Count==1&&prefs.MaxSlim,"Middle click on bridge keeps preview and global setting");
                Assert(n.choiceFeedbackSlim==false&&n.choiceFeedback is {IsHitTestVisible:false}&&n.end.Height==peekHeight,
                    "Summary glyph does not alter preview height or take input");
                await Task.Delay(310);
                Assert(n.choiceFeedback!.Opacity>.85&&Math.Abs(n.choiceScale.ScaleY-1)<.01,"Animated summary glyph");
                Middle(n);await Task.Delay(60);Middle(n);await Task.Delay(65);Middle(n);await Task.Delay(295);
                Assert(n.choiceFeedbackSlim==true&&n.choiceScale.ScaleY<.3&&n.choiceDetail.Opacity<.01&&n.UseSlim,"Repeated presses reverse into strip");
                await Task.Delay(480);
                Assert(n.choiceFeedbackSlim==null&&n.choiceFeedback!.Visibility==Visibility.Collapsed,"Feedback disappears automatically");
                Middle(n);
                Preview(n,false);
                Assert(n.choiceFeedbackSlim==null,"Leaving preview cancels feedback");
                var compactHeight=n.end.Height;
                Assert(n.shape==Shape.Compact&&n.InTopZone(At(0,0))&&!n.InTopZone(At(n.topWidth/2+2,0))
                    &&!n.OverInteractiveArea(At(0,CapsuleGap+compactHeight+1)),"Summary persists without enlarging bottom edge");
                var second=await Position(b,work);
                Assert(n.maxOwner.Handle==second&&n.shape==Shape.Bar,"Second window of same process uses its own default");
                Preview(n,true);
                await Position(a,work);
                Assert(n.maxOwner==key&&n.shape==Shape.Peek&&!n.UseSlim,"First choice restored between maximized windows");
                Preview(n,false);
                if(monitors.Length>1){
                    var other=monitors.First(p=>p!=n);
                    await Position(a,other.display!.WorkingArea);
                    Assert(n.shape==Shape.Bar&&other.shape==Shape.Compact&&other.maxOwner==key,"Choice follows window across displays");
                    await Position(a,work);
                }
                await Position(a,new Rect(work.Left+work.Width/4,work.Top,work.Width/2,work.Height/2));
                Assert(!n.maxOwner.Valid&&n.desktop==Desktop.Normal&&n.shape==Shape.Compact&&!n.CanChoose,
                    "Desktop summary has no maximized-window choice");
                var half=n.topWidth/2;
                Assert(n.OverEdge(real)&&n.InTopZone(At(0,0))&&n.InTopZone(At(half-1,7.99))&&n.InTopZone(At(1-half,0)),
                    "Desktop capsule receives the top pixel and the whole vertical gap");
                double scale=GetDpiForWindow(n.handle)/96d;
                int gapPixels=(int)Math.Ceiling(CapsuleGap*scale);
                Assert(Enumerable.Range(0,gapPixels).All(row=>n.OverEdge(new(real.X,real.Y+row)))&&
                    !n.OverEdge(new(real.X,real.Y-1))&&!n.OverEdge(new(real.X,real.Y+gapPixels)),
                    $"Desktop gap covers exactly {gapPixels} physical rows at {scale:P0}");
                Assert(monitors.All(m=>m==n||!m.OverEdge(real)),"Top hover stays on the pointer monitor");
                Assert(!n.InTopZone(At(half+1,0))&&!n.InTopZone(At(-half-1,0))&&!n.InTopZone(At(0,-1))&&
                    !n.InTopZone(At(0,CapsuleGap))&&!n.OverInteractiveArea(At(0,CapsuleGap+n.end.Height+1)),
                    "Desktop sides and bottom do not grow");
                Assert(!n.OverInteractiveArea(At(0,0))&&!n.InDropGap(At(0,0)),
                    "Top gap passes clicks through until desktop preview");
                SetDropButton(true);
                Assert(n.InDropGap(At(0,0))&&!n.OverInteractiveArea(At(0,0)),"Desktop drag bridge still handles files alone");
                SetDropButton(false);
                Preview(n,true);
                Assert(n.shape==Shape.Peek&&n.OverInteractiveArea(At(0,0))&&!n.InTopZone(At(half+1,0))&&n.topWidth==2*half,
                    "Desktop preview keeps only its original narrow approach bridge");
                Middle(n,true);
                Assert(n.peek&&n.choiceFeedbackSlim==null&&windowChoices.Count==1&&!n.CanChoose,
                    "Middle click on desktop cannot change a window preference");
                Preview(n,false);
                await Position(a,new Rect(work.Left+work.Width/4,work.Top,work.Width/2,work.Height));
                Assert(n.desktop==Desktop.Slim&&!n.maxOwner.Valid&&n.shape==Shape.Bar&&!n.CanChoose&&n.OverEdge(real),
                    "Tiled window has top hover without a middle-click override");
                await Position(a,work);
                Assert(n.maxOwner==key&&!n.UseSlim,"Restore then maximize keeps choice");
                await Position(a,bounds);
                SetDropButton(true);
                Assert(!n.InDropGap(At(0,0)),"Hidden monitor ignores drag");
                SetDropButton(false);
                Assert(n.shape==Shape.Hidden&&!n.maxOwner.Valid&&!n.InTopZone(At(0,0)),"Fullscreen excludes top area and window shortcut");
                await Position(a,work);
                prefs.Floating=false;Update();
                Assert(n.end.Height==compactHeight-4&&!n.InTopZone(At(0,0)),"Capsule adds two DIP above and below summary");
                Preview(n,true);
                Assert(n.end.Height==peekHeight-4&&n.edgeBridge.Visibility==Visibility.Collapsed,"Waterfall keeps original height and no bridge");
                Middle(n);Preview(n,false);
                Assert(n.shape==Shape.Bar&&windowChoices.Count==0,"Middle click on visible preview restores default in waterfall");
                prefs.Floating=true;Update();
                n.Open(View.Home);n.Draw(false);n.UpdateLayout();
                Assert(!n.InTopZone(At(0,0))&&!n.OverInteractiveArea(At(0,0))&&n.content.Margin.Top==2&&
                    n.content.Margin.Bottom==2,"Expanded panel keeps its transparent gap and vertical padding");
                SetDropButton(true);
                Assert(n.InDropGap(At(0,0))&&!n.InDropGap(At(n.dropBridge.Width/2+1,2)),"Open panel has drag-only top coverage");
                SetDropButton(false);
                Assert(!n.InDropGap(At(0,0)),"End of drag restores click-through");
                n.Collapse();Update();
                Preview(n,true);Middle(n);Preview(n,false);
                a.Close();await Task.Delay(230);Update();
                Assert(!windowChoices.ContainsKey(key)&&n.maxOwner.Handle==second&&n.UseSlim,"Destroy event forgets closed window");
                a=Create();await Position(a,work);
                Assert(n.shape==Shape.Bar&&windowChoices.Count==0,"New window starts with original setting");
                prefs.MaxSlim=false;Update();
                Preview(n,true);Middle(n);Preview(n,false);
                Assert(n.shape==Shape.Bar&&!prefs.MaxSlim,"Default summary can be made thin temporarily");
                Preview(n,true);Middle(n);Preview(n,false);
                Assert(n.shape==Shape.Compact&&windowChoices.Count==0,"Repeated click returns to summary");
                prefs.MaxSlim=true;Update();
                Assert(original==JsonSerializer.Serialize(prefs),"Temporary choices never enter preferences");
            }
        }finally{
            foreach(var box in boxes)if(box.IsVisible)box.Close();
        }
    }
}
