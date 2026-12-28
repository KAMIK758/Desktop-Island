using System.Windows;
using System.Windows.Media;

namespace Island;
internal partial class Notch
{
    sealed partial class WaterDrops
    {
        static T Frozen<T>(T resource) where T:Freezable {resource.Freeze();return resource;}
        static readonly Brush Gap=Frozen(new SolidColorBrush(Color.FromArgb(1,0,0,0)));
        static readonly Brush Surface=Frozen(new LinearGradientBrush(Color.FromRgb(19,20,23),Color.FromRgb(6,6,8),88));
        static readonly Pen Lip=Frozen(new Pen(new LinearGradientBrush(
            Color.FromArgb(56,229,235,247),Color.FromArgb(7,255,255,255),83),.8));
        static readonly Brush CatchLight=Frozen(new RadialGradientBrush(
            Color.FromArgb(26,215,228,244),Color.FromArgb(0,215,228,244)){
                GradientOrigin=new Point(.31,.03),Center=new Point(.36,.05),RadiusX=.52,RadiusY=.49});
        static readonly Brush Flame=B("#FFB14B"),Jade=B("#51E996"),Red=B("#FF494F");
        static readonly Brush Halo=B("#1BFFFFFF"),Shade=B("#42000000");
        static readonly Pen Strike=Frozen(new Pen(Red,2.5){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round});
        static readonly Pen Waiting=Frozen(new Pen(Gold,1.6){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round});
        // Optical centre and stroke weights are tuned independently of font/DPI.
        static readonly Geometry Recorder=Frozen(Geometry.Parse(
            "M6,2.65 Q6,0 8.65,0 L11.35,0 Q14,0 14,2.65 L14,8.6 C14,13.6 6,13.6 6,8.6 Z "+
            "M2.7,8.8 C2.7,7.6 4.6,7.6 4.6,8.8 C4.6,16.35 15.4,16.35 15.4,8.8 "+
            "C15.4,7.6 17.3,7.6 17.3,8.8 Q17.3,15.25 11,16.2 L11,18.1 L13.5,18.1 "+
            "C14.85,18.1 14.85,20 13.5,20 L6.5,20 C5.15,20 5.15,18.1 6.5,18.1 "+
            "L9,18.1 L9,16.2 Q2.7,15.25 2.7,8.8 Z"));
        static readonly Geometry Video=Frozen(Geometry.Parse(
            "M0,6 Q0,3.1 2.95,3.1 L10.55,3.1 Q13.5,3.1 13.5,6 L13.5,14 Q13.5,16.9 10.55,16.9 "+
            "L2.95,16.9 Q0,16.9 0,14 Z M15.1,7.1 L18.55,4.65 Q20,3.65 20,5.65 L20,14.35 "+
            "Q20,16.35 18.55,15.35 L15.1,12.9 Z"));
        static Rect Box(double x,double y,double size)=>size<.24?Rect.Empty:new Rect(x-size*.5,y-size*.5,size,size);
        // Lay down all the ink before any highlights. When the new caps are
        // still nested, their antialiased outlines need only the exposed part.
        static void Body(DrawingContext dc,Rect bounds,double exposed){
            if(bounds.IsEmpty||exposed<=0)return;
            double r=bounds.Height*.5;
            if(exposed<1.5)dc.PushOpacity(Ease(exposed/1.5));
            dc.DrawRoundedRectangle(Ink,null,bounds,r,r);
            if(exposed<1.5)dc.Pop();
        }
        // This reflection lives wholly inside each released cap. Its
        // position follows the extension, not the time since MouseEnter,
        // so it takes the same path back after an interruption.
        readonly TranslateTransform streakPosition=new();
        Pen? streak;
        double glimmer;
        void Reflect(double split,double scale,double count){
            glimmer=0;
            if(progress<=0||progress>=1||!Animate)return;
            double speed=Math.Abs(axes[Menu].Speed(progress))*96+
                Math.Abs(axes[R].Speed(progress))*3.8+
                Math.Abs(axes[X].Speed(progress))*1.46+
                Math.Abs(axes[Mic].Speed(progress)+axes[Cam].Speed(progress)+axes[Loc].Speed(progress))*36;
            glimmer=.84*Ease(speed)*Ease(scale);
            if(glimmer<.002)return;
            if(streak==null){
                var brush=new RadialGradientBrush(new GradientStopCollection{
                    new(Color.FromArgb(102,216,241,255),0),
                    new(Color.FromArgb(56,202,226,255),.42),
                    new(Color.FromArgb(0,183,210,247),1)}){
                    Center=new(.5,.055),GradientOrigin=new(.5,.055),
                    RadiusX=.314,RadiusY=.228,RelativeTransform=streakPosition
                };
                streak=new Pen(brush,1.04);
            }
            streakPosition.X=-.49+.31*Ease(scale)+.13*Ease((count-1)*.5)+.47*Ease((split-.48)/.54);
        }
        void Disc(DrawingContext dc,Rect bounds,double shine,double hover){
            if(bounds.IsEmpty||shine<.003)return;
            double r=bounds.Height*.5;
            if(r<.2)return;
            bool release=glimmer>.002&&r>5&&(bounds==Near||bounds==Far||bounds==Third);
            dc.PushOpacity(shine);
            bounds.Inflate(-.12,-.12);
            dc.DrawRoundedRectangle(Surface,Lip,bounds,r-.12,r-.12);
            if(r>3){
                dc.PushOpacity(Math.Clamp(.34+.66*(1-shine)+.44*hover,0,1));
                dc.DrawRoundedRectangle(CatchLight,null,bounds,r-.12,r-.12);
                dc.Pop();
            }
            if(release){
                Rect inside=bounds;
                inside.Inflate(-1.29,-1.29);
                dc.PushOpacity(glimmer);
                dc.DrawRoundedRectangle(null,streak,inside,inside.Height*.5,inside.Height*.5);
                dc.Pop();
            }
            if(Math.Abs(hover)>.001&&r>1){
                dc.PushOpacity(Math.Clamp(Math.Abs(hover),0,1));
                bounds.Inflate(-.58,-.58);
                dc.DrawRoundedRectangle(hover>0?Halo:Shade,null,bounds,r-.7,r-.7);
                dc.Pop();
            }
            dc.Pop();
        }

