using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;
internal partial class Notch
{
    // A retained drawing and two round, independent hit targets. All geometry
    // is relative to the live moving edge; no window resize, bitmap scaling,
    // layout animation or DispatcherTimer drives the water.
    sealed partial class WaterDrops : Grid
    {
        sealed class Art(WaterDrops owner) : FrameworkElement
        {
            internal readonly DrawingGroup Layer=new();
            protected override void OnRender(DrawingContext c)=>c.DrawDrawing(Layer);
            protected override HitTestResult? HitTestCore(PointHitTestParameters p)=>
                owner.Contains(p.HitPoint)?new PointHitTestResult(this,p.HitPoint):null;
        }
        enum Mode { Empty,Mic,Camera,Both,Menu }
        const double ButtonSize=40;
        readonly Art art;
        readonly Button mic=new(),cam=new();
        readonly TranslateTransform micPosition=new(),camPosition=new();
        internal Action<bool>? Request;
        PrivacyState status;
        bool inputBusy,cameraBusy,stopped;
        Mode mode;
        double edge,top,height,shown;
        internal Rect Near {get;private set;}=Rect.Empty;
        internal Rect Far {get;private set;}=Rect.Empty;
        internal Rect MicIcon {get;private set;}=Rect.Empty;
        internal Rect CamIcon {get;private set;}=Rect.Empty;
        internal bool MicCross=>status.Input.Off;
        internal bool CamCross=>status.Camera.Off;
        internal bool HasNeck {get;private set;}
        Rect path=Rect.Empty;

        internal WaterDrops(){
            art=new Art(this);Children.Add(art);
            Add(mic,micPosition,false);
            Add(cam,camPosition,true);
            IsHitTestVisible=false;
        }
        void Add(Button button,TranslateTransform position,bool camera){
            button.SetResourceReference(Control.TemplateProperty,"CaptureButton");
            AutomationProperties.SetAutomationId(button,camera?"CameraControl":"MicrophoneControl");
            button.HorizontalAlignment=HorizontalAlignment.Left;
            button.VerticalAlignment=VerticalAlignment.Top;
            button.Width=button.Height=ButtonSize;
            button.Cursor=Cursors.Hand;
            button.Focusable=button.IsTabStop=false;
            button.RenderTransform=position;
            button.IsHitTestVisible=false;
            button.Visibility=Visibility.Hidden;
            ToolTipService.SetIsEnabled(button,false);
            button.Click+=(_,e)=>{
                e.Handled=true;
                if(button.IsHitTestVisible&&button.IsEnabled&&mode==Mode.Menu)Request?.Invoke(camera);
            };
            button.MouseEnter+=(_,_)=>Feedback(camera,1,126);
            button.MouseLeave+=(_,_)=>Feedback(camera,0,154);
            button.PreviewMouseLeftButtonDown+=(_,_)=>Feedback(camera,-1,74);
            button.PreviewMouseLeftButtonUp+=(_,_)=>Feedback(camera,button.IsMouseOver?1:0,216);
            button.LostMouseCapture+=(_,_)=>Feedback(camera,button.IsMouseOver?1:0,201);
            Children.Add(button);
        }
        static void Describe(Button target,bool camera,CaptureGroup state,bool busy){
            string label=camera?"摄像头":"麦克风";
            string action=camera?"禁用":"静音";
            string undo=camera?"启用":"取消静音";
            string detail=state.Active?"正在使用":!state.ActivityKnown?"占用状态未知":"空闲";
            string title=busy?label+" · 正在切换…":
                state.Failed>0?label+" · 无法确认全部设备状态":
                state.Total==0?"未检测到可用"+label:
                state.Off?$"{label}已{action} · {undo}全部 {state.Total} 个{label}":
                state.Blocked>0?$"部分{label}已{action} · {action}全部 {state.Total} 个{label}":
                $"{label}{detail} · {action}全部 {state.Total} 个{label}";
            if(state.Active&&state.Blocked>0)title+="（仍被占用）";
            if(camera&&!busy&&state.CanChange)title+="\n需要 Windows 管理员许可";
            if(AutomationProperties.GetName(target)!=title)AutomationProperties.SetName(target,title);
            target.IsEnabled=state.CanChange&&!busy;
        }

