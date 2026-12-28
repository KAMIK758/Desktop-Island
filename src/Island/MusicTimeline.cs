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
    double runningDuration;
    double scrubFraction;
    void ReleaseSeek(){
        var active=seekSurface;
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
    void PositionRail(double seconds,double total,bool playing){
        if(elapsedScale is not {} scale||progressFill is not {} bar)return;
        double fraction=Math.Clamp(seconds/total,0,1);
        if(!playing||!Animate||scrubbing||fraction>=1){
            StopPlaybackClock();
            scale.ScaleX=1;
            bar.Width=FullWidth*fraction;
            return;
        }
        // The 400 ms maintenance tick is for time labels and reconciliation.
        // A single compositor clock advances the bar between player updates.
        bool continuing=scale.HasAnimatedProperties&&runningDuration==total;
        double error=Math.Abs(scale.ScaleX-fraction)*FullWidth;
        if(continuing&&error<.62)return;
        double start=continuing&&error<2.7?scale.ScaleX:fraction;
        runningDuration=total;
        bar.Width=FullWidth;
        double horizon=Math.Min(3600,total-seconds);
        double end=Math.Min(1,fraction+horizon/total);
        scale.ScaleX=end;
        var clock=new DoubleAnimation(start,end,TimeSpan.FromSeconds(horizon)){FillBehavior=FillBehavior.Stop};
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,clock,HandoffBehavior.SnapshotAndReplace);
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
    void SetSeekFocus(bool on){
        if(seekHint==null||seekDot==null||railScale==null)return;
        var visibility=on?Visibility.Visible:Visibility.Collapsed;
        if(visibility==seekHint.Visibility)return;
        seekHint.Visibility=seekDot.Visibility=visibility;
        double from=railScale.ScaleY;
        railScale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        railScale.ScaleY=on?1.72:1;
        if(!Animate)return;
        railScale.BeginAnimation(ScaleTransform.ScaleYProperty,Travel(from,railScale.ScaleY,on?154:151,Float,on?.035:0));
        if(on){
            Arrival(seekHint,4,168,.33);
            seekDot.RenderTransformOrigin=new Point(.5,.5);
            var dot=new ScaleTransform();
            seekDot.RenderTransform=dot;
            ScaleCue(dot,.52,1,.062,166);
        }
    }
    void TrackPointer(MediaInfo track,Point point){
        if(seekSurface is not {} area||seekLabel==null||seekHint==null||seekDot==null||!SameTrack(media,track))return;
        SetSeekFocus(true);
        double width=area.ActualWidth>0?area.ActualWidth:FullWidth;
        double x=Math.Clamp(point.X,0,width);
        seekAway=scrubbing&&Math.Abs(point.Y-area.Height*.5)>33;
        double fraction=x/width;
        if(scrubbing){scrubFraction=fraction;UpdateProgress();}
        seekLabel.Text=seekAway?"松开取消":Format(TimeSpan.FromTicks((long)(track.Duration.Ticks*fraction)));
        seekLabel.Foreground=seekAway?Coral:White;
        Canvas.SetLeft(seekHint,Math.Clamp(x-seekHint.Width*.5,0,Math.Max(0,width-seekHint.Width)));
        Canvas.SetLeft(seekDot,Math.Clamp(x-seekDot.Width*.5,0,Math.Max(0,width-seekDot.Width)));
        seekDot.Opacity=seekAway?.35:1;
    }
    void CancelScrub(){
        scrubbing=seekAway=false;
        if(seekSurface?.IsMouseCaptured==true)seekSurface.ReleaseMouseCapture();
        SetSeekFocus(false);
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
        if(seekSurface?.IsMouseOver!=true)SetSeekFocus(false);
        if(!test&&!opened&&!Hovering())ChangeHover(false);
        await SeekTrack(track,target);
    }
    Border TimelineBar(MediaInfo track,bool slim,Border? container=null){
        double height=slim?2.5:3.5;
        elapsedScale=new ScaleTransform();
        progressFill=new Border{Height=height,CornerRadius=new(3),HorizontalAlignment=HorizontalAlignment.Left,RenderTransform=elapsedScale,
            Background=new LinearGradientBrush(Color.FromRgb(249,143,126),Color.FromRgb(255,200,145),0)};
        railScale=new ScaleTransform();
        var rail=new Border{Height=height,Background=Line,CornerRadius=new(3),Child=progressFill,
            RenderTransformOrigin=new(.5,.5),RenderTransform=railScale};
        var overlay=new Canvas{IsHitTestVisible=false};
        seekLabel=Center(Text("0:00",11.5,White,true));
        seekHint=new Border{Background=B("#29292F"),BorderBrush=B("#434249"),BorderThickness=new(.7),
            CornerRadius=new(7),Width=65,Height=22,Child=seekLabel,Visibility=Visibility.Collapsed};
        seekDot=new Border{Background=White,CornerRadius=new(6),Width=10,Height=10,Visibility=Visibility.Collapsed};
        overlay.Children.Add(seekHint);overlay.Children.Add(seekDot);
        var area=seekSurface=new Border{Height=slim?14:17,Width=FullWidth,
            Child=new Grid{Children={rail,overlay}},Background=Brushes.Transparent,
            Tag="MusicTimeline",IsHitTestVisible=track.CanSeek,Cursor=track.CanSeek?Cursors.Hand:Cursors.Arrow};
        Canvas.SetTop(seekHint,area.Height*.5-31);Canvas.SetTop(seekDot,area.Height*.5-5);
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