        // Group adjoining caps before laying down any glass or edge light.
        // A receding camera and a shrinking microphone can share the same
        // pixels, but an individual rim must never cross the other symbol.
        void FinishDrops(DrawingContext dc,double front,double h1,double h2){
            var skin=Near;
            double light=front,hover=h1;
            void AddCap(Rect cap,double tone){
                if(cap.IsEmpty)return;
                double gap=cap.Left-skin.Right;
                if(gap>0){
                    double free=Ease(gap/7);
                    Disc(dc,skin,light*free,hover);
                    skin=cap;light=front*free;hover=tone;
                    return;
                }
                double extra=cap.Right-skin.Right;
                if(extra<=0)return;
                // The narrow bridge has become a single capsule by the
                // time its highlight returns. Follow its outermost edge.
                double radius=Math.Min(skin.Height,cap.Height)*.5;
                double likeness=Ease(1-Math.Abs(skin.Height-cap.Height)*.125);
                double distance=radius*Mix(.22,1,likeness);
                light*=1-Ease(extra/distance);
                // Follow the opacity of the emerging cap for the first
                // subpixel, without moving a fully hidden rim.
                skin.Width+=extra<1.5?extra*Ease(extra/1.5):extra;
            }
            AddCap(Far,h2);AddCap(Third,0);
            Disc(dc,skin,light,hover);
        }