        // The second sensor only extends the right cap, leaving the left,
        // top and bottom exactly where a single-device indicator sits.
        // x, radius, x2, radius2, mic size, cam size, menu, extra width
        static readonly double[][] poses=[
            [-9,0,-9,0,0,0,0,0],
            [25,16,25,0,17.5,0,0,0],
            [25,16,25,0,0,17.5,0,0],
            [25,16,47,0,15.5,15.5,0,22],
            [30,20,77,20,20,20,1,0]
        ];
        const int X=0,R=1,X2=2,R2=3,MicSize=4,CamSize=5,Menu=6,Extra=7;
        readonly double[] live=(double[])poses[0].Clone();
        readonly SpringAxis[] axes=new SpringAxis[poses[0].Length];
        double progress=1;
        public double Progress {get=>(double)GetValue(ProgressProperty);set=>SetValue(ProgressProperty,value);}
        public static readonly DependencyProperty ProgressProperty=DependencyProperty.Register(
            "Progress",typeof(double),typeof(WaterDrops),new PropertyMetadata(1d,(d,e)=>((WaterDrops)d).MoveTo((double)e.NewValue)));
        static DependencyProperty InkProperty(string name)=>DependencyProperty.Register(
            name,typeof(double),typeof(WaterDrops),new PropertyMetadata(0d,(d,e)=>((WaterDrops)d).QueuePaint()));
        static readonly DependencyProperty MicHover=InkProperty("MicHover"),CamHover=InkProperty("CamHover"),
            MicBlock=InkProperty("MicBlock"),CamBlock=InkProperty("CamBlock"),
            MicUse=InkProperty("MicUse"),CamUse=InkProperty("CamUse");

