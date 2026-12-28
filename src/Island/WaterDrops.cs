using System.Diagnostics;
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
        // The three low bits are stable icon slots. In preview the two
        // controls are present even when capture is idle.
        [Flags] enum Mode { Empty=0, Mic=1, Camera=2, Location=4, Menu=8 }
        static bool Previewing(Mode m)=>(m&Mode.Menu)!=0;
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
        internal Rect Third {get;private set;}=Rect.Empty;
        internal Rect LocationIcon {get;private set;}=Rect.Empty;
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
                if(button.IsHitTestVisible&&button.IsEnabled&&Previewing(mode))Request?.Invoke(camera);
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

        // Animate the presence of each symbol. Layout is computed from
        // these continuous weights, so no icon needs a discrete slot swap.
        const int X=0,R=1,Mic=2,Cam=3,Loc=4,Menu=5;
        static double[] Pose(Mode slots){
            bool menu=Previewing(slots);
            return [slots==Mode.Empty?-9:menu?30:25,slots==Mode.Empty?0:menu?20:16,
                (slots&Mode.Mic)!=0?1:0,(slots&Mode.Camera)!=0?1:0,
                (slots&Mode.Location)!=0?1:0,menu?1:0];
        }
        static readonly double[][] poses=Enumerable.Range(0,16).Select(i=>Pose((Mode)i)).ToArray();
        readonly double[] live=(double[])poses[0].Clone();
        readonly SpringAxis[] axes=new SpringAxis[poses[0].Length];
        double progress=1;
        public double Progress {get=>(double)GetValue(ProgressProperty);set=>SetValue(ProgressProperty,value);}
        public static readonly DependencyProperty ProgressProperty=DependencyProperty.Register(
            "Progress",typeof(double),typeof(WaterDrops),new PropertyMetadata(1d,(d,e)=>((WaterDrops)d).Advance((double)e.NewValue)));
        static DependencyProperty InkProperty(string name)=>DependencyProperty.Register(
            name,typeof(double),typeof(WaterDrops),new PropertyMetadata(0d,(d,e)=>((WaterDrops)d).QueuePaint()));
        static readonly DependencyProperty MicHover=InkProperty("MicHover"),CamHover=InkProperty("CamHover"),
            MicBlock=InkProperty("MicBlock"),CamBlock=InkProperty("CamBlock"),
            MicUse=InkProperty("MicUse"),CamUse=InkProperty("CamUse");

        // Keep the current ink until WPF supplies the first clock tick.
        // An interrupted hover, press or release can share the same frame
        // with a change in device state. Only the latest target may settle.
        void Tint(DependencyProperty key,double value,int ms,bool animate){
            double current=(double)GetValue(key);
            if(animate&&Math.Abs(value-current)>.001){
                SetValue(key,value);
                bool hover=key==MicHover||key==CamHover;
                double lift=hover&&current<-.05&&value>=0?(value-current)*.087:0;
                BeginCue(this,key,Travel(current,value,ms,hover?Float:Dissolve,lift));
            }else{
                SetValue(key,value);BeginAnimation(key,null);
            }
        }
        // The small wait arc uses a retained transform only. It should not
        // rebuild all the water geometry or leave a frame callback running.
        readonly RotateTransform waitingTurn=new(0,17,17);
        bool spinWanted,spinning;
        void SyncTurn(){
            bool active=spinWanted&&!stopped&&shown>.005&&height>1;
            if(spinning==active)return;
            spinning=active;
            waitingTurn.BeginAnimation(RotateTransform.AngleProperty,!active?null:
                new DoubleAnimation(0,360,TimeSpan.FromMilliseconds(964)){RepeatBehavior=RepeatBehavior.Forever});
        }
        void Feedback(bool camera,double tone,int ms){
            if(stopped)return;
            Tint(camera?CamHover:MicHover,tone,ms,Animate);
        }
        internal void Show(PrivacyState state,bool peek,bool normal,bool micBusy,bool camBusy,bool animate){
            if(stopped)return;
            var next=peek?Mode.Menu|Mode.Mic|Mode.Camera:!normal?Mode.Empty:
                (state.Input.Active?Mode.Mic:0)|(state.Camera.Active?Mode.Camera:0);
            if((normal||peek)&&state.LocationActive)next|=Mode.Location;
            bool preview=Previewing(next);
            spinWanted=animate&&((micBusy&&(next&Mode.Mic)!=0&&!state.Input.Off)
                              ||(camBusy&&(next&Mode.Camera)!=0&&!state.Camera.Off));
            SyncTurn();
            if(state!=status||inputBusy!=micBusy||cameraBusy!=camBusy||next!=mode||!animate){
                var old=status;
                status=state;inputBusy=micBusy;cameraBusy=camBusy;
                Describe(mic,false,state.Input,micBusy);
                Describe(cam,true,state.Camera,camBusy);
                if(old.Input.Off!=MicCross||!animate)Tint(MicBlock,MicCross?1:0,165,animate);
                if(old.Camera.Off!=CamCross||!animate)Tint(CamBlock,CamCross?1:0,165,animate);
                if(old.Input.Active!=state.Input.Active||!animate)Tint(MicUse,state.Input.Active?1:0,146,animate);
                if(old.Camera.Active!=state.Camera.Active||!animate)Tint(CamUse,state.Camera.Active?1:0,146,animate);
                AutomationProperties.SetName(art,(next&Mode.Location)!=0?"正在使用定位":"");
                if(!preview){
                    Tint(MicHover,0,115,animate);Tint(CamHover,0,115,animate);
                }
            }
            if(mode==next&&animate){if(mode!=Mode.Empty&&progress==1)Paint();return;}
            var before=mode;mode=next;
            if(!animate||shown<=.003&&next==Mode.Empty){
                BeginAnimation(ProgressProperty,null);
                MoveTo(1);return;
            }
            bool wasPreview=Previewing(before);
            int ms=next==Mode.Empty?282:preview&&!wasPreview?368:wasPreview&&!preview?324:
                before==Mode.Empty?340:preview?247:274;
            var dest=poses[(int)mode];
            for(int i=0;i<axes.Length;i++){
                double delta=Math.Abs(dest[i]-live[i]);
                double turn=i switch {Menu=>.654,Cam=>.617,Loc=>.66,_=>.58};
                // Radius and glyph animation finish with one small crest.
                // The split moves the farthest icon last, along the same
                // clock. Preserve the tangent on every interrupted change.
                double bump=next==Mode.Empty||dest[i]==0?0:i switch {
                    X=>Math.Min(2.65,delta*.062),R=>Math.Min(.94,delta*.049),
                    Menu=>.026*delta,_=>.038*delta
                };
                axes[i]=new SpringAxis(live[i],dest[i],ms,turn,bump,axes[i].Speed(progress));
            }
            const double lead=4.4;
            cadence.Reset(ms,lead);
            stamp=0;firstPaint=true;
            BeginAnimation(ProgressProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(ms)){
                BeginTime=TimeSpan.FromMilliseconds(-lead),FillBehavior=FillBehavior.Stop},
                HandoffBehavior.SnapshotAndReplace);
            MoveTo(0);
        }
        // The shell and the droplets incur the same cold-layout cost. Use
        // the same bounded phase recovery on both, while allowing an
        // occupancy-only change to run without a shell clock.
        FrameTiming cadence;
        long stamp;
        bool firstPaint;
        void Advance(double phase){
            long now=Stopwatch.GetTimestamp();
            double elapsed=stamp==0?0:(now-stamp)*1000d/Stopwatch.Frequency;
            stamp=now;
            MoveTo(cadence.Read(phase,elapsed));
        }
        void MoveTo(double t){
            progress=t;
            if(t>=1)firstPaint=false;
            var end=poses[(int)mode];
            for(int i=0;i<live.Length;i++)live[i]=t>=1?end[i]:axes[i].At(t);
            if(t<=0||t>=1)PaintNow();else QueuePaint();
        }
        internal void Follow(double x,double y,double h,double opacity){
            edge=x;top=y;height=h;shown=opacity;
            if(spinWanted)SyncTurn();
            if(mode==Mode.Empty&&progress==1&&Near.IsEmpty)return;
            if(progress<1)QueuePaint();else PaintNow();
        }
        // Shell, satellites and hover ink have independent clocks. Sample
        // them together just before the compositor presents this frame.
        bool queued,dirty;
        // Coalesce the shell edge and all liquid axes into one layer.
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
            if(firstPaint&&stamp!=0){firstPaint=false;stamp=Stopwatch.GetTimestamp();}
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
        internal bool Contains(Point p)=>IsHitTestVisible&&(Inside(Near,p)||Inside(Far,p)||Inside(Third,p)||path.Contains(p));
        static void Place(Button b,TranslateTransform move,double x,double y,bool ready){
            if(ready){move.X=x-ButtonSize*.5;move.Y=y-ButtonSize*.5;}
            if(b.IsHitTestVisible!=ready)b.IsHitTestVisible=ready;
            var next=ready?Visibility.Visible:Visibility.Hidden;
            if(b.Visibility!=next)b.Visibility=next;
        }
        internal void Stop(){
            stopped=true;
            SyncTurn();
            DetachPaint();
            foreach(var key in new[]{ProgressProperty,MicHover,CamHover,MicUse,CamUse,MicBlock,CamBlock})BeginAnimation(key,null);
            Request=null;
        }
    }
}
