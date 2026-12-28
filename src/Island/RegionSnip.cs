using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;
using Wpf=System.Windows;

namespace Island;

// The app is PerMonitorV2. One frozen bitmap and one unscaled native canvas
// avoid per-monitor DIP rounding for drags which cross the display seam.
internal sealed class RegionSnip
{
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    [DllImport("user32.dll")] static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint hwnd,nint dc);
    [DllImport("gdi32.dll",SetLastError=true)]
    static extern bool BitBlt(nint dst,int dx,int dy,int width,int height,nint source,int sx,int sy,uint operation);

    SnipSurface? active;
    bool cancelled;
    internal void Cancel(){
        cancelled=true;
        active?.CancelSelection();
    }
    internal async Task Run(){
        var desktop=Forms.SystemInformation.VirtualScreen;
        Wpf.DataObject data;
        using(var frame=CaptureDesktop(desktop)){
            if(cancelled)return;
            var rect=Select(frame,desktop);
            if(cancelled||rect.IsEmpty)return;
            data=ImageData(frame,rect);
        }
        if(!cancelled)await Copy(data);
    }
    internal Rectangle Select(Bitmap frame,Rectangle desktop){
        using var overlay=new SnipSurface(frame,desktop);
        active=overlay;
        try{
            var result=overlay.ShowDialog();
            if(overlay.StartupError is {} error)throw error;
            return result==Forms.DialogResult.OK?overlay.Selection:Rectangle.Empty;
        }
        finally{active=null;}
    }
    static Bitmap CaptureDesktop(Rectangle desktop){
        Marshal.ThrowExceptionForHR(DwmFlush());
        var pixels=new Bitmap(desktop.Width,desktop.Height,PixelFormat.Format32bppRgb);
        try{
            using var graphics=Graphics.FromImage(pixels);
            var screen=GetDC(0);
            if(screen==0)throw new InvalidOperationException();
            try{
                var target=graphics.GetHdc();
                try{
                    // Include layered windows. The island is already hidden.
                    if(!BitBlt(target,0,0,desktop.Width,desktop.Height,screen,desktop.Left,desktop.Top,0x40CC0020))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                }finally{graphics.ReleaseHdc(target);}
            }finally{ReleaseDC(0,screen);}
            return pixels;
        }catch{pixels.Dispose();throw;}
    }
    internal static Rectangle Crop(Rectangle desktop,Point a,Point b){
        int left=Math.Max(desktop.Left,Math.Min(a.X,b.X)),top=Math.Max(desktop.Top,Math.Min(a.Y,b.Y));
        int right=Math.Min(desktop.Right,Math.Max(a.X,b.X)),bottom=Math.Min(desktop.Bottom,Math.Max(a.Y,b.Y));
        if(left>=right||top>=bottom)return Rectangle.Empty;
        return new(left-desktop.Left,top-desktop.Top,right-left,bottom-top);
    }
    internal static Wpf.DataObject ImageData(Bitmap frame,Rectangle crop){
        // Copy only the unannotated crop. The top byte of GDI screen pixels
        // is padding, not alpha. Interpret them as opaque before encoding.
        using var part=frame.Clone(crop,PixelFormat.Format32bppRgb);
        var bits=part.LockBits(new Rectangle(Point.Empty,part.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        BitmapSource image;
        try{
            image=BitmapSource.Create(part.Width,part.Height,96,96,System.Windows.Media.PixelFormats.Bgr32,
                null,bits.Scan0,checked(bits.Stride*part.Height),bits.Stride);
            image.Freeze();
        }finally{part.UnlockBits(bits);}
        var png=new MemoryStream();
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        encoder.Save(png);png.Position=0;
        var data=new Wpf.DataObject();
        data.SetImage(image);
        data.SetData("PNG",png,false);
        return data;
    }
    internal static async Task Copy(Wpf.DataObject data){
        for(int attempt=0;;attempt++){
            try{
                Wpf.Clipboard.SetDataObject(data,true);
                return;
            }catch(COMException)when(attempt<2){await Task.Delay(55);}
        }
    }
}

internal sealed class SnipSurface : Forms.Form
{
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int w,int h,uint flags);
    readonly Bitmap frame;
    readonly Rectangle desktop;
    readonly SolidBrush shade=new(Color.FromArgb(101,5,9,15));
    readonly Pen edge=new(Color.FromArgb(102,235,210),2);
    Point? anchor;
    bool prepared,ending;
    internal Rectangle Selection{get;private set;}
    internal Exception? StartupError{get;private set;}

    internal SnipSurface(Bitmap frame,Rectangle desktop){
        this.frame=frame;this.desktop=desktop;
        AutoScaleMode=Forms.AutoScaleMode.None;
        FormBorderStyle=Forms.FormBorderStyle.None;
        StartPosition=Forms.FormStartPosition.Manual;
        ShowInTaskbar=false;
        TopMost=true;
        Cursor=Forms.Cursors.Cross;
        SetStyle(Forms.ControlStyles.UserPaint|Forms.ControlStyles.AllPaintingInWmPaint|Forms.ControlStyles.Opaque,true);
        Bounds=desktop;
    }
    protected override void OnLoad(EventArgs e){
        base.OnLoad(e);
        // A DPI negotiation may have changed bounds during handle creation.
        // Never accept a shifted or scaled overlay.
        if(!SetWindowPos(Handle,-1,desktop.X,desktop.Y,desktop.Width,desktop.Height,0x10))
            StartupError=new Win32Exception(Marshal.GetLastWin32Error());
        else if(ClientSize!=frame.Size||PointToScreen(Point.Empty)!=desktop.Location||
                Forms.SystemInformation.VirtualScreen!=desktop)
            StartupError=new InvalidOperationException("截屏画布与屏幕范围不一致");
        // Report failures outside the WinForms event pump, so no platform
        // exception dialog can leave the desktop covered.
        if(StartupError!=null){CancelSelection();return;}
        prepared=true;
    }
    protected override void OnPaint(Forms.PaintEventArgs e){
        var g=e.Graphics;
        var area=Rectangle.Intersect(ClientRectangle,e.ClipRectangle);
        if(area.IsEmpty)return;
        g.DrawImage(frame,area,area,GraphicsUnit.Pixel);
        if(Selection.IsEmpty){g.FillRectangle(shade,area);return;}
        var saved=g.Save();
        g.ExcludeClip(Selection);
        g.FillRectangle(shade,area);
        g.Restore(saved);
        g.DrawRectangle(edge,Selection);
    }
    static Rectangle Padded(Rectangle rect)=>rect.IsEmpty?rect:Rectangle.Inflate(rect,3,3);
    Point Absolute(Forms.MouseEventArgs e)=>new(e.X+desktop.Left,e.Y+desktop.Top);
    void UpdateSelection(Point cursor){
        if(anchor is not {} start)return;
        // Allow a drag right to the physical last pixel to reach the
        // exclusive edge of the desktop even while the cursor is clamped.
        if(cursor.X==desktop.Right-1&&cursor.X>start.X)cursor.X++;
        else if(start.X==desktop.Right-1&&cursor.X<start.X)start.X++;
        if(cursor.Y==desktop.Bottom-1&&cursor.Y>start.Y)cursor.Y++;
        else if(start.Y==desktop.Bottom-1&&cursor.Y<start.Y)start.Y++;
        var next=RegionSnip.Crop(desktop,start,cursor);
        if(next==Selection)return;
        var old=Selection;
        Selection=next;
        // Update only changed pixels and the two outlines, not both screens.
        using var dirty=new Region(Padded(old));
        dirty.Union(Padded(next));
        var common=Rectangle.Intersect(old,next);
        if(common.Width>6&&common.Height>6)dirty.Exclude(Rectangle.Inflate(common,-3,-3));
        Invalidate(dirty);
    }
    protected override void OnMouseDown(Forms.MouseEventArgs e){
        if(e.Button==Forms.MouseButtons.Right){CancelSelection();return;}
        if(e.Button!=Forms.MouseButtons.Left||ending||anchor!=null)return;
        anchor=Absolute(e);
        Capture=true;
    }
    protected override void OnMouseMove(Forms.MouseEventArgs e){
        if(anchor!=null)UpdateSelection(Absolute(e));
    }
    protected override void OnMouseUp(Forms.MouseEventArgs e){
        if(e.Button!=Forms.MouseButtons.Left||anchor==null)return;
        UpdateSelection(Absolute(e));
        Finish(!Selection.IsEmpty);
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
        base.OnMouseCaptureChanged(e);
        if(anchor!=null&&!Capture)CancelSelection();
    }
    protected override bool ProcessCmdKey(ref Forms.Message msg,Forms.Keys key){
        if(key==Forms.Keys.Escape){CancelSelection();return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
    protected override void OnDeactivate(EventArgs e){
        base.OnDeactivate(e);
        if(prepared)CancelSelection();
    }
    protected override void WndProc(ref Forms.Message msg){
        if(prepared&&(msg.Msg==0x7e||msg.Msg==0x2e0)){CancelSelection();return;}
        base.WndProc(ref msg);
    }
    internal void CancelSelection()=>Finish(false);
    void Finish(bool accept){
        if(ending)return;
        ending=true;anchor=null;Capture=false;
        if(!accept)Selection=Rectangle.Empty;
        DialogResult=accept?Forms.DialogResult.OK:Forms.DialogResult.Cancel;
    }
    protected override void Dispose(bool disposing){
        if(disposing){shade.Dispose();edge.Dispose();}
        base.Dispose(disposing);
    }
}
