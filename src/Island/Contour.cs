using System.Windows;
using System.Windows.Media;

namespace Island;

// The clip, reflection, shadow and inset light all use these same curves.
// Compact ends approach a circular cap. A taller panel eases from zero
// curvature on the flats into the bend rather than joining a quarter arc
// abruptly. Each half mirrors the other across the diagonal at its seam.
internal readonly struct Contour
{
    readonly double a,b,c,d;
    public readonly double Radius,Flare;
    static double Blend(double x){
        x=Math.Clamp(x,0,1);
        return x*x*(3-2*x);
    }
    static double Limit(double value,double cap,double ease){
        double edge=Math.Max(0,ease-Math.Abs(value-cap));
        return Math.Min(value,cap)-edge*edge/(4*ease);
    }
    public Contour(double height,double shoulder){
        Radius=Limit(height*.5,26.5,3.5);
        Flare=Limit(height*.39,shoulder,1.85);
        double cap=.81*(1-Blend((height-40)/32));
        // Subdivision of a circular cubic at t=.5 at the compact end.
        a=.165+cap*(.276142374915397-.165);
        b=.518+cap*(.526142374915397-.518);
        c=.111928812542302*cap;
        d=.5*(1+b-c);
    }
    // The shoulder rolls underneath the top edge before lift-off. Carry
    // the offset through the content and the side droplet in the same tick.
    public static double Lift(double round)=>Blend((round-.305)/.695);
    public void Shoulder(double round,out double reach,out double tangent){
        double inner=Radius*round*(1.17-.17*round);
        double outer=Flare*(1-Blend(round/.355));
        reach=inner-outer;
        tangent=Math.Sqrt(inner*inner+outer*outer);
    }

    public readonly struct Corner
    {
        readonly Point p,q,m,r,s,to;
        internal Corner(Contour shape,Point from,Point corner,Point end){
            Vector along=corner-from,down=end-corner;
            p=from+along*shape.a;
            q=from+along*shape.b+down*shape.c;
            m=from+along*shape.d+down*(1-shape.d);
            r=end-down*shape.b-along*shape.c;
            s=end-down*shape.a;
            to=end;
        }
        public void Append(StreamGeometryContext path){
            path.BezierTo(p,q,m,true,true);
            path.BezierTo(r,s,to,true,true);
        }
        public void Append(PathFigure path){
            path.Segments.Add(new BezierSegment(p,q,m,true){IsSmoothJoin=true});
            path.Segments.Add(new BezierSegment(r,s,to,true){IsSmoothJoin=true});
        }
    }
    public Corner Bend(Point from,Point vertex,Point to)=>new(this,from,vertex,to);
}
