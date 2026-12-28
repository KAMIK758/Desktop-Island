using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;
internal partial class Notch
{
    Border? seekSurface;
    Action<TimeSpan>? testSeek;
    bool scrubbing,seekAway;
    Border? seekMount,seekHint,seekDot;
    TextBlock? seekLabel;
    ScaleTransform? railScale;
    ScaleTransform? elapsedScale;
    double runningDuration,runningFrom,runningRate,blendingFor;
    long runningAt;
    int playbackGeneration;
    double scrubFraction;
    void ReleaseSeek(){
        var active=seekSurface;
        seekGuide?.FocusAtRail(false,true);seekGuide=null;
        StopPlaybackClock();
        elapsedScale=null;
        seekSurface=seekDot=seekHint=seekMount=null;
        seekLabel=null;railScale=null;scrubbing=seekAway=false;
        if(active?.IsMouseCaptured==true)active.ReleaseMouseCapture();
    }
    void StopPlaybackClock(){
        if(elapsedScale is {HasAnimatedProperties:true} scale){
            double here=scale.ScaleX;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            scale.ScaleX=here;
        }
        runningDuration=0;
    }
    void PositionRail(double seconds,double total,bool playing,double rate){
        if(elapsedScale is not {} scale||progressFill==null)return;
        double fraction=Math.Clamp(seconds/total,0,1);
        if(!playing||!Animate||scrubbing||fraction>=1){
            StopPlaybackClock();
            scale.ScaleX=fraction;
            return;
        }
        // The maintenance tick reconciles with the player. A single WPF
        // timeline advances at the source rate between two reports.
        bool continuing=scale.HasAnimatedProperties&&runningDuration==total;
        double visible=scale.ScaleX;
        double drift=(visible-fraction)*total;
        double error=Math.Abs(drift)*FullWidth/total;
        long stamp=Now;
        if(continuing&&runningRate==rate){
            double elapsed=Math.Max(0,stamp-runningAt)*.001;
            double expected=runningFrom+elapsed*rate;
            double slip=Math.Abs(expected-seconds)*FullWidth/total;
            // A regular time-label refresh must not restart a correction.
            if(slip<.39&&(elapsed<blendingFor+.095||error<.83+rate*FullWidth*.036/total))return;
        }
        double horizon=Math.Min(3600,(total-seconds)/rate);
        if(horizon<.001){StopPlaybackClock();scale.ScaleX=fraction;return;}
        double end=Math.Min(1,fraction+horizon*rate/total);
        double blend=0;
        if(continuing&&error<=3.6&&Math.Abs(drift)<1.65){
            // Correct small timing discrepancies without running backwards.
            // When the rail is ahead, give the source time to catch up.
            blend=drift>0?Math.Max(.31,2.08*drift/rate):.36;
            if(blend+.015>=horizon||fraction+blend*rate/total-visible<1e-10)blend=0;
        }
        double start=blend>0?visible:fraction;
        var path=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.HoldEnd};
        path.KeyFrames.Add(new DiscreteDoubleKeyFrame(start,TimeSpan.Zero));
        if(blend>0){
            double target=fraction+blend*rate/total;
            // Match the nominal speed at both ends of the cubic, so the
            // following linear clock joins without a second speed change.
            double tangent=Math.Clamp(blend*rate/total/(3*(target-start)),0,1);
            path.KeyFrames.Add(new SplineDoubleKeyFrame(target,AtMs(blend*1000),
                Curve(1d/3,tangent,2d/3,1-tangent)));
        }
        path.KeyFrames.Add(new LinearDoubleKeyFrame(end,TimeSpan.FromSeconds(horizon)));
        int generation=++playbackGeneration;
        runningDuration=total;runningRate=rate;runningFrom=seconds;runningAt=stamp;blendingFor=blend;
        // Starting with the real fraction prevents a full bar flashing in
        // the brief gap before the composition clock is bound.
        scale.ScaleX=start;
        path.Completed+=(_,_)=>{
            if(elapsedScale!=scale||playbackGeneration!=generation||runningDuration==0)return;
            scale.ScaleX=end;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            runningDuration=0;
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,path,HandoffBehavior.SnapshotAndReplace);
    }
    static bool SameTrack(MediaInfo? current,MediaInfo captured)=>current is {CanSeek:true}&&captured.CanSeek&&
        current.Title==captured.Title&&current.Artist==captured.Artist&&current.SourceAppId==captured.SourceAppId&&
        current.Duration==captured.Duration&&current.Duration>TimeSpan.Zero;
    async Task SeekTrack(MediaInfo captured,double fraction){
        if(!double.IsFinite(fraction)||!SameTrack(media,captured))return;
        var target=TimeSpan.FromTicks((long)Math.Round(captured.Duration.Ticks*Math.Clamp(fraction,0,1)));
        if(test){testSeek?.Invoke(target);return;}
        bool ok=await bridge.SeekAsync(captured,target);
        if(closing||!SameTrack(media,captured))return;
        if(ok){
            Each(n=>{if(SameTrack(n.media,captured)){
                n.media=n.media! with{Position=target};n.mediaAt=Now;n.UpdateProgress();
            }});
        }else{
            UpdateProgress();
            Notify("播放器未接受进度调整","",1);
        }
    }
    // Only the rail gets thicker. The hit area, times and controls never reflow.
    void SetSeekFocus(bool on)=>seekGuide?.FocusAtRail(on);
    void TrackPointer(MediaInfo track,Point point){
        if(seekSurface is not {} area||seekLabel==null||seekHint==null||seekDot==null||!SameTrack(media,track))return;
        SetSeekFocus(true);
        double width=area.ActualWidth>0?area.ActualWidth:FullWidth;
        double x=Math.Clamp(point.X,0,width);
        seekAway=scrubbing&&Math.Abs(point.Y-area.Height*.5)>33;
        double fraction=x/width;
        if(scrubbing){scrubFraction=fraction;UpdateProgress();}
        seekGuide?.PointAt(x,width,TimeSpan.FromTicks((long)(track.Duration.Ticks*fraction)),scrubbing,seekAway);
    }
    void CancelScrub(){
        scrubbing=seekAway=false;
        if(seekSurface?.IsMouseCaptured==true)seekSurface.ReleaseMouseCapture();
        seekGuide?.FocusAtRail(false,true);
        UpdateProgress();
        if(!test&&!opened&&!Hovering())ChangeHover(false);
    }
    async Task FinishScrub(MediaInfo track,Point point){
        if(!scrubbing)return;
        if(!SameTrack(media,track)){CancelScrub();return;}
        TrackPointer(track,point);
        if(seekAway){CancelScrub();return;}
        var target=scrubFraction;
        scrubbing=false;
        if(seekSurface?.IsMouseCaptured==true)seekSurface.ReleaseMouseCapture();
        if(seekSurface?.IsMouseOver==true)TrackPointer(track,point);
        else SetSeekFocus(false);
        if(!test&&!opened&&!Hovering())ChangeHover(false);
        await SeekTrack(track,target);
    }
    Border TimelineBar(MediaInfo track,bool slim,Border? container=null){
        double height=slim?2.5:3.5;
        elapsedScale=new ScaleTransform();
        progressFill=new Border{Height=height,Width=FullWidth,CornerRadius=new(3),HorizontalAlignment=HorizontalAlignment.Left,RenderTransform=elapsedScale,
            Background=new LinearGradientBrush(Color.FromRgb(249,143,126),Color.FromRgb(255,200,145),0)};
        railScale=new ScaleTransform();
        var rail=new Border{Height=height,Background=Line,CornerRadius=new(3),Child=progressFill,
            RenderTransformOrigin=new(.5,.5),RenderTransform=railScale};
        double hit=slim?14:17;
        var overlay=seekGuide=new SeekOverlay(railScale,hit);
        seekLabel=overlay.Label;seekHint=overlay.Hint;seekDot=overlay.Dot;
        var area=seekSurface=new Border{Height=hit,Width=FullWidth,
            Child=new Grid{Children={rail,overlay}},Background=Brushes.Transparent,
            Tag="MusicTimeline",IsHitTestVisible=track.CanSeek,Cursor=track.CanSeek?Cursors.Hand:Cursors.Arrow};
        AutomationProperties.SetName(area,track.CanSeek?"拖动调整播放进度":"播放进度");
        area.MouseEnter+=(_,e)=>{if(area==seekSurface)TrackPointer(track,e.GetPosition(area));};
        area.MouseLeave+=(_,_)=>{if(area==seekSurface&&!scrubbing)SetSeekFocus(false);};
        area.PreviewMouseLeftButtonDown+=(_,e)=>{
            e.Handled=true;
            if(!SameTrack(media,track)||area!=seekSurface)return;
            leave.Stop();
            scrubbing=area.CaptureMouse();
            TrackPointer(track,e.GetPosition(area));
        };
        area.MouseMove+=(_,e)=>{
            if(area!=seekSurface)return;
            TrackPointer(track,e.GetPosition(area));
            if(scrubbing)e.Handled=true;
        };
        area.PreviewMouseLeftButtonUp+=async(_,e)=>{
            if(!scrubbing||area!=seekSurface)return;
            e.Handled=true;
            await FinishScrub(track,e.GetPosition(area));
        };
        area.LostMouseCapture+=(_,_)=>{if(area==seekSurface&&scrubbing)CancelScrub();};
        UpdateProgress();
        seekMount=container??new Border();
        seekMount.Child=area;
        return seekMount;
    }
}
