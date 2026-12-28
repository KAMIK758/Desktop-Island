using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

static partial class Integration
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool PostThreadMessage(uint tid,int msg,nint wp,nint lp);
    // Exercise a real WPF/OLE drag with no global mouse clicks or key presses.
    // The source can only release the generated file onto this test HWND.
    static async Task DropProbe(Window main){
        await Task.Delay(450);
        var prefs=Get(main,"prefs");
        void Pref(string key,bool value)=>prefs.GetType().GetProperty(key)!.SetValue(prefs,value);
        Pref("Floating",true);Pref("MaxSlim",true);
        var members=((System.Collections.IEnumerable)Get(main,"members")).Cast<Window>().ToArray();
        var files=(List<string>)Get(main,"shelf").GetType().GetProperty("Files")!.GetValue(Get(main,"shelf"))!;
        var scratch=Directory.CreateDirectory(Path.Combine(root,"drag-"+Guid.NewGuid().ToString("N"))).FullName;
        for(int i=0;i<18;i++){
            var p=Forms.Cursor.Position;
            await Task.Delay(450);
            if(p==Forms.Cursor.Position&&Forms.Control.MouseButtons==Forms.MouseButtons.None)break;
        }
        var saved=Forms.Cursor.Position;
        var last=saved;
        bool Still()=>Forms.Cursor.Position==last&&Forms.Control.MouseButtons==Forms.MouseButtons.None;
        void Move(int x,int y){
            if(!Still())throw new OperationCanceledException("Pointer in use");
            Forms.Cursor.Position=last=new System.Drawing.Point(x,y);
        }
        try{
            foreach(var n in members){
                n.Topmost=true;
                var display=(Forms.Screen)Get(n,"display");
                nint hwnd=(nint)Get(n,"handle");
                int mid=display.Bounds.Left+display.Bounds.Width/2,top=display.Bounds.Top;
                // Offset this probe horizontally if there is room. A second running
                // island can otherwise cover the body during a cross-boundary drag.
                int offset=display.Bounds.Width>=2200 ? -640 : 0;
                mid+=offset;
                SetWindowPos(hwnd,-1,mid-(int)Math.Round(n.ActualWidth*System.Windows.Media.VisualTreeHelper.GetDpi(n).DpiScaleX/2),top,0,0,0x11);n.Opacity=1;
                Log(display.DeviceName+" "+Get(n,"display")+" "+display.WorkingArea);
                foreach(string mode in new[]{"Normal","Slim","Panel","Cross","Waterfall","Cancel"}){
                    string file=Path.Combine(scratch,$"{mid}-{mode}.txt");
                    File.WriteAllText(file,"temporary file");
                    bool cancel=mode=="Cancel", waterfall=mode=="Waterfall",cross=mode=="Cross";
                    Pref("Floating",!waterfall);
                    Call(n,"Collapse");
                    var desktop=n.GetType().GetField("desktop",Access)!;
                    desktop.SetValue(n,Enum.Parse(desktop.FieldType,mode=="Slim"?"Slim":"Normal"));
                    if(mode=="Panel")Call(n,"Open",Enum.Parse(n.GetType().Assembly.GetType("Island.View")!,"Home"));
                    Call(n,"Draw",false,false);n.UpdateLayout();
                    await Task.Delay(130);
                    Yes((WindowFromPoint(new System.Drawing.Point(mid,top))==hwnd)==waterfall,mode+" idle top hit matches outline");
                    // Arm the same button-down state as edgeWatch without injecting any physical press.
                    var watch=(DispatcherTimer)Get(main,"edgeWatch");
                    Call(main,"SetDropButton",true);watch.Stop();n.UpdateLayout();
                    await Task.Delay(140);
                    var bridge=(Border)Get(n,"dropBridge");
                    var scale=System.Windows.Media.VisualTreeHelper.GetDpi(n).DpiScaleX;
                    Yes(WindowFromPoint(new System.Drawing.Point(mid+(int)Math.Ceiling(bridge.Width*scale/2)+(waterfall?22:3),top))!=hwnd,
                        mode+" no sideways extension");
                    int startY=top+(cross?(int)(scale*16):0);
                    Move(mid,startY);await Task.Delay(45);
                    ((DispatcherTimer)Get(n,"hover")).Stop();
                    Yes(WindowFromPoint(last)==hwnd&&(bridge.IsVisible!=waterfall),mode+$" native hit at {last}, own={WindowFromPoint(last)==hwnd} bridge={bridge.IsVisible} shape={Get(n,"shape")}");
                    var data=new DataObject(DataFormats.FileDrop,new[]{file});
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    bool seen=false,held=false,done=false;
                    var source=new Border();
                    int queries=0;
                    var tid=GetWindowThreadProcessId(hwnd,out uint ownPid);
                    Yes(ownPid==Environment.ProcessId,"Target belongs to test");
                    using var watchdog=new System.Threading.Timer(_=>{
                        if(System.Threading.Volatile.Read(ref done))return;
                        if(clock.ElapsedMilliseconds>4400){
                            Log("Timeout queries="+queries);
                            if(Still())Forms.Cursor.Position=saved;
                            Environment.Exit(9);
                        }
                        // OLE re-evaluates hit-testing at each real pointer update.
                        if(Still()&&WindowFromPoint(last)==hwnd){
                            Forms.Cursor.Position=last=new System.Drawing.Point(last.X==mid?mid+1:mid,cross&&clock.ElapsedMilliseconds<350?startY:top);
                        }else PostThreadMessage(tid,0x202,0,(mid&65535)|(top<<16));
                    },null,105,95);
                    source.QueryContinueDrag+=(_,e)=>{
                        queries++;
                        e.Handled=true;e.Action=DragAction.Cancel;
                        if(e.EscapePressed||!Still()||WindowFromPoint(last)!=hwnd||clock.ElapsedMilliseconds>2600){
                            Log($"Stopped {queries} escape={e.EscapePressed} idle={Still()} hit={WindowFromPoint(last)==hwnd} armed={bridge.IsVisible} received={Get(n,"receivingDrop")} view={Get(n,"view")}");
                            return;
                        }
                        if((bool)Get(n,"receivingDrop")&&Get(n,"view").ToString()=="Shelf"&&(bool)Get(n,"opened")){
                            seen=true;
                            Call(n,"PollDesktop");
                            if(clock.ElapsedMilliseconds>610&&last.Y==top){
                                held=true;
                                e.Action=cancel?DragAction.Cancel:DragAction.Drop;
                                return;
                            }
                        }
                        e.Action=DragAction.Continue;
                    };

                    DragDropEffects result;
                    try{result=DragDrop.DoDragDrop(source,data,DragDropEffects.Copy);}
                    finally{System.Threading.Volatile.Write(ref done,true);watchdog.Change(-1,-1);Call(main,"SetDropButton",false);}
                    await Task.Delay(260);
                    Log($"{mode} result={result} entered={seen} held={held} opened={Get(n,"opened")} elapsed={clock.ElapsedMilliseconds}ms");
                    Yes(seen&&held,mode+" real OLE target held through shelf layout");
                    Yes(result==(cancel?DragDropEffects.None:DragDropEffects.Copy)&&files.Contains(file)!=cancel&&
                        File.ReadAllText(file)=="temporary file",mode+" exact effect, source untouched");
                    Yes(!(bool)Get(n,"receivingDrop")&&(bool)Get(n,"opened")!=cancel&&
                        WindowFromPoint(last)!=hwnd,mode+" release removes drop area");
                    Move(mid+465,top+290);
                    files.Clear();
                }
                Call(n,"Collapse");
            }
        }finally{
            if(Still())Forms.Cursor.Position=saved;
        }
    }
}
