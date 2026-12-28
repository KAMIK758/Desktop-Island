using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;
internal partial class Notch
{
    (string App,int Direction,long Until) expectedTrack;
    TextBlock? durationText;
    Border? artistSlot;
    readonly List<(Grid Slot,Border Live,Canvas Ghost)> trackSlides=new();
    int changeSerial;

    void ExpectTrack(int direction,string app)=>expectedTrack=(app,direction,Now+3500);
    Grid TrackSlot(Border body){
        // A short incoming title must not close the mask on a longer
        // departing one. Only the compact music-only island hugs its text.
        double width=shape is Shape.Peek or Shape.Panel&&body.Child is TextBlock text?
            text.MaxWidth:double.NaN;
        return new(){VerticalAlignment=VerticalAlignment.Center,Width=width,
            HorizontalAlignment=HorizontalAlignment.Stretch,Children={body}};
    }
    FrameworkElement ArtistSlot(string caption,double size,double width)=>SharedPart(Part.Artist,TrackSlot(
        artistSlot=new Border{HorizontalAlignment=HorizontalAlignment.Left,Child=Text(caption,size,Grey,false,width)}));

    static void SleeveEdge(UIElement? image,bool inside){
        // Only the stationary viewport owns the four rounded corners.
        if(image is Border b)b.CornerRadius=inside?new(0):new(Math.Max(4,b.Width*.21));
        else if(image is Grid blend)foreach(UIElement layer in blend.Children)SleeveEdge(layer,inside);
    }
    void EndTrackChange(){
        changeSerial++;
        foreach(var (slot,body,ghost) in trackSlides){
            if(slot.Clip is RectangleGeometry)SleeveEdge(body.Child,false);
            slot.Children.Remove(ghost);
            slot.ClipToBounds=false;slot.ClearValue(ClipProperty);slot.ClearValue(OpacityMaskProperty);
            body.ClearValue(RenderTransformProperty);
            body.BeginAnimation(OpacityProperty,null);body.ClearValue(OpacityProperty);
        }
        trackSlides.Clear();
    }
    static void FeatherLane(Grid slot,double width,Color entry){
        // Soften only moving glyphs near the physical edge of the lane.
        // The mask is removed at rest, including on interrupted song changes.
        if(width<14)return;
        double edge=Math.Clamp(11/width,.032,.22);
        var white=Colors.White;
        var fade=new ColorAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
        fade.KeyFrames.Add(new DiscreteColorKeyFrame(entry,TimeSpan.Zero));
        fade.KeyFrames.Add(new SplineColorKeyFrame(Color.FromArgb(4,255,255,255),AtMs(39),Float));
        fade.KeyFrames.Add(new LinearColorKeyFrame(Color.FromArgb(4,255,255,255),AtMs(103)));
        fade.KeyFrames.Add(new SplineColorKeyFrame(white,AtMs(188),Dissolve));
        var start=new GradientStop(white,0);var end=new GradientStop(white,1);
        start.BeginAnimation(GradientStop.ColorProperty,fade);
        end.BeginAnimation(GradientStop.ColorProperty,fade);
        slot.OpacityMask=new LinearGradientBrush(new GradientStopCollection{
            start,new(white,edge),new(white,1-edge),end},0);
    }
    // Keep a single shortcut in place. A late cover or an overlapping change
    // replaces only its paint. Old tracks never own a second command.
    sealed record LanePose(Canvas Layer,double X,double Light,Color Edge);
    Dictionary<Border,LanePose>? CaptureLanes(){
        if(trackSlides.Count==0)return null;
        var poses=new Dictionary<Border,LanePose>(trackSlides.Count);
        foreach(var (slot,body,ghost) in trackSlides){
            var edge=slot.OpacityMask is LinearGradientBrush mask?mask.GradientStops[0].Color:Colors.White;
            poses[body]=new(ghost,body.RenderTransform.Value.OffsetX,body.Opacity,edge);
        }
        return poses;
    }

