
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;

internal partial class Notch
{
    // Navigation lasts for one hover on a single screen, independent of playback state.
    enum HoverView { Overview, Player, Apps }
    HoverView hoverView;
    bool previewPlayer=>hoverView==HoverView.Player;
    bool previewApps=>hoverView==HoverView.Apps;
    double previewFloor;
    long wheelAt,smallWheelAt;
    int lastWheelDirection,wheelRemainder;
    FrameworkElement? previewBody;
    Action<string>? testTransport;

    void ResetPreview(){
        hoverView=HoverView.Overview;
        favoritePage=0;
        StopRecordLayout();
        previewFloor=0;previewBody=null;previewLead=previewCaption=previewKeys=null;swipe=null;
        wheelAt=smallWheelAt=0;lastWheelDirection=wheelRemainder=0;
    }

    void PreviewWheel(object sender,MouseWheelEventArgs e){
        if(!CanSwitchPreview)return;
        // Keep a long notification scrollable even when a player is available.
        if(notices.Child is ScrollViewer {ScrollableHeight:>0} scroll&&
           e.OriginalSource is DependencyObject hit&&(hit==scroll||scroll.IsAncestorOf(hit)))return;
        e.Handled=SwitchHoverView(e.Delta,e.GetPosition(this));
    }

    bool CanSwitchPreview=>!scrubbing&&peek&&shape==Shape.Peek&&!opened&&!dragging&&!modal;
    bool WheelAtPoint(int delta,Point p){
        if(!CanSwitchPreview||!OverInteractiveArea(p))return false;
        if(notices.Child is ScrollViewer {ScrollableHeight:>0} scroll&&
            new Rect(scroll.RenderSize).Contains(TranslatePoint(p,scroll)))return false;
        return SwitchHoverView(delta,p);
    }

    bool SwitchHoverView(int delta,Point p){
        int direction=Math.Sign(delta);
        if(direction==0)return false;
        long now=Now;
        // A wheel detent always wins. Precision touchpads also emit tiny
        // opposite pulses on release. Only integrate a deliberate movement.
        if(Math.Abs((long)delta)<48){
            if(now-smallWheelAt>115||Math.Sign(wheelRemainder)!=direction)wheelRemainder=0;
            smallWheelAt=now;
            wheelRemainder+=delta;
            if(Math.Abs(wheelRemainder)<48)return true;
        }
        wheelRemainder=0;
        var target=direction>0?HoverView.Apps:HoverView.Player;
        if(hoverView==target)return true;
        if(prefs.WheelReturn){
            if(hoverView!=HoverView.Overview)target=HoverView.Overview;
            else if(direction==lastWheelDirection&&now-wheelAt<165){
                wheelAt=now;return true;
            }
        }
        lastWheelDirection=direction;wheelAt=now;
        // Do not let the new page recede from beneath the pointer at the bottom.
        if(previewBody!=null){
            double y=TranslatePoint(p,previewBody).Y;
            previewFloor=Math.Clamp(y+6,0,previewBody.ActualHeight);
        }
        StartSwipe(direction,record:target!=HoverView.Apps);
        hoverView=target;
        Draw();
        return true;
    }

    FrameworkElement Preview(){
        StopRecordLayout();
        previewLead=previewCaption=previewKeys=null;
        var p=Stack();
        p.Width=hoverView==HoverView.Overview&&mode==Mode.Weather?(Current==null?286:234):FullWidth;
        FrameworkElement body;
        if(previewApps)body=FavoritesPreview();
        else if(previewPlayer)body=Player();
        else if(mode==Mode.Weather){
            var w=Current;
            var label=SharedPart(Part.Conditions,RefreshInk(Text(WeatherLabel,14,White,true),"sky"));
            if(w==null)body=Split(Row(SharedPart(Part.Sky,WeatherArt(null,35)),Space(12),Stack(label,Space(0,3),
                Text(prefs.Place?.Label??"点击选择城市",12,Grey,false,171))),SnipButton());
            else body=ForecastOnHover(Split(Row(SharedPart(Part.Sky,WeatherArt(w,31)),Space(10),label),PreviewTemperature(w,18)),w);
        }else{
            // Keep the overview's existing read-only music summary. Only
            // the dedicated player view has transport buttons.
            var overview=Stack();
            if(mode==Mode.Music){
                var artist=string.IsNullOrWhiteSpace(media!.Artist)?"正在播放":media.Artist;
                var heading=PreviewCaption(Stack(SongPart(Part.Title,Text(media.Title,14,White,true,252)),
                    Space(0,3),ArtistSlot(artist,12,252)));
                overview.Children.Add(Split(Row(Cover(media,38),Space(12),heading),SongPart(Part.Wave,Wave())));
                if(media.Duration>TimeSpan.Zero)overview.Children.Add(MarginOf(TimelineBar(media,true),0,5));
                else overview.Children.Add(Divider());
            }
            if(agent.Running){
                overview.Children.Add(CodexSummary());
                overview.Children.Add(Divider());
            }
            overview.Children.Add(WeatherSummary(false));
            body=overview;
        }
        body.VerticalAlignment=VerticalAlignment.Center;
        previewBody=new Grid{MinHeight=previewFloor,Children={body}};
        PresentSwipe();
        p.Children.Add(previewBody);
        if(shelf.Files.Count>0){
            p.Children.Add(Divider());
            p.Children.Add(Split(Text("文件暂存",12,Grey),ShelfShortcut));
        }
        AddPending(p);
        return MarginOf(p,20,11,20,14);
    }

    FrameworkElement TransportControls(MediaInfo m){
        Button Key(string glyph,string label,string command,bool enabled,bool center=false){
            var b=Symbol(glyph,label,async()=>{
                if(command is "prev" or "next")Each(n=>n.ExpectTrack(command=="prev"?-1:1,m.SourceAppId));
                if(test){testTransport?.Invoke(command);return;}
                await bridge.ControlAsync(command);
            },center?Ink:White,center?20:17,center?White:null,center?41:36);
            b.IsEnabled=enabled;
            if(center&&playbackChanged&&b.Content is FrameworkElement mark){
                var cue=new ScaleTransform();
                mark.RenderTransformOrigin=new(.5,.5);mark.RenderTransform=cue;
                ScaleCue(cue,.68,1,.07,214);
            }
            if(!opened){b.Focusable=false;b.IsTabStop=false;b.ClickMode=ClickMode.Press;}
            return b;
        }
        var controls=Row(Key("\uE892","上一曲","prev",m.CanPrevious),Space(30),
            Key(m.Playing?"\uE769":"\uE768",m.Playing?"暂停":"播放","toggle",m.CanToggle,true),Space(30),
            Key("\uE893","下一曲","next",m.CanNext));
        // ButtonBase handles active controls. Swallow gaps and disabled buttons
        // here so that the shell's click-to-open gesture cannot take over.
        var guard=new Border{Background=Brushes.Transparent,Child=controls,VerticalAlignment=VerticalAlignment.Center};
        if(shape==Shape.Peek)previewKeys=guard;
        guard.MouseLeftButtonDown+=(_,e)=>e.Handled=true;
        return guard;
    }
}
