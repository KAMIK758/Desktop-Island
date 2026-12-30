using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Controls;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Threading;

static partial class Integration
{
    static string root="";
    static bool renderSamples;
    const BindingFlags Access=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static void Log(string s)=>File.AppendAllText(Path.Combine(root,"check.log"),s+Environment.NewLine);
    static object Get(object instance,string name)=>instance.GetType().GetField(name,Access)!.GetValue(instance)!;
    static object? Call(object instance,string name,params object[] args)=>instance.GetType().GetMethod(name,Access)!.Invoke(instance,args);
    static void Yes(bool value,string label){if(!value)throw new Exception(label);Log("OK "+label);}
    static void Image(Window win,Grid shell,string name,bool refresh=true)
    {
        if(refresh)Call(win,"Draw",false,false);
        var content=(FrameworkElement)Get(win,"content");
        content.BeginAnimation(UIElement.OpacityProperty,null);win.UpdateLayout();
        var offset=shell.TranslatePoint(new Point(0,0),win);
        var w=shell.ActualWidth;var h=shell.ActualHeight;
        var dv=new DrawingVisual();
        using(var ctx=dv.RenderOpen()){
            var brush=new VisualBrush((Visual)win.Content){Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(offset.X,offset.Y,w,h)};
            ctx.DrawRectangle(brush,null,new Rect(0,0,w,h));
        }
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(w*2),(int)Math.Ceiling(h*2),192,192,PixelFormats.Pbgra32);
        bitmap.Render(dv);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
        using var f=File.Create(Path.Combine(root,name+".png"));png.Save(f);
    }
    [DllImport("user32.dll")]static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(nint hwnd,out uint id);

    // Explicit local integration check only. No process starts, screenshots or messages.
    static int VerifyTray(Assembly a){
        var prior=GetForegroundWindow();
        var chat=a.GetType("Island.InstalledChat")!;
        var tray=a.GetType("Island.TrayActivation")!;
        foreach(var kind in new[]{"WeChat","QQ"}){
            var id=Enum.Parse(a.GetType("Island.ChatApp")!,kind);
            var installed=chat.GetMethod("Resolve")!.Invoke(null,new[]{id})!;
            Yes(installed!=null&&((bool)tray.GetMethod("Exists")!.Invoke(null,new[]{installed})!),kind+" is already running");
            var name=Path.GetFileNameWithoutExtension((string)chat.GetProperty("Path")!.GetValue(installed)!);
            var original=System.Diagnostics.Process.GetProcessesByName(name).Select(p=>(uint)p.Id).ToHashSet();
            using var timeout=new CancellationTokenSource(3500);
            bool resume=Task.Run(()=>(bool)tray.GetMethod("Restore")!.Invoke(null,new object[]{installed!,timeout.Token})!)
                .WaitAsync(timeout.Token).GetAwaiter().GetResult();
            Yes(resume,kind+" tray operation");
            uint pid=0;
            for(int i=0;i<24;i++){
                GetWindowThreadProcessId(GetForegroundWindow(),out pid);
                if(original.Contains(pid))break;
                Thread.Sleep(85);
            }
            Yes(original.Contains(pid)&&(bool)chat.GetMethod("Matches")!.Invoke(installed,new object[]{pid})!,kind+" original process activated pid="+pid);
            Thread.Sleep(570);
            GetWindowThreadProcessId(GetForegroundWindow(),out var settled);
            Yes(settled==pid,kind+" foreground stable after tray dismissal");
        }
        GetWindowThreadProcessId(GetForegroundWindow(),out var top);
        using(var current=System.Diagnostics.Process.GetProcessById((int)top)){
            if(current.ProcessName is "QQ" or "QQNT")SetForegroundWindow(prior);
        }
        return 0;
    }
    [DllImport("user32.dll")] static extern nint WindowFromPoint(System.Drawing.Point p);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll")] static extern bool PostMessage(nint h,int msg,nint w,nint l);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern nint GetEx(nint h,int i);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] static extern nint SetEx(nint h,int i,nint v);
    static async Task PointerProbe(Window main){
        await Task.Delay(400);
        var prefs=Get(main,"prefs");
        foreach(var name in new[]{"Floating","MaxSlim"})prefs.GetType().GetProperty(name)!.SetValue(prefs,true);
        var box=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowActivated=false,
            ShowInTaskbar=false,Topmost=true,Width=440,Height=310,IsHitTestVisible=false,
            AllowsTransparency=true,Background=Brushes.Transparent,Opacity=0};
        box.Show();
        nint fixture=new System.Windows.Interop.WindowInteropHelper(box).Handle;
        SetEx(fixture,-20,(GetEx(fixture,-20)&~(nint)0x08000080)|0x20);
        for(int retry=0;retry<20;retry++){
            var p=System.Windows.Forms.Cursor.Position;
            await Task.Delay(300);
            if(System.Windows.Forms.Cursor.Position==p&&System.Windows.Forms.Control.MouseButtons==System.Windows.Forms.MouseButtons.None)break;
        }
        var saved=System.Windows.Forms.Cursor.Position;
        var last=saved;
        void Move(int x,int y){
            if(last!=System.Windows.Forms.Cursor.Position||System.Windows.Forms.Control.MouseButtons!=System.Windows.Forms.MouseButtons.None)
                throw new OperationCanceledException("Pointer is in use");
            System.Windows.Forms.Cursor.Position=last=new System.Drawing.Point(x,y);
        }
        try{
            foreach(Window n in ((System.Collections.IEnumerable)Get(main,"members")).Cast<Window>().ToArray()){
                var display=(System.Windows.Forms.Screen)Get(n,"display");
                var b=display.Bounds;var work=display.WorkingArea;var mid=b.Left+b.Width/2;
                double scale=VisualTreeHelper.GetDpi(n).DpiScaleX;
                nint hwnd=(nint)Get(n,"handle");
                string Shape()=>Get(n,"shape").ToString()!;
                for(int i=0;i<2;i++)SetWindowPos(fixture,-1,work.Left,work.Top,work.Width,work.Height,0x10);
                await Task.Delay(120);
                Call(n,"PollDesktop");
                n.Opacity=1; n.Topmost=true;
                SetWindowPos(hwnd,-1,0,0,0,0,0x13);
                Call(n,"Draw",false,false);
                n.UpdateLayout();
                Log($"{display.DeviceName} {scale} {Shape()} {work}");
                Yes(Shape()=="Bar","Start on bar");
                Move(mid,b.Top+(int)Math.Ceiling(scale*18));await Task.Delay(270);
                Yes(Shape()=="Bar","No hover under bar");
                Move(mid+(int)Math.Ceiling(scale*37),b.Top);await Task.Delay(240);
                Yes(Shape()=="Bar","No hover beside top gap");
                Move(mid,b.Top);
                var clock=System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<28&&Shape()!="Peek";i++)await Task.Delay(12);
                Yes(Shape()=="Peek","Native hover y=0 in "+clock.ElapsedMilliseconds+"ms");
                await Task.Delay(305);
                void Click(){
                    Yes(WindowFromPoint(last)==hwnd&&System.Windows.Forms.Cursor.Position==last,"Native hit is our own island");
                    var p=n.PointFromScreen(new Point(last.X,last.Y));
                    nint lp=(int)Math.Round(p.X*scale)|((int)Math.Round(p.Y*scale)<<16);
                    Yes(PostMessage(hwnd,0x207,16,lp)&&PostMessage(hwnd,0x208,0,lp),"Directed middle click");
                }
                Click();await Task.Delay(265);
                Yes((bool)Get(n,"choiceFeedbackSlim")==false&&((Border)Get(n,"choiceFeedback")).Opacity>.8,"Summary animation shown");
                Move(mid+420,b.Top+290);await Task.Delay(470);
                Yes(Shape()=="Compact","Leave retains summary");
                Move(mid,b.Top);await Task.Delay(450);
                Yes(Shape()=="Peek","Summary top edge produces preview");
                Move(mid,b.Top+(int)(scale*23));await Task.Delay(100);
                Click();await Task.Delay(265);
                Yes((bool)Get(n,"choiceFeedbackSlim")&&((Border)Get(n,"choiceFeedback")).Opacity>.8,"Strip animation shown");
                Move(mid+420,b.Top+290);await Task.Delay(460);
                Yes(Shape()=="Bar","Middle on preview restores bar");
                // The probe only posts to its own HWND, with a dummy callback instead of a player.
                var sent=new List<string>();
                n.GetType().GetField("testTransport",Access)!.SetValue(n,(Action<string>)sent.Add);
                object Session(bool playing)=>Activator.CreateInstance(n.GetType().Assembly.GetType("Island.MediaInfo")!,
                    new object?[]{"本地演示","示例歌手",playing,TimeSpan.FromSeconds(32),TimeSpan.FromSeconds(76),true,true,true,null})!;
                Call(n,"Music",Session(true));
                Move(mid,b.Top);await Task.Delay(495);
                bool PanelFree()=>Shape()=="Peek"&&!(bool)Get(n,"opened");
                void Wheel(int delta){
                    Yes(WindowFromPoint(last)==hwnd&&System.Windows.Forms.Cursor.Position==last,"Wheel over probe");
                    Yes(PostMessage(hwnd,0x20A,delta<<16,(last.X&65535)|(last.Y<<16)),"Native wheel");
                }
                Yes(PanelFree()&&Get(n,"media")!=null,"Song ready in hover");
                Wheel(-120);await Task.Delay(480);
                Log("After native wheel "+Shape()+" player="+Get(n,"hoverView").ToString());
                Yes(PanelFree()&&Get(n,"hoverView").ToString()=="Player","Top pixel wheel opens only the player preview");
                static IEnumerable<Button> Buttons(DependencyObject el){
                    if(el is Button b)yield return b;
                    for(int i=0;i<VisualTreeHelper.GetChildrenCount(el);i++){
                        foreach(var child in Buttons(VisualTreeHelper.GetChild(el,i)))yield return child;
                    }
                }
                async Task Key(string name,string cmd){
                    var key=Buttons(n).Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)==name);
                    var screen=key.PointToScreen(new Point(key.ActualWidth/2,key.ActualHeight/2));
                    Move((int)screen.X,(int)screen.Y);await Task.Delay(90);
                    int previous=sent.Count;
                    Yes(WindowFromPoint(last)==hwnd&&System.Windows.Forms.Cursor.Position==last,"Key target "+name);
                    var pt=n.PointFromScreen(new Point(last.X,last.Y));
                    nint lp=(int)Math.Round(pt.X*scale)|((int)Math.Round(pt.Y*scale)<<16);
                    if(!PostMessage(hwnd,0x201,1,lp))throw new Exception("press");
                    await Task.Delay(65);
                    if(!PostMessage(hwnd,0x202,0,lp))throw new Exception("release");
                    await Task.Delay(125);
                    Yes(PanelFree()&&sent.Count==previous+1&&sent.Last()==cmd,"Direct "+name+" / "+Shape()+" commands="+sent.Count);
                }
                await Key("上一曲","prev");await Key("下一曲","next");await Key("暂停","toggle");
                Call(n,"Music",Session(false));await Task.Delay(170);
                await Key("播放","toggle");
                Wheel(120);await Task.Delay(335);
                Yes(PanelFree()&&Get(n,"hoverView").ToString()=="Apps","Wheel up opens favorites");
                Move(mid+420,b.Top+290);await Task.Delay(440);
                Call(n,"Music",new object[]{null!});
                if(n!=main)n.Opacity=0;
            }
        }finally{
            if(System.Windows.Forms.Cursor.Position==last)System.Windows.Forms.Cursor.Position=saved;
            box.Close();
        }
    }
    [STAThread] public static int Main(string[] args)
    {
        bool checkTray=args.Length==2&&args[1]=="--tray";
        renderSamples=args.Length==2&&args[1]=="--motion";
        root=Directory.CreateDirectory(checkTray?"tray-reports":"native-reports").FullName;
        File.WriteAllText(Path.Combine(root,"check.log"),"");
        try {
            var binary=Path.GetFullPath(args[0]);
            var assembly=Assembly.LoadFrom(binary);
            if(checkTray)return VerifyTray(assembly);
            bool pointer=args.Length==2&&args[1]=="--pointer";
            bool still=args.Length==2&&args[1]=="--still";
            bool drops=args.Length==2&&args[1]=="--drop-probe";
            bool hourly=args.Length==2&&args[1]=="--hourly";
            bool panel=args.Length==2&&args[1] is "--panel" or "--panel-waterfall";
            bool pending=args.Length==2&&args[1]=="--pending";
            bool privacy=args.Length==2&&args[1]=="--privacy";
            bool location=args.Length==2&&args[1] is "--location" or "--location-signal" or "--location-observe" or "--location-replay" or "--location-lifetime" or "--water-return";
            bool rhythm=args.Length==2&&args[1].StartsWith("--rhythm-",StringComparison.Ordinal);
            bool monitorCheck=args.Length==2&&args[1].StartsWith("--monitor-",StringComparison.Ordinal);
            bool waterHit=args.Length==2&&args[1]=="--water-hit";
            bool snip=args.Length==2&&args[1]=="--snip";
            bool sensors=args.Length==2&&args[1]=="--sensors";
            bool shortcuts=args.Length==2&&args[1] is "--lookup" or "--activate-running";
            var app=new Application();
            var notch=assembly.GetType("Island.Notch")!;
            var win=(Window)Activator.CreateInstance(notch,new object[]{true,false})!;
            if(rhythm||monitorCheck||snip||privacy||location||waterHit||pending||panel||pointer||drops||still||hourly||args.Length==2&&args[1] is "--signals" or "--cadence" or "--idle-cadence" or "--coexist" or "--compose" or "--feel")Call(win,"PrepareDisplayCheck");
            if(args.Length==2&&args[1]=="--reel")win.Opacity=0;
            win.Loaded+=async(_,_)=>{
                try {
                if(args.Length==2&&args[1]=="--rhythm-spacing")SpacingProbe(win);
                else if(args.Length==2&&args[1]=="--rhythm-clock")TimingProbe(win);
                else if(args.Length==2&&args[1]=="--rhythm-contour")ContourProbe(win,assembly);
                else if(args.Length==2&&args[1]=="--rhythm-turn")TurnProbe(win);
                    else if(args.Length==2&&args[1] is "--rhythm-cost" or "--rhythm-layers" or "--rhythm-layout" or "--rhythm-access" or "--rhythm-rows" or "--rhythm-gallery" or "--rhythm-gallery-nav" or "--rhythm-gallery-swipe" or "--rhythm-gallery-all" or "--rhythm-compact" or "--rhythm-clarity" or "--rhythm-quota-ink" or "--rhythm-crowded" or "--rhythm-depth" or "--rhythm-burst" or "--rhythm-soak" or "--rhythm-tabs" or "--rhythm-rail-pixels" or "--rhythm-press" or "--rhythm-wheel" or "--rhythm-grip" or "--rhythm-swipe" or "--rhythm-middle" or "--rhythm-tail" or "--rhythm-input-life" or "--rhythm-album" or "--rhythm-scrub" or "--rhythm-tempo" or "--rhythm-wave" or "--rhythm-songs" or "--rhythm-sleeve" or "--rhythm-media-life" or "--rhythm-numbers" or "--rhythm-codex" or "--rhythm-value-grid" or "--rhythm-counter-life" or "--rhythm-weather" or "--rhythm-forecast" or "--rhythm-forecast-fit" or "--rhythm-rain" or "--rhythm-forecast-resize" or "--rhythm-water" or "--rhythm-liquid" or "--rhythm-water-clock" or "--rhythm-water-edge" or "--rhythm-hue" or "--rhythm-light-path" or "--rhythm-notices" or "--rhythm-onset" or "--rhythm-check" or "--rhythm-reactions" or "--rhythm-handoff" or "--rhythm-reentry" or "--rhythm-parcel" or "--rhythm-reuse" or "--rhythm-flashes" or "--rhythm-wellness")await LayerProbe(win,assembly,args[1]);
                    else if(rhythm)await Rhythm(win,assembly,args[1]);
                    else if(monitorCheck)await MonitorCheck(win,assembly,args[1]);
                    else if(args.Length==2&&args[1]=="--water-motion")await WaterMotion(win,assembly);
                    else if(args.Length==2&&args[1]=="--reel")await MotionReel(win,assembly);
                    else if(args.Length==2&&args[1]=="--feel")await FeelProbe(win,assembly);
                    else if(snip)await SnipProbe(win,assembly);
                    else if(waterHit)await WaterHitProbe(win,assembly);
                    else if(privacy)await PrivacyProbe(win,assembly);
                    else if(args.Length==2&&args[1]=="--location-lifetime")await LocationLifetime(win,assembly);
                    else if(location)await LocationProbe(win,assembly,args[1]);
                    else if(sensors)await SensorProbe(assembly);
                    else if(pending)await PendingProbe(win,assembly);
                    else if(panel)await PanelProbe(win,assembly,args[1]=="--panel");
                    else if(shortcuts)await ShortcutProbe(win,assembly,args[1]=="--activate-running");
                    else if(args.Length==2&&args[1]=="--signals")await SignalProbe(win,assembly);
                    else if(args.Length==2&&args[1] is "--cadence" or "--idle-cadence" or "--compose" or "--coexist")await CadenceProbe(win,assembly,args[1]=="--coexist",args[1]=="--idle-cadence",args[1]=="--compose");
                    else if(args.Length==2&&args[1]=="--spring")await SpringProbe(win,assembly);
                    else if(hourly)await HourlyProbe(win,assembly);
                    else if(still)await StillProbe(win);else if(drops)await DropProbe(win);else if(pointer)await PointerProbe(win);else await Test(win,assembly);
                    Log("PASS");app.Shutdown(0);
                }catch(Exception ex){Log(ex.ToString());app.Shutdown(1);}
            };
            return app.Run(win);
        }catch(Exception e){Log(e.ToString());return 1;}
    }
    static async Task Test(Window win,Assembly assembly){
        await Task.Delay(150);
        var shell=(Grid)Get(win,"shell");
        var shelf=Get(win,"shelf");
        var files=(List<string>)shelf.GetType().GetProperty("Files")!.GetValue(shelf)!;
        object Id(string name)=>Enum.Parse(assembly.GetType("Island.View")!,name);
        void Go(string name)=>Call(win,"Go",Id(name));
        void Put(string field,object value)=>win.GetType().GetField(field,Access)!.SetValue(win,value);
        void Draw()=>Call(win,"Draw",false,false);
        var dir=Directory.CreateDirectory(Path.Combine(root,"batch-"+Guid.NewGuid().ToString("N"))).FullName;
        string a=Path.Combine(dir,"零件一.txt"),b=Path.Combine(dir,"测试资料.txt");
        File.WriteAllText(a,"sample1");File.WriteAllText(b,"sample2");
        var d=new DataObject(DataFormats.FileDrop,new string[]{a,b,a});
        var ctor=typeof(DragEventArgs).GetConstructors(Access).First(x=>x.GetParameters().Any(p=>p.ParameterType==typeof(IDataObject)));
        DragEventArgs Raise(RoutedEvent which, DragDropEffects effect){
            object Arg(Type type){
                if(type==typeof(IDataObject))return d;
                if(type==typeof(DragDropKeyStates))return DragDropKeyStates.LeftMouseButton;
                if(type==typeof(DragDropEffects))return effect;
                if(type==typeof(Point))return new Point(30,5);
                if(type==typeof(RoutedEvent))return which;
                if(type.IsAssignableFrom(typeof(Grid)))return shell;
                throw new InvalidDataException(type.Name);
            }
            var e=(DragEventArgs)ctor.Invoke(ctor.GetParameters().Select(p=>Arg(p.ParameterType)).ToArray());
            e.RoutedEvent=which;
            shell.RaiseEvent(e);return e;
        }
        Draw();win.UpdateLayout();
        Yes(Raise(DragDrop.PreviewDragEnterEvent,DragDropEffects.Move).Effects==DragDropEffects.None,"Reject move-only drag");
        Yes(Raise(DragDrop.PreviewDragEnterEvent,DragDropEffects.Copy|DragDropEffects.Move).Effects==DragDropEffects.Copy,"Accept file data as copy");
        await Task.Delay(310);
        Yes(Get(win,"view").ToString()=="Shelf"&&(bool)Get(win,"opened"),"Open shelf on drag enter");
        Yes(Raise(DragDrop.PreviewDropEvent,DragDropEffects.Copy).Effects==DragDropEffects.Copy&&files.SequenceEqual(new[]{a,b}),"Two distinct references from three paths");
        Call(shelf,"Finish",new[]{a},DragDropEffects.None);
        Yes(files.Count==2,"Cancelled drop retained");
        var dest=Directory.CreateDirectory(Path.Combine(dir,"accepted")).FullName;
        var payload=new DataObject(DataFormats.FileDrop,new[]{a});
        foreach(var file in (string[])payload.GetData(DataFormats.FileDrop)!)File.Copy(file,Path.Combine(dest,Path.GetFileName(file)));
        Call(shelf,"Finish",new[]{a},DragDropEffects.Copy);
        Yes(files.SequenceEqual(new[]{b})&&File.ReadAllText(Path.Combine(dest,Path.GetFileName(a)))=="sample1"&&File.ReadAllText(a)=="sample1","Copy payload in same volume, original survives");
        var renamed=Path.Combine(dir,"结构说明.txt");
        File.Move(b,renamed);
        Draw();win.UpdateLayout();
        Yes(files.Count==1&&!File.Exists(files.First())&&File.ReadAllText(renamed)=="sample2","Renamed reference kept");
        static IEnumerable<DependencyObject> Children(DependencyObject node){
            for(int n=0;n<VisualTreeHelper.GetChildrenCount(node);n++){var x=VisualTreeHelper.GetChild(node,n);yield return x;foreach(var y in Children(x))yield return y;}
        }
        Yes(Children(shell).OfType<TextBlock>().Any(t=>t.Text.StartsWith("已失效")),"Missing source label visible");
        var clear=Children(shell).OfType<Button>().Single(t=>(t.Content as TextBlock)?.Text=="清空暂存");
        clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Yes(files.Count==0&&File.ReadAllText(a)=="sample1"&&File.ReadAllText(renamed)=="sample2","UI clear leaves source files in place");
        if(Path.GetPathRoot(Path.GetTempPath())!=Path.GetPathRoot(dir)){
            var tmp=Path.Combine(Path.GetTempPath(),"IslandCheck-"+Guid.NewGuid().ToString("N")+".txt");
            using(var temp=new FileStream(tmp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.ReadWrite|FileShare.Delete,4096,FileOptions.DeleteOnClose)){
                temp.Write("temporary sample"u8);temp.Flush();
                d=new DataObject(DataFormats.FileDrop,new string[]{tmp});
                Raise(DragDrop.PreviewDragEnterEvent,DragDropEffects.Copy);
                Raise(DragDrop.PreviewDropEvent,DragDropEffects.Copy);
                Yes(files.Count==1&&files[0]==tmp,"Different volume file accepted");
                var output=Path.Combine(dest,"cross-volume.txt");
                using(var input=new FileStream(tmp,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var receiver=File.Create(output))input.CopyTo(receiver);
                Call(shelf,"Finish",new[]{tmp},DragDropEffects.Copy);
                Yes(files.Count==0&&File.Exists(tmp)&&File.ReadAllText(output)=="temporary sample","Cross volume simulated receiver, copy confirmed");
            }
            Yes(!File.Exists(tmp),"Temporary input automatically released");
        }
        var prefs=Get(win,"prefs");
        var bj=assembly.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null) as Array;
        var place=bj!.GetValue(0);
        object New(string type,params object?[] values)=>Activator.CreateInstance(assembly.GetType("Island."+type)!,values)!;
        void Weather(object? city){
            prefs.GetType().GetProperty("Place")!.SetValue(prefs,city);
            prefs.GetType().GetProperty("Cached")!.SetValue(prefs,New("Reading",city,DateTimeOffset.Now,2,18,true));
        }
        Weather(place);Call(win,"InstallHourlyFixture");
        Go("Home");Draw();Call(win,"SetHourlyHover",true);Image(win,shell,"forecast");
        await (Task)Call(win,"LoadApps")!;
        Call(win,"Collapse");
        var sampleDate=new DateTime(2026,12,26);
        var floating=prefs.GetType().GetProperty("Floating")!;
        floating.SetValue(prefs,true);
        Call(win,"RefreshGreeting",sampleDate.AddHours(17));
        Image(win,shell,"greeting-weather");
        Yes(Children(shell).OfType<TextBlock>().Any(t=>t.Text=="你好吗？"),"Weather greeting rendered");
        floating.SetValue(prefs,false);
        Image(win,shell,"weather");
        var idle=New("CodexState",true,"本周剩余 83%","","暂无任务",Array.Empty<string>(),true);
        Put("agent",idle);
        floating.SetValue(prefs,true);
        Call(win,"RefreshGreeting",sampleDate.AddHours(22));
        Image(win,shell,"greeting-idle");
        Yes(Children(shell).OfType<TextBlock>().Any(t=>t.Text=="今天开心吗？"),"Idle greeting rendered");
        Call(win,"RefreshGreeting",sampleDate.AddHours(5));
        Image(win,shell,"greeting-morning");
        floating.SetValue(prefs,false);
        Call(win,"RefreshGreeting",DateTime.Now);
        object Tasks(string first)=>New("CodexState",true,"本周剩余 72%","5 小时剩余 86%   ·   19:40 重置\n本周剩余 72%   ·   周五 18:00 重置","正在执行",new[]{first,"导出本周复习资料"},true);
        var sample=Tasks("整理装配图纸与明细表");
        Put("agent",sample);Image(win,shell,"coding");Call(win,"Open",Id("Home"));Image(win,shell,"tasks");
        var song=New("MediaInfo","远山来信","示例歌手",true,TimeSpan.FromSeconds(93),TimeSpan.FromSeconds(228),true,true,true,null);
        var paused=New("MediaInfo","远山来信","示例歌手",false,TimeSpan.FromSeconds(93),TimeSpan.FromSeconds(228),true,true,true,null);
        Put("agent",New("CodexState",true,"本周剩余 72%","本周剩余 72%   ·   周五 18:00 重置","暂无任务",Array.Empty<string>(),true));
        Put("media",paused);
        Image(win,shell,"paused-row");
        var entry=Children(shell).OfType<Button>().Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="打开音乐播放器");
        entry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Image(win,shell,"paused-player");
        Yes(Get(win,"view").ToString()=="Player"&&Get(win,"media")==paused,"Paused row navigates without playback");
        Put("agent",sample);
        Put("media",song);
        Go("Home");
        Image(win,shell,"player");Call(win,"Collapse");Image(win,shell,"music");
        Call(win,"Notify","微信 · 小林","图纸收到了，明天一起看。",0);Call(win,"Notify","已接通电源   72%","",1);
        Image(win,shell,"notices");
        Call(Get(win,"logic"),"Clear");
        Call(win,"Notify","微信 · 小林","周五下午 3 点一起核对装配图，地点还是上次的教室。记得带上新版的明细表和图纸，方便现场核查。",0);
        Call(win,"Notify","微信 · 小林","另外，图号 03 的尺寸也改过了。",0);
        Call(win,"Notify","QQ · 课程小组","复习提纲已上传。",0);
        Image(win,shell,"chat");
        Call(Get(win,"logic"),"Expire",Environment.TickCount64+6000);
        var light=(FrameworkElement)Get(win,"glint");
        void SetPref(string key,object value)=>prefs.GetType().GetProperty(key)!.SetValue(prefs,value);
        async Task CaptureLight(string label,int delay=640){
            Draw();win.UpdateLayout();await Task.Delay(delay);
            Image(win,shell,label);
            Yes(light.IsVisible&&!light.IsHitTestVisible,label+" light is visible and click-through");
        }
        async Task CaptureLoop(string folder,bool capsule){
            if(!renderSamples)return;
            if(!(bool)light.GetType().GetProperty("Moving")!.GetValue(light)!)return;
            var period=(double)light.GetType().GetProperty("SweepSeconds")!.GetValue(light)!*(capsule?1:2);
            int count=(int)Math.Round(period*25);
            var dest=Directory.CreateDirectory(Path.Combine(root,folder)).FullName;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<count;i++){
                int delay=(int)Math.Round(i*period*1000/count-clock.Elapsed.TotalMilliseconds);
                if(delay>0)await Task.Delay(delay);
                Image(win,shell,Path.Combine(folder,$"frame-{i:0000}"),false);
            }
            File.WriteAllText(Path.Combine(dest,"count.txt"),count.ToString());
            Log($"Captured {folder}: {count} native frames");
        }
        await CaptureLight("pending",935);
        await CaptureLoop("waterfall-loop",false);
        SetPref("Floating",true);
        await CaptureLight("pending-capsule",935);
        await CaptureLight("pending-corner",820);
        await CaptureLoop("capsule-loop",true);
        SetPref("LightLevel",0);await CaptureLight("pending-soft",580);
        SetPref("LightLevel",2);await CaptureLight("pending-bright",580);
        SetPref("LightLevel",1);
        Put("peek",true);
        await CaptureLight("pending-peek",760);
        Put("peek",false);
        Put("desktop",Enum.Parse(assembly.GetType("Island.Desktop")!,"Slim"));
        await CaptureLight("pending-bar",750);
        SetPref("Floating",false);await CaptureLight("pending-waterfall-bar",540);
        Put("desktop",Enum.Parse(assembly.GetType("Island.Desktop")!,"Normal"));
        Call(win,"Open",Id("Home"));await CaptureLight("pending-open",780);
        Call(Get(win,"logic"),"Clear");
        Call(win,"Open",Id("Shelf"));
        files.Add(a);files.Add(renamed);
        Image(win,shell,"shelf-full");files.Clear();Go("Clipboard");
        Put("clipboard",new[]{"设计图纸已导出","今天 15:30 和小组成员一起核对装配尺寸"});Put("clipStatus","");
        Image(win,shell,"clipboard");
        Go("Tools");Image(win,shell,"tools");Go("Settings");Put("startup","已关闭");Image(win,shell,"settings");
        Go("Wellness");Image(win,shell,"wellness");
        prefs.GetType().GetProperty("BannerText")!.SetValue(prefs,true);
        prefs.GetType().GetProperty("MessagesEnabled")!.SetValue(prefs,true);
        Go("Messages");Image(win,shell,"messages");
        Yes(Directory.GetFiles(root,"*.png").Length>=10,"Live rendered pages");

        void CheckView(string name,string shape,bool music){
            Image(win,shell,name);
            Yes(Get(win,"shape").ToString()==shape,name+" reached "+shape);
            var text=Children(shell).OfType<TextBlock>().Where(t=>t.IsVisible&&t.Opacity>0&&t.ActualWidth>0&&t.ActualHeight>0).ToArray();
            bool Has(string value)=>text.Any(t=>t.Text.Contains(value));
            Yes(Has("多云")&&Has("18°C"),name+" condition and temperature");
            if(music)Yes(Has("远山来信"),name+" track title");
            else Yes(Has("整理装配")||Has("本周剩余 72%"),name+" Codex task or quota");

            var frame=new Rect(shell.RenderSize);
            Yes(frame.Width<=win.ActualWidth+1&&frame.Height<=win.ActualHeight+1,name+" fits window");
            frame.Inflate(1,1);
            var labels=new List<(string Text,Rect Box)>();
            foreach(var t in text){
                var box=t.TransformToAncestor(shell).TransformBounds(new Rect(t.RenderSize));
                var s=t.Text;
                if(!frame.Contains(box))throw new Exception($"{name} clipped label {s} at {box} in {frame}");
                if((s.Contains("整理装配")||s.Contains("新疆维吾尔")||s.Contains("远山来信"))&&box.Width<3*t.FontSize)
                    throw new Exception($"{name} insufficient label width for {s}: {box}");
                foreach(var other in labels){
                    var overlap=Rect.Intersect(box,other.Box);
                    if(overlap.Width>1&&overlap.Height>1)
                        throw new Exception($"{name} overlapping labels {s} and {other.Text} at {overlap}");
                }
                labels.Add((s,box));
            }
            Log($"OK {name} {labels.Count} text bounds, no overlaps");
        }
        void Pair(string prefix,bool music=false){
            Call(win,"Collapse");
            Put("peek",true);
            CheckView(prefix+"-peek","Peek",music);
            Call(win,"Open",Id("Home"));
            CheckView(prefix+"-panel","Panel",music);
        }
        Put("media",null!);
        Pair("codex");
        prefs.GetType().GetProperty("Floating")!.SetValue(prefs,true);
        Call(win,"Collapse");Image(win,shell,"capsule");
        await CaptureLight("codex-working",1110);
        await CaptureLoop("codex-loop",true);
        var events=Get(win,"logic");
        var waiting=New("CodexState",true,"本周剩余 72%","","等待你操作",new[]{"确认表格的导出格式"},true);
        Call(win,"ApplyCodex",waiting);
        await CaptureLight("codex-request",650);
        Call(events,"Expire",Environment.TickCount64+5000);
        await CaptureLight("codex-wait",850);
        Put("agent",idle);
        Call(win,"Notify","Codex 任务完成","装配图整理完毕",4);
        await CaptureLight("codex-finished",310);
        Call(events,"Clear");
        Call(win,"Notify","倒计时结束","",3);
        await CaptureLight("timer-alert",890);
        Call(events,"Clear");
        Call(events,"Remind",Enum.Parse(assembly.GetType("Island.BreakType")!,"Water"),Environment.TickCount64);
        await CaptureLight("water-alert",890);
        Call(events,"Clear");
        Put("agent",sample);
        Put("peek",true);Draw();win.UpdateLayout();
        Call(win,"SetHourlyHover",true);
        CheckView("hourly-peek","Peek",false);
        Yes(!Children(shell).OfType<TextBlock>().Any(t=>t.Text=="降水概率"),"Preview hides probabilities during dwell");
        Call(win,"Open",Id("Home"));Draw();win.UpdateLayout();
        CheckView("hourly-before","Panel",false);
        Call(win,"SetHourlyHover",true);
        CheckView("hourly-panel","Panel",false);
        Yes(Children(shell).OfType<TextBlock>().Any(t=>t.Text=="75%"),"Four hours after panel hover");
        Call(win,"SetHourlyHover",false);
        Pair("capsule-codex");
        Call(win,"Collapse");
        var key=win.GetType().GetNestedType("WindowKey",BindingFlags.NonPublic)!;
        Put("maxOwner",key.GetMethod("Read")!.Invoke(null,new[]{Get(win,"handle")})!);
        Put("desktop",Enum.Parse(assembly.GetType("Island.Desktop")!,"Slim"));
        Put("peek",true);
        CheckView("max-window","Peek",false);
        if(renderSamples){
            var directory=Directory.CreateDirectory(Path.Combine(root,"choice-loop")).FullName;
            const int frames=54;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<frames;i++){
                int delay=(int)(i*40-clock.Elapsed.TotalMilliseconds);
                if(delay>0)await Task.Delay(delay);
                if(i==4||i==31)Call(win,"ShowChoiceFeedback",i==4);
                Image(win,shell,Path.Combine(directory,$"frame-{i:0000}"),false);
                if(i==12||i==39)Image(win,shell,i==12?"choice-bar":"choice-wide",false);
            }
            File.WriteAllText(Path.Combine(directory,"count.txt"),frames.ToString());
            Log($"Captured choice-loop: {frames} native frames");
        }
        Call(win,"HideChoiceFeedback");
        Put("maxOwner",Activator.CreateInstance(key)!);
        Put("desktop",Enum.Parse(assembly.GetType("Island.Desktop")!,"Normal"));
        Put("peek",false);
        prefs.GetType().GetProperty("Floating")!.SetValue(prefs,false);
        Weather(New("Place","新疆维吾尔自治区 · 巴音郭楞蒙古自治州 · 库尔勒市",41.7,86.1,false));
        Put("agent",Tasks("整理装配图纸与明细表，逐一核对零部件编号、材料和装配尺寸并导出打印版"));
        Pair("long");
        Weather(place);Call(win,"InstallHourlyFixture");Put("agent",sample);
        Put("media",song);
        Pair("music",true);
        Call(win,"Collapse");
        SetPref("Floating",true);
        Put("peek",true);
        Draw();win.UpdateLayout();
        void Wheel(int delta){
            shell.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,delta){
                RoutedEvent=Mouse.PreviewMouseWheelEvent});
        }
        Wheel(-120);await Task.Delay(390);
        Image(win,shell,"hover-player");
        Yes(Get(win,"hoverView").ToString()=="Player"&&Children(shell).OfType<Button>().Count(b=>b.Tag is not "AppShortcut")==3,"Hover player has exactly three controls");
        Wheel(120);await Task.Delay(360);Image(win,shell,"favorites-empty");
        var launch=(List<string>)prefs.GetType().GetProperty("Launch")!.GetValue(prefs)!;
        var dirSystem=Environment.SystemDirectory;
        var choices=new[]{"notepad.exe","calc.exe","Taskmgr.exe","SnippingTool.exe","mstsc.exe","cmd.exe","control.exe","charmap.exe"};
        launch.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"));
        launch.AddRange(choices.Select(f=>Path.Combine(dirSystem,f)).Where(File.Exists).Take(7));
        Draw();win.UpdateLayout();await Task.Delay(490);Image(win,shell,"hover-apps");
        Yes(Get(win,"hoverView").ToString()=="Apps"&&Children(shell).OfType<Image>().Count()>=3,"Favorites use real executable icons");
        Call(win,"Open",Id("Tools"));Image(win,shell,"favorites-editor");
        launch.Clear();
    }
}
