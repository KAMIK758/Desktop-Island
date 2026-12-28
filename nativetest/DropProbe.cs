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
    static IEnumerable<DependencyObject> Nodes(DependencyObject? rootElement){
        if(rootElement==null)yield break;
        yield return rootElement;
        for(int j=0;j<System.Windows.Media.VisualTreeHelper.GetChildrenCount(rootElement);j++)
            foreach(var child in Nodes(System.Windows.Media.VisualTreeHelper.GetChild(rootElement,j)))yield return child;
    }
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
                    if(mode=="Normal"&&members.Length==2){
                        var other=members.Single(o=>o!=n);
                        other.UpdateLayout();
                        var shortcut=Nodes(Get(other,"page") as DependencyObject).OfType<Button>()
                            .Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="打开文件暂存");
                        shortcut.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Call(other,"Draw",false,false);other.UpdateLayout();
                        var sourceItem=Nodes(Get(other,"page") as DependencyObject).OfType<Border>().Single(el=>Equals(el.ToolTip,file));
                        Yes(Get(other,"view").ToString()=="Shelf"&&sourceItem.IsVisible,"Peer opens the real staged file");
                        var pad=new Border{AllowDrop=true,Background=System.Windows.Media.Brushes.Black};
                        var receiver=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
                            ShowActivated=false,Topmost=true,Width=140,Height=100,AllowsTransparency=true,Content=pad,Opacity=.08};
                        var screen=((Forms.Screen)Get(other,"display")).Bounds;
                        int targetX=screen.Left+470,targetY=screen.Top+390;
                        bool copied=false,ready=false;
                        var copyPath=Path.Combine(scratch,"copy-"+Path.GetFileName(file));
                        pad.DragOver+=(_,e)=>{ready=true;e.Effects=DragDropEffects.Copy;e.Handled=true;};
                        pad.Drop+=(_,e)=>{
                            e.Effects=DragDropEffects.None;e.Handled=true;
                            if(e.Data.GetData(DataFormats.FileDrop) is string[] paths&&paths.Length==1&&paths[0]==file){
                                File.Copy(file,copyPath,false);copied=true;e.Effects=DragDropEffects.Copy;
                            }
                        };
                        try{
                            receiver.Show();
                            var receiveHandle=new System.Windows.Interop.WindowInteropHelper(receiver).Handle;
                            SetWindowPos(receiveHandle,-1,targetX-50,targetY-35,0,0,0x11);
                            await Task.Delay(140);Move(targetX,targetY);await Task.Delay(100);
                            Yes(WindowFromPoint(last)==receiveHandle,"Outbound drag has an isolated local destination");
                            var elapsed=System.Diagnostics.Stopwatch.StartNew();
                            sourceItem.QueryContinueDrag+=(_,e)=>{
                                e.Handled=true;e.Action=DragAction.Cancel;
                                if(e.EscapePressed||!Still()||WindowFromPoint(last)!=receiveHandle||elapsed.ElapsedMilliseconds>2100)return;
                                e.Action=ready?DragAction.Drop:DragAction.Continue;
                            };
                            using var pump=new System.Threading.Timer(_=>{
                                if(elapsed.ElapsedMilliseconds>3300){if(Still())Forms.Cursor.Position=saved;Environment.Exit(10);}
                                if(Still()&&WindowFromPoint(last)==receiveHandle){
                                    Forms.Cursor.Position=last=new System.Drawing.Point(last.X==targetX?targetX+1:targetX,targetY);
                                }else PostThreadMessage(tid,0x202,0,0);
                            },null,70,80);
                            Call(other,"SendShelfFiles",sourceItem,new[]{file});
                            pump.Change(-1,-1);
                            Yes(copied&&files.Count==0&&File.ReadAllText(copyPath)=="temporary file"&&File.ReadAllText(file)=="temporary file",
                                "Real OLE copy out on the other monitor clears shelf only upon success");
                        }finally{receiver.Close();Call(other,"Collapse");}
                    }
                    files.Clear();
                }
                Call(n,"Collapse");
            }
            if(members.Length==2){
                Pref("Floating",true);Pref("MessagesEnabled",true);Pref("Body",true);
                var a=members[0];var b=members[1];
                void At(Window win,int y){
                    var bounds=((Forms.Screen)Get(win,"display")).Bounds;
                    Move(bounds.Left+bounds.Width/2-640,bounds.Top+y);
                }
                bool Body(Window win,string phrase)=>Nodes((DependencyObject)Get(win,"notices")).OfType<TextBlock>().Any(t=>t.Text.Contains(phrase));
                At(a,280);
                Call(main,"Notify","微信 · 本机测试","受保护的按钮",0);
                await Task.Delay(420);
                Yes(members.All(w=>Body(w,"受保护的按钮")),"Off by default, full body is drawn on both");
                At(a,54);await Task.Delay(500);
                var before=Get(a,"heldAction");
                Yes(before is Button&&Get(a,"shape").ToString()=="Peek","Real pointer hover holds first app target");
                Call(main,"Notify","QQ · 本机测试","第二个事件",0);
                await Task.Delay(300);
                Yes(ReferenceEquals(before,Get(a,"heldAction"))&&Body(b,"第二个事件"),"A real hover keeps the same target and peer still updates");
                At(a,360);await Task.Delay(550);
                Yes(Body(a,"第二个事件"),"Pointer exit releases the protected button");
                Call(main,"ToggleRoutes");
                await Task.Delay(330);
                Yes(Body(a,"第二个事件")&&!Body(b,"第二个事件"),"Default off then smart on, pointer screen shows full body");
                At(b,360);await Task.Delay(400);
                Yes(Body(b,"第二个事件")&&!Body(a,"第二个事件"),"Crossing pointer transfers details to the other screen");
                Call(main,"ToggleRoutes");await Task.Delay(200);
                Yes(members.All(w=>Body(w,"第二个事件")),"Turning smart mode back off restores both screens");
            }
        }finally{
            if(Still())Forms.Cursor.Position=saved;
        }
    }
}
