using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Island;
internal partial class Notch
{
    Border? seekSurface;
    Action<TimeSpan>? testSeek;
    bool scrubbing;
    double scrubFraction;
    void ReleaseSeek(){
        var active=seekSurface;
        seekSurface=null;scrubbing=false;
        if(active?.IsMouseCaptured==true)active.ReleaseMouseCapture();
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
    FrameworkElement TimelineBar(MediaInfo track,bool slim){
        double height=slim?2.5:3.5;
        progressFill=new Border{Height=height,CornerRadius=new(3),HorizontalAlignment=HorizontalAlignment.Left,
            Background=new LinearGradientBrush(Color.FromRgb(249,143,126),Color.FromRgb(255,200,145),0)};
        var rail=new Border{Height=height,Background=Line,CornerRadius=new(3),Child=progressFill};
        var area=seekSurface=new Border{Height=slim?13:16,Width=FullWidth,Child=rail,Background=Brushes.Transparent,
            Tag="MusicTimeline",IsHitTestVisible=track.CanSeek,Cursor=track.CanSeek?Cursors.Hand:Cursors.Arrow};
        AutomationProperties.SetName(area,track.CanSeek?"拖动调整播放进度":"播放进度");
        void Scrub(double x){
            if(!scrubbing||area!=seekSurface||!SameTrack(media,track))return;
            scrubFraction=Math.Clamp(x/Math.Max(1,area.ActualWidth),0,1);
            UpdateProgress();
        }
        area.PreviewMouseLeftButtonDown+=(_,e)=>{
            e.Handled=true;
            if(!SameTrack(media,track)||area!=seekSurface)return;
            leave.Stop();
            scrubbing=area.CaptureMouse();
            Scrub(e.GetPosition(area).X);
        };
        area.MouseMove+=(_,e)=>{if(scrubbing){Scrub(e.GetPosition(area).X);e.Handled=true;}};
        area.PreviewMouseLeftButtonUp+=async(_,e)=>{
            if(!scrubbing||area!=seekSurface)return;
            e.Handled=true;
            Scrub(e.GetPosition(area).X);
            var target=scrubFraction;
            scrubbing=false;area.ReleaseMouseCapture();
            if(!test&&!opened&&!Hovering())ChangeHover(false);
            await SeekTrack(track,target);
        };
        area.LostMouseCapture+=(_,_)=>{
            if(area==seekSurface&&scrubbing){scrubbing=false;UpdateProgress();}
        };
        UpdateProgress();
        return area;
    }
}
