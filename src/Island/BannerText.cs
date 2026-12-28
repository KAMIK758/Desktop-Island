using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace Island;

internal partial class Notch
{
    [DllImport("user32.dll")]static extern bool PrintWindow(nint hwnd,nint hdc,uint flags);
    [DllImport("user32.dll")]static extern bool IsWindow(nint hwnd);
    readonly SemaphoreSlim readerGate=new(1,1);
    sealed record BannerInfo(nint Window,uint Process,int Width,int Height,string Class);
    sealed record BannerResult(string Title,string Body,string Method);
    static BannerInfo? IdentifyBanner(nint hwnd,uint pid){
        if(hwnd==0||pid==0||!IsWindow(hwnd)||hwnd==GetForegroundWindow()||!IsWindowVisible(hwnd)||IsIconic(hwnd))return null;
        GetWindowThreadProcessId(hwnd,out var current);
        if(pid!=current||!GetWindowRect(hwnd,out var r))return null;
        var cls=new StringBuilder(120);GetClassName(hwnd,cls,cls.Capacity);
        int w=r.Right-r.Left,h=r.Bottom-r.Top;
        var work=Forms.Screen.FromHandle(hwnd).WorkingArea;
        var factor=Math.Max(1,GetDpiForWindow(hwnd)/96d);
        long flags=GetStyle(hwnd,-20),style=GetStyle(hwnd,-16);
        // A chat window, settings dialog, tray or interactive tool window must never be a capture source.
        if((style&0x40000000)!=0||w is <150 or >1800||h is <32 or >750)return null;
        var name=cls.ToString();
        if(name.StartsWith("Qt",StringComparison.Ordinal)&&(style&0x00C40000)!=0)return null;
        if(!BannerCandidate(name,flags,w/factor,h/factor,(work.Right-r.Right)/factor,
            (work.Bottom-r.Bottom)/factor,(r.Top-work.Top)/factor))return null;
        return new(hwnd,pid,w,h,name);
    }
    static string[] TextElements(BannerInfo target){
        try{
            var root=AutomationElement.FromHandle(target.Window);
            if(root.Current.ProcessId!=target.Process)return [];
            var bounds=root.Current.BoundingRectangle;
            var texts=root.FindAll(TreeScope.Descendants,new PropertyCondition(
                AutomationElement.ControlTypeProperty,ControlType.Text));
            var fields=new List<string>();
            foreach(AutomationElement text in texts){
                var view=text.Current;
                if(view.IsOffscreen||view.ProcessId!=target.Process||view.IsPassword||
                    view.BoundingRectangle.IsEmpty||!view.BoundingRectangle.IntersectsWith(bounds))continue;
                if(!string.IsNullOrWhiteSpace(view.Name))fields.Add(view.Name);
            }
            return fields.ToArray();
        }catch{return [];}
    }
    static BannerResult? ParseBanner(IEnumerable<string> lines,string method){
        var fields=lines.Select(line=>line.Trim()).Where(t=>t.Length>0&&
            t is not ("微信" or "WeChat" or "Weixin" or "关闭" or "回复" or "标为已读" or "查看" or "打开微信" or "刚刚" or "×")
            &&!Regex.IsMatch(t,@"^\d{1,2}:\d{2}$")).ToArray();
        if(fields.Length==0)return null;
        var (title,body)=WindowsBridge.FormatMessage("微信",fields);
        if(NoDetails(body))return null;
        return new(title,body,method);
    }
    static async Task<string[]> Recognize(Drawing.Bitmap bmp,CancellationToken token){
        var lang=OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(l=>l.LanguageTag.StartsWith("zh-Hans"));
        var ocr=lang==null?OcrEngine.TryCreateFromUserProfileLanguages():OcrEngine.TryCreateFromLanguage(lang);
        if(ocr==null)return [];
        int w=bmp.Width,h=bmp.Height;
        using var writer=new DataWriter();
        var data=bmp.LockBits(new Drawing.Rectangle(0,0,w,h),Drawing.Imaging.ImageLockMode.ReadOnly,Drawing.Imaging.PixelFormat.Format32bppRgb);
        try{
            byte[] bytes=new byte[4*w*h];
            try{
                for(int y=0;y<h;y++)Marshal.Copy(data.Scan0+y*data.Stride,bytes,y*w*4,w*4);
                writer.WriteBytes(bytes);
            }finally{Array.Clear(bytes);}
        }finally{bmp.UnlockBits(data);}
        using var bitmap=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Bgra8,w,h,BitmapAlphaMode.Ignore);
        var result=await ocr.RecognizeAsync(bitmap).AsTask(token);
        return result.Lines.Select(l=>Regex.Replace(l.Text,@"(?<=[\p{IsCJKUnifiedIdeographs}])\s+(?=[\p{IsCJKUnifiedIdeographs}])","")).ToArray();
    }
    static Drawing.Bitmap? RenderBanner(BannerInfo target,uint flags){
        var bmp=new Drawing.Bitmap(target.Width,target.Height,Drawing.Imaging.PixelFormat.Format32bppRgb);
        try{
            using var graphics=Drawing.Graphics.FromImage(bmp);
            var dc=graphics.GetHdc();
            try{
                // Print just this verified popup, never the screen or the windows behind it.
                if(PrintWindow(target.Window,dc,flags))return bmp;
            }finally{graphics.ReleaseHdc(dc);}
        }catch{}
        bmp.Dispose();return null;
    }
    bool CanReadBanner=>CanFallback&&prefs.Body&&prefs.BannerText;
    async Task<BannerResult?> ReadBanner(BannerInfo target,int generation){
        if(!CanReadBanner||test||!chatApps.TryGetValue(ChatApp.WeChat,out var app)||!readerGate.Wait(0))return null;
        var work=Task.Run(async ()=>{
            bool StillValid()=>generation==pendingGeneration&&CanReadBanner&&
                app.Matches(target.Process)&&IdentifyBanner(target.Window,target.Process)==target;
            try{
                if(!StillValid())return null;
                var fields=TextElements(target);
                if(!StillValid())return null;
                var result=ParseBanner(fields,"弹窗文字");
                if(result!=null&&result.Title!="微信")return result;
                // Some windows paint a blank surface for PW_RENDERFULLCONTENT. Prefer normal
                // painting and retry with a client-only surface if no text could be recovered.
                using var timeout=new CancellationTokenSource(950);
                foreach(uint flags in new uint[]{0,3}){
                    if(!StillValid()||timeout.IsCancellationRequested)return null;
                    using var bmp=RenderBanner(target,flags);
                    if(bmp==null)continue;
                    if(!StillValid())return null;
                    var ocr=ParseBanner(await Recognize(bmp,timeout.Token),"弹窗识别");
                    if(!StillValid())return null;
                    if(ocr!=null)return result==null||ocr.Title!="微信"?ocr:result;
                }
                return result;
            }catch{return null;}
            finally{readerGate.Release();}
        });
        try{return await work.WaitAsync(TimeSpan.FromMilliseconds(1100));}
        catch{return null;}
    }
}
