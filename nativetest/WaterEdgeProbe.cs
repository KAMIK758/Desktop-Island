using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class Integration
{
    // Compare the moving surface with the same geometry temporarily at
    // rest. The highlight may add light inside a cap, never alpha outside.
    static Task WaterEdgeProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        int samples=0,shapes=0,dim=0,outside=0,alpha=0,maximum=0;
        foreach(bool pill in new[]{true,false}){
            stage("calm",pill,true);
            foreach(var n in CurrentWindows(main)){
                var w=Get(n,"water");
                var layer=(DrawingGroup)Get(Get(w,"art"),"Layer");
                double q=VisualTreeHelper.GetDpi(n).DpiScaleX;
                int width=(int)Math.Ceiling(177*q),height=(int)Math.Ceiling(71*q);
                var view=new DrawingVisual();
                double origin=(double)Get(w,"edge")-10;
                using(var dc=view.RenderOpen()){
                    dc.PushTransform(new TranslateTransform(-origin,0));
                    dc.DrawDrawing(layer);
                    dc.Pop();
                }
                var bmp=new RenderTargetBitmap(width,height,q*96,q*96,PixelFormats.Pbgra32);
                byte[] lit=new byte[4*width*height],baseInk=new byte[lit.Length];
                void Read(byte[] buffer){
                    bmp.Clear();bmp.Render(view);bmp.CopyPixels(buffer,width*4,0);
                }
                var triple=WaterMask(a,7);
                foreach(bool opening in new[]{true,false}){
                    Call(w,"Show",triple,!opening,opening,false,false,false);
                    Call(w,"Show",triple,opening,!opening,false,false,true);
                    int visible=0;
                    for(int j=0;j<=42;j++){
                        double p=j/42d;
                        Call(w,"MoveTo",p);Call(w,"PaintNow");Read(lit);
                        w.GetType().GetField("progress",Access)!.SetValue(w,1d);
                        Call(w,"PaintNow");Read(baseInk);
                        var pieces=new[]{Region(w,"Near"),Region(w,"Far"),Region(w,"Third")};
                        int changed=0;
                        for(int k=0;k<lit.Length;k+=4){
                            if(lit[k+3]!=baseInk[k+3])alpha++;
                            int diff=Math.Abs(lit[k+1]-baseInk[k+1]);
                            maximum=Math.Max(maximum,diff);
                            if(diff<6)continue;
                            double x=origin+(k/4%width+.5)/q,y=(k/4/width+.5)/q;
                            bool InRim(Rect b){
                                if(b.IsEmpty)return false;
                                double r=b.Height*.5;
                                double dx=x-Math.Clamp(x,b.Left+r,Math.Max(b.Right-r,b.Left+r)),dy=y-b.Top-r;
                                double d=r-Math.Sqrt(dx*dx+dy*dy);
                                return d>=-.25&&d<3.25;
                            }
                            if(!pieces.Any(InRim))outside++;
                            changed++;
                        }
                        if(changed>4)visible++;
                        samples++;
                    }
                    shapes++;if(visible<4)dim++;
                    Log($"RIM EDGE q={q} capsule={pill} split={opening} litFrames={visible}");
                }
            }
        }
        Log($"GLASS samples={samples} strokes={shapes} unlit={dim} outside={outside} alpha={alpha} peak={maximum}");
        Yes(samples>0&&dim==0&&maximum>=12&&maximum<107,"brief bounded inner reflection on split and rejoin");
        Yes(outside+alpha==0,"no change to opacity, icons or space outside the moving circles");
        return Task.CompletedTask;
    }
}
