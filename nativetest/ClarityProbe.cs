using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class Integration
{
    // Observe the WPF trees and composition clock of hidden test windows. No
    // desktop capture, real account, pointer movement or media session.
    static async Task ClarityProbe(Window main,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)
            throw new Exception("Requires Windows animations and normal contrast");
        var peers=CurrentWindows(main).ToArray();
        bool frames=Environment.GetEnvironmentVariable("ISLAND_TEST_PREVIEW_FRAMES")=="1";
        int transitions=0,flips=0,observations=0,duplicates=0,scaled=0,fractional=0,dim=0,lost=0,stale=0;
        var roles=new HashSet<string>();
        var shots=new List<(string Name,BitmapSource Picture)>();
        void Snapshot(Window window,string name){
            var dpi=VisualTreeHelper.GetDpi(window);
            var frame=(FrameworkElement)Get(window,"frame");
            int w=(int)Math.Round(frame.ActualWidth*dpi.DpiScaleX);
            int h=(int)Math.Round(228*dpi.DpiScaleY);
            var bmp=new RenderTargetBitmap(w,h,dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
            bmp.Render(frame);
            int width=Math.Min(w,(int)Math.Ceiling(460*dpi.DpiScaleX));
            var crop=new CroppedBitmap(bmp,new Int32Rect((w-width)/2,0,width,h));
            crop.Freeze();shots.Add((name,crop));
        }
        foreach(bool pill in new[]{true,false})foreach(string kind in new[]{"work","sky","song","duet","calm"}){
            stage(kind,pill,true);
            await RenderTurn(main,110);
            foreach(bool entering in new[]{true,false}){
                var points=new int[peers.Length];
                var took=new bool[peers.Length];
                var owners=new Dictionary<(int,string),bool>();
                int db=duplicates,sz=scaled,fr=fractional,lo=dim;
                double scaleError=0,minAlpha=1;
                TimeSpan last=TimeSpan.MinValue;
                void Observe(object? _,EventArgs args){
                    if(args is not RenderingEventArgs now||last==now.RenderingTime)return;
                    last=now.RenderingTime;
                    for(int j=0;j<peers.Length;j++){
                        var w=peers[j];var dpi=VisualTreeHelper.GetDpi(w);
                        var frame=(FrameworkElement)Get(w,"frame");
                        var page=(Border)Get(w,"page");var prev=(Border)Get(w,"outgoing");
                        var links=(IList)Get(w,"songLinks");
                        if(links.Count==0||!page.IsArrangeValid||!prev.IsArrangeValid)continue;
                        points[j]++;
                        foreach(object link in links){
                            object Field(string key)=>link.GetType().GetProperty(key,Access)!.GetValue(link)!;
                            var key=Field("Kind").ToString()!;
                            if(key is not ("Allowance" or "Headline" or "Title" or "Conditions" or "Degrees"))continue;
                            roles.Add(key);observations++;
                            var a=(Border)Field("Before");var b=(Border)Field("After");
                            double x=a.Opacity*prev.Opacity,y=b.Opacity*page.Opacity;
                            if(Math.Min(x,y)>.01)duplicates++;
                            var slot=(j,key);
                            if(owners.TryGetValue(slot,out bool changed)&&changed&&x>y)flips++;
                            owners[slot]=y>x;
                            minAlpha=Math.Min(minAlpha,Math.Max(x,y));
                            if(Math.Max(x,y)<.72)dim++;
                            void Inspect(Border box,double alpha){
                                if(alpha<=.01)return;
                                var label=Nodes(box).OfType<TextBlock>().First();
                                var pose=label.TransformToAncestor(frame);
                                var origin=pose.Transform(new Point());
                                var unit=pose.Transform(new Point(1,1))-origin;
                                var error=Math.Max(Math.Abs(unit.X-1),Math.Abs(unit.Y-1));
                                scaleError=Math.Max(scaleError,error);
                                if(error>.0001)scaled++;
                                // Measure the carrier, not glyph bearings inside an Ideal-mode
                                // number. Fractional digit advances are part of its font.
                                var at=box.TranslatePoint(new Point(),w);
                                double px=at.X*dpi.DpiScaleX,py=at.Y*dpi.DpiScaleY;
                                if(Math.Max(Math.Abs(px-Math.Round(px)),Math.Abs(py-Math.Round(py)))>.005)fractional++;
                            }
                            Inspect(a,x);Inspect(b,y);
                        }
                        double ms=(double)Get(w,"sampledPhase")*(int)Get(w,"motionMs");
                        if(frames&&entering&&!took[j]&&ms>=53){
                            took[j]=true;
                            Snapshot(w,$"{kind}-{(pill?"pill":"edge")}-{dpi.PixelsPerInchY:F0}-{ms:F0}");
                        }
                    }
                }
                foreach(var w in peers){set(w,"peek",entering);Call(w,"Draw",true,false);w.UpdateLayout();transitions++;}
                CompositionTarget.Rendering+=Observe;
                try{await Task.Delay(399);}finally{CompositionTarget.Rendering-=Observe;}
                foreach(var w in peers){
                    if(((IList)Get(w,"songLinks")).Count!=0||((Border)Get(w,"outgoing")).Child!=null||
                       ((Border)Get(w,"page")).Opacity!=1||!((Grid)Get(w,"shell")).ClipToBounds)stale++;
                }
                lost+=points.Count(p=>p<3);
                Log(FormattableString.Invariant($"INK {kind} floating={pill} open={entering} ticks={string.Join(',',points)} double={duplicates-db} scale={scaled-sz} subpixel={fractional-fr} weak={dim-lo} peakScaleError={scaleError:F5} minAlpha={minAlpha:F3}"));
            }
        }
        foreach(var shot in shots){
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(shot.Picture));
            using var stream=File.Create(Path.Combine(root,shot.Name+".png"));encoder.Save(stream);
        }
        Log($"CLARITY screens={string.Join(',',peers.Select(x=>VisualTreeHelper.GetDpi(x).PixelsPerInchY))} transitions={transitions} samples={observations} double={duplicates} scaled={scaled} fractional={fractional} dim={dim} backtrack={flips} skipped={lost} residue={stale}");
        Yes(roles.Count==5&&lost==0&&observations>100,"compact/preview title, quota, song, sky and temperature on both silhouettes");
        Yes(duplicates==0,"never paint competing text at the same position");
        Yes(scaled==0&&fractional==0,"one native-size label anchored to the physical pixel grid");
        Yes(dim==0&&flips==0,"same and changing words stay legible through a single handoff");
        Yes(stale==0,"intermediate layers and clips released");
    }
}
