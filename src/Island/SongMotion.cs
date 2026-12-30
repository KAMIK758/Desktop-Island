using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Island;

internal partial class Notch
{
    // Keep each pair of matching elements on one trajectory while their
    // parent pages crossfade. No image capture or duplicate click targets.
    enum Part { Cover,Title,Wave,Artist,Codex,Sky,Degrees,Badge,Allowance,Headline,Conditions }
    // Use a neutral carrier for each common item. Its own transform can
    // then keep animating the weather, changing digits or a new track.
    FrameworkElement SharedPart(Part kind,FrameworkElement child){
        if(!(shape==Shape.Compact&&mode!=Mode.Music||shape==Shape.Peek&&hoverView==HoverView.Overview||
                shape==Shape.Panel&&view==View.Home))return child;
        if(kind is Part.Headline or Part.Allowance or Part.Badge&&mode!=Mode.Codex)return child;
        var box=new Border{Child=child,VerticalAlignment=VerticalAlignment.Center,
            HorizontalAlignment=kind switch{Part.Allowance=>HorizontalAlignment.Right,
                Part.Headline or Part.Badge=>HorizontalAlignment.Left,_=>HorizontalAlignment.Stretch}};
        songParts[kind]=box;
        return box;
    }
    readonly Dictionary<Part,Border> songParts=new();
    FrameworkElement SongPart(Part kind,FrameworkElement child){
        var box=new Border{Child=child,VerticalAlignment=VerticalAlignment.Center,
            HorizontalAlignment=HorizontalAlignment.Left};
        songParts[kind]=box;
        return kind==Part.Wave?box:TrackSlot(box);
    }
    readonly record struct Origin(Part Kind,Border Box,Rect Bounds);
    readonly record struct Link(Part Kind,Border Before,Border After,Rect Start,Rect OldLayout,Rect Destination,
        MatrixTransform Out,MatrixTransform In,bool Exchange,bool NativeText,RectangleGeometry? OutClip,RectangleGeometry? InClip);
    readonly List<Link> songLinks=new(7);
    readonly List<UIElement> songEntering=new(),songLeaving=new();
    EventHandler? songArranged;
    // Collect only the siblings of the moving parts. This keeps the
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
    readonly List<(UIElement Item,Rect Bounds)> revealing=new(),retiring=new();
    bool rowFlight;
    double flightMs;
    Rect RelativeBox(UIElement box){
        var rect=box.TransformToAncestor(frame).TransformBounds(new Rect(box.RenderSize));
        rect.Offset(0,-contentLift.Y);
        return rect;
    }
    Origin[]? CaptureSong(bool detailed){
        if(songParts.Count==0)return null;
        var origins=songParts.Where(kv=>detailed||mode!=Mode.Music||kv.Key is Part.Title or Part.Cover or Part.Wave)
            .Where(kv=>page.IsAncestorOf(kv.Value)&&kv.Value.ActualHeight>=1)
            .Select(kv=>new Origin(kv.Key,kv.Value,RelativeBox(kv.Value))).ToArray();
        return origins.Length>0&&(detailed||mode!=Mode.Music||origins.Length==3)?origins:null;
    }
    void LinkSong(Origin[] origins,int duration,bool detailed,bool crisp){
        // Wait for the single target layout, never force a synchronous
        // measure from a frame callback. The moving rim uses the same clock.
        flightMs=duration-(detailed?29:32);rowFlight=detailed;
        songArranged=(_,_)=>{
            if(!page.IsArrangeValid||!outgoing.IsArrangeValid)return;
            page.LayoutUpdated-=songArranged;songArranged=null;
            foreach(var old in origins){
                if(!songParts.TryGetValue(old.Kind,out var fresh)||!page.IsAncestorOf(fresh)||
                    !outgoing.IsAncestorOf(old.Box)||fresh.ActualHeight<1||old.Box.ActualHeight<1)continue;
                bool text=old.Kind is Part.Headline or Part.Title or Part.Artist or Part.Conditions;
                var link=new Link(old.Kind,old.Box,fresh,old.Bounds,RelativeBox(old.Box),RelativeBox(fresh),new(),new(),
                    old.Kind==Part.Headline&&old.Box.Child is TextBlock a&&fresh.Child is TextBlock b&&a.Text!=b.Text,
                    crisp&&(text||old.Kind is Part.Allowance or Part.Degrees or Part.Codex),
                    text?new RectangleGeometry():null,text?new RectangleGeometry():null);
                if(text){old.Box.Clip=link.OutClip;fresh.Clip=link.InClip;}
                old.Box.RenderTransform=link.Out;fresh.RenderTransform=link.In;
                songLinks.Add(link);
            }
            if(songLinks.Count>0){
                // The fixed target can be much shorter than the *visible*
                // shell. Use the live silhouette as the sole moving clip
                // until all matched items fit the smaller target.
                shell.ClipToBounds=false;
                Accessories(page,songLinks.Select(p=>p.After),songEntering);
                Accessories(outgoing,songLinks.Select(p=>p.Before),songLeaving);
                foreach(var item in songEntering){
                    var bounds=RelativeBox(item);
                    revealing.Add((item,bounds));
                }
                foreach(var item in songLeaving){
                    var bounds=RelativeBox(item);
                    retiring.Add((item,bounds));
                }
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
        double t=Math.Min(1,ms/flightMs);
        double u=1-t,glide=1-u*u*u*(1+3*t);
        double extent=end.Height-start.Height;
        double travel=Math.Abs(extent)<15?glide:Math.Clamp((currentOutline.Height-start.Height)/extent,0,1);
        double follow=glide+(.79*(travel-glide))*(1-Soften((t-.75)/.25));
        Span<Rect> live=stackalloc Rect[songLinks.Count];
        double oldAlpha=outgoing.Opacity,newAlpha=page.Opacity;
        bool incoming=newAlpha>=oldAlpha;
        // Keep a small accent when the words change, without an empty
        // frame between the greeting and the new task description.
        double change=1-.16*Ease(Math.Min(oldAlpha,newAlpha));
        var dpi=VisualTreeHelper.GetDpi(frame);
        double sx=dpi.DpiScaleX*surfaceScale,sy=dpi.DpiScaleY*surfaceScale;
        int index=0;
        foreach(var item in songLinks){
            // A greeting and a task are different words sharing the same
            // space. Exchange them at the midpoint, never draw both there.
            if(item.Exchange&&!item.NativeText){
                item.Before.Opacity=1-Ease((ms-16)/53);
                item.After.Opacity=Ease((ms-69)/55);
            }
            bool row=item.Kind is Part.Codex or Part.Sky or Part.Degrees;
            double p=row?follow:glide;
            bool summary=item.Kind is Part.Badge or Part.Allowance or Part.Headline or Part.Conditions;
            var a=item.Start;var b=item.Destination;
            double px=item.Kind==Part.Degrees&&rowFlight?.78*Ease(t/.69)+.22*p:p;
            if((summary||!rowFlight&&row)&&Math.Abs(end.Width-start.Width)>10){
                double ratio=Math.Clamp((currentOutline.Width-start.Width)/(end.Width-start.Width),0,1);
                px+=.78*(ratio-px)*(1-Soften((t-.70)/.30));
            }
            double x=a.X+(b.X-a.X)*px,y=a.Y+(b.Y-a.Y)*p;
            // Give both layers the same shallow arc, with zero endpoint velocities.
            double bow=Math.Min(row?1.15:2.45,Math.Abs(b.X-a.X)*.04);
            y-=bow*(4*p*(1-p));
            double height=a.Height+(b.Height-a.Height)*p;
            // The two sizes can choose different hinted digit advances.
            // Match *both* limits of the measured number, not just its
            // baseline and height. Long names keep their natural proportions.
            double width=a.Width+(b.Width-a.Width)*px;
            if(item.NativeText){
                live[index++]=MoveLabel(item,new Rect(x,y,width,height),incoming,
                    item.Exchange?change:1,sx,sy);
                continue;
            }
            double ko=height/item.OldLayout.Height,ki=height/b.Height;
            bool fit=item.Kind is Part.Allowance or Part.Degrees||
                item.OutClip!=null&&!item.Exchange&&Math.Abs(item.OldLayout.Width*ko-b.Width*ki)<.074*width;
            double xo=fit&&item.OldLayout.Width>.1?width/item.OldLayout.Width:ko;
            double xi=fit&&b.Width>.1?width/b.Width:ki;
            item.Out.Matrix=new(xo,0,0,ko,x-item.OldLayout.X,y-item.OldLayout.Y);
            item.In.Matrix=new(xi,0,0,ki,x-b.X,y-b.Y);
            double occupied=item.Exchange?Math.Max(item.OldLayout.Width*xo,b.Width*xi):
                fit||item.OutClip!=null?width:ki*b.Width;
            live[index++]=new Rect(x,y,occupied,height);
        }
        FitMovingLabels(live);
        // The paths are measured from the actual DPI-rounded
        // layout. Reveal the transport only as the task row clears its keys.
        double h=currentOutline.Height;
        foreach(var (item,box) in retiring){
            double delay=compact&&box.Top>43?30:0;
            double span=delay>0?82:rowFlight?58:compact?46:35;
            double alpha=1-Ease((ms-delay)/span);
            if(extent<0)alpha*=EdgeVisibility(box,h,start.Height);
            if(item.Opacity!=alpha)item.Opacity=alpha;
        }
        foreach(var (item,box) in revealing){
            double delay=compact?82:rowFlight?58:42;
            if(rowFlight&&box.Top>end.Height-118)delay+=34;
            double alpha=Ease((ms-delay)/(compact?54:rowFlight?79:72));
            if(extent>0)alpha*=EdgeVisibility(box,h,end.Height);
            if(alpha>0&&(rowFlight||compact||mode!=Mode.Music))alpha*=Clearance(box,live,t);
            if(item.Opacity!=alpha)item.Opacity=alpha;
        }
    }
    // Two differently hinted runs never coincide perfectly, even when
    // their bounding boxes match. Only one run paints, at its native size.
    // The hidden carrier follows its bounds for hit testing and reversal.
    Rect MoveLabel(Link pair,Rect lane,bool incoming,double alpha,double sx,double sy){
        double before=incoming?0:alpha,after=incoming?alpha:0;
        if(pair.Before.Opacity!=before)pair.Before.Opacity=before;
        if(pair.After.Opacity!=after)pair.After.Opacity=after;
        var face=incoming?pair.Destination:pair.OldLayout;
        bool right=pair.Kind is Part.Allowance or Part.Degrees or Part.Codex;
        double x=right?lane.Right-face.Width:lane.Left;
        double y=lane.Top+(lane.Height-face.Height)*.5;
        x=Math.Round(x*sx)/sx;
        y=Math.Round((y+contentLift.Y)*sy)/sy-contentLift.Y;
        Matrix At(Rect layout)=>new(layout.Width>0?face.Width/layout.Width:1,0,0,face.Height/layout.Height,
            x-layout.X,y-layout.Y);
        var outgoingPose=At(pair.OldLayout);var incomingPose=At(pair.Destination);
        if(pair.Out.Matrix!=outgoingPose)pair.Out.Matrix=outgoingPose;
        if(pair.In.Matrix!=incomingPose)pair.In.Matrix=incomingPose;
        return new Rect(x,y,face.Width,face.Height);
    }
    void FitMovingLabels(Span<Rect> positions){
        // The title's two ellipsized versions can be different lengths.
        // Their moving lane ends at the *current* quota or waveform rather
        // than at a fixed width taken from either the new or old layout.
        for(int i=0;i<positions.Length;i++){
            var link=songLinks[i];
            if(link.OutClip==null||link.InClip==null)continue;
            Part fence=link.Kind switch{Part.Headline=>Part.Allowance,Part.Conditions=>Part.Degrees,_=>Part.Wave};
            var lane=positions[i];
            for(int j=0;j<positions.Length;j++){
                if(songLinks[j].Kind!=fence)continue;
                Rect edge=positions[j];
                if(edge.Bottom<=lane.Top||edge.Top>=lane.Bottom)continue;
                double room=edge.Left-lane.Left;
                lane.Width=Math.Clamp(room-Math.Clamp(room-lane.Width,3,9),0,lane.Width);
            }
            positions[i]=lane;
            static void Limit(RectangleGeometry clip,MatrixTransform pose,double width,double height){
                double room=width/Math.Max(.01,pose.Matrix.M11);
                var crop=new Rect(0,-2,room,height+4);
                if(clip.Rect!=crop)clip.Rect=crop;
            }
            Limit(link.OutClip,link.Out,lane.Width,link.OldLayout.Height);
            Limit(link.InClip,link.In,lane.Width,link.Destination.Height);
        }
    }
    static double EdgeVisibility(Rect box,double height,double target){
        // Keep line art and captions together, even as a shallow screen
        // or an arriving notification changes the available height.
        double inset=Math.Clamp(box.Height*.28,2,10);
        double bottom=Math.Min(target-3,box.Bottom);
        return Ease((height-bottom+inset)/Math.Min(21,target-bottom+inset));
    }
    double Clearance(Rect box,ReadOnlySpan<Rect> positions,double t){
        double amount=1;
        for(int i=0;i<positions.Length;i++){
            Rect final=songLinks[i].Destination,now=positions[i];
            double gap,space;
            if(box.Right<=final.Left||box.Left>=final.Right){
                if(final.Bottom<=box.Top||final.Top>=box.Bottom)continue;
                if(box.Left>=final.Right){gap=box.Left-final.Right;space=box.Left-now.Right;}
                else {gap=final.Left-box.Right;space=now.Left-box.Right;}
            }else if(box.Bottom<=final.Top){
                gap=final.Top-box.Bottom;space=now.Top-box.Bottom;
            }else if(box.Top>=final.Bottom){
                gap=box.Top-final.Bottom;space=box.Top-now.Bottom;
            }else continue;
            double gate=Ease((space+.45)/Math.Clamp(gap+.45,1,14));
            amount=Math.Min(amount,gate);
        }
        return amount+(1-amount)*Soften((t-.78)/.22);
    }
    void ReleaseSongLinks(){
        if(songArranged!=null){page.LayoutUpdated-=songArranged;songArranged=null;}
        foreach(var item in songLinks){
            item.Before.ClearValue(RenderTransformProperty);
            item.After.ClearValue(RenderTransformProperty);
            if(item.OutClip!=null)item.Before.ClearValue(ClipProperty);
            if(item.InClip!=null)item.After.ClearValue(ClipProperty);
            if(item.Exchange||item.NativeText){
                item.Before.ClearValue(OpacityProperty);item.After.ClearValue(OpacityProperty);
            }
        }
        foreach(var item in songEntering)item.ClearValue(OpacityProperty);
        foreach(var item in songLeaving)item.ClearValue(OpacityProperty);
        songEntering.Clear();songLeaving.Clear();
        songLinks.Clear();retiring.Clear();revealing.Clear();rowFlight=false;
        if(!shell.ClipToBounds)shell.ClipToBounds=true;
    }
}
