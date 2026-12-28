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
        var selected=view switch {View.Player=>View.Home,View.Location or View.Wellness=>View.Settings,_=>view};
        var main=view==View.Player?Mode.Music:mode;
        var label=main switch {Mode.Music=>"音乐",Mode.Weather=>"天气",_=>"Codex"};
        var title=view switch {
            View.Shelf=>"文件暂存",View.Clipboard=>"剪贴板历史",View.Tools=>"实用工具",
            View.Wellness=>"日常提醒",View.Messages=>"微信与 QQ",View.Settings=>"设置",View.Location=>"当地天气",_=>main switch {Mode.Music=>media?.Playing==true?"正在播放":media==null?"音乐控制":"已暂停",Mode.Weather=>"当地天气",_=>"Codex"}
        };
        Brush accent=selected==View.Home?main switch {Mode.Music=>Orange,Mode.Weather=>Gold,_=>Mint}:Mint;
        var header=Row();
        if(view is View.Location or View.Player or View.Messages or View.Wellness)
            header.Children.Add(Symbol("\uE72B","返回",()=>Go(view==View.Player?View.Tools:view==View.Wellness?wellnessBack:View.Settings),Grey,14,null,26));
        else {
            header.Children.Add(Icon(view switch {View.Settings=>"\uE713",View.Shelf=>"\uE8B7",View.Clipboard=>"\uE77F",View.Tools=>"\uE90F",_=>main==Mode.Weather?"\uE9CA":main==Mode.Music?"\uEC4F":"\uE756"},16,accent));
            header.Children.Add(Space(8));
        }
        header.Children.Add(Text(title,14,accent,true));
        if(logic.Pending.Count>0)header.Children.Add(MarginOf(PendingApps(),10));
        var controls=Row(Symbol("\uE708",logic.Quiet?"关闭勿扰":"开启勿扰",Mute,logic.Quiet?Mint:Grey,15,logic.Quiet?Selection:null,28),
            Space(4),Symbol("\uE713","设置",()=>Go(View.Settings),selected==View.Settings?Mint:Grey,15,selected==View.Settings?Selection:null,28),
            Space(4),Symbol("\uE70E","收起",Collapse,Grey,15,null,28));
        p.Children.Add(Split(header,controls));p.Children.Add(Space(0,9));
        FrameworkElement body=view switch{
            View.Shelf=>ShelfPage(),View.Clipboard=>ClipboardPage(),View.Tools=>ToolsPage(),View.Settings=>SettingsPage(),View.Location=>LocationPage(),View.Player=>Player(),View.Messages=>MessagesPage(),View.Wellness=>WellnessPage(),
            _=>main switch {Mode.Music=>Player(),Mode.Codex=>Tasks(),_=>WeatherPage()}
        };
        p.Children.Add(body);
        if(selected==View.Home){
            if(main!=Mode.Codex&&agent.Running){p.Children.Add(Divider());p.Children.Add(CodexSummary());}
            if(main!=Mode.Weather){p.Children.Add(Divider());p.Children.Add(WeatherSummary(true));}
        }
        p.Children.Add(Divider());
        var nav=Row();
        foreach(var (id,name) in new[]{(View.Home,label),(View.Shelf,"暂存"+(shelf.Files.Count>0?$" {shelf.Files.Count}":"")),(View.Clipboard,"剪贴板"),(View.Tools,"工具")}){
            if(nav.Children.Count>0)nav.Children.Add(Space(4));
            var active=id==selected;
            nav.Children.Add(Btn(Text(name,13,active?accent:Grey,active),()=>Go(id),active?(accent==Mint?Selection:accent==Orange?B("#36241F"):B("#382D1A")):null,name,85,32));
        }
        p.Children.Add(nav);
        return MarginOf(p,20,10,20,14);
    }
    ScrollViewer? taskRows,taskDetails;
    FrameworkElement Tasks()
    {
        var list=Stack();
        string status=agent.Titles.Length==0?TaskLabel:$"{agent.Titles.Length} 项任务  ·  {agent.Status}";
        list.Children.Add(Split(Row(Busy(agent.Status=="正在执行"),Space(10),Text(status,15,White,true,192)),Text(Quota,13,Mint,true,147)));
        if(agent.Titles.Length>0){
            var rows=Stack();
            for(int k=0;k<agent.Titles.Length;k++){
                string t=agent.Titles[k];var text=Text(t,14,White,false,292);
                text.ToolTip=t;
                rows.Children.Add(MarginOf(Row(Text($"{k+1:00}",12,Mint,true),Space(12),text),0,3,0,4));
            }
            taskRows=Scroll(rows,126);
            list.Children.Add(MarginOf(Box(taskRows),0,12));
        }
        string detail=agent.QuotaDetail;
        if(!string.IsNullOrWhiteSpace(detail)){
            var sub=Text("",12,Grey);sub.Text=detail;sub.TextWrapping=TextWrapping.Wrap;sub.LineHeight=19;
            taskDetails=Scroll(sub,76);
            list.Children.Add(MarginOf(taskDetails,0,10,0,2));
        }
        if(media!=null&&media.Playing==false)list.Children.Add(ResumeRow());
        return list;
    }
    FrameworkElement ResumeRow()=>MarginOf(Split(Row(Cover(media,25),Space(9),Text(media?.Title??"",12,Grey,false,225)),Btn(Text("返回音乐",12,Orange),()=>Go(View.Player),Muted)),0,10);
    FrameworkElement Player()
    {
        if(media==null)return Stack(Text("未连接音乐播放器",16,White,true),MarginOf(Text("在 QQ 音乐播放歌曲，并开启系统媒体控制。",13,Grey),0,8,0,12));
        var m=media;
        var p=Stack(Split(Row(Cover(media,53),Space(13),Stack(Text(m.Title,18,White,true,235),Space(0,4),
            Text(m.Artist.Length==0?(m.Playing?"正在播放":"已暂停"):m.Artist,13,Grey,false,235))),Wave(m.Playing)));
        if(m.Duration.TotalSeconds>0){
            progressFill=new Border {Height=4,Background=Orange,CornerRadius=new(2),HorizontalAlignment=HorizontalAlignment.Left};
            p.Children.Add(MarginOf(new Border {Child=progressFill,Background=Line,CornerRadius=new(2)},0,14,0,5));
            positionText=Text("",11,Grey);
            p.Children.Add(Split(positionText,Text(Format(m.Duration),11,Grey)));UpdateProgress();
        }else p.Children.Add(Space(0,14));
        Button MediaBtn(string glyph,string name,string cmd,bool on,bool center=false){
            var b=Symbol(glyph,name,async()=>{if(!test)await bridge.ControlAsync(cmd);},center?Ink:White,center?20:17,center?White:null,center?41:36);
            b.IsEnabled=on;return b;
        }
        p.Children.Add(Center(Row(MediaBtn("\uE892","上一曲","prev",m.CanPrevious),Space(30),
            MediaBtn(m.Playing?"\uE769":"\uE768",m.Playing?"暂停":"播放","toggle",m.CanToggle,true),Space(30),
            MediaBtn("\uE893","下一曲","next",m.CanNext))));
        return p;
    }
    bool dragOpen;
    void FileOver(object sender,DragEventArgs e)
    {
        bool can=!dragging&&e.Data.GetDataPresent(DataFormats.FileDrop)&&(e.AllowedEffects&DragDropEffects.Copy)!=0;
        e.Effects=can?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
        if(can&&(!opened||view!=View.Shelf)){dragOpen=!opened;opened=true;Go(View.Shelf);}
    }
    void FileDrop(object sender,DragEventArgs e)
    {
        e.Handled=true;e.Effects=DragDropEffects.None;
        if(dragging||(e.AllowedEffects&DragDropEffects.Copy)==0)return;
        try{
            if(e.Data.GetData(DataFormats.FileDrop) is string[] files){
                shelf.Add(files);e.Effects=DragDropEffects.Copy;
                dragOpen=false;opened=true;Go(View.Shelf);
            }
        }catch{Notify("文件暂存失败","",1);}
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
            dragging=true;
            try {
                var data=new DataObject(DataFormats.FileDrop,paths);
                var effect=DragDrop.DoDragDrop(item,data,DragDropEffects.Copy);
                shelf.Finish(paths,effect);
            }catch{}finally{dragging=false;Draw();}
        };
    }
    FrameworkElement ShelfPage()
    {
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
            list.Children.Add(MarginOf(Split(area,Symbol("\uE711","移除暂存",()=>{shelf.Files.Remove(file);Draw();},Grey,13)),0,0,0,5));
        }
        var all=Box(Row(Icon("\uE76F",14,Mint),Space(6),Text("全部拖出",12,Mint)),Selection,9,7);
        Source(all,()=>shelf.Files.ToArray());
        return Stack(Scroll(list,188),Split(all,Btn(Text("清空暂存",12,Grey),()=>{shelf.Files.Clear();Draw();})));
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
            head.Children.Add(Space(12));head.Children.Add(timeText);
            p.Children.Add(Split(head,Row(Btn(timer.End==null?"继续":"暂停",()=>{timer.Toggle(DateTimeOffset.Now);Draw();},Selection),Space(6),Btn("取消",()=>{timer.Stop();Draw();},Muted))));
        }else{
            var input=Input(minutes,60,3);input.TextChanged+=(_,_)=>minutes=input.Text;
            void StartTimer(){
                if(int.TryParse(minutes,out var value)&&value>0&&value<=999){timer.Start(TimeSpan.FromMinutes(value),DateTimeOffset.Now);toolStatus="";}
                else toolStatus="请输入 1 到 999 分钟";
                Draw();
            }
            input.KeyDown+=(_,e)=>{if(e.Key==Key.Enter)StartTimer();};
            p.Children.Add(Split(head,Row(input,Space(6),Text("分钟",12,Grey),Space(12),Btn(Text("开始",13,Ink,true),StartTimer,Mint,null,58))));
        }
        if(toolStatus!="")p.Children.Add(MarginOf(Text(toolStatus,12,Orange),0,7));
        p.Children.Add(Divider());
        p.Children.Add(Split(Text("快捷启动",13,Grey,true),Btn(Text("＋ 添加应用",12,Mint),AddApp)));
        var apps=Stack();
        foreach(var path in prefs.Launch){
            var label=System.IO.Path.GetFileNameWithoutExtension(path);
            var button=Btn(Row(Icon("\uE8A7",15,Mint),Space(9),Text(label,13,White,false,244)),()=>{
                if(File.Exists(path)&&Launch(path)){toolStatus="";Collapse();}else {toolStatus="无法启动，请移除后重新添加";Draw();}
            },Muted,path);button.HorizontalContentAlignment=HorizontalAlignment.Left;
            apps.Children.Add(MarginOf(Split(button,Symbol("\uE711","移除快捷方式",()=>{prefs.Launch.Remove(path);toolStatus="";Save();Draw();},Grey,13)),0,4));
        }
        if(prefs.Launch.Count>0)p.Children.Add(Scroll(apps,128));
        p.Children.Add(MarginOf(Split(Btn(Row(Icon("\uEC4F",14,Orange),Space(7),Text(media==null?"音乐控制":"打开播放器",13)),()=>Go(View.Player),Muted,null,171,36),
            Btn(Row(Icon("\uE823",15,Blue),Space(7),Text("日常提醒")),ShowWellness,Muted,null,171,36)),0,10));
        return p;
    }
    void AddApp()
    {
        if(test)return;
        modal=true;
        try {
            var dialog=new OpenFileDialog{Filter="应用程序 (*.exe)|*.exe",CheckFileExists=true,Title="添加快捷启动"};
            if(dialog.ShowDialog(this)==true&&!prefs.Launch.Contains(dialog.FileName,StringComparer.OrdinalIgnoreCase)){
                prefs.Launch.Add(dialog.FileName);toolStatus="";Save();Draw();
            }
        }finally{modal=false;}
    }
    FrameworkElement SettingsPage()
    {
        Grid Option(string label,string value,Action click,bool active=false){
            var b=Btn(Text(value,12,active?Mint:White,false,175),click,active?Selection:Muted,label);
            return MarginOf(Split(Text(label,13),b),0,2,0,4);
        }
        var levels=new[]{"柔和","明亮","醒目"};
        void CycleLight(){
            prefs.LightLevel=(prefs.LightLevel+1)%levels.Length;
            leader.previewLightUntil=Now+6000;
            Save();Each(n=>n.Draw());
        }
        var light=Row(Btn(Text("预览 6 秒",12,White),PreviewLight,Muted,"预览跑马灯",76,30),Space(6),
            Btn(Text(levels[prefs.LightLevel],12,Mint),CycleLight,Selection,"跑马灯亮度",61,30));
        var p=Stack(
            Option("常态与悬停外形",prefs.Floating?"胶囊刘海":"瀑布刘海",()=>{prefs.Floating=!prefs.Floating;Save();Each(n=>n.Draw());},true),
            MarginOf(Split(Text("未读跑马灯",13),light),0,2,0,4),
            Option("窗口最大化时",prefs.MaxSlim?"收为细条":"保留摘要",()=>{prefs.MaxSlim=!prefs.MaxSlim;Save();Each(n=>n.Draw());}),
            Option("天气位置",prefs.Place?.Label??"设置位置",()=>Go(View.Location)),
            Option("微信与 QQ 通知",prefs.MessagesEnabled?"已开启 · 查看状态":"未开启 · 去设置",()=>Go(View.Messages),prefs.MessagesEnabled),
            Option("久坐与喝水提醒",prefs.StretchEnabled||prefs.WaterEnabled?"调整间隔":"已关闭",ShowWellness,prefs.StretchEnabled||prefs.WaterEnabled),
            Option("勿扰模式",prefs.Dnd?"已开启":"已关闭",Mute,prefs.Dnd),
            Option("勿扰快捷键",!leader.hotOk&&prefs.Hotkey!=3&&!test?"冲突 · 点击更换":Keys[prefs.Hotkey],()=>{prefs.Hotkey=(prefs.Hotkey+1)%4;ConfigureHotkey();Save();Draw();}),
            Option("登录时自动启动",leader.startup,async()=>await CheckStartup(true),leader.startup=="已开启")
        );
        double scale=VisualTreeHelper.GetDpi(this).DpiScaleX;
        p.Children.Add(MarginOf(Text($"已连接 {leader.members.Count} 块屏幕   ·   本屏缩放 {scale:P0}   ·   灵动岛 1.2.2",12,Grey),0,8,0,5));
        return p;
    }
}
