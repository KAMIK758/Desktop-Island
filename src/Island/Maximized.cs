using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Island;

internal partial class Notch
{
    // A window may move between monitors. The choice belongs to its native
    // window lifetime, never to an executable name, screen or saved preferences.
    readonly record struct WindowKey(nint Handle,uint ProcessId,uint ThreadId)
    {
        public bool Valid=>Handle!=0&&ProcessId!=0&&ThreadId!=0;
        public static WindowKey Read(nint hwnd){
            uint thread=GetWindowThreadProcessId(hwnd,out uint pid);
            return thread==0||pid==0?default:new WindowKey(hwnd,pid,thread);
        }
    }
    WindowKey maxOwner;
    readonly Dictionary<WindowKey,bool> windowChoices=new();
    nint destroyHook;
    WinEvent? destroyCallback;
    bool UseSlim=>maxOwner.Valid&&leader.windowChoices.TryGetValue(maxOwner,out bool slim)?slim:prefs.MaxSlim;
    bool CanChoose=>desktop==Desktop.Slim&&maxOwner.Valid&&!opened&&!modal&&!dragging;
    // Hover belongs to the visible capsule, even on the desktop and over a
    // tiled window. Only the middle-click override needs a maximized owner.
    bool EdgeActive=>prefs.Floating&&(desktop is Desktop.Normal or Desktop.Slim)&&
        !opened&&!modal&&!dragging&&shape is Shape.Bar or Shape.Compact or Shape.Peek or Shape.Alerts;
    void WatchWindowChoices(){
        if(windowChoices.Count==0){
            if(destroyHook!=0)UnhookWinEvent(destroyHook);
            destroyHook=0;
        }else if(destroyHook==0){
            destroyCallback??=(_,_,hwnd,obj,child,thread,_)=>{
                if(closing||hwnd==0||obj!=0||child!=0)return;
                var key=windowChoices.Keys.FirstOrDefault(k=>k.Handle==hwnd&&k.ThreadId==thread);
                if(key.Valid&&windowChoices.Remove(key))Ui(()=>{
                    WatchWindowChoices();
                    Each(n=>{if(n.maxOwner==key){n.maxOwner=default;n.PollDesktop();}});
                });
            };
            destroyHook=SetWinEventHook(0x8001,0x8001,0,destroyCallback,0,0,0);
        }
    }
    void PruneWindowChoices(){
        if(windowChoices.Count==0)return;
        foreach(var key in windowChoices.Keys.ToArray())
            if(!IsWindow(key.Handle)||WindowKey.Read(key.Handle)!=key)windowChoices.Remove(key);
        WatchWindowChoices();
    }
    void ToggleWindowChoice(){
        if(!CanChoose||!peek||shape!=Shape.Peek||closing)return;
        // A task switch may precede the delayed desktop refresh. Never use a
        // stale preview to change another window's state.
        if(InspectDesktop(out var current)!=Desktop.Slim||current!=maxOwner){
            PollDesktop();return;
        }
        bool next=!UseSlim;
        if(next==prefs.MaxSlim)leader.windowChoices.Remove(current);
        else leader.windowChoices[current]=next;
        leader.WatchWindowChoices();
        ShowChoiceFeedback(next);
    }