        // Join with paired cubic curves, tangent to the moving rim. Their
        // narrow waist shrinks to zero before the two circular rims appear.
        static bool Neck(DrawingContext dc,double left,double right,double y,double r,double height,bool root){
            double gap=right-left;
            if(r<.4||gap>=7||gap<=-2*r)return false;
            double film=1-Soften((gap+2.3)/9.3);
            if(film<.01)return false;
            double radius=Math.Min(r,height*.46);
            double bulge=radius*(.2+.64*Math.Sqrt(film));
            double narrow=bulge*(.07+.83*film);
            if(!root&&gap<0){
                // Flatten the waist continuously as the circles overlap.
                // Leaving two intersecting circles here creates a sharp
                // notch immediately before the final camera-only pose.
                double fuse=Soften(-gap/radius);
                bulge=Mix(bulge,radius,fuse);
                narrow=Mix(narrow,radius,fuse);
            }
            double inset=radius-Math.Sqrt(Math.Max(0,radius*radius-bulge*bulge));
            double a=left-(root?Math.Max(5,bulge*.65):inset),b=right+inset;
            if(b<=a+.03)return false;
            double m=(a+b)*.5,w=(b-a)*.5;
            // At the circular contact the Bezier handle is perpendicular to
            // the radius. Both halves also share a horizontal waist tangent.
            double tangent=bulge/Math.Max(.01,radius-inset);
            double bend=Math.Min(w*.55/Math.Max(.4,tangent),Math.Max(.04,(bulge-narrow)*.78));
            double side=tangent*bend,baseSide=root?Math.Min(side,.52*bend):side;
            var geometry=new StreamGeometry();
            using(var c=geometry.Open()){
                c.BeginFigure(new Point(a,y-bulge),true,true);
                c.BezierTo(new(a+baseSide,y-bulge+bend),new(m-w*.38,y-narrow),new(m,y-narrow),true,true);
                c.BezierTo(new(m+w*.38,y-narrow),new(b-side,y-bulge+bend),new(b,y-bulge),true,true);
                c.LineTo(new Point(b,y+bulge),true,true);
                c.BezierTo(new(b-side,y+bulge-bend),new(m+w*.38,y+narrow),new(m,y+narrow),true,true);
                c.BezierTo(new(m-w*.38,y+narrow),new(a+baseSide,y+bulge-bend),new(a,y+bulge),true,true);
            }
            geometry.Freeze();
            dc.PushOpacity(Ease(film*3.2));
            dc.DrawGeometry(Ink,null,geometry);
            dc.Pop();
            return true;
        }
        static readonly Geometry WaitArc=Frozen(Geometry.Parse("M16.14,14.48 A2.66,2.66 0 1 1 14.40,17.55"));
        void Icon(DrawingContext dc,Rect box,Geometry glyph,Brush active,double used,double cross,
                         CaptureGroup state,bool busy,double opacity,double hover){
            if(box.IsEmpty||opacity<.003)return;
            double size=box.Width*(1+hover*(hover<0?.115:.065));
            double x=box.Left+box.Width*.5,y=box.Top+box.Height*.5+.8*Math.Max(0,-hover);
            dc.PushOpacity(Math.Clamp(opacity,0,1));
            dc.PushTransform(new MatrixTransform(size/20,0,0,size/20,x-size*.5,y-size*.5));
            var color=state.CanChange?White:Dim;
            if(used<.999)dc.DrawGeometry(color,null,glyph);
            if(used>.001){
                dc.PushOpacity(Math.Clamp(used,0,1));
                dc.DrawGeometry(active,null,glyph);dc.Pop();
            }
            if(cross>.001){
                dc.PushOpacity(Ease(cross*2));
                double seal=.74+.26*cross+.052*Math.Sin(cross*Math.PI);
                dc.PushTransform(new ScaleTransform(seal,seal,17.3,16.8));
                dc.DrawEllipse(Ink,null,new Point(17.3,16.8),6.45,6.45);
                double down=Ease(cross/.76),up=Ease((cross-.27)/.73);
                dc.DrawLine(Strike,new(14.5,14),new(14.5+5.6*down,14+5.6*down));
                if(up>.001)dc.DrawLine(Strike,new(14.5,19.6),new(14.5+5.6*up,19.6-5.6*up));
                dc.Pop();dc.Pop();
            }else if(busy||state.Blocked>0&&!state.Off||state.Failed>0){
                dc.DrawEllipse(Ink,null,new Point(17,17),4.6,4.6);
                if(busy){
                    dc.PushTransform(waitingTurn);
                    dc.DrawGeometry(null,Waiting,WaitArc);
                    dc.Pop();
                }
                else dc.DrawLine(Waiting,new Point(14.7,17),new Point(19.3,17));
            }
            dc.Pop();dc.Pop();
        }

        // Navigation pointer drawn in vector units. The optical centre is
        // slightly above the lower notch. The outline stays legible at 125%.
        static readonly Geometry Compass=Frozen(Geometry.Parse(
            "M1.72,10.85 L18.17,1.32 L14.24,18.72 L10.66,11.75 Z"));
        static readonly Pen SkyLine=Frozen(new Pen(B("#71CCFF"),1.96){
            StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round});
        static readonly Brush SkyWash=Frozen(new LinearGradientBrush(
            Color.FromArgb(92,104,210,255),Color.FromArgb(13,85,155,255),126));
        static void Pointer(DrawingContext dc,Rect box,double opacity,double tilt){
            if(box.IsEmpty||opacity<.003)return;
            double k=box.Width/20;
            dc.PushOpacity(Math.Clamp(opacity,0,1));
            var pose=new Matrix(k,0,0,k,box.X,box.Y);
            if(Math.Abs(tilt)>.001)pose.RotateAt(tilt,box.X+box.Width*.5,box.Y+box.Height*.5);
            dc.PushTransform(new MatrixTransform(pose));
            dc.DrawGeometry(SkyWash,SkyLine,Compass);
            dc.Pop();dc.Pop();
        }

