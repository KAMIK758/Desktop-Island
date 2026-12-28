using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class Integration
{
    // All samples come from the test window's own animated vector clip.
    // No screen or live desktop data is used here.
    static void ContourProbe(Window win,Assembly assembly){
        Call(win,"Draw",false,false);win.UpdateLayout();
        Type owner=win.GetType();
        var shape=Get(win,"start").GetType();
        var frame=(FrameworkElement)Get(win,"frame");
        var lift=(TranslateTransform)Get(win,"lift");
        var paint=(Action<double>)owner.GetMethod("PaintOutline",Access)!.CreateDelegate(typeof(Action<double>),win);
        var source=owner.GetField("start",Access)!;
        double mid=frame.ActualWidth*.5;
        Geometry Contour(double w,double h,double amount){
            source.SetValue(win,Activator.CreateInstance(shape,w+22,h,amount,1d));
            paint(0);
            return frame.Clip;
        }
        var ink=Color.FromRgb(6,6,9);
        var proof=new DrawingVisual();
        using(var dc=proof.RenderOpen()){
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(207,221,232)),null,new Rect(0,0,768,328));
            var brush=new SolidColorBrush(ink);
            for(int i=0;i<12;i++){
                double u=new[]{0,.10,.20,.28,.32,.36,.42,.55,.68,.78,.9,1}[i];
                double x=i%4*192, y=i/4*94;
                var g=Contour(138,69,u);
                dc.PushTransform(new TranslateTransform(x+96-mid,y));
                dc.DrawGeometry(brush,null,g);
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(150,67,121,154)),1),new Point(mid-96,0),new Point(mid+96,0));
                dc.Pop();
            }
            foreach((double w,double x) in new[]{(140d,96d),(100d,288d),(182d,480d),(74d,672d)}){
                dc.PushTransform(new TranslateTransform(x-mid,271));
                dc.DrawGeometry(brush,null,Contour(w,x>550?7:36,1));
                dc.Pop();
            }
        }
        var image=new RenderTargetBitmap(1536,656,192,192,PixelFormats.Pbgra32);image.Render(proof);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using(var file=File.Create(Path.Combine(root,"contour.png")))png.Save(file);
        int detached=0,mismatch=0,unsafeBounds=0,incorrectShape=0,count=0,unstable=0;
        double worst=0,largestStep=0;
        foreach(var (w,h) in new[]{(70d,5d),(70d,7d),(118d,32d),(174d,37d),(203d,48d),(241d,50d),(338d,52d),(392d,137d),(392d,466d)}){
            double lastTop=0,lastWidth=w+22;
            for(int i=0;i<=400;i++){
                double u=i/400d;
                var g=Contour(w,h,u);
                var box=g.Bounds;
                double lip=(box.Width-w)*.5;
                if(box.Y>.002&&lip>.002){detached++;worst=Math.Max(worst,lip);}
                if(Math.Abs(box.Top-lift.Y)>.001||Math.Abs(box.Height-h)>.001||
                   Math.Abs(mid-(box.Left+box.Right)*.5)>.001)mismatch++;
                if(box.Width>w+22.001||box.Width<w-.001||!g.FillContains(new Point(mid,box.Top+h*.5)))unsafeBounds++;
                if((i==0&&box.Y>.001)||(i==400&&(Math.Abs(box.Y-8)>.001||Math.Abs(lip)>.001)))incorrectShape++;
                if(box.Y<lastTop-.001||box.Width>lastWidth+.001)unstable++;
                if(i>0)largestStep=Math.Max(largestStep,Math.Abs(box.Width-lastWidth)*.5);
                lastTop=box.Y;lastWidth=box.Width;
                count++;
            }
        }
        Log(FormattableString.Invariant($"SAMPLES {count} mismatch={mismatch} bounds={unsafeBounds} endpoint={incorrectShape} monotone={unstable} detached={detached} worstLip={worst:F3} step={largestStep:F3}"));
        Yes(mismatch==0&&unsafeBounds==0&&incorrectShape==0,"clip, content offset, center and final sizes agree");
        Yes(unstable==0&&largestStep<.51,"no single-step jump or reverse");
        Yes(detached==0,"no floating waterfall lip after lift-off");
        Type stripe=assembly.GetType("Island.UnreadLight")!;
        var route=stripe.GetMethod("Track",Access|BindingFlags.Static)!;
        var length=stripe.GetMethod("Length",Access|BindingFlags.Static)!;
        int failures=0,outside=0;
        foreach(double h in new[]{5d,7d,36d,46d,50d,70d,124d,458d}){
            foreach(bool capsule in new[]{true,false}){
                double w=h>80?392:160;
                if(h<8)w=70;
                var outline=Contour(w,h,capsule?1:0);
                foreach(var thickness in new[]{1.65,2.25,2.85,3.65}){
                    double inset=Math.Min(h*.27,thickness*.5+.65);
                    var track=(PathGeometry)route.Invoke(null,new object[]{w+22,h,11d,inset,capsule})!;
                    // 1.6.0 can project an old glow onto a resized track.
                    // Its out parameter is unused for a clean start.
                    var args=length.GetParameters().Length==1?new object?[]{track}:new object?[]{track,null,0d};
                    double measured=(double)length.Invoke(null,args)!;
                    if(args.Length==3&&(double)args[2]! !=0)failures++;
                    var figure=track.GetFlattenedPathGeometry(.012,ToleranceType.Absolute).Figures.Single();
                    var last=figure.StartPoint;
                    double actual=0;
                    foreach(var segment in figure.Segments){
                        foreach(var p in segment is PolyLineSegment poly?poly.Points:new PointCollection{((LineSegment)segment).Point}){
                            actual+=(p-last).Length;last=p;
                            if(!outline.FillContains(new Point(p.X+mid-(w+22)*.5,p.Y+lift.Y),.025,ToleranceType.Absolute))outside++;
                        }
                    }
                    if(Math.Abs(actual-measured)>.25||figure.IsClosed!=capsule)failures++;
                }
            }
        }
        Log($"LIGHT wrongLength={failures} outside={outside}");
        Yes(failures==0&&outside==0,"all 64 inset paths stay within the shell and retain arc length");
    }
}
