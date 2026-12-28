using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Island;

internal partial class Notch
{
    // Both overlays share one queue. Changing screen only changes presentation,
    // never delivery time, ordering, unread flags or countdowns.
    Notch? detailOwner;
    readonly DispatcherTimer routeClock=new(){Interval=TimeSpan.FromMilliseconds(80)};
    bool DetailHere=>!prefs.SmartDisplays||leader.members.Count<2||ReferenceEquals(leader.detailOwner??leader,this);
    void InitRoutes(){
        routeClock.Tick+=(_,_)=>RefreshRoute();
        detailOwner=this;
    }
    void ToggleRoutes(){
        prefs.SmartDisplays=!prefs.SmartDisplays;
        Save();leader.RefreshRoute();
        Each(n=>{n.ReleaseHold();n.Draw(false);});
    }
    void RefreshRoute(){
        if(leader!=this){leader.RefreshRoute();return;}
        var active=HoverEnabled&&!closing&&prefs.SmartDisplays&&members.Count>1&&
            (logic.Alerts||members.Any(n=>n.opened&&n.view==View.History));
        if(active)RouteDetails(AtMouse());
        routeClock.IsEnabled=active;
    }
    void RouteDetails(Notch owner){
        if(leader!=this){leader.RouteDetails(owner);return;}
        if(ReferenceEquals(detailOwner,owner))return;
        detailOwner=owner;
        if(!prefs.SmartDisplays)return;
        Each(n=>{
            n.ReleaseHold();
            // Do not cross-fade a previous screen's private text.
            n.StopContentFade();
            n.Draw(false,n.view!=View.History);
        });
        SyncMessagePause();
    }
    FrameworkElement AlertSymbol(LightKind light,ChatApp? app,int size){
        if(app is {} kind)return ChatIcon(kind,size);
        var (glyph,color)=light switch{
            LightKind.Completed=>("\uE73E",Blue),
            LightKind.Waiting=>("\uE8BD",Amber),
            LightKind.Timer=>("\uE916",Coral),
            LightKind.Wellness=>("\uE823",Gold),
            _=>("\uEA8F",Grey)
        };
        return Disc(glyph,color,Muted,size);
    }
    FrameworkElement IconNotice(){
        var item=logic.CurrentCard;
        FrameworkElement icon=AlertSymbol(item.Light,item.Chat?.App,25);
        if(item.Chat is {} chat){
            var b=Btn(icon,()=>OpenChat(chat.App),null,"打开"+chat.AppName,27,27);
            b.Tag="LiveChatNotice";
            b.ToolTip=null;WireChat(b,chat.App,false);
            icon=b;
        }
        return Center(MarginOf(icon,20,opened?0:6,20,8));
    }

