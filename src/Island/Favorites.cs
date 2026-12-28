using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Island;

internal partial class Notch
{
    const int FavoritesPerPage=8;
    int favoritePage;
    readonly Dictionary<string,Task<ImageSource?>> favoriteIcons=new(StringComparer.OrdinalIgnoreCase);
    ScrollViewer? favoriteList;
    double favoriteScroll;
    void RememberFavorites(){
        if(favoriteList==null)return;
        favoriteScroll=favoriteList is IslandList list?list.ReadingPosition:favoriteList.VerticalOffset;
        favoriteList=null;
    }

    static bool FavoritePath(string path)=>!string.IsNullOrWhiteSpace(path)&&
        System.IO.Path.IsPathFullyQualified(path)&&!path.StartsWith(@"\\")&&
        string.Equals(System.IO.Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase);

    // Decode each local icon once, off the UI thread. Both monitors share
    // the frozen bitmap. Replacing only the icon preserves hover and focus.
    FrameworkElement FavoriteIcon(string path,int size){
        var holder=new Border{Width=size,Height=size,Child=Center(Icon("\uE8A7",size*.82,Mint))};
        if(!FavoritePath(path))return holder;
        if(!leader.favoriteIcons.TryGetValue(path,out var pending)){
            pending=Task.Run(()=>InstalledChat.FileIcon(path));
            leader.favoriteIcons[path]=pending;
        }
        async Task Update(){
            if(await pending is {} icon&&!closing)
                holder.Child=new Image{Source=icon,Width=size,Height=size,Stretch=Stretch.Uniform};
        }
        _=Update();
        return holder;
    }

    void LaunchFavorite(string path){
        if(FavoritePath(path)&&File.Exists(path)&&Launch(path)){
            toolStatus="";
            Collapse();
        }else{
            toolStatus="无法启动，请移除后重新添加";
            if(opened)Draw();else Open(View.Tools);
        }
    }

    static Button PreviewKey(Button key){
        key.Focusable=false;
        key.IsTabStop=false;
        key.ClickMode=ClickMode.Press;
        return key;
    }

    UniformGrid? favoriteCells;
    FrameworkElement FavoritesPreview(){
        favoriteCells=null;
        int pages=Math.Max(1,(prefs.Launch.Count+FavoritesPerPage-1)/FavoritesPerPage);
        favoritePage=Math.Clamp(favoritePage,0,pages-1);
        var actions=Row();
        if(pages>1){
            Button Arrow(string glyph,string label,int step){
                var b=PreviewKey(Symbol(glyph,label,()=>TurnFavoritePage(step),White,13,null,28));
                b.IsEnabled=favoritePage+step>=0&&favoritePage+step<pages;
                return b;
            }
            actions.Children.Add(Arrow("\uE76B","上一页",-1));
            actions.Children.Add(MarginOf(Text($"{favoritePage+1} / {pages}",11.5,Grey),2,0,2));
            actions.Children.Add(Arrow("\uE76C","下一页",1));
            actions.Children.Add(Space(8));
        }
        actions.Children.Add(PreviewKey(Btn(Text("管理",12,Mint,true),()=>Open(View.Tools),
            Selection,"管理常用应用",52,28)));
        var title=PreviewHeading(Row(Icon("\uE71D",15,Mint),Space(8),Text("常用应用",14,White,true)));
        var body=Stack(Split(title,actions),Space(0,7));
        if(prefs.Launch.Count==0){
            body.Children.Add(PreviewKey(Btn(Row(Icon("\uE710",14,Mint),Space(8),Text("添加常用应用",13)),()=>{
                Open(View.Tools);
                Ui(()=>{if(opened&&view==View.Tools)AddApp();});
            },Muted,"添加常用应用",FullWidth,52)));
        }else{
            var grid=favoriteCells=new UniformGrid{Columns=4,Rows=prefs.Launch.Count<=4?1:2};
            foreach(var path in prefs.Launch.Skip(favoritePage*FavoritesPerPage).Take(FavoritesPerPage)){
                var name=System.IO.Path.GetFileNameWithoutExtension(path);
                var cell=Stack(Center(FavoriteIcon(path,29)),Space(0,5),Center(Text(name,12,White,false,76)));
                var button=PreviewKey(Btn(cell,()=>LaunchFavorite(path),null,"启动 "+name,84,65));
                button.ToolTip=path;
                grid.Children.Add(React(button));
            }
            body.Children.Add(grid);
        }
        // Do not let a disabled arrow or an empty cell expand the island.
        body.Background=Brushes.Transparent;
        body.MouseLeftButtonDown+=(_,e)=>e.Handled=true;
        return body;
    }

    void FavoritesChanged(int reveal){
        toolStatus="";
        Save();
        Each(n=>{if(n.previewApps||n.opened&&n.view==View.Tools)n.Draw();});
        if(favoriteList is {} list&&reveal>=0&&list.Content is StackPanel rows&&reveal<rows.Children.Count){
            var row=(FrameworkElement)rows.Children[reveal];
            Ui(()=>{if(list==favoriteList&&opened&&view==View.Tools)row.BringIntoView();});
        }
    }

    void AddFavorites(IEnumerable<string> files){
        int start=prefs.Launch.Count;
        foreach(var file in files){
            if(FavoritePath(file)&&File.Exists(file)&&!prefs.Launch.Contains(file,StringComparer.OrdinalIgnoreCase))
                prefs.Launch.Add(file);
        }
        if(prefs.Launch.Count>start)FavoritesChanged(prefs.Launch.Count-1);
        else{
            toolStatus="请选择尚未添加的本机 EXE 应用";
            Draw();
        }
    }

    void MoveFavorite(string path,int step){
        var items=prefs.Launch;
        int from=items.IndexOf(path),to=from+step;
        if(from<0||to<0||to>=items.Count)return;
        (items[from],items[to])=(items[to],items[from]);
        FavoritesChanged(to);
    }

    FrameworkElement FavoriteManager(){
        var apps=prefs.Launch;
        var panel=Stack(Split(Text("常用应用",13,Grey,true),
            Btn(Text("＋ 添加应用",12,Mint),AddApp,null,"添加常用应用")));
        if(apps.Count==0){favoriteScroll=0;return panel;}
        var rows=Stack();
        foreach(var path in apps){
            var name=System.IO.Path.GetFileNameWithoutExtension(path);
            var item=Btn(Row(FavoriteIcon(path,19),Space(8),Text(name,13,White,false,175)),
                ()=>LaunchFavorite(path),Muted,"启动 "+name);
            item.HorizontalContentAlignment=HorizontalAlignment.Left;
            item.ToolTip=path;
            var up=Symbol("\uE70E","上移 "+name,()=>MoveFavorite(path,-1),Grey,12);
            var down=Symbol("\uE70D","下移 "+name,()=>MoveFavorite(path,1),Grey,12);
            up.IsEnabled=rows.Children.Count>0;
            down.IsEnabled=rows.Children.Count<apps.Count-1;
            var remove=Symbol("\uE711","移除 "+name,()=>{
                int pos=apps.IndexOf(path);
                if(pos<0)return;
                apps.RemoveAt(pos);
                leader.favoriteIcons.Remove(path);
                FavoritesChanged(Math.Min(pos,apps.Count-1));
            },Grey,13);
            rows.Children.Add(MarginOf(Split(item,Row(up,down,remove)),0,4));
        }
        var list=Scroll(rows,144);
        favoriteList=list;
        if(favoriteScroll>0)list.RestorePosition(favoriteScroll);
        panel.Children.Add(favoriteList);
        return panel;
    }
}