        // Keep the radius and left anchor fixed as occupancy changes. Give
        // each icon a continuous share of the row, instead of snapping visible
        // ones to their new slots when an earlier member appears or leaves.
        static double Mix(double a,double b,double t)=>a+(b-a)*t;
        void Paint(){
            if(stopped)return;
            double r=live[R];
            bool visible=shown>.005&&height>1&&r>.3;
            if(!visible&&Near.IsEmpty)return;
            Near=Far=Third=MicIcon=CamIcon=LocationIcon=path=Rect.Empty;
            HasNeck=false;
            using var dc=art.Layer.Open();
            if(!visible){
                IsHitTestVisible=false;
                Place(mic,micPosition,0,0,false);Place(cam,camPosition,0,0,false);
                return;
            }
            double shoulder=4*(1-top/CapsuleGap)*Ease((live[X]+5)/30);
            double x=edge+live[X]+shoulder;
            double a=Math.Clamp(live[Mic],0,1.055),b=Math.Clamp(live[Cam],0,1.055),c=Math.Clamp(live[Loc],0,1.055);
            double count=a+b+c,scale=Math.Min(1,r/16);
            double menu=Math.Clamp(live[Menu],0,1.032),split=Math.Min(1,menu);
            double pitch=22*scale,extra=Math.Max(0,count-1);
            // Join the circular and capsule regimes with a continuous slope.
            double span=extra*pitch*(extra<.16?1-Math.Pow(1-extra/.16,2):1);
            double left=x+(span-pitch*count)*.5;
            double mx=Mix(left+a*pitch*.5,x,split);
            const double step=ButtonSize+7;
            double cx=Mix(left+(a+b*.5)*pitch,x+step,menu);
            // The last droplet follows a little behind the first two. A new
            // location signal during preview emerges from the camera's rim.
            double follow=menu-.135*menu*(1-menu);
            double lx=Mix(left+(a+b+c*.5)*pitch,x+2*step-31*(1-c),follow);
            double body=span*(1-Ease(split*1.29));
            double size=17.5-2*Ease(count-1);
            double glyph=Mix(size,ButtonSize*.5,split)*scale;
            double m=a*glyph,k=b*glyph,l=c*glyph;
            // As the cap separates the two further discs already sit under
            // their glyphs. There is no frame where an icon floats in a gap.
            double s=menu>.0001?r*Math.Min(1,b):0;
            double t=menu>.0001?r*Math.Min(1,c):0;
            double y=Math.Max(1+Math.Max(r,Math.Max(s,t)),top+Math.Min(height*.5,21+3*split));
            Near=new Rect(x-r,y-r,2*r+body,2*r);
            Far=Box(cx,y,s*2);Third=Box(lx,y,t*2);
            MicIcon=Box(mx,y,m);CamIcon=Box(cx,y,k);LocationIcon=Box(lx,y,l);
            bool interactive=mode!=Mode.Empty&&shown>.3&&r>4;
            bool ready=interactive&&Previewing(mode)&&menu>.78&&s>17&&cx-x>40;
            if(IsHitTestVisible!=interactive)IsHitTestVisible=interactive;
            Place(mic,micPosition,x,y,ready);
            Place(cam,camPosition,cx,y,ready);
            if(interactive&&x>edge){
                // Invisible horizontal bridge only. No third button and no
                // enlargement below the row, even on mixed-DPI systems.
                double last=Math.Max(x+body,Math.Max(s>.3?cx:x,t>.3?lx:x));
                path=new Rect(edge-6,y-9,last+6-edge,18);
                dc.DrawRectangle(Gap,null,path);
            }
            dc.PushOpacity(Math.Clamp(shown,0,1));
            double g=x-r-edge,farStart=cx-s,join=x+r+body;
            double lastEdge=s>.3?Math.Max(join,cx+s):join;
            HasNeck=Neck(dc,edge,x-r,y,r,height,true);
            if(s>.3)HasNeck|=Neck(dc,join,farStart,y,Math.Min(r,s),height,false);
            if(t>.3)HasNeck|=Neck(dc,lastEdge,lx-t,y,Math.Min(t,lastEdge==join?r:s),height,false);
            double front=Ease((g+1)/9);
            double h1=(double)GetValue(MicHover),h2=(double)GetValue(CamHover);
            Body(dc,Near,2);
            Body(dc,Far,Math.Max(cx+s-join,s-r));
            Body(dc,Third,Math.Max(lx+t-lastEdge,t-Math.Max(r,s)));
            Reflect(split,scale,count);
            FinishDrops(dc,front,h1,h2);
            Icon(dc,MicIcon,Recorder,Flame,(double)GetValue(MicUse),(double)GetValue(MicBlock),status.Input,inputBusy,
                Ease((mx-edge+1)/21)*Ease(m/13),h1);
            Icon(dc,CamIcon,Video,Jade,(double)GetValue(CamUse),(double)GetValue(CamBlock),status.Camera,cameraBusy,
                Ease((cx-edge+1)/21)*Ease(k/13),h2);
            // Slightly tip the arrow into the split. Derive it from the live
            // springs so interruption never resets a separate rotation clock.
            double tilt=11*(c-1)+15*menu*(1-menu);
            Pointer(dc,LocationIcon,Ease((lx-edge+1)/21)*Ease(l/13),tilt);
            dc.Pop();
        }
    }
}
