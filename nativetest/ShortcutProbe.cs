using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using Manager=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

static partial class Integration
{
    // Lookup is passive by default. Only --activate-running tries to reveal an existing
    // ChatGPT or QQ Music window. No playback commands, content, titles or tray UI.
    static async Task ShortcutProbe(Window win,Assembly assembly,bool activate){
        var notch=win.GetType();
        var find=notch.GetMethod("FindShortcutWindow",BindingFlags.Static|BindingFlags.NonPublic)!;
        void Put(string field,object value)=>notch.GetField(field,Access)!.SetValue(win,value);
        object New(string type,params object?[] values)=>Activator.CreateInstance(assembly.GetType("Island."+type)!,values)!;
        var manager=await Manager.RequestAsync();
        var session=manager.GetSessions().FirstOrDefault(s=>s.SourceAppUserModelId.Contains("QQMusic",StringComparison.OrdinalIgnoreCase)||
            s.SourceAppUserModelId.Contains("QQ音乐"));
        var qqId=session?.SourceAppUserModelId;
        Put("agent",New("CodexState",true,"","","暂无任务",Array.Empty<string>(),true));
        var media=New("MediaInfo","测试","",false,TimeSpan.Zero,TimeSpan.Zero,false,false,false,null);
        media.GetType().GetProperty("SourceAppId")!.SetValue(media,qqId??"QQMusic");
        Put("media",media);
        var original=GetForegroundWindow();
        foreach(string? source in new string?[]{null,qqId??"QQMusic"}){
            string expected=source==null?"ChatGPT":"QQMusic";
            var target=find.Invoke(null,new object?[]{source})!;
            var hwnd=(nint)target.GetType().GetProperty("Handle")!.GetValue(target)!;
            if(hwnd==0){Log(expected+" no unambiguous window, skip");continue;}
            GetWindowThreadProcessId(hwnd,out var pid);
            using var p=Process.GetProcessById((int)pid);
            Yes(p.ProcessName.Equals(expected,StringComparison.OrdinalIgnoreCase)||source==null&&p.ProcessName=="Codex",expected+" window matched");
            if(source!=null)Log("QQMusic SMTC session="+(session!=null));
            if(!activate)continue;
            if(GetForegroundWindow()!=original){Log("Foreground changed, stopping");break;}
            try{
                bool ok=await (Task<bool>)Call(win,"RevealShortcut",target,source!)!;
                GetWindowThreadProcessId(GetForegroundWindow(),out uint focus);
                Log(expected+" existing window foreground="+(ok&&pid==focus));
            }finally{
                if(original!=0&&GetForegroundWindow()==hwnd&&hwnd!=original){
                    SetForegroundWindow(original);await Task.Delay(240);
                }
                Log("Prior foreground restored="+(GetForegroundWindow()==original));
            }
        }
    }
}
