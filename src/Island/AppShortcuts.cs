using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32.SafeHandles;

namespace Island;

internal partial class Notch
{
    // null selects the desktop ChatGPT window. A media ID is only a lookup
    // key, never an executable, command line, shell URI or window title.
    bool activatingShortcut;
    Action<string?>? testShortcut;

    Button Shortcut(FrameworkElement icon,double size,string name,string? source)
    {
        var button=Btn(icon,()=>ActivateShortcut(source),null,name,size,size);
        button.Focusable=false;
        button.Tag="AppShortcut";
        React(button);
        button.ToolTip=null;
        return button;
    }

    bool ShortcutCurrent(string? source)=>!closing&&!modal&&!dragging&&
        (source==null?agent.Running:media?.SourceAppId==source&&(test||bridge.HasMediaSource(source)));

    async void ActivateShortcut(string? source)
    {
        if(leader.activatingShortcut||!ShortcutCurrent(source))return;
        // Even test mode with an actual media session must not activate an app.
        if(test){testShortcut?.Invoke(source);return;}
        leader.activatingShortcut=true;
        hover.Stop();
        try{
            var before=GetForegroundWindow();
            var target=await Task.Run(()=>FindShortcutWindow(source)).WaitAsync(TimeSpan.FromMilliseconds(1200));
            if(!ShortcutCurrent(source))return;
            // Do not steal focus if another application was deliberately activated in the meantime.
            var front=GetForegroundWindow();
            if(front!=before&&front!=target.Handle&&front!=handle)return;
            if(target.Valid&&await RevealShortcut(target,source)){
                if(!closing&&(opened||peek))CollapseCore(false);
                return;
            }
        }catch{ /* A closing or unavailable app leaves its island controls usable. */ }
        finally{leader.activatingShortcut=false;}
        if(!closing)Notify(source==null?"请从任务栏或托盘打开 ChatGPT":"请从任务栏或托盘打开播放器","",1);
    }

    async Task<bool> RevealShortcut(WindowKey target,string? source)
    {
        nint w=target.Handle;
        bool Current()=>ShortcutCurrent(source)&&WindowKey.Read(w)==target;
        if(!Current())return false;
        if(IsIconic(w)||!IsWindowVisible(w)){
            // SW_RESTORE for minimised windows, SW_SHOW for a hidden main
            // window. Do not toggle an app's tray item or launch a new process.
            ShowWindowAsync(w,IsIconic(w)?9:5);
            for(int i=0;i<12&&Current()&&(IsIconic(w)||!IsWindowVisible(w));i++)await Task.Delay(25);
        }
        if(!Current()||!IsWindowVisible(w)||IsIconic(w))return false;
        if(GetForegroundWindow()!=w)SetForegroundWindow(w);
        for(int i=0;i<5&&Current()&&GetForegroundWindow()!=w;i++)await Task.Delay(30);
        return GetForegroundWindow()==w;
    }

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetApplicationUserModelId(SafeProcessHandle process,ref uint size,StringBuilder id);

    static bool ShortcutPathMatches(string? source,string path,string? appId)
    {
        const StringComparison ci=StringComparison.OrdinalIgnoreCase;
        if(string.IsNullOrEmpty(path))return false;
        string file=System.IO.Path.GetFileName(path);
        if(source==null)return !path.Contains(@"\resources\",ci)&&
            (file.Equals("ChatGPT.exe",ci)||path.EndsWith(@"\app\Codex.exe",ci));
        string id=source.Trim().Trim('"');
        if(id.Length==0)return false;
        if(!string.IsNullOrWhiteSpace(appId)&&appId.Equals(id,ci))return true;
        if(System.IO.Path.IsPathFullyQualified(id))return path.Equals(id,ci);
        // SMTC desktop providers may expose either a filename or an app ID.
        // Match known aliases exactly so QQ, QQMusic and helpers stay distinct.
        if(id.StartsWith('{')&&id.Contains(@"}\",StringComparison.Ordinal)&&
           Guid.TryParse(id.Split('\\')[0],out _))id=System.IO.Path.GetFileName(id);
        if(id.Contains('\\')||id.Contains('/')||id.Contains('!'))return false;
        if(id.EndsWith(".exe",ci))return id.Equals(file,ci);
        return id.ToLowerInvariant() switch {
            "qqmusic" or "qq音乐" or "qq 音乐" or "qqmusic.qqmusic" or "tencent.qqmusic" or "com.tencent.qqmusic"=>file.Equals("QQMusic.exe",ci),
            "com.squirrel.spotify.spotify" or "spotify"=>file.Equals("Spotify.exe",ci),
            _=>file.Equals(id+".exe",ci)
        };
    }

    static bool ShortcutMatchesProcess(uint pid,string? source)
    {
        try{
            using var p=Process.GetProcessById((int)pid);
            string? path=p.MainModule?.FileName;
            if(path==null)return false;
            if(ShortcutPathMatches(source,path,null))return true;
            if(source==null||!source.Contains('!'))return false;
            uint size=256;
            var id=new StringBuilder((int)size);
            return GetApplicationUserModelId(p.SafeHandle,ref size,id)==0&&ShortcutPathMatches(source,path,id.ToString());
        }catch{return false;}
    }

    static WindowKey FindShortcutWindow(string? source)
    {
        var matches=new Dictionary<uint,bool>();
        WindowKey minimized=default,hidden=default;
        int hiddenCount=0;
        // Top-level windows on our own interactive desktop only. Ignore tooltips,
        // owned dialogs and windows on other virtual desktops. No UI text access.
        nint w=GetTopWindow(0);
        for(int i=0;i<1024&&w!=0;i++,w=GetWindow(w,2)){
            long ex=GetStyle(w,-20);
            if((ex&0x08000080)!=0||GetWindow(w,4)!=0)continue;
            bool visible=IsWindowVisible(w),iconic=IsIconic(w);
            if(!GetWindowRect(w,out var bounds))continue;
            int width=bounds.Right-bounds.Left,height=bounds.Bottom-bounds.Top;
            if(!visible){
                // Hidden transient widgets may share an executable with the
                // main window. Only consider one unambiguous application frame.
                long style=GetStyle(w,-16);
                if(width<440||height<260||((ex&0x40000)==0&&(style&0x000A0000)!=0x000A0000))continue;
            }else if(!iconic&&(width<220||height<135))continue;
            if(GetCloak(w,14,out var cloak,4)==0&&cloak!=0)continue;
            var key=WindowKey.Read(w);
            if(!key.Valid||key.ProcessId==Environment.ProcessId)continue;
            if(!matches.TryGetValue(key.ProcessId,out bool match))
                matches[key.ProcessId]=match=ShortcutMatchesProcess(key.ProcessId,source);
            if(!match)continue;
            if(!visible){hidden=key;hiddenCount++;}
            else if(iconic){if(!minimized.Valid)minimized=key;}
            else return key;
        }
        return minimized.Valid?minimized:hiddenCount==1?hidden:default;
    }
}
