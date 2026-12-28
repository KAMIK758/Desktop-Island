using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Reflection;
using System.Linq;
using System.Windows.Input;
using System.Collections.Generic;

static partial class Integration
{
    static async Task NoticeProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)return;
        var peers=CurrentWindows(main);
        var prefs=Get(main,"prefs");
        var logic=Get(main,"logic");
        void Pref(string name,object v)=>prefs.GetType().GetProperty(name,Access)!.SetValue(prefs,v);
        void Deliver(string who,string info){
            Call(main,"ReceiveMessage",who,info);
            foreach(var n in peers)n.UpdateLayout();
        }
        Border Host(Window n)=>(Border)Get(n,"notices");
        Button[] Chats(Window n)=>Nodes(Host(n)).OfType<Button>().Where(b=>b.Tag is "LiveChatNotice").ToArray();
        FrameworkElement Art(Button b)=>(FrameworkElement)((StackPanel)b.Content).Children[0];
        double Alpha(Window n,FrameworkElement node){
            double value=1;
            for(DependencyObject? it=node;it!=null;it=VisualTreeHelper.GetParent(it)){
                if(it is UIElement el)value*=el.Opacity;
                if(it==Host(n))return value;
            }
            return -1;
        }
        int count=0,first=0,dim=0,cancelled=0,missing=0,press=0,leak=0,stale=0;
        double min=1,top=0;
        string[] names={"微信 · 远山","QQ · 小满","微信 · 远山","微信 · 远山","QQ · 清风"};
        foreach(bool pill in new[]{true,false}){
            Pref("Body",true);stage("calm",pill,true);await RenderTurn(main,90);
            for(int i=0;i<names.Length;i++){
                Deliver(names[i],"模拟卡片"+i);
                foreach(var n in peers){
                    var host=Host(n);
                    var rows=Chats(n);
                    var firstIcon=Art(rows[0]);
                    var k=firstIcon.RenderTransform.Value.M11;
                    double opacity=Alpha(n,rows[0]);
                    if(k<.65||k>.99||opacity<.27||opacity>.95)first++;
                    top=Math.Max(top,k);
                    if(rows.Length!=names.Take(i+1).Distinct().Count()||
                       !Nodes(rows[0]).OfType<TextBlock>().Any(b=>b.Text.Contains("模拟卡片"+i)))missing++;
                    if(rows.Any(b=>b.ToolTip!=null||!b.RenderTransform.Value.IsIdentity||!b.IsHitTestVisible))press++;
                    count++;
                }
                await RenderTurn(main,46);
                foreach(var n in peers){
                    foreach(var row in Chats(n).Skip(1)){
                        double alpha=Alpha(n,row);min=Math.Min(min,alpha);
                        if(alpha<.99)dim++;
                    }
                }
                await RenderTurn(main,185);
                foreach(var n in peers){
                    if(Host(n).Opacity<.999||Alpha(n,Chats(n)[0])<.999)stale++;
                }
            }
            var locked=peers.Select(n=>Chats(n)[0]).ToArray();
            for(int i=0;i<peers.Length;i++){
                set(peers[i],"heldAction",locked[i]);set(peers[i],"heldApp",Enum.Parse(a.GetType("Island.ChatApp")!,"QQ"));
            }
            Deliver("微信 · 林间","模拟卡片5");
            for(int i=0;i<peers.Length;i++){
                if(Chats(peers[i])[0]!=locked[i])cancelled++;
            }
            Pref("Body",false);
            foreach(var n in peers){
                Call(n,"Draw",true,true);n.UpdateLayout();
                if(Nodes(Host(n)).OfType<TextBlock>().Any(b=>b.Text.Contains("模拟卡片"))||
                    Nodes((DependencyObject)Get(n,"outgoing")).OfType<TextBlock>().Any(b=>b.Text.Contains("模拟卡片")))leak++;
            }
            Call(logic,"Clear");Call(main,"ShowNotices");
            await RenderTurn(main,126);
        }
        Log($"NOTICE rows={count} entryJump={first} scale={top:F3} dim={dim} lowest={min:F3} cancelled={cancelled} missing={missing} press={press} leaked={leak} stale={stale}");
        Yes(first+dim==0,"new and merged messages animate on arrival without dimming older messages");
        Yes(count>0&&cancelled+missing+press+leak+stale==0,"order, merging, privacy, pressed target and final opacity survive");
    }

    static async Task OnsetProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)return;
        int incoming=0,bad=0,end=0;
        var flags=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        var type=main.GetType();
        var scale=type.GetMethod("ScaleCue",flags)!;
        var arrive=type.GetMethod("Arrival",flags)!;
        var parts=new List<(ScaleTransform,Border)>();
        foreach(double start in new[]{.63,.82,1.125}){
            foreach(double wait in new[]{0d,17,36}){
                var size=new ScaleTransform();var item=new Border();
                scale.Invoke(null,[size,start,1d,.06,169,wait]);
                arrive.Invoke(null,[item,5d,172,.44,wait,-3d]);
                incoming++;
                if(Math.Abs(size.ScaleX-start)>.001||Math.Abs(size.ScaleY-start)>.001)bad++;
                var m=item.RenderTransform.Value;
                if(Math.Abs(m.OffsetX+3)>.001||Math.Abs(m.OffsetY-5)>.001||Math.Abs(item.Opacity-.44)>.001)bad++;
                parts.Add((size,item));
            }
        }
        await RenderTurn(main,345);
        foreach(var (s,ink) in parts){
            if(!s.Value.IsIdentity||!ink.RenderTransform.Value.IsIdentity||ink.Opacity!=1)end++;
        }
        Log($"ONSET motions={incoming*2} flash={bad} residue={end}");
        Yes(bad+end==0,"scale, offset and opacity start on their first sample and land on the base state");
    }
}