        void Tint(DependencyProperty key,double value,int ms,bool animate){
            double current=(double)GetValue(key);
            if(animate&&Math.Abs(value-current)>.001){
                SetValue(key,value);
                bool hover=key==MicHover||key==CamHover;
                double lift=hover&&current<-.05&&value>=0?(value-current)*.087:0;
                BeginAnimation(key,Travel(current,value,ms,hover?Float:Dissolve,lift));
            }else{
                BeginAnimation(key,null);SetValue(key,value);
            }
        }
        void Feedback(bool camera,double tone,int ms){
            if(stopped)return;
            Tint(camera?CamHover:MicHover,tone,ms,Animate);
        }
        internal void Show(PrivacyState state,bool peek,bool normal,bool micBusy,bool camBusy,bool animate){
            if(stopped)return;
            var next=peek?Mode.Menu:!normal?Mode.Empty:(state.Input.Active,state.Camera.Active) switch {
                (true,true)=>Mode.Both,(true,false)=>Mode.Mic,(false,true)=>Mode.Camera,_=>Mode.Empty};
            if(state!=status||inputBusy!=micBusy||cameraBusy!=camBusy||next!=mode||!animate){
                var old=status;
                status=state;inputBusy=micBusy;cameraBusy=camBusy;
                Describe(mic,false,state.Input,micBusy);
                Describe(cam,true,state.Camera,camBusy);
                if(old.Input.Off!=MicCross||!animate)Tint(MicBlock,MicCross?1:0,165,animate);
                if(old.Camera.Off!=CamCross||!animate)Tint(CamBlock,CamCross?1:0,165,animate);
                if(old.Input.Active!=state.Input.Active||!animate)Tint(MicUse,state.Input.Active?1:0,146,animate);
                if(old.Camera.Active!=state.Camera.Active||!animate)Tint(CamUse,state.Camera.Active?1:0,146,animate);
                if(next!=Mode.Menu){
                    Tint(MicHover,0,115,animate);Tint(CamHover,0,115,animate);
                }
            }
            if(mode==next&&animate){if(mode!=Mode.Empty&&progress==1)Paint();return;}
            var before=mode;mode=next;
            if(!animate||shown<=.003&&next==Mode.Empty){
                BeginAnimation(ProgressProperty,null);
                MoveTo(1);return;
            }
            int ms=next==Mode.Menu?362:next==Mode.Empty?281:before==Mode.Menu?316:before==Mode.Empty?331:258;
            var dest=poses[(int)mode];
            for(int i=0;i<axes.Length;i++){
                double delta=Math.Abs(dest[i]-live[i]);
                bool far=i is X2 or R2 or CamSize;
                double delay=next==Mode.Menu?(far?.083:0):before==Mode.Menu&&!far?.043:0;
                double bump=i==Menu||next==Mode.Empty?0:Math.Min(i is X or X2?2.8:1.05,delta*(i is R or R2?.048:.065));
                axes[i]=new SpringAxis(live[i],dest[i],ms,.58+delay,bump,axes[i].Speed(progress));
            }
            BeginAnimation(ProgressProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(ms)){
                BeginTime=TimeSpan.FromMilliseconds(-3),FillBehavior=FillBehavior.Stop},
                HandoffBehavior.SnapshotAndReplace);
            MoveTo(0);
        }
        void MoveTo(double t){
            progress=t;
            var end=poses[(int)mode];
            for(int i=0;i<live.Length;i++)live[i]=t>=1?end[i]:axes[i].At(t);
            if(t<=0||t>=1)PaintNow();else QueuePaint();
        }
        internal void Follow(double x,double y,double h,double opacity){
            edge=x;top=y;height=h;shown=opacity;
            if(mode==Mode.Empty&&progress==1&&Near.IsEmpty)return;
            if(progress<1)QueuePaint();else PaintNow();
        }
        // Shell, satellites and hover ink have independent clocks. Sample
        // them together just before the compositor presents this frame.
        bool queued,dirty;
        // Coalesce the shell edge and all eight liquid axes into one layer.
        // Keep a single subscription for the stroke, then disconnect at rest.
        void QueuePaint(){
            if(stopped)return;
            if(!IsLoaded){PaintNow();return;}
            dirty=true;
            if(queued)return;
            queued=true;CompositionTarget.Rendering+=PaintFrame;
        }
        void PaintFrame(object? sender,EventArgs args){
            if(!dirty||!IsLoaded||stopped){DetachPaint();return;}
            dirty=false;Paint();
        }
        void DetachPaint(){
            if(queued){CompositionTarget.Rendering-=PaintFrame;queued=false;}
            dirty=false;
        }
        void PaintNow(){
            DetachPaint();Paint();
        }
        static bool Inside(Rect rect,Point p){
            if(rect.IsEmpty)return false;
            double r=rect.Height*.5;
            double x=p.X-Math.Clamp(p.X,rect.Left+r,Math.Max(rect.Left+r,rect.Right-r)),y=p.Y-rect.Y-r;
            return x*x+y*y<=r*r;
        }
        internal bool Contains(Point p)=>IsHitTestVisible&&(Inside(Near,p)||Inside(Far,p)||path.Contains(p));
        static void Place(Button b,TranslateTransform move,double x,double y,bool ready){
            if(ready){move.X=x-ButtonSize*.5;move.Y=y-ButtonSize*.5;}
            if(b.IsHitTestVisible!=ready)b.IsHitTestVisible=ready;
            var next=ready?Visibility.Visible:Visibility.Hidden;
            if(b.Visibility!=next)b.Visibility=next;
        }
        internal void Stop(){
            stopped=true;
            DetachPaint();
            foreach(var key in new[]{ProgressProperty,MicHover,CamHover,MicUse,CamUse,MicBlock,CamBlock})BeginAnimation(key,null);
            Request=null;
        }
    }
}
