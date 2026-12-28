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
        static void Disc(DrawingContext dc,double x,double y,double r,double shine,double hover,double extra=0){
            if(r<.2)return;
            var bounds=new Rect(x-r,y-r,2*r+extra,2*r);
            dc.DrawRoundedRectangle(Ink,null,bounds,r,r);
            if(shine<.003)return;
            dc.PushOpacity(shine);
            bounds.Inflate(-.12,-.12);
            dc.DrawRoundedRectangle(Surface,Lip,bounds,r-.12,r-.12);
            if(r>3){
                dc.PushOpacity(Math.Clamp(.34+.66*(1-shine)+.44*hover,0,1));
                dc.DrawRoundedRectangle(CatchLight,null,bounds,r-.12,r-.12);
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
        static void Icon(DrawingContext dc,Rect box,Geometry glyph,Brush active,double used,double cross,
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
                if(busy)dc.DrawEllipse(null,Waiting,new Point(17,17),2.65,2.65);
                else dc.DrawLine(Waiting,new Point(14.7,17),new Point(19.3,17));
            }
            dc.Pop();dc.Pop();
        }

        void Paint(){
            if(stopped)return;
            double r=live[R],s=live[R2];
            bool visible=shown>.005&&height>1&&r>.3;
            if(!visible&&Near.IsEmpty)return;
            Near=Far=MicIcon=CamIcon=path=Rect.Empty;
            HasNeck=false;
            using var dc=art.Layer.Open();
            if(!visible){
                IsHitTestVisible=false;
                Place(mic,micPosition,0,0,false);Place(cam,camPosition,0,0,false);
                return;
            }
            // The upper corner of a waterfall extends 11 DIPs outwards.
            // Let the droplets clear its entire silhouette at rest.
            double shoulder=4*(1-top/CapsuleGap)*Ease((live[X]+5)/30);
            double x=edge+live[X]+shoulder,z=edge+live[X2]+shoulder;
            double menu=Math.Clamp(live[Menu],0,1);
            double extra=Math.Max(0,live[Extra]);
            // The right glyph travels with the extending end cap. As the cap
            // splits, retain enough ink behind the camera at every instant,
            // including reversals part-way through the transition.
            if(s<=.1&&mode!=Mode.Menu)z=x+extra;
            else z=Math.Max(z,x+extra);
            double m=Math.Clamp(live[MicSize],0,1.21*r);
            double c=Math.Clamp(live[CamSize],0,1.21*Math.Max(r,s));
            if(m>0&&c>0){
                double space=2*Math.Max(0,z-x-2.3);
                if(m>=c)c=Math.Min(c,Math.Max(0,space-m));
                else m=Math.Min(m,Math.Max(0,space-c));
            }
            if(z+c*.82>x+extra+r)s=Math.Max(s,c*.82);
            double y=Math.Max(1+Math.Max(r,s),top+Math.Min(height*.5,21+3*menu));
            Near=new Rect(x-r,y-r,2*r+extra,2*r);Far=Box(z,y,s*2);
            MicIcon=Box(x,y,m);CamIcon=Box(z,y,c);
            bool interactive=mode!=Mode.Empty&&shown>.3&&r>4;
            bool ready=interactive&&mode==Mode.Menu&&menu>.78&&s>17&&z-x>40;
            if(IsHitTestVisible!=interactive)IsHitTestVisible=interactive;
            Place(mic,micPosition,x,y,ready);
            Place(cam,camPosition,z,y,ready);
            // Only a narrow corridor between circles holds the hover. The
            // transparent gutters pass through even in the expanded HWND.
            if(interactive&&x>edge){
                path=new Rect(edge-6,y-9,Math.Max(x,z)+6-edge,18);
                dc.DrawRectangle(Gap,null,path);
            }
            dc.PushOpacity(Math.Clamp(shown,0,1));
            double g=x-r-edge,g2=z-s-x-r-extra;
            HasNeck=Neck(dc,edge,x-r,y,r,height,true);
            if(s>.3)HasNeck|=Neck(dc,x+r+extra,z-s,y,Math.Min(r,s),height,false);
            double front=Ease((g+1)/9);
            double split=s<.3?1:Ease((g2+1)/8);
            double h1=(double)GetValue(MicHover),h2=(double)GetValue(CamHover);
            Disc(dc,x,y,r,front*Math.Max(split,1-Ease((z+s-x-extra-r)/18)),h1,extra);
            Disc(dc,z,y,s,front*split,h2);
            Icon(dc,MicIcon,Recorder,Flame,(double)GetValue(MicUse),(double)GetValue(MicBlock),status.Input,inputBusy,
                Ease((x-edge+1)/21)*Ease(m/13),h1);
            Icon(dc,CamIcon,Video,Jade,(double)GetValue(CamUse),(double)GetValue(CamBlock),status.Camera,cameraBusy,
                Ease((z-edge+1)/21)*Ease(c/13),h2);
            dc.Pop();
        }
    }
}