    Button? heldAction;
    ChatApp? heldApp;
    bool LockedNotices=>heldAction!=null;
    void ReleaseHold(){heldAction=null;heldApp=null;}
    void WireChat(Button button,ChatApp app,bool protect){
        button.PreviewMouseDown+=(_,e)=>{
            if(e.ChangedButton!=MouseButton.Right)return;
            e.Handled=true;
            ReleaseHold();
            if(app==ChatApp.WeChat)leader.CancelFallback();
            leader.Acknowledge(app);
        };
        if(!protect)return;
        button.MouseEnter+=(_,_)=>{heldAction=button;heldApp=app;};
        button.MouseLeave+=(_,_)=>{
            // A change from alert to peek may move the host between panels.
            // Defer until hit testing has settled, and never replace a pressed target.
            Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{
                if(closing||heldAction!=button||button.IsMouseOver||button.IsMouseCaptured)return;
                ReleaseHold();
                Draw(true,true);
            });
        };
        button.LostMouseCapture+=(_,_)=>{
            if(heldAction==button&&!button.IsMouseOver){ReleaseHold();Ui(()=>Draw(true,true));}
        };
    }
    static void MarkArrival(FrameworkElement emblem,bool merged=false){
        // The icon alone can pop. Neither the transparent button nor the
        // text under a stationary pointer may move or turn white on click.
        if(emblem.ReadLocalValue(RenderTransformProperty)!=DependencyProperty.UnsetValue)return;
        var size=new ScaleTransform();
        emblem.RenderTransformOrigin=new Point(.5,.5);emblem.RenderTransform=size;
        if(merged)ScaleCue(size,.926,1,.027,166);
        else ScaleCue(size,.79,1,.048,211);
    }
    static void RevealNotice(FrameworkElement body,bool merged){
        // Keep every existing row fully legible, including another
        // conversation from the same app. The incoming row alone fades.
        UIElement first=body is StackPanel {Orientation:Orientation.Vertical} stack&&stack.Children.Count>0?
            stack.Children[0]:body;
        BeginCue(first,OpacityProperty,Travel(merged?.735:.41,1,merged?126:156,Dissolve));
        GreetReminder(first);
        if(first is Button{Content:UIElement content})first=content;
        if(first is StackPanel {Orientation:Orientation.Horizontal} row&&row.Children.Count>0)first=row.Children[0];
        if(first is FrameworkElement icon&&first is not Button&&icon.ActualWidth<=48&&
            (icon is Image||icon is TextBlock||icon is Border{Width:>0 and <=48}))MarkArrival(icon,merged);
    }
    long presentedOrder;
    bool presentedBody;
    void RenderNotices(bool show,double limit,bool sameSurface,bool motion){
        bool reveal=show&&DetailHere&&prefs.Body;
        bool keep=show&&sameSurface&&DetailHere&&presentedBody==reveal&&LockedNotices&&
            logic.Messages.Any(m=>m.App==heldApp)&&notices.Child is ScrollViewer;
        if(!keep){
            ReleaseHold();
            long order=show?logic.CurrentCard.Order:0;
            bool enter=motion&&Animate&&show&&order>presentedOrder;
            // Store only the offset. Never retain a previous card's text when
            // privacy, routing or the identity of the newest notice changes.
            double offset=show&&DetailHere&&sameSurface&&order==presentedOrder&&
                reveal==presentedBody&&notices.Child is IslandList list?list.ReadingPosition:0;
            presentedBody=reveal;
            presentedOrder=order;
            var body=show?(DetailHere?NoticeList():IconNotice()):null;
            if(enter&&body!=null)RevealNotice(body,logic.CurrentCard.Chat is {Count:>1});
            var next=body==null?null:Scroll(body,limit);
            notices.Child=next;
            next?.RestorePosition(offset);
        }else if(notices.Child is ScrollViewer old)old.MaxHeight=limit;
    }
    View historyBack=View.Home;
    void Review(){
        if(view==View.History){Go(historyBack);return;}
        historyBack=view;
        Go(View.History);
    }
    FrameworkElement HistoryPage(){
        if(!DetailHere)return Box(Center(Text("移到此屏查看通知",13,Grey)),Muted,12,18);
        if(logic.Recent.Count==0)return Box(Center(Stack(Center(Icon("\uEA8F",23,Mint)),Space(0,9),
            Center(Text("暂无通知",14,White,true)),Space(0,5),Text("仅在本次运行期间保留最近 10 条",12,Grey))),Muted,14,18);
        var rows=Stack();
        foreach(var entry in logic.Recent){
            var headline=Text(entry.Title,13,White,true);
            headline.ToolTip=entry.Title;
            var details=Stack(Split(MarginOf(headline,0,0,7),Text(entry.Received.LocalDateTime.ToString("HH:mm"),11.5,Grey)));
            if(entry.Body.Length>0&&(entry.App==null||prefs.Body)){
                var body=Text("",12.5,Grey);
                body.Text=entry.Body;body.TextWrapping=TextWrapping.Wrap;body.LineHeight=18;
                body.TextTrimming=TextTrimming.None;
                details.Children.Add(MarginOf(body,0,3));
            }
            var icon=AlertSymbol(entry.Light,entry.App,28);
            icon.VerticalAlignment=VerticalAlignment.Top;
            var item=Split(MarginOf(icon,0,1,10),details,true);
            FrameworkElement target;
            if(entry.App is {} app){
                var open=Btn(item,()=>OpenChat(app),Muted,"打开"+InstalledChat.Name(app),double.NaN,double.NaN);
                open.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                open.Padding=new Thickness(10);
                target=open;
            }else target=Box(item,Muted,11,10);
            rows.Children.Add(MarginOf(target,0,0,4,5));
        }
        return Stack(Scroll(rows,254),MarginOf(Split(Text("最近 10 条  ·  退出后清空",12,Grey),
            Btn(Text("清空记录",12,Grey),()=>{logic.ClearHistory();Draw();},Muted,"清空通知记录",78,28)),0,6));
    }
    TextBlock? quietLabel,untilLabel;
    string QuietLabel(DateTimeOffset now)=>prefs.QuietUntil is {} end?
        $"剩 {Math.Max(1,(int)Math.Ceiling((end-now).TotalMinutes))} 分钟":prefs.Dnd?"已开启":"已关闭";
    void UpdateQuietLabels(){
        if(!opened)return;
        if(view==View.Settings&&quietLabel!=null)quietLabel.Text=QuietLabel(DateTimeOffset.Now);
        if(view==View.QuietHours&&untilLabel!=null)untilLabel.Text=QuietDescription();
    }
    string QuietDescription()=>prefs.QuietUntil is {} end?$"{end.LocalDateTime:HH:mm} 自动恢复  ·  "+QuietLabel(DateTimeOffset.Now):
        prefs.Dnd?"已开启，手动关闭后恢复":"选择时长，到时自动恢复";
    FrameworkElement QuietOptions(){
        quietLabel=Text(QuietLabel(DateTimeOffset.Now),12,prefs.Dnd?Mint:White);
        return MarginOf(Split(Text("勿扰模式"),Row(Btn(quietLabel,Mute,prefs.Dnd?Selection:Muted,"勿扰模式",85),
            Space(6),Btn(Row(Icon("\uE916",13,Blue),Space(5),Text("定时",12)),()=>Go(View.QuietHours),Muted,"定时勿扰",78))),0,1,0,3);
    }
    FrameworkElement QuietPage(){
        untilLabel=Text(QuietDescription(),13,prefs.Dnd?Mint:Grey,true);
        var p=Stack(Box(Row(Icon("\uE708",17,Mint),Space(9),untilLabel)),Space(0,12));
        var intervals=Row();
        foreach(int minutes in new[]{15,30,60}){
            if(intervals.Children.Count>0)intervals.Children.Add(Space(8));
            intervals.Children.Add(Btn(Text(minutes==60?"1 小时":$"{minutes} 分钟",13,White,true),
                ()=>SetQuiet(true,minutes),Muted,$"勿扰 {minutes} 分钟",112,38));
        }
        p.Children.Add(intervals);
        p.Children.Add(MarginOf(Text("只暂停灵动岛提醒，恢复后不会补发。",12,Grey),0,12,0,6));
        if(prefs.Dnd)p.Children.Add(Btn(Text("结束勿扰",13,Mint,true),Mute,Selection,"结束勿扰",FullWidth,34));
        return p;
    }

    void RefreshShelf(){
        Each(n=>{if(!n.dragging&&!n.modal&&(!n.opened||n.view is View.Shelf or View.Tools or View.Home))n.Draw();});
    }
    Button ShelfShortcut{
        get{
            int count=shelf.Files.Count;
            var icon=Row(Icon("\uE8B7",13,Mint),Space(4),Text(count>99?"99+":count.ToString(),11,Mint,true));
            var shortcut=Btn(icon,()=>Open(View.Shelf),Selection,"打开文件暂存",count>9?48:39,23);
            shortcut.Focusable=false;
            return shortcut;
        }
    }
}
