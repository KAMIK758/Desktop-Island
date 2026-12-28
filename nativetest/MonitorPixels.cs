using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using Bounds=System.Drawing.Rectangle;

static partial class Integration
{
    // No display mode changes. Only parentless WPF roots get synthetic DPI.
    static async Task MonitorPixels(Window owner,Assembly a){
        static T Read<T>(object x,string key)=>(T)x.GetType().GetProperty(key,Access)!.GetValue(x)!;
        var t=owner.GetType();
        var plan=t.GetMethod("PlanDisplay",BindingFlags.Static|BindingFlags.NonPublic)!;
        object New(string type,params object?[] args)=>Activator.CreateInstance(a.GetType("Island."+type,true)!,args)!;
        var scales=new uint[]{96,106,110,120,125,128,132,144,156,160,168,180,192,216,240,264,288,336,384,432,480};
        int failures=0,checks=0;
        double worstMid=0,worstBottom=0,worstRim=0,worstNav=0,worstMarker=0;
        var n=(Window)Activator.CreateInstance(t,new object[]{true,false})!;
        // A disconnected tree lets WPF re-measure text at each exact pixel
        // density, without briefly changing any live monitor or its settings.
        var surface=(Grid)n.Content;n.Content=null;
        var wrap=new ContentControl{Content=surface,UseLayoutRounding=true,HorizontalContentAlignment=HorizontalAlignment.Stretch,
            VerticalContentAlignment=VerticalAlignment.Stretch,FontSize=n.FontSize,FontFamily=n.FontFamily,Foreground=n.Foreground};
        wrap.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Island;component/Theme.xaml",UriKind.Relative)});
        TextOptions.SetTextFormattingMode(wrap,TextFormattingMode.Display);
        var frame=(Grid)Get(n,"frame");
        var water=(FrameworkElement)Get(n,"water");
        var shell=(Grid)Get(n,"shell");
        var prefs=Get(n,"prefs");
        void Put(string name,object? value)=>t.GetField(name,Access)!.SetValue(n,value);
        void Pref(string name,object value)=>prefs.GetType().GetProperty(name,Access)!.SetValue(prefs,value);
        object Tab(string name)=>Enum.Parse(a.GetType("Island.View")!,name);
        var city=((Array)a.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        Pref("Place",city);Pref("Cached",New("Reading",city,DateTimeOffset.Now,2,-6,true));
        Pref("Floating",true);Pref("MessagesEnabled",true);
        var state=New("PrivacyState",New("CaptureGroup",4,0,0,true),New("CaptureGroup",2,0,0,true));
        state.GetType().GetProperty("LocationActive",Access)!.SetValue(state,true);Put("privacy",state);
        var agent=New("CodexState",true,"本周剩余 69%","","正在执行",new[]{"检查显示器布局","文字宽度复核"},true);
        var song=New("MediaInfo","浮光与远山","岛屿电台",true,TimeSpan.FromSeconds(47),TimeSpan.FromSeconds(205),true,true,true,null);
        Put("agent",agent);
        var logic=Get(n,"logic");
        var source=new Size(718,576);
        void Place(){
            wrap.Measure(source);wrap.Arrange(new Rect(source));wrap.UpdateLayout();
            Call(n,"PaintOutline",1d);
        }
        void Prove(string tag,bool condition,string info){
            checks++;if(condition)return;
            if(failures++<26)Log("FAIL "+tag+" "+info);
        }
        void Save(int dpi,int width,int height,string id){
            var bitmap=new RenderTargetBitmap(width,height,dpi,dpi,PixelFormats.Pbgra32);
            bitmap.Render(wrap);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bitmap));
            using var output=File.Create(Path.Combine(root,id+"-"+dpi+".png"));enc.Save(output);
        }
        foreach(uint dpi in scales){
            double physical=dpi/96d;
            VisualTreeHelper.SetRootDpi(wrap,new DpiScale(physical,physical));
            VisualTreeHelper.SetRootDpi(n,new DpiScale(physical,physical));
            int start=checks;
            foreach(string layout in new[]{"native","narrow","shallow"}){
                int width=(int)Math.Round((layout=="narrow"?546:1100)*physical);
                int height=(int)Math.Round((layout=="shallow"?456:762)*physical);
                var monitor=new Bounds(0,0,width,height);
                var selected=plan.Invoke(null,new object[]{monitor,monitor,dpi})!;
                var actual=Read<Bounds>(selected,"Pixels");
                Call(n,"ProjectSurface",selected,dpi);
                source=new Size(actual.Width/physical,actual.Height/physical);
                Call(logic,"Clear");
                foreach(string mode in new[]{"idle","hover","waterfall","player","settings","history","tools","location","alerts"}){
                    string key=$"{dpi}-{layout}-{mode}";
                    bool peek=mode is "hover" or "waterfall";
                    bool panel=mode is not ("idle" or "alerts")&&!peek;
                    Pref("Floating",mode!="waterfall");
                    Put("peek",peek);Put("opened",panel);
                    Put("media",mode=="player"?song:null);
                    Put("view",Tab(mode switch{"settings"=>"Settings","history"=>"History","location"=>"Location","tools"=>"Tools",_=>"Home"}));
                    if(mode=="alerts")Call(n,"ReceiveMessage","微信 · 画面对齐演示","示例提醒");
                    Call(n,"Draw",false,false);Place();
                    if(mode=="alerts")Prove(key,((Border)Get(n,"notices")).Child is ScrollViewer{ViewportHeight:>=30},"message visible");
                    double visual=VisualTreeHelper.GetDpi(shell).PixelsPerInchX;
                    var box=frame.Clip.Bounds;
                    var p=frame.TranslatePoint(new Point(box.Left+box.Width/2,box.Bottom),wrap);
                    double mid=Math.Abs(p.X*physical-actual.Width*.5);
                    double bottom=p.Y*physical-actual.Height;
                    worstMid=Math.Max(mid,worstMid);worstBottom=Math.Max(bottom,worstBottom);
                    Prove(key,Math.Abs(visual-dpi)<.1,"visual DPI "+visual);
                    Prove(key,mid<=1.35&&bottom<=.5&&box.Height>4,$"frame delta={mid:F2} bottom={bottom:F2} {box}");
                    Prove(key,shell.ActualHeight+1>=((FrameworkElement)Get(n,"content")).ActualHeight&&
                        shell.ActualWidth+1>=((FrameworkElement)Get(n,"content")).ActualWidth,"content exceeds shell");
                    if(peek){
                        var last=Region(water,"Third");
                        var limit=water.TranslatePoint(new Point(last.Right,last.Top),wrap);
                        double spill=limit.X*physical-actual.Width;
                        worstRim=Math.Max(spill,worstRim);
                        Prove(key,!last.IsEmpty&&spill<=0&&limit.Y>=-.01,"location edge overflow "+spill);
                    }
                    if(panel){
                        foreach(var list in Nodes(shell).OfType<ScrollViewer>().Where(l=>l.ScrollableHeight>1&&l.VerticalScrollBarVisibility==ScrollBarVisibility.Auto)){
                            if(list.Content is FrameworkElement body){
                                var bar=Nodes(list).OfType<System.Windows.Controls.Primitives.ScrollBar>().FirstOrDefault(x=>x.Orientation==Orientation.Vertical&&x.ActualWidth>0);
                                if(dpi==96&&bar!=null)Log($"BAR {bar.GetType().Name} Actual={bar.ActualWidth} Width={bar.Width} Min={bar.MinWidth} Max={bar.MaxWidth} style={bar.Style?.Setters.Count} host={bar.TemplatedParent?.GetType().Name} maxSource={DependencyPropertyHelper.GetValueSource(bar,FrameworkElement.MaxWidthProperty).BaseValueSource} minSource={DependencyPropertyHelper.GetValueSource(bar,FrameworkElement.MinWidthProperty).BaseValueSource}");
                                Prove(key,list.ViewportWidth+.9>=body.ActualWidth,
                                    $"scroll width {list.ViewportWidth:F1} body {body.ActualWidth:F1} bar {bar?.ActualWidth}");
                            }
                        }
                        var nav=(FrameworkElement)Get(n,"navigationRail");
                        var local=nav.TranslatePoint(new Point(nav.ActualWidth/2,nav.ActualHeight),frame);
                        Prove(key,local.Y<=box.Bottom+.1,"navigation cut off");
                        var controls=((Panel)nav).Children.OfType<Button>().ToArray();
                        Prove(key,controls.Length==4,"four tab targets");
                        double ratio=physical*surface.LayoutTransform.Value.M11;
                        for(int j=0;j<controls.Length;j++){
                            var c=controls[j];
                            var at=c.TranslatePoint(new Point(c.ActualWidth*.5,c.ActualHeight*.5),nav);
                            var edge=c.TranslatePoint(new Point(c.ActualWidth,c.ActualHeight),nav);
                            var over=(edge.X-nav.ActualWidth)*ratio;
                            var gap=Math.Abs(at.X-(42.5+j*89))*ratio;
                            worstNav=Math.Max(worstNav,over);
                            worstMarker=Math.Max(worstMarker,gap);
                            Prove(key,over<=1.05&&gap<=1.05,$"nav{j} offset={gap:F2}px overflow={over:F2}px");
                            Prove(key,c.ActualWidth>83&&c.ActualHeight>=30,"navigation hit target too small");
                        }
                    }
                    if(dpi is 96 or 120 or 144 or 192 or 288 &&
                        ((mode=="hover"&&layout!="shallow")||(mode=="settings"&&layout=="shallow")||(mode=="player"&&layout=="native"))){
                        Save((int)dpi,actual.Width,Math.Min(actual.Height,(int)Math.Ceiling(p.Y*physical+10*physical)),layout+"-"+mode);
                    }
                }
            }
            Log($"DENSITY {dpi} cases={checks-start}");
            await Task.Delay(10);
        }
        n.Close();
        Log($"PIXELS profiles={scales.Length} layouts={scales.Length*3*9} tests={checks} failed={failures} maxCenterPx={worstMid:F3} bottomOverflowPx={worstBottom:F3} dropletOverflowPx={worstRim:F3} navOverflowPx={worstNav:F3} markerOffsetPx={worstMarker:F3}");
        Yes(failures==0,"all visual DPI checks");
    }
}
