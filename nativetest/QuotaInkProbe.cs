using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class Integration
{
    // Render only a synthetic Island. Sample the mint ink of the same
    // allowance at the start, while moving and at rest, at the window's DPI.
    static async Task QuotaInkProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        const string weekly="本周剩余 68%";
        var home=Enum.Parse(a.GetType("Island.View")!,"Home");
        var peers=CurrentWindows(main).ToArray();
        var save=Environment.GetEnvironmentVariable("ISLAND_TEST_PREVIEW_FRAMES")=="1";
        var pictures=new List<(string Name,BitmapSource Shot)>();
        int total=0,both=0,resized=0,off=0,dim=0,changed=0,missing=0,draws=0,unstable=0;
        double largest=0;
        static double Alpha(TextBlock t,FrameworkElement frame){
            double alpha=1;
            for(DependencyObject? e=t;e!=null&&e!=frame;e=VisualTreeHelper.GetParent(e))
                if(e is UIElement el)alpha*=el.Opacity;
            return alpha;
        }
        static TextBlock? Find(Border host,string name)=>Nodes(host).OfType<TextBlock>().FirstOrDefault(x=>x.Text==name);
        static Rect Position(TextBlock block,FrameworkElement root)=>
            block.TransformToAncestor(root).TransformBounds(new Rect(block.RenderSize));
        // Compare antialiased strokes after normalising overall opacity, not
        // the surrounding animated shell or neighbouring labels.
        static double Distance(byte[] start,byte[] moving){
            double prod=0,x=0,y=0;
            for(int k=0;k<start.Length;k+=4){
                int u=Math.Max(0,start[k+1]-start[k+2]-3);
                int v=Math.Max(0,moving[k+1]-moving[k+2]-3);
                prod+=u*v;x+=u*u;y+=v*v;
            }
            return x<50000||y<50000?1:1-prod/Math.Sqrt(x*y);
        }
        byte[] Raster(Window w,TextBlock label,string name){
            var v=(Grid)Get(w,"frame");var dpi=VisualTreeHelper.GetDpi(v);
            double factor=dpi.DpiScaleX;
            var point=Position(label,v);
            int width=(int)Math.Round(v.ActualWidth*factor);
            var bmp=new RenderTargetBitmap(width,(int)Math.Ceiling(224*factor),
                dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
            bmp.Render(v);
            int len=(int)Math.Round(94*factor),height=(int)Math.Round(22*factor);
            var area=new Int32Rect((int)Math.Round(point.Right*factor)+2-len,
                Math.Max(0,(int)Math.Round((point.Top+point.Height/2)*factor)-height/2),len,height);
            var sample=new byte[len*height*4];
            bmp.CopyPixels(area,sample,len*4,0);
            if(save){
                var crop=new CroppedBitmap(bmp,area);
                crop.Freeze();pictures.Add((name,crop));
            }
            draws++;
            return sample;
        }
        foreach(bool pill in new[]{true,false})
        foreach(string scene in new[]{"calm","work","last","dual","duet"}){
            stage(scene is "calm" or "duet"?scene:"work",pill,true);
            string expected=scene switch{"last"=>"上次 · 本周剩余 68%","dual"=>"5 小时剩余 100%",_=>weekly};
            foreach(var w in peers){
                var state=Get(w,"agent");
                void Assign(string k,object? value)=>state.GetType().GetProperty(k,Access)!.SetValue(state,value);
                Assign("Quota",expected);
                Assign("QuotaReset",DateTimeOffset.Now.AddHours(scene=="dual"?3:90));
                Assign("WeekQuota",scene=="dual"?weekly:null);
                Assign("WeekReset",scene=="dual"?DateTimeOffset.Now.AddDays(5):null);
                Call(w,"Draw",false,false);w.UpdateLayout();
            }
            await RenderTurn(main,110);
            var refs=new Dictionary<Window,byte[]>();var size=new Dictionary<Window,double>();
            string Name(Window w,string step)=>$"{scene}-{(pill?"pill":"edge")}-{VisualTreeHelper.GetDpi(w).PixelsPerInchX:F0}-{step}";
            foreach(var w in peers){
                var label=Find((Border)Get(w,"page"),expected)!;
                size[w]=label.FontSize;
                if(scene=="calm")refs[w]=Raster(w,label,Name(w,"start"));
            }
            foreach(string path in new[]{"hover","expand","close","direct","return"}){
                int d0=both,r0=resized,p0=off,c0=changed,bl0=dim,seen=0;
                var ticks=new int[peers.Length];var snaps=new int[peers.Length];
                double worst=0;TimeSpan last=TimeSpan.MinValue;
                void CheckImage(Window w,TextBlock label,string step){
                    var current=Raster(w,label,Name(w,path+"-"+step));
                    var delta=Distance(refs[w],current);
                    if(delta>.015)unstable++;
                    worst=Math.Max(worst,delta);
                }
                foreach(var w in peers){
                    set(w,"peek",path=="hover");set(w,"opened",path is "expand" or "direct");
                    set(w,"view",home);Call(w,"Draw",true,false);w.UpdateLayout();
                }
                var data=peers.Select(w=>{
                    var prev=(Border)Get(w,"outgoing");var page=(Border)Get(w,"page");
                    return (frame:(Grid)Get(w,"frame"),prev,page,before:Find(prev,expected),after:Find(page,expected));
                }).ToArray();
                void Observe(object? sender,EventArgs args){
                    if(args is not RenderingEventArgs ev||ev.RenderingTime==last)return;
                    last=ev.RenderingTime;
                    for(int i=0;i<peers.Length;i++){
                        var w=peers[i];var d=data[i];
                        if(d.before==null||d.after==null)continue;
                        if(d.prev.Child==null&&(double)Get(w,"sampledPhase")>=1)continue;
                        double x=d.prev.Child==null?0:Alpha(d.before,d.frame),y=Alpha(d.after,d.frame);
                        var text=x>=y?d.before:d.after;
                        if(Math.Min(x,y)>.01)both++;
                        // A music summary swaps a compact badge for a separate
                        // row below the player. Only the row-to-row leg is continuous.
                        if(Math.Max(x,y)<.72&&(scene!="duet"||path=="expand"))dim++;
                        if(text.FontSize!=size[w])changed++;
                        var tr=text.TransformToAncestor(d.frame);
                        var unit=tr.Transform(new Point(1,1))-tr.Transform(new Point());
                        if(Math.Abs(unit.X-1)>.0001||Math.Abs(unit.Y-1)>.0001)resized++;
                        var carrier=(Grid)VisualTreeHelper.GetParent(text);
                        var origin=carrier.TranslatePoint(new Point(),w);
                        var dpi=VisualTreeHelper.GetDpi(w);
                        double px=origin.X*dpi.DpiScaleX,py=origin.Y*dpi.DpiScaleY;
                        if(Math.Max(x,y)>.01&&(Math.Abs(px-Math.Round(px))>.005||Math.Abs(py-Math.Round(py))>.005))off++;
                        ticks[i]++;total++;seen++;
                        if(scene=="calm"&&snaps[i]<5){
                            double ms=(double)Get(w,"sampledPhase")*(int)Get(w,"motionMs");
                            if(ms>=36+snaps[i]*42)CheckImage(w,text,(++snaps[i]).ToString());
                        }
                    }
                }
                CompositionTarget.Rendering+=Observe;
                try{await Task.Delay(418);}finally{CompositionTarget.Rendering-=Observe;}
                for(int i=0;i<peers.Length;i++){
                    var d=data[i];var w=peers[i];
                    if(ticks[i]<3||d.after==null||d.prev.Child!=null||!d.after.IsVisible){missing++;continue;}
                    if(scene=="calm"){
                        if(snaps[i]<3)missing++;
                        CheckImage(w,d.after,"rest");
                    }
                    if(scene=="dual"&&path=="hover"&&Find(d.page,weekly)==null)missing++;
                }
                largest=Math.Max(worst,largest);
                Log(FormattableString.Invariant($"QUOTA {scene} pill={pill} {path} samples={seen} double={both-d0} scale={resized-r0} offGrid={off-p0} resize={changed-c0} dim={dim-bl0} inkError={worst:F6}"));
            }
        }
        // A click can interrupt the opening just as the two pages trade
        // prominence. The active allowance must stay legible on that frame.
        int jumps=0,weak=0,twins=0,turns=0,dirty=0,aliases=0;
        double faintest=1,worstJump=0;
        foreach(bool pill in new[]{true,false}){
            stage("calm",pill,true);
            await RenderTurn(main,110);
            (TextBlock ink,double level) Visible(Window w){
                var frame=(Grid)Get(w,"frame");
                var prev=(Border)Get(w,"outgoing");var page=(Border)Get(w,"page");
                var holding=prev.Child==null?null:Find(prev,weekly);var current=Find(page,weekly)!;
                double x=holding==null?0:Alpha(holding,frame),y=Alpha(current,frame);
                return x>y?(holding!,x):(current,y);
            }
            foreach(var (state,delay) in new (string,int)[]{
                ("hover",22),("direct",90),("close",157),("hover",38),("direct",52),("close",110),
                ("hover",53),("close",38),("hover",61),("direct",120),("close",91),
                ("hover",77),("close",48),("hover",135),("direct",65),("close",422)}){
                var watch=new List<(Window win,Grid frame,TextBlock before,TextBlock after)>();
                foreach(var w in peers){
                    var frame=(Grid)Get(w,"frame");
                    var start=Position(Visible(w).ink,frame);
                    set(w,"peek",state=="hover");set(w,"opened",state=="direct");set(w,"view",home);
                    Call(w,"Draw",true,false);w.UpdateLayout();
                    var prev=(Border)Get(w,"outgoing");var page=(Border)Get(w,"page");
                    var left=Find(prev,weekly);var right=Find(page,weekly);
                    if(left==null||right==null){dirty++;continue;}
                    var now=Position(Visible(w).ink,frame);
                    var dpi=VisualTreeHelper.GetDpi(frame);
                    double jump=Math.Max(Math.Abs(start.Right-now.Right)*dpi.DpiScaleX,Math.Abs(start.Top-now.Top)*dpi.DpiScaleY);
                    worstJump=Math.Max(worstJump,jump);turns++;if(jump>1.01)jumps++;
                    watch.Add((w,frame,left,right));
                }
                void Tick(object? sender,EventArgs e){
                    foreach(var (win,frame,before,after) in watch){
                        double x=frame.IsAncestorOf(before)?Alpha(before,frame):0;
                        double y=Alpha(after,frame);
                        if(Math.Min(x,y)>.01)twins++;
                        if(Math.Max(x,y)<.72)weak++;
                        faintest=Math.Min(faintest,Math.Max(x,y));
                        var run=x>y?before:after;
                        var transform=run.TransformToAncestor(frame);
                        var unit=transform.Transform(new Point(1,1))-transform.Transform(new Point());
                        if(Math.Abs(unit.X-1)>.0001||Math.Abs(unit.Y-1)>.0001)aliases++;
                    }
                }
                Tick(null,EventArgs.Empty);
                CompositionTarget.Rendering+=Tick;
                try{await Task.Delay(delay);}finally{CompositionTarget.Rendering-=Tick;}
            }
            foreach(var w in peers){
                if(((Border)Get(w,"outgoing")).Child!=null||((Border)Get(w,"page")).Opacity!=1)dirty++;
            }
        }
        Log(FormattableString.Invariant($"RETARGET turns={turns} jumps={jumps} step={worstJump:F4} double={twins} low={weak} minimum={faintest:F3} scaled={aliases} lost={dirty}"));
        foreach(var p in pictures){
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(p.Shot));
            using var stream=File.Create(Path.Combine(root,p.Name+".png"));encoder.Save(stream);
        }
        Log(FormattableString.Invariant($"WEEKLY screens={peers.Length} samples={total} double={both} scale={resized} offGrid={off} fontChanges={changed} dim={dim} missing={missing} rasters={draws} unstable={unstable} worst={largest:F6}"));
        Yes(turns==32*peers.Length&&dirty==0&&jumps==0,"click or reverse mid-flight from the current quota position");
        Yes(twins==0&&weak==0&&aliases==0,"no blurry or faint quota during interrupted openings");
        Yes(total>300&&missing==0,"every path sampled without missing the primary or secondary allowance");
        Yes(both==0&&dim==0,"only one bright allowance at all times");
        Yes(resized==0&&off==0&&changed==0,"native glyphs and consistent font at physical-pixel positions");
        Yes(unstable==0,"weekly allowance keeps the same stroke pattern at rest and during motion");
    }
}
