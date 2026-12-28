using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

static partial class Integration
{
    static async Task CrowdedSummary(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var logic=Get(main,"logic");
        var peers=CurrentWindows(main);
        int simultaneous=0,material=0,overlap=0,clipped=0,ghost=0,cases=0,missing=0;
        double worst=0,glyphError=0;
        object New(string type,params object?[] args)=>Activator.CreateInstance(a.GetType("Island."+type,true)!,args)!;
        foreach(bool pill in new[]{false,true}){
            foreach(string title in new[]{"检查动画","再检查一下显示器切换和窗口重新排布。正在核对主屏上的图像边缘和字号",
                    "Review the animation · 第二次检查 / iteration 3 · diagram 04 / 16"}){
                stage("work",pill,true);
                var test=New("CodexState",true,"5 小时剩余 100%","","正在执行",new[]{title},true);
                void Item(string field,object value)=>test.GetType().GetProperty(field,Access)!.SetValue(test,value);
                Item("WeekQuota","本周剩余 76%");Item("QuotaReset",DateTimeOffset.Now.AddMinutes(99));Item("WeekReset",DateTimeOffset.Now.AddDays(5));
                foreach(var win in peers)set(win,"agent",test);
                foreach(string app in new[]{"微信","QQ"}){
                    Call(main,"ReceiveMessage",app+" · 演示","合成提示");
                    Call(logic,"Expire",Environment.TickCount64+6000);
                    Call(main,"ShowNotices");
                }
                foreach(var n in peers){Call(n,"Draw",false,false);n.UpdateLayout();}
                await Task.Delay(180);
                foreach(bool peek in new[]{true,false}){
                    foreach(var n in peers){
                        set(n,"peek",peek);Call(n,"Draw",true,false);n.UpdateLayout();cases++;
                    }
                    for(int k=0;k<16;k++){
                        await Task.Delay(9);
                        foreach(var n in peers){
                            var links=(IList)Get(n,"songLinks");if(links.Count==0)continue;
                            var frame=(FrameworkElement)Get(n,"frame");
                            var live=(Border)Get(n,"page");var old=(Border)Get(n,"outgoing");
                            var marks=new List<(bool Quota,Rect Bounds)>(4);
                            foreach(object link in links){
                                string kind=link.GetType().GetProperty("Kind",Access)!.GetValue(link)!.ToString()!;
                                if(kind is not ("Headline" or "Allowance"))continue;
                                Border Part(string name)=>(Border)link.GetType().GetProperty(name,Access)!.GetValue(link)!;
                                var before=Part("Before");var after=Part("After");
                                Rect Bounds(Border e){
                                    var r=new Rect(e.RenderSize);
                                    if(e.Clip!=null)r.Intersect(e.Clip.Bounds);
                                    return e.TransformToAncestor(frame).TransformBounds(r);
                                }
                                Rect first=Bounds(before),last=Bounds(after);
                                bool quota=kind=="Allowance";
                                bool a1=before.Opacity*old.Opacity>.14,a2=after.Opacity*live.Opacity>.14;
                                if(a1)marks.Add((quota,first));
                                if(a2)marks.Add((quota,last));
                                if(quota&&a1&&a2){
                                    simultaneous++;
                                    double error=Math.Abs(first.Right-last.Right);
                                    glyphError=Math.Max(glyphError,error);if(error>1.15)ghost++;
                                }
                            }
                            foreach(var left in marks.Where(m=>!m.Quota))foreach(var right in marks.Where(m=>m.Quota)){
                                if(left.Bounds.IsEmpty||right.Bounds.IsEmpty)continue;
                                double dx=left.Bounds.Right-right.Bounds.Left;
                                if(dx>.5&&left.Bounds.IntersectsWith(right.Bounds)){overlap++;worst=Math.Max(worst,dx);}
                                if(right.Bounds.Right>frame.Clip.Bounds.Right+.5)clipped++;
                                material++;
                            }
                        }
                    }
                    await Task.Delay(295);
                    foreach(var n in peers){
                        var labels=Nodes((Border)Get(n,"page")).OfType<TextBlock>().ToList();
                        if(!labels.Any(l=>l.Text=="5 小时剩余 100%")||peek!=labels.Any(l=>l.Text=="本周剩余 76%"))missing++;
                        if((int)Get(n,"pendingMask")!=3)missing++;
                    }
                }
            }
        }
        Log(FormattableString.Invariant($"BUSY strokes={cases} visible={material} overlap={overlap} widest={worst:F2} edge={clipped} absent={missing} doubles={ghost}/{simultaneous} discrepancy={glyphError:F3}"));
        Yes(material>100&&missing==0,"long titles, both quota periods, pending applications and two densities");
        Yes(overlap==0&&clipped==0,"moving title and quota keep their own space");
        Yes(ghost==0,"coincident labels stay aligned throughout the crossfade");
    }
}