    const double CapsuleGap=8;
    readonly Grid surface=new();
    // Only after a preview is visible does the gap need an actual hit surface
    // (otherwise a middle click at y=0 could close a browser tab underneath).
    readonly Border edgeBridge=new(){
        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,
        Height=CapsuleGap,Visibility=Visibility.Collapsed,
        Background=new SolidColorBrush(Color.FromArgb(1,0,0,0)),Cursor=Cursors.Hand
    };
    readonly DispatcherTimer edgeWatch=new(){Interval=TimeSpan.FromMilliseconds(25)};
    readonly DispatcherTimer panelLeave=new(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(1500)};
    bool panelVisited;
    bool PanelBusy=>modal||dragging||receivingDrop||scrubbing||surface.IsMouseCaptureWithin;
    void ResetPanelLeave(){
        panelLeave.Stop();
        panelVisited=false;
    }
    void TrackPanelPointer(bool inside){
        // A tray command can open the panel while the mouse is still across the
        // desktop. Start counting only after an actual visit, once per exit.
        if(inside)panelVisited=true;
        if(inside||PanelBusy)panelLeave.Stop();
        else if(panelVisited&&!panelLeave.IsEnabled)panelLeave.Start();
    }
    double topWidth;
    // Work in the current monitor's DIPs. Use recent motion only. Crossing
    // the edge at speed must not penalize a pointer already at rest.
    readonly Queue<(long Time,Point Position)> approach=new();
    bool PassingAcross(Point point,long time){
        while(approach.Count>0&&time-approach.Peek().Time>64)approach.Dequeue();
        bool crossing=false;
        if(approach.TryPeek(out var start)&&time-start.Time>=20){
            var d=point-start.Position;
            crossing=Math.Abs(d.X)>Math.Max(24,(time-start.Time)*.84)&&Math.Abs(d.X)>Math.Abs(d.Y)*1.6;
        }
        approach.Enqueue((time,point));
        return crossing;
    }
    void SampleApproach(System.Drawing.Point p){
        if(hover.IsEnabled)PassingAcross(PointFromScreen(new Point(p.X,p.Y)),Now);
    }
    bool InTopZone(Point p)=>EdgeActive&&p.Y>=0&&p.Y<CapsuleGap&&Math.Abs(p.X-ActualWidth/2)<topWidth/2;
    bool OverInteractiveArea(Point p)=>OnIsland(p)||water.Contains(p)||edgeBridge.Visibility==Visibility.Visible&&InTopZone(p);
    bool OverEdge(System.Drawing.Point screenPoint){
        if(!EdgeActive||!initialized||closing||!IsVisible||display==null||
            !display.Bounds.Contains(screenPoint))return false;
        return InTopZone(PointFromScreen(new Point(screenPoint.X,screenPoint.Y)));
    }
    // Headless checks must ignore the user's pointer. The visible native
    // integration probe uses the same input path as the installed window.
    bool HoverEnabled=>!leader.snipping&&(!test||screenCheck&&Opacity>0);
    bool Hovering()=>surface.IsMouseOver||OverEdge(Forms.Cursor.Position);
    void UpdateEdge(double width){
        // Only bridge the gap straight above the visible capsule. No side or
        // bottom padding, and no invisible expansion along the title bar in Peek.
        if(!peek||topWidth==0)topWidth=Math.Max(0,width-2*Shoulder);
        edgeBridge.Width=topWidth;
        edgeBridge.Visibility=EdgeActive&&peek?Visibility.Visible:Visibility.Collapsed;
        dropBridge.Width=Math.Max(0,width-2*Shoulder);
        RefreshDropBridge();
        leader.UpdateEdgeWatch();
    }
    void UpdateEdgeWatch(){
        if(leader!=this||!HoverEnabled||closing)return;
        edgeWatch.IsEnabled=members.Any(n=>!n.closing&&(n.EdgeActive||n.MayBridgeDrop||n.hover.IsEnabled));
        if(!edgeWatch.IsEnabled)SetDropButton(false);
    }
    void ChangeHover(bool inside){
        if(!HoverEnabled)return;
        if(opened){TrackPanelPointer(inside);return;}
        if(inside){
            leave.Stop();
            if(!opened&&!peek&&!hover.IsEnabled&&!MouseDownAnywhere()){
                approach.Clear();hover.Start();SampleApproach(Forms.Cursor.Position);
                leader.UpdateEdgeWatch();
            }
        }else{
            if(hover.IsEnabled){hover.Stop();leader.UpdateEdgeWatch();}
            if(!scrubbing&&!opened&&peek&&!leave.IsEnabled)leave.Start();
        }
    }
    void SetupHover(){
        panelLeave.Tick+=(_,_)=>{
            panelLeave.Stop();
            if(!opened||closing||PanelBusy||PointerOnPanel())return;
            Collapse();
        };
        if(leader==this)edgeWatch.Tick+=(_,_)=>{
            SetDropButton(MouseDownAnywhere()&&!members.Any(n=>n.dragging||n.moving));
            var p=Forms.Cursor.Position;
            foreach(var n in members){
                if(n.closing)continue;
                n.SampleApproach(p);
                if(n.opened&&n.HoverEnabled){
                    // The animated outline can move past a stationary pointer.
                    // Use the same per-monitor hit test as native clicks.
                    n.TrackPanelPointer(n.PointerOnPanel(p));
                }else if(n.EdgeActive)n.ChangeHover(n.surface.IsMouseOver||n.OverEdge(p));
            }
            UpdateEdgeWatch();
        };
        surface.MouseEnter+=(_,_)=>{leader.SyncMessagePause();ChangeHover(true);};
        surface.MouseLeave+=(_,_)=>{leader.SyncMessagePause();ChangeHover(OverEdge(Forms.Cursor.Position));};
        leave.Tick+=(_,_)=>{leave.Stop();if(!scrubbing&&!Hovering()&&!opened){peek=false;Draw();}};
        hover.Tick+=(_,_)=>{
            hover.Stop();
            if(!opened&&!dragging&&Hovering()&&!MouseDownAnywhere()){
                var pt=Forms.Cursor.Position;
                if(PassingAcross(PointFromScreen(new Point(pt.X,pt.Y)),Now)){
                    hover.Start();
                }else{
                    peek=true;Draw();leader.SyncMessagePause();
                }
            }
            leader.UpdateEdgeWatch();
        };
        surface.PreviewMouseWheel+=PreviewWheel;
        surface.PreviewMouseDown+=(_,e)=>{
            if(e.ChangedButton!=MouseButton.Middle||!CanChoose||shape!=Shape.Peek||!peek||water.Contains(e.GetPosition(this)))return;
            e.Handled=true;
            ToggleWindowChoice();
        };
        edgeBridge.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;Open(View.Home);};
        edgeBridge.MouseRightButtonDown+=(_,e)=>{e.Handled=true;Open(View.Settings);};
    }
}
