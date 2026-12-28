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
    static Grid TrackSlot(Border body)=>new(){VerticalAlignment=VerticalAlignment.Center,
        HorizontalAlignment=HorizontalAlignment.Stretch,Children={body}};
    Grid ArtistSlot(string caption,double size,double width)=>TrackSlot(
        artistSlot=new Border{HorizontalAlignment=HorizontalAlignment.Left,Child=Text(caption,size,Grey,false,width)});

    void EndTrackChange(){
        changeSerial++;
        foreach(var (slot,body,ghost) in trackSlides){
            slot.Children.Remove(ghost);
            slot.ClipToBounds=false;slot.ClearValue(ClipProperty);
            body.ClearValue(RenderTransformProperty);
            body.BeginAnimation(OpacityProperty,null);
        }
        trackSlides.Clear();
    }
    void ChangePart(Border body,FrameworkElement fresh,double direction){
        if(!Animate||!body.IsLoaded||body.Parent is not Grid slot||body.Child is not FrameworkElement old||body.ActualHeight<1){
            body.Child=fresh;return;
        }
        // Canvas has no desired size. Outgoing text or artwork never pushes
        // the new controls aside, nor intercepts a click during the slide.
        var depart=new TranslateTransform();
        var ghost=new Canvas{IsHitTestVisible=false,RenderTransform=depart};
        old.Width=body.ActualWidth;old.Height=body.ActualHeight;
        body.Child=fresh;
        fresh.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        bool cover=body==songParts[Part.Cover];
        // Move the two items on a single belt. Their separation must exceed
        // the outgoing width going left, or the incoming width going right.
        double distance=direction*((direction>0?old.Width:fresh.DesiredSize.Width)+(cover?3:9));
        if(cover)slot.Clip=new RectangleGeometry(new Rect(slot.RenderSize),old.Width*.21,old.Width*.21);
        ghost.Children.Add(old);
        slot.Children.Insert(0,ghost);slot.ClipToBounds=true;
        trackSlides.Add((slot,body,ghost));
        var shift=new TranslateTransform();
        body.RenderTransform=shift;
        DoubleAnimationUsingKeyFrames Slide(double from,double to){
            var slide=new DoubleAnimationUsingKeyFrames();
            slide.KeyFrames.Add(new DiscreteDoubleKeyFrame(from,TimeSpan.Zero));
            slide.KeyFrames.Add(new SplineDoubleKeyFrame(to-direction*1.45,TimeSpan.FromMilliseconds(183),new KeySpline(.31,.12,.27,1)));
            slide.KeyFrames.Add(new SplineDoubleKeyFrame(to,TimeSpan.FromMilliseconds(232),new KeySpline(.3,0,.24,1)));
            return slide;
        }
        var fade=new SineEase{EasingMode=EasingMode.EaseInOut};
        depart.BeginAnimation(TranslateTransform.XProperty,Slide(0,-distance));
        ghost.BeginAnimation(OpacityProperty,new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(166)){EasingFunction=fade});
        var arrive=Slide(distance,0);
        int serial=changeSerial;
        if(trackSlides.Count==1)arrive.Completed+=(_,_)=>{if(serial==changeSerial)EndTrackChange();};
        shift.BeginAnimation(TranslateTransform.XProperty,arrive);
        body.BeginAnimation(OpacityProperty,new DoubleAnimation(.54,1,TimeSpan.FromMilliseconds(154)){
            EasingFunction=fade,FillBehavior=FillBehavior.Stop});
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
            EndTrackChange();
            double sign=expectedTrack.App==next.SourceAppId&&expectedTrack.Until>=Now?expectedTrack.Direction:1;
            expectedTrack=default;
            lastSong=next.Playing?next.Title:null;
            ChangePart(title,Text(next.Title,text.FontSize,White,true,text.MaxWidth),sign);
            ChangePart(art,Cover(next,compact?23:summary?38:53),sign);
            if(artistSlot?.Child is TextBlock sub)
                ChangePart(artistSlot,Text(next.Artist.Length>0?next.Artist:next.Playing?"正在播放":"已暂停",
                    sub.FontSize,Grey,false,sub.MaxWidth),sign);
        }else if(old.Cover!=next.Cover){
            // Late SMTC album art is still the same track.
            art.Child=Cover(next,compact?23:summary?38:53);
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
