using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Island;

internal partial class Notch
{
    // Keep each pair of matching elements on one trajectory while their
    // parent pages crossfade. No image capture or duplicate click targets.
    enum Part { Cover,Title,Wave }
    readonly Dictionary<Part,Border> songParts=new();
    FrameworkElement SongPart(Part kind,FrameworkElement child){
        var box=new Border{Child=child,VerticalAlignment=VerticalAlignment.Center,
            HorizontalAlignment=HorizontalAlignment.Left};
        songParts[kind]=box;
        return kind==Part.Wave?box:TrackSlot(box);
    }
    readonly record struct Origin(Part Kind,Border Box,Rect Bounds);
    readonly record struct Link(Border Before,Border After,Rect Start,Rect OldLayout,Rect Destination,
        MatrixTransform Out,MatrixTransform In);
    readonly List<Link> songLinks=new(3);
    readonly List<UIElement> songEntering=new(),songLeaving=new();
    EventHandler? songArranged;
    // Collect only the siblings of the three moving parts. This keeps the
    // player controls and quota clear of their path, without walking the
    // button templates or changing the timeline of the wave or the rim.
    static void Accessories(Border host,IEnumerable<Border> parts,List<UIElement> result){
        var branch=new HashSet<DependencyObject>();
        foreach(var part in parts){
            DependencyObject? cursor=part;
            while(cursor!=null&&cursor!=host&&branch.Add(cursor))cursor=VisualTreeHelper.GetParent(cursor);
        }
        foreach(var panel in branch.OfType<Panel>()){
            foreach(UIElement child in panel.Children){
                if(!branch.Contains(child)&&child is not Border{Child:null,Background:null}&&
                    child.ReadLocalValue(OpacityProperty)==DependencyProperty.UnsetValue&&child.Opacity==1&&
                    !child.HasAnimatedProperties)result.Add(child);
            }
        }
    }
    static void RevealParts(List<UIElement> items,double alpha){
        foreach(var item in items)if(item.Opacity!=alpha)item.Opacity=alpha;
    }
    double flightMs;
    Rect RelativeBox(Border box){
        var rect=box.TransformToAncestor(frame).TransformBounds(new Rect(box.RenderSize));
        rect.Offset(0,-lift.Y);
        return rect;
    }
    Origin[]? CaptureSong(){
        if(songParts.Count!=3||songParts.Values.Any(b=>!page.IsAncestorOf(b)||b.ActualHeight<1))return null;
        return songParts.Select(kv=>new Origin(kv.Key,kv.Value,RelativeBox(kv.Value))).ToArray();
    }
    void LinkSong(Origin[] origins,int duration){
        // Wait for the single target layout, never force a synchronous
        // measure from a frame callback. The moving rim uses the same clock.
        flightMs=duration-12;
        songArranged=(_,_)=>{
            if(!page.IsArrangeValid||!outgoing.IsArrangeValid)return;
            page.LayoutUpdated-=songArranged;songArranged=null;
            foreach(var old in origins){
                if(!songParts.TryGetValue(old.Kind,out var fresh)||!page.IsAncestorOf(fresh)||
                    !outgoing.IsAncestorOf(old.Box)||fresh.ActualHeight<1||old.Box.ActualHeight<1)continue;
                var link=new Link(old.Box,fresh,old.Bounds,RelativeBox(old.Box),RelativeBox(fresh),new(),new());
                old.Box.RenderTransform=link.Out;fresh.RenderTransform=link.In;
                songLinks.Add(link);
            }
            if(songLinks.Count==3){
                Accessories(page,songLinks.Select(p=>p.After),songEntering);
                Accessories(outgoing,songLinks.Select(p=>p.Before),songLeaving);
            }
            MoveSong(sampledPhase);
        };
        page.LayoutUpdated+=songArranged;
    }
    void MoveSong(double phase){
        double ms=phase*motionMs;
        if(ms>=flightMs){ReleaseSongLinks();return;}
        // The compact quota sits in the path of the moving waveform.
        // Clear it early on opening and reveal it after the wave on closing.
        bool compact=shape==Shape.Compact;
        RevealParts(songLeaving,1-Ease(ms/(compact?46:35)));
        RevealParts(songEntering,Ease((ms-(compact?81:42))/(compact?54:72)));
        double t=Math.Min(1,ms/flightMs);
        double u=1-t,p=1-u*u*u*(1+3*t);
        foreach(var item in songLinks){
            var a=item.Start;var b=item.Destination;
            double x=a.X+(b.X-a.X)*p,y=a.Y+(b.Y-a.Y)*p;
            // Give both layers the same shallow arc, with zero endpoint velocities.
            double bow=Math.Min(2.45,Math.Abs(b.X-a.X)*.04);
            y-=bow*(4*p*(1-p));
            double h=a.Height+(b.Height-a.Height)*p;
            double k=h/item.OldLayout.Height;
            item.Out.Matrix=new(k,0,0,k,x-item.OldLayout.X,y-item.OldLayout.Y);
            k=h/b.Height;
            item.In.Matrix=new(k,0,0,k,x-b.X,y-b.Y);
        }
    }
    void ReleaseSongLinks(){
        if(songArranged!=null){page.LayoutUpdated-=songArranged;songArranged=null;}
        foreach(var item in songLinks){
            item.Before.ClearValue(RenderTransformProperty);
            item.After.ClearValue(RenderTransformProperty);
        }
        foreach(var item in songEntering)item.ClearValue(OpacityProperty);
        foreach(var item in songLeaving)item.ClearValue(OpacityProperty);
        songEntering.Clear();songLeaving.Clear();
        songLinks.Clear();
    }
}