    void ChangePart(Border body,FrameworkElement fresh,double direction,Dictionary<Border,LanePose>? poses){
        if(!Animate||!body.IsLoaded||body.Parent is not Grid slot||body.Child is not FrameworkElement old||body.ActualHeight<1){
            body.Child=fresh;return;
        }
        // Flatten the *visible* fragments onto the new outgoing belt. A quick
        // reversal continues at the exact translation and opacity on screen.
        // Off-screen ink is clipped so it cannot reappear on a reversal.
        bool cover=body==songParts[Part.Cover];
        var pose=poses?.GetValueOrDefault(body);
        var depart=new TranslateTransform();
        var ghost=new Canvas{IsHitTestVisible=false,RenderTransform=depart,
            Clip=new RectangleGeometry(new Rect(slot.RenderSize))};
        double lane=slot.ActualWidth;
        double near=lane,far=0;
        void Retain(FrameworkElement ink,double x,double light){
            if(light<=.025||x+ink.Width<-.1||x>lane+.1)return;
            if(cover){
                var piece=ink.Clip is RectangleGeometry crop?crop.Rect:new Rect(0,0,ink.Width,ink.Height);
                piece.Intersect(new Rect(-x,0,lane,slot.ActualHeight));
                if(piece.IsEmpty||piece.Width<.02)return;
                ink.Clip=new RectangleGeometry(piece);
                SleeveEdge(ink,true);
            }
            ink.RenderTransform=new TranslateTransform(x,0);
            ink.BeginAnimation(OpacityProperty,null);
            ink.Opacity=Math.Clamp(light,0,1);
            near=Math.Min(near,Math.Max(0,x));
            far=Math.Max(far,Math.Min(lane,x+ink.Width));
            ghost.Children.Add(ink);
        }
        if(pose?.Layer is {} prior){
            double dx=prior.RenderTransform.Value.OffsetX;
            double opacity=prior.Opacity;
            var pieces=prior.Children.OfType<FrameworkElement>().ToArray();
            prior.Children.Clear();
            foreach(var ink in pieces)Retain(ink,dx+ink.RenderTransform.Value.OffsetX,ink.Opacity*opacity);
        }
        old.Width=body.ActualWidth;old.Height=body.ActualHeight;
        body.Child=fresh;
        Retain(old,pose?.X??0,(pose?.Light??1)*old.Opacity);
        fresh.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        const double gap=9;
        double width=fresh.DesiredSize.Width;
        double distance=direction>0?Math.Max(far+gap,Math.Min(lane,width)*.36):
            Math.Min(near-width-gap,-width*.36);
        if(cover){
            SleeveEdge(fresh,true);
            distance=direction*(Math.Max(lane,width)+.75);
            slot.Clip=new RectangleGeometry(new Rect(slot.RenderSize),old.Width*.21,old.Width*.21);
        }
        else FeatherLane(slot,Math.Max(1,lane),pose?.Edge??Colors.White);
        slot.Children.Insert(0,ghost);slot.ClipToBounds=true;
        trackSlides.Add((slot,body,ghost));

        var shift=new TranslateTransform(distance,0);
        body.RenderTransform=shift;
        // Independent opacity, identical travel. The gap never contracts
        // while the two sets of glyphs are both visible.
        DoubleAnimationUsingKeyFrames Slide(double from,double to){
            var path=Travel(from,to,252,Curve(.31,0,.27,1),-direction*(cover?.16:1.02));
            path.FillBehavior=FillBehavior.HoldEnd;return path;
        }
        depart.BeginAnimation(TranslateTransform.XProperty,Slide(0,-distance));

        var arrive=Slide(distance,0);
        int serial=changeSerial;
        if(trackSlides.Count==1)arrive.Completed+=(_,_)=>{if(serial==changeSerial)EndTrackChange();};
        shift.BeginAnimation(TranslateTransform.XProperty,arrive);
        if(cover)return;
        var fade=Travel(1,0,179,Curve(.36,0,.56,1));fade.FillBehavior=FillBehavior.HoldEnd;
        ghost.BeginAnimation(OpacityProperty,fade);
        body.Opacity=0;
        var reveal=Travel(0,1,146,Dissolve);reveal.FillBehavior=FillBehavior.HoldEnd;
        body.BeginAnimation(OpacityProperty,reveal);
    }
    void RestoreArtwork(Border art,Border fresh){
        if(!Animate||!art.IsLoaded||art.Child is not FrameworkElement current){art.Child=fresh;return;}
        if(art.Parent is Grid {Clip:RectangleGeometry})SleeveEdge(fresh,true);
        if(current is Grid layers){
            var top=layers.Children[^1];
            current=(FrameworkElement)(top.Opacity>=.5?top:layers.Children[0]);
            layers.Children.Clear();
            current.BeginAnimation(OpacityProperty,null);current.Opacity=1;
        }
        var blend=new Grid{IsHitTestVisible=false,Width=fresh.Width,Height=fresh.Height};
        art.Child=blend;
        blend.Children.Add(current);blend.Children.Add(fresh);
        fresh.Opacity=0;
        var fade=Travel(0,1,174,Dissolve);fade.FillBehavior=FillBehavior.HoldEnd;
        fade.Completed+=(_,_)=>{
            fresh.Opacity=1;fresh.BeginAnimation(OpacityProperty,null);
            if(art.Child!=blend)return;
            blend.Children.Clear();
            art.Child=fresh;
        };
        fresh.BeginAnimation(OpacityProperty,fade);
    }
    bool UpdateTrack(MediaInfo old,MediaInfo next){
        if(old.SourceAppId!=next.SourceAppId){expectedTrack=default;return false;}
        if(old.Playing!=next.Playing||old.CanToggle!=next.CanToggle||
            old.CanPrevious!=next.CanPrevious||old.CanNext!=next.CanNext||
            (old.Duration>TimeSpan.Zero)!=(next.Duration>TimeSpan.Zero)||
            !songParts.TryGetValue(Part.Title,out var title)||!songParts.TryGetValue(Part.Cover,out var art)||
            title.Child is not TextBlock text||!page.IsAncestorOf(title))return false;
        bool changed=old.Title!=next.Title||old.Artist!=next.Artist;
        bool compact=shape==Shape.Compact,summary=shape==Shape.Peek&&hoverView==HoverView.Overview;
        if(changed){
            if(outgoing.Child!=null||songLinks.Count>0)StopContentFade();
            var poses=CaptureLanes();
            EndTrackChange();
            double sign=expectedTrack.App==next.SourceAppId&&expectedTrack.Until>=Now?expectedTrack.Direction:1;
            expectedTrack=default;
            lastSong=next.Playing?next.Title:null;
            ChangePart(title,Text(next.Title,text.FontSize,White,true,text.MaxWidth),sign,poses);
            ChangePart(art,Sleeve(next,compact?23:summary?38:53),sign,poses);
            if(artistSlot?.Child is TextBlock sub)
                ChangePart(artistSlot,Text(next.Artist.Length>0?next.Artist:next.Playing?"正在播放":"已暂停",
                    sub.FontSize,Grey,false,sub.MaxWidth),sign,poses);
        }else if(old.Cover!=next.Cover){
            // Late SMTC album art is still the same track.
            RestoreArtwork(art,Sleeve(next,compact?23:summary?38:53));
        }
        if(seekMount is {} mount&&(changed||old.Duration!=next.Duration||old.CanSeek!=next.CanSeek)){
            // An old captured thumb may never seek the newly loaded item.
            ReleaseSeek();
            TimelineBar(next,summary,mount);
            if(durationText!=null)durationText.Text=Format(next.Duration);
        }
        UpdateProgress();
        if(changed&&compact&&!ShowMusicQuota&&page.Child is FrameworkElement body){
            body.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            Resize(Math.Max(124,body.DesiredSize.Width),body.DesiredSize.Height+content.Margin.Top+content.Margin.Bottom,true);
        }
        return true;
    }
}
