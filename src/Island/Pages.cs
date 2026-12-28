using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
namespace Island;
internal partial class Notch
{
    FrameworkElement Panel()
    {
        var p=Stack();p.Width=FullWidth;
        var selected=view switch {View.Player=>View.Home,View.Location or View.Wellness or View.QuietHours=>View.Settings,_=>view};
        var main=view==View.Player?Mode.Music:mode;
        var label=main switch {Mode.Music=>"音乐",Mode.Weather=>"天气",_=>"Codex"};
        var title=view switch {
            View.History=>"最近通知",View.QuietHours=>"定时勿扰",View.Shelf=>"文件暂存",View.Clipboard=>"剪贴板历史",View.Tools=>"实用工具",
            View.Wellness=>"日常提醒",View.Messages=>"微信与 QQ",View.Settings=>"设置",View.Location=>"当地天气",_=>main switch {Mode.Music=>media?.Playing==true?"正在播放":media==null?"音乐控制":"已暂停",Mode.Weather=>"当地天气",_=>"Codex"}
        };
        Brush accent=selected==View.Home?main switch {Mode.Music=>Orange,Mode.Weather=>Gold,_=>Mint}:Mint;
        var header=Row();
        if(view is View.Location or View.Player or View.Messages or View.Wellness or View.History or View.QuietHours)
            header.Children.Add(Symbol("\uE72B","返回",()=>Go(view==View.Player?View.Tools:view==View.Wellness?wellnessBack:view==View.History?historyBack:View.Settings),Grey,14,null,26));
        else {
            header.Children.Add(view==View.Home&&main==Mode.Codex ? SharedPart(Part.Badge,ChatGptIcon()) :
                Icon(view switch {View.Settings=>"\uE713",View.Shelf=>"\uE8B7",View.Clipboard=>"\uE77F",View.Tools=>"\uE90F",_=>main==Mode.Weather?"\uE9CA":"\uEC4F"},16,accent));
            header.Children.Add(Space(8));
        }
        var heading=Text(title,14,accent,true);
        header.Children.Add(heading);
        AddPending(header);
        var controls=Row(Symbol("\uE708",logic.Quiet?"关闭勿扰":"开启勿扰",Mute,logic.Quiet?Mint:Grey,15,logic.Quiet?Selection:null,28),
            Space(4),Symbol("\uE713","设置",()=>Go(View.Settings),selected==View.Settings?Mint:Grey,15,selected==View.Settings?Selection:null,28),
            Space(4),Symbol("\uEA8F","最近通知",Review,view==View.History?Mint:Grey,15,view==View.History?Selection:null,28),
            Space(4),Symbol("\uE70E","收起",Collapse,Grey,15,null,28));
        p.Children.Add(Split(header,controls));p.Children.Add(Space(0,9));
        FrameworkElement body=view switch{
            View.History=>HistoryPage(),View.QuietHours=>QuietPage(),View.Shelf=>ShelfPage(),View.Clipboard=>ClipboardPage(),View.Tools=>ToolsPage(),View.Settings=>SettingsPage(),View.Location=>LocationPage(),View.Player=>Player(),View.Messages=>MessagesPage(),View.Wellness=>WellnessPage(),
            _=>main switch {Mode.Music=>Player(),Mode.Codex=>Tasks(),_=>WeatherPage()}
        };
        p.Children.Add(body);
        if(selected==View.Home){
            if(main!=Mode.Codex&&agent.Running){p.Children.Add(Divider());p.Children.Add(CodexSummary());}
            if(main!=Mode.Weather){p.Children.Add(Divider());p.Children.Add(WeatherSummary(true));}
        }
        PresentPanel(heading,p,selected);
        p.Children.Add(Space(0,19)); // The line moves with the rail.
        var fill=accent==Mint?Selection:accent==Orange?B("#36241F"):B("#382D1A");
        var nav=navigationRail=new NavigationRail((int)selected,fill,markerSource,navigating||markerSource.HasValue);
        foreach(var (id,name) in new[]{(View.Home,label),(View.Shelf,"暂存"+(shelf.Files.Count>0?$" {shelf.Files.Count}":"")),(View.Clipboard,"剪贴板"),(View.Tools,"工具")}){
            if(nav.Children.Count>0)nav.Children.Add(Space(4));
            var active=id==selected;
            var caption=Text(name,13,active?accent:Grey,active);
            if(id==View.Shelf)shelfBadge=caption;
            nav.Children.Add(Btn(caption,()=>Go(id),null,name,85,32));
        }
        p.Children.Add(nav);
        return MarginOf(p,20,10,20,14);
    }
    ScrollViewer? taskRows;
    FrameworkElement Tasks()
    {
        var list=Stack();
        string status=agent.Titles.Length==0?TaskLabel:$"{agent.Titles.Length} 项任务  ·  {agent.Status}";
        if(agent.Activities.Length>1)status=$"{agent.Titles.Length} 项任务";
        FrameworkElement statusLine=SharedPart(Part.Headline,RefreshInk(Text(status,15,White,true,192),"status"));
        if(agent.Working)statusLine=Row(TaskProgress(),Space(10),statusLine);
        statusLine.HorizontalAlignment=HorizontalAlignment.Left;
        list.Children.Add(Split(statusLine,SharedPart(Part.Allowance,Number(QuotaText(),"quota"))));
        if(agent.Titles.Length>0){
            if(agent.Activities.Length>1&&ActivityCounts() is {Length:>0} counts)
                list.Children.Add(MarginOf(Text(counts,12,Grey),0,4));
            var rows=Stack();
            for(int k=0;k<agent.Titles.Length;k++){
                rows.Children.Add(TaskRow(k,agent.Titles[k]));
            }
            taskRows=Scroll(rows,126);
            list.Children.Add(MarginOf(Box(taskRows),0,12));
        }
        if(media!=null&&media.Playing==false)list.Children.Add(ResumeRow());
        return list;
    }
    FrameworkElement ResumeRow()
    {
        var track=Split(MarginOf(Cover(media,25,false),0,0,9),Text(media?.Title??"",12,Grey),fitStart:true);
        var row=Btn(track,()=>Go(View.Player),null,"打开音乐播放器",FullWidth,31);
        row.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        row.ToolTip=null;
        return MarginOf(row,0,10);
    }
    FrameworkElement Player()
    {
        if(media==null)return Stack(PreviewHeading(Text("未连接音乐播放器",16,White,true)),MarginOf(Text("在 QQ 音乐播放歌曲，并开启系统媒体控制。",13,Grey),0,8,0,12));
        var m=media;
        var heading=PreviewCaption(Stack(SongPart(Part.Title,Text(m.Title,18,White,true,235)),Space(0,4),
            ArtistSlot(m.Artist.Length==0?(m.Playing?"正在播放":"已暂停"):m.Artist,13,235)));
        var p=Stack(Split(Row(Cover(media,53),Space(13),heading),SongPart(Part.Wave,Wave(m.Playing))));
        if(m.Duration.TotalSeconds>0){
            p.Children.Add(MarginOf(TimelineBar(m,false),0,8,0,1));
            positionText=Text("",11,Grey);
            p.Children.Add(PreviewHeading(Split(positionText,durationText=Text(Format(m.Duration),11,Grey))));UpdateProgress();
        }else p.Children.Add(Space(0,14));
        p.Children.Add(Center(TransportControls(m)));
        return p;
    }
    void Source(FrameworkElement item,Func<IEnumerable<string>> select)
    {
        Point? start=null;
        item.Cursor=Cursors.SizeAll;
        item.PreviewMouseLeftButtonDown+=(_,e)=>start=e.GetPosition(this);
        item.MouseLeave+=(_,_)=>{if(Mouse.LeftButton!=MouseButtonState.Pressed)start=null;};
        item.PreviewMouseMove+=(_,e)=>{
            if(start==null||dragging||e.LeftButton!=MouseButtonState.Pressed)return;
            Vector delta=e.GetPosition(this)-start.Value;
            if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            start=null;
            var paths=select().Where(Shelf.Exists).ToArray();
            if(paths.Length==0){Draw();return;}
            SendShelfFiles(item,paths);
        };
    }
    void SendShelfFiles(FrameworkElement item,string[] paths){
            dragging=true;
            leader.SetDropButton(false);
            try {
                var data=new DataObject(DataFormats.FileDrop,paths);
                var effect=DragDrop.DoDragDrop(item,data,DragDropEffects.Copy);
                shelf.Finish(paths,effect);
            }catch{}finally{dragging=false;RefreshShelf();}
    }
    FrameworkElement ShelfPage()
    {
        if(receivingDrop)return DropTarget();
        if(shelf.Files.Count==0){
            return Box(Center(Stack(Center(Icon("\uE898",24,Mint)),Space(0,10),Center(Text("把文件拖到这里",15,White,true)),Space(0,5),Text("拖出后只复制，原文件保留在原处",12,Grey))),Muted,15,19);
        }
        var list=Stack();
        foreach(var file in shelf.Files){
            bool valid=Shelf.Exists(file);
            var name=System.IO.Path.GetFileName(file);
            var row=Row(Icon(Directory.Exists(file)?"\uE8B7":"\uE8A5",16,valid?Mint:Orange),Space(9),
                Text((valid?"":"已失效  ")+name,13,valid?White:Orange,false,250));
            var area=Box(row,Muted,9,9);area.ToolTip=file;
            Source(area,()=>new[]{file});
            list.Children.Add(MarginOf(Split(area,Symbol("\uE711","移除暂存",()=>{shelf.Files.Remove(file);RefreshShelf();},Grey,13)),0,0,0,5));
        }
        var all=Box(Row(Icon("\uE76F",14,Mint),Space(6),Text("全部拖出",12,Mint)),Selection,9,7);
        Source(all,()=>shelf.Files.ToArray());
        return Stack(Scroll(list,188),Split(all,Btn(Text("清空暂存",12,Grey),()=>{shelf.Files.Clear();RefreshShelf();})));
    }
    async Task ReadClipboard()
    {
        int req=++clipboardRequest;
        if(test)return;
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Input);
        if(!opened||req!=clipboardRequest||closing)return;
        var result=IsActive?await bridge.ReadClipboardAsync():("点击重试以读取剪贴板。",Array.Empty<string>());
        if(req!=clipboardRequest||!opened||closing||view!=View.Clipboard)return;
        clipStatus=result.Item1;clipboard=result.Item2;Draw();
    }
    FrameworkElement ClipboardPage()
    {
        var list=Stack();
        foreach(var t in clipboard){
            var text=Text(t.Length>192?t[..192]:t,13,White,false,280);
            var b=Btn(Split(text,Icon("\uE8C8",14,Mint)),()=>{
                if(test)return;
                try { Clipboard.SetText(t);Collapse();Notify("已复制文字","",1); }
                catch{clipStatus="剪贴板正忙，请重试。";Draw();}
            },Muted,"复制这条文字",double.NaN,41);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            list.Children.Add(MarginOf(b,0,0,0,5));
        }
        return Stack(Scroll(list,220),Split(Text(clipStatus==""?"与 Win + V 共用，点击一条即可复制":clipStatus,12,Grey,false,298),
            Symbol("\uE72C","刷新",()=>Go(View.Clipboard),Grey,14)));
    }
    string toolStatus="";
    string minutes="25";
    FrameworkElement ToolsPage()
    {
        var p=Stack();
        var head=Row(Icon("\uE916",15,Mint),Space(7),Text("倒计时",14,White,true));
        if(timer.Active){
            timeText=Text(timer.Display(DateTimeOffset.Now),22,Mint,true);
            head.Children.Add(Space(12));head.Children.Add(Number(timeText,"timer"));
            p.Children.Add(Split(head,Row(Btn(timer.End==null?"继续":"暂停",()=>{timer.Toggle(DateTimeOffset.Now);PersistTimer();Draw();},Selection),Space(6),Btn("取消",()=>{timer.Stop();PersistTimer();Draw();},Muted))));
        }else{
            var input=Input(minutes,60,3);input.TextChanged+=(_,_)=>minutes=input.Text;
            void StartTimer(){
                if(int.TryParse(minutes,out var value)&&value>0&&value<=999){timer.Start(TimeSpan.FromMinutes(value),DateTimeOffset.Now);PersistTimer();toolStatus="";}
                else toolStatus="请输入 1 到 999 分钟";
                Draw();
            }
            input.KeyDown+=(_,e)=>{if(e.Key==Key.Enter)StartTimer();};
            p.Children.Add(Split(head,Row(input,Space(6),Text("分钟",12,Grey),Space(12),Btn(Text("开始",13,Ink,true),StartTimer,Mint,null,58))));
        }
        if(toolStatus!="")p.Children.Add(MarginOf(Text(toolStatus,12,Orange),0,7));
        p.Children.Add(Divider());
        p.Children.Add(FavoriteManager());
        p.Children.Add(MarginOf(Split(Btn(Row(Icon("\uEC4F",14,Orange),Space(7),Text(media==null?"音乐控制":"打开播放器",13)),()=>Go(View.Player),Muted,null,171,36),
            Btn(Row(Icon("\uE823",15,Blue),Space(7),Text("日常提醒")),ShowWellness,Muted,null,171,36)),0,10));
        return p;
    }
    void AddApp()
    {
        if(test)return;
        modal=true;
        try {
            var dialog=new OpenFileDialog{Filter="应用程序 (*.exe)|*.exe",CheckFileExists=true,
                Title="添加常用应用",Multiselect=true};
            if(dialog.ShowDialog(this)==true)AddFavorites(dialog.FileNames);
        }finally{modal=false;}
    }
    static readonly string BuildLabel=typeof(Notch).Assembly.GetName().Version!.ToString(3);
    TextBlock? displayNote;
    void UpdateDisplayNote(){
        if(displayNote==null||!opened||view!=View.Settings)return;
        double scale=VisualTreeHelper.GetDpi(this).DpiScaleX;
        string label=$"已连接 {leader.members.Count} 块屏幕   ·   本屏缩放 {scale:P0}   ·   灵动岛 {BuildLabel}";
        if(displayNote.Text!=label)displayNote.Text=label;
    }
    FrameworkElement SettingsPage()
    {
        Grid Option(string label,string value,Action click,bool active=false){
            var b=Btn(RefreshInk(Text(value,12,active?Mint:White,false,175),label),click,active?Selection:Muted,label,height:26);
            b.Padding=new(9,3,9,3);
            return MarginOf(Split(Text(label,13),b),0,1,0,2);
        }
        var levels=new[]{"柔和","明亮","醒目"};
        void CycleLight(){
            prefs.LightLevel=(prefs.LightLevel+1)%levels.Length;
            leader.previewLightUntil=Now+6000;
            Save();Each(n=>n.Draw());
        }
        var light=Row(Btn(Text("预览 6 秒",12,White),PreviewLight,Muted,"预览跑马灯",76,30),Space(6),
            Btn(RefreshInk(Text(levels[prefs.LightLevel],12,Mint),"level"),CycleLight,Selection,"跑马灯亮度",61,30));
        var p=Stack(
            Option("常态与悬停外形",prefs.Floating?"胶囊刘海":"瀑布刘海",()=>{prefs.Floating=!prefs.Floating;Save();Each(n=>n.Draw());},true),
            MarginOf(Split(Text("通知与任务跑马灯",13),light),0,1,0,3),
            Option("窗口最大化时",prefs.MaxSlim?"收为细条":"保留摘要",()=>{prefs.MaxSlim=!prefs.MaxSlim;Save();Each(n=>n.Draw());}),
            Option("音乐与 Codex 共存",prefs.MusicQuota?"常态显示额度":"仅显示音乐",()=>{prefs.MusicQuota=!prefs.MusicQuota;Save();Each(n=>n.Draw());},prefs.MusicQuota),
            Option("反向滚动返回概览",prefs.WheelReturn?"开启":"关闭 · 直接切换",()=>{prefs.WheelReturn=!prefs.WheelReturn;Save();Each(n=>n.Draw());},prefs.WheelReturn),
            Option("天气位置",prefs.Place?.Label??"设置位置",()=>Go(View.Location)),
            Option("微信与 QQ 通知",prefs.MessagesEnabled?"已开启 · 查看状态":"未开启 · 去设置",()=>Go(View.Messages),prefs.MessagesEnabled),
            Option("久坐与喝水提醒",prefs.StretchEnabled||prefs.WaterEnabled?"调整间隔":"已关闭",ShowWellness,prefs.StretchEnabled||prefs.WaterEnabled),
            Option("智能双屏提醒",prefs.SmartDisplays?"跟随鼠标显示正文":"关闭 · 两屏完整显示",ToggleRoutes,prefs.SmartDisplays),
            QuietOptions(),
            Option("勿扰快捷键",!leader.hotOk&&prefs.Hotkey!=3&&!test?"冲突 · 点击更换":Keys[prefs.Hotkey],()=>{prefs.Hotkey=(prefs.Hotkey+1)%4;ConfigureHotkey();Save();Draw();}),
            Option("登录时自动启动",leader.startup,async()=>await CheckStartup(true),leader.startup=="已开启")
        );
        displayNote=Text("",12,Grey);
        UpdateDisplayNote();
        p.Children.Add(MarginOf(displayNote,0,8,0,5));
        return p;
    }
}
