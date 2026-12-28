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
    bool EdgeActive=>CanChoose&&prefs.Floating&&shape is Shape.Bar or Shape.Compact or Shape.Peek or Shape.Alerts;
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
    System.Drawing.Point lastEdgePointer;
    long lastEdgeMove;
    double topWidth;
    bool InTopZone(Point p)=>EdgeActive&&p.Y>=0&&p.Y<CapsuleGap&&Math.Abs(p.X-ActualWidth/2)<topWidth/2;
    bool OverInteractiveArea(Point p)=>OnIsland(p)||edgeBridge.Visibility==Visibility.Visible&&InTopZone(p);
    bool OverEdge(System.Drawing.Point screenPoint){
        if(!EdgeActive||!initialized||closing||!IsVisible||display==null||
            !display.Bounds.Contains(screenPoint))return false;
        return InTopZone(PointFromScreen(new Point(screenPoint.X,screenPoint.Y)));
    }
    // Headless checks must ignore the user's pointer. The visible native
    // integration probe uses the same input path as the installed window.
    bool HoverEnabled=>!test||screenCheck&&Opacity>0;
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
        edgeWatch.IsEnabled=members.Any(n=>!n.closing&&(n.EdgeActive||n.MayBridgeDrop));
        if(!edgeWatch.IsEnabled)SetDropButton(false);
    }
    void ChangeHover(bool inside){
        if(!HoverEnabled)return;
        if(inside){
            leave.Stop();
            if(!opened&&!peek&&!hover.IsEnabled&&!MouseDownAnywhere())hover.Start();
        }else{
            hover.Stop();
            if(hover.Interval.TotalMilliseconds!=100)hover.Interval=TimeSpan.FromMilliseconds(100);
            if(!opened&&peek&&!leave.IsEnabled)leave.Start();
        }
    }
    void SetupHover(){
        if(leader==this)edgeWatch.Tick+=(_,_)=>{
            var p=Forms.Cursor.Position;
            bool down=MouseDownAnywhere();
            bool moved=lastEdgePointer!=p;
            if(moved||down){lastEdgeMove=Now;lastEdgePointer=p;}
            bool rested=edgeWatch.Interval.TotalMilliseconds>25;
            bool idle=Now-lastEdgeMove>1400;
            if(rested!=idle)edgeWatch.Interval=TimeSpan.FromMilliseconds(idle?78:25);
            SetDropButton(down&&!members.Any(n=>n.dragging||n.moving));
            if(idle&&!dropPressed)return;
            foreach(var n in members){
                if(!n.EdgeActive||n.closing)continue;
                var inside=n.surface.IsMouseOver||n.OverEdge(p);
                // Credit time already spent at the edge while polling was backed off.
                if(inside&&rested&&moved&&!down&&!n.hover.IsEnabled&&!n.peek)
                    n.hover.Interval=TimeSpan.FromMilliseconds(100-Math.Min(75,InactiveMs()));
                n.ChangeHover(inside);
            }
        };
        surface.MouseEnter+=(_,_)=>{leader.SyncMessagePause();ChangeHover(true);};
        surface.MouseLeave+=(_,_)=>{leader.SyncMessagePause();ChangeHover(OverEdge(Forms.Cursor.Position));};
        leave.Tick+=(_,_)=>{leave.Stop();if(!Hovering()&&!opened){peek=false;Draw();}};
        hover.Tick+=(_,_)=>{
            hover.Stop();
            hover.Interval=TimeSpan.FromMilliseconds(100);
            if(!opened&&!dragging&&Hovering()&&!MouseDownAnywhere()){
                peek=true;Draw();leader.SyncMessagePause();
            }
        };
        surface.PreviewMouseWheel+=PreviewWheel;
        surface.PreviewMouseDown+=(_,e)=>{
            if(e.ChangedButton!=MouseButton.Middle||!CanChoose||shape!=Shape.Peek||!peek)return;
            e.Handled=true;
            ToggleWindowChoice();
        };
        edgeBridge.MouseLeftButtonDown+=(_,e)=>{e.Handled=true;Open(View.Home);};
        edgeBridge.MouseRightButtonDown+=(_,e)=>{e.Handled=true;Open(View.Settings);};
    }
}
