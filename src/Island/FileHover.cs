using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;

namespace Island;

internal partial class Notch
{
    // Normally there must be no layered-window pixels in the gap. Put a
    // droppable surface there while a drag approaches, before OLE hit-tests it.
    readonly Border dropBridge=new(){
        Height=CapsuleGap,Visibility=Visibility.Collapsed,AllowDrop=true,
        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,
        Background=new SolidColorBrush(Color.FromArgb(1,0,0,0))
    };
    bool dropPressed,receivingDrop,dragOpen;
    int dropGeneration;
    bool MayBridgeDrop=>!closing&&!modal&&!dragging&&desktop is not (Desktop.Full or Desktop.Moving)
        &&shape!=Shape.Hidden&&(prefs.Floating||shape==Shape.Panel);

    void SetupFileHover(){
        surface.Children.Insert(0,dropBridge);
        surface.AllowDrop=true;
        shell.AllowDrop=true;
        surface.PreviewDragEnter+=FileOver;
        surface.PreviewDragOver+=FileOver;
        surface.PreviewDrop+=FileDrop;
        surface.PreviewDragLeave+=(_,_)=>{
            if(!receivingDrop)return;
            // Moving between the upper gap and the body can produce a leave
            // followed by another enter in one OLE dispatch.
            int version=++dropGeneration;
            Ui(()=>{if(version==dropGeneration&&receivingDrop)FinishFileHover(false);});
        };
    }
    void RefreshDropBridge(){
        bool show=MayBridgeDrop&&(receivingDrop||leader.dropPressed);
        var visibility=show?Visibility.Visible:Visibility.Collapsed;
        if(dropBridge.Visibility!=visibility)dropBridge.Visibility=visibility;
    }
    void SetDropButton(bool pressed){
        if(dropPressed==pressed)return;
        dropPressed=pressed;
        foreach(var n in members)n.RefreshDropBridge();
    }
    bool InDropGap(Point p)=>dropBridge.Visibility==Visibility.Visible&&MayBridgeDrop&&
        p.Y>=0&&p.Y<CapsuleGap&&Math.Abs(p.X-ActualWidth/2)<dropBridge.Width/2;
    bool PointerOnPanel(){
        var p=Forms.Cursor.Position;
        var local=PointFromScreen(new Point(p.X,p.Y));
        return OnIsland(local)||InDropGap(local);
    }
    bool CanTakeFiles(DragEventArgs e){
        if(closing||modal||shape==Shape.Hidden||leader.members.Any(n=>n.dragging)
            ||(e.AllowedEffects&DragDropEffects.Copy)==0)return false;
        try{return e.Data.GetDataPresent(DataFormats.FileDrop);}
        catch{return false;}
    }
    void FileOver(object sender,DragEventArgs e){
        e.Handled=true;
        bool can=CanTakeFiles(e);
        e.Effects=can?DragDropEffects.Copy:DragDropEffects.None;
        if(!can){if(receivingDrop)FinishFileHover(false);return;}
        ++dropGeneration;
        if(receivingDrop)return;
        receivingDrop=true;
        dragOpen=!opened;
        hover.Stop();leave.Stop();peek=false;
        if(!opened||view!=View.Shelf){
            opened=true;Go(View.Shelf);
        }
        RefreshDropBridge();
    }
    void FinishFileHover(bool accepted){
        ++dropGeneration;
        bool restore=dragOpen&&!accepted;
        dragOpen=receivingDrop=false;
        if(!MouseDownAnywhere())leader.SetDropButton(false);
        RefreshDropBridge();
        if(restore)Collapse();
    }
    void FileDrop(object sender,DragEventArgs e){
        e.Handled=true;e.Effects=DragDropEffects.None;
        try{
            if(CanTakeFiles(e)&&e.Data.GetData(DataFormats.FileDrop) is string[] {Length:>0} files){
                shelf.Add(files);
                e.Effects=DragDropEffects.Copy;
                opened=true;peek=false;Go(View.Shelf);RefreshShelf();
            }
        }catch{Notify("文件暂存失败","",1);}
        finally{FinishFileHover(e.Effects==DragDropEffects.Copy);}
    }
}
