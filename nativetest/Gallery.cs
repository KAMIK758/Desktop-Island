using System;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;

static partial class Integration
{
    // VisualBrush always references this test's own isolated WPF content.
    // Never capture the desktop. Rendering to a bitmap affects wall-clock
    // timing, so this visual inspection is separate from performance tests.
    static async Task Gallery(Window win,object home,Action<string,bool,bool> stage,
                             Action<Window,string,object?> set,bool thorough,bool tabs,bool swipe){
        const int width=616,height=518;
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            var brush=new VisualBrush((Visual)win.Content){
                ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect((win.ActualWidth-width)/2,0,width,height),Stretch=Stretch.Fill};
            dc.DrawRectangle(brush,null,new Rect(0,0,width,height));
        }
        RenderTargetBitmap Shot(){
            var b=new RenderTargetBitmap(width*5/4,height*5/4,120,120,PixelFormats.Pbgra32);
            b.Render(visual);b.Freeze();return b;
        }
        string[] choices=swipe?new[]{"duet"}:tabs?new[]{"work"}:thorough?new[]{"calm","work","sky","song","duet"}:new[]{"calm","sky","work"};
        int total=0;
        foreach(bool pill in thorough?new[]{true,false}:new[]{true}){
            foreach(string kind in choices){
                stage(kind,pill,false);
                Call(win,"InstallHourlyFixture");
                Call(win,"Draw",false,false);
                win.UpdateLayout();await Task.Delay(188);_ =Shot();
                var dir=Directory.CreateDirectory(Path.Combine(root,"sample-"+kind+"-"+(pill?"capsule":"waterfall"))).FullName;
                var delays=new List<int>();var frames=new List<BitmapSource>();
                void Hold(int duration){frames.Add(Shot());delays.Add(duration);}
                async Task Capture(Action action,int end){
                    action();win.UpdateLayout();
                    var sw=Stopwatch.StartNew();
                    long prev=0;
                    while(sw.ElapsedMilliseconds<399){
                        int stamp=(int)sw.ElapsedMilliseconds;
                        if(stamp-prev>=12){
                            if(prev!=0)delays[^1]=(int)(stamp-prev);
                            prev=stamp;Hold(17);
                        }
                        await Task.Delay(3);
                    }
                    delays[^1]=end;
                    Yes(Get(win,"end").Equals(Get(win,"currentOutline")),kind+" settled");
                }
                if(swipe){
                    var prefs=Get(win,"prefs");
                    prefs.GetType().GetProperty("WheelReturn",Access)!.SetValue(prefs,false);
                    prefs.GetType().GetProperty("Launch",Access)!.SetValue(prefs,new List<string>{
                        "浏览器","文稿","日历","音乐","笔记","绘图","阅读","计算器","时钟","提醒","备忘"
                    });
                    set(win,"peek",true);Call(win,"Draw",false,false);
                    win.UpdateLayout();await Task.Delay(181);Hold(590);
                    void Wheel(int delta)=>Call(win,"SwitchHoverView",delta,new Point(win.Width*.5,39));
                    void Page(string label)=>DescendantButtons((FrameworkElement)Get(win,"page"))
                        .Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)==label)
                        .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    await Capture(()=>Wheel(-120),630);
                    await Capture(()=>Wheel(120),630);
                    await Capture(()=>Page("下一页"),450);
                    await Capture(()=>Page("上一页"),450);
                    await Capture(()=>Wheel(-120),630);
                }else if(tabs){
                    Call(win,"Open",home);win.UpdateLayout();await Task.Delay(415);
                    Hold(580);
                    foreach(var key in new[]{"Tools","Shelf","Clipboard","Home","Settings","Tools"}){
                        await Capture(()=>{
                            set(win,"view",Enum.Parse(home.GetType(),key));
                            set(win,"clipboard",key=="Clipboard"?Enumerable.Repeat("给明天的自己留个便签",7).ToArray():Array.Empty<string>());
                            Call(win,"Draw",true,false);
                        },460);
                    }
                }else{
                    Hold(540);
                    await Capture(()=>{set(win,"peek",true);Call(win,"Draw",true,false);},430);
                    await Capture(()=>Call(win,"Open",home),610);
                    await Capture(()=>Call(win,"Collapse"),430);
                }
                for(int i=0;i<frames.Count;i++){
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(frames[i]));
                    using var file=File.Create(Path.Combine(dir,$"frame-{i:0000}.png"));encoder.Save(file);
                }
                File.WriteAllLines(Path.Combine(dir,"delays.txt"),delays.Select(n=>n.ToString()));
                Log($"GALLERY {kind} pill={pill} frames={frames.Count}");
                total+=frames.Count;frames.Clear();
            }
        }
        Yes(total>=38*choices.Length,"all profiles rendered to off-screen samples");
    }
}
