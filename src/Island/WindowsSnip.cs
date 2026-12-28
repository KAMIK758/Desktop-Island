using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Windows.System;
using Forms=System.Windows.Forms;

namespace Island;

// Windows owns the capture UI and the resulting image. In particular, neither
// clipboard changes nor the lifetime of the editor tell us when snipping ends.
internal sealed class SnipWatch
{
    long? missingSince;
    internal bool Seen {get;private set;}
    internal bool Wait(long elapsed,bool visible){
        if(visible){Seen=true;missingSince=null;return true;}
        // Allow for a cold start. Once on screen, a selection has no timeout.
        // Ignore short gaps while Windows changes snipping modes or monitors.
        if(!Seen)return elapsed<4500;
        missingSince??=elapsed;
        return elapsed-missingSince.Value<105;
    }
}

internal partial class Notch
{
    const string SnippingFamily="Microsoft.ScreenSketch_8wekyb3d8bbwe";
    [DllImport("dwmapi.dll")]static extern int DwmFlush();
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="FindWindowExW",ExactSpelling=true)]
    static extern nint FindSnipWindow(nint parent,nint after,string name,string? title);

    static bool SnippingOverlayVisible(){
        // Recent builds create a single root across the virtual desktop and
        // a XAML surface per monitor. The root need not be the foreground HWND.
        nint root=0;
        for(int i=0;i<12;i++){
            root=FindSnipWindow(0,root,"SnipOverlayRootWindow",null);
            if(root==0)break;
            if(IsWindowVisible(root)&&!IsIconic(root)&&
                (GetCloak(root,14,out var cloak,4)!=0||cloak==0))return true;
        }
        // Older Windows versions can expose only a foreground clipping host.
        // A normal editor (including a maximized one) must not hold the islands.
        var active=GetForegroundWindow();
        if(active==0||!IsWindowVisible(active)||IsIconic(active)||IsZoomed(active)||
            !GetWindowRect(active,out var box))return false;
        var bounds=Forms.Screen.FromHandle(active).Bounds;
        if(box.Left>bounds.Left||box.Top>bounds.Top||box.Right<bounds.Right||box.Bottom<bounds.Bottom)return false;
        GetWindowThreadProcessId(active,out uint pid);
        try{
            using var process=Process.GetProcessById((int)pid);
            if(process.ProcessName=="ScreenClippingHost")return true;
            if(process.ProcessName is not ("SnippingTool" or "SnippingToolHost"))return false;
            var name=new StringBuilder(120);
            GetClassName(active,name,name.Capacity);
            return name.ToString() is "XamlWindow" or "SnipOverlayRootWindow" or "ScreenClippingHost";
        }catch(ArgumentException){return false;}
        catch(InvalidOperationException){return false;}
        catch(System.ComponentModel.Win32Exception){return false;}
    }

    static Task<bool> LaunchWindowsTool(nint owner,Uri uri,string family,CancellationToken stop){
        var options=new LauncherOptions{
            TargetApplicationPackageFamilyName=family,DisplayApplicationPicker=false
        };
        WinRT.Interop.InitializeWithWindow.Initialize(options,owner);
        DwmFlush();
        stop.ThrowIfCancellationRequested();
        return Launcher.LaunchUriAsync(uri,options).AsTask(stop);
    }

    async Task<bool> StartWindowsSnip(nint owner,CancellationToken stop){
        // The plain Windows snipping command gives the same interactive
        // clipboard flow as Win+Shift+S. We don't request an app result, a
        // file-access token, a forced save or an image of the user's desktop.
        var uri=new Uri("ms-screenclip:");
        var launch=test?snipTest!(uri,SnippingFamily):LaunchWindowsTool(owner,uri,SnippingFamily,stop);
        var watch=new SnipWatch();
        long start=Now;
        // Watch from the first instant, even if the launcher returns after
        // the user already dismissed the snipping toolbar.
        while(true){
            stop.ThrowIfCancellationRequested();
            if(launch.IsCompleted&&!await launch)return false;
            long elapsed=Now-start;
            if(!watch.Wait(elapsed,test?snipOverlayTest!():SnippingOverlayVisible())){
                if(watch.Seen||launch.IsCompleted)return true;
                return await launch.WaitAsync(TimeSpan.FromSeconds(3),stop);
            }
            await Task.Delay(watch.Seen?40:24,stop);
        }
    }
}
