using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Island;

// Read-only. Never requests permission, touches toast text or examines window captions.
internal static class NotificationProbe
{
    internal static void Run()
    {
        foreach (string name in new[] { "Weixin", "WeChat", "QQ" })
        {
            var pids = new HashSet<uint>();
            var known = new HashSet<string>();
            foreach (var proc in Process.GetProcessesByName(name))
            {
                using (proc)
                {
                    pids.Add((uint)proc.Id);
                    var handle = OpenProcess(0x1000, false, (uint)proc.Id);
                    if (handle == 0) continue;
                    try
                    {
                        var buffer = new StringBuilder(256);
                        uint size = (uint)buffer.Capacity;
                        if (GetApplicationUserModelId(handle, ref size, buffer) == 0)
                            known.Add(SafeId(buffer.ToString()));
                    }
                    finally { CloseHandle(handle); }
                }
            }
            if (pids.Count == 0) continue;
            EnumWindows((window, _) =>
            {
                GetWindowThreadProcessId(window, out var pid);
                if (!pids.Contains(pid)) return true;
                var guid = typeof(PropertyStore).GUID;
                if (SHGetPropertyStoreForWindow(window, ref guid, out var store) != 0) return true;
                var key = new PropertyKey { Format = Guid.Parse("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id=5 };
                try
                {
                    if (store.GetValue(ref key, out var value) == 0)
                    {
                        try
                        {
                            if (value.Type == 31 && value.String != 0 &&
                                Marshal.PtrToStringUni(value.String) is { Length: > 0 } id)
                                    known.Add(SafeId(id));
                        }
                        finally { PropVariantClear(ref value); }
                    }
                }
                finally { Marshal.ReleaseComObject(store); }
                return true;
            }, 0);
            Console.WriteLine(name + " explicit AppUserModelID: " + (known.Count == 0 ? "(none)" : string.Join(", ", known)));
        }
        Task.Run(InspectAsync).GetAwaiter().GetResult();
    }

    static string SafeId(string id)
    {
        var file = Path.GetFileName(id);
        return file.Length <= 50 && file.All(c => char.IsAsciiLetter(c) || " ._!-".Contains(c)) &&
            new[] {"wechat","weixin","qq","tencent"}.Any(term=>file.Contains(term,StringComparison.OrdinalIgnoreCase))
            ? file : "(other id suppressed)";
    }

    static async Task InspectAsync()
    {
        static void Changed(UserNotificationListener sender, UserNotificationChangedEventArgs args) { }
        try
        {
            var listener = UserNotificationListener.Current;
            var status = listener.GetAccessStatus();
            Console.WriteLine("Notification access in probe only: " + status);
            if (status != UserNotificationListenerAccessStatus.Allowed) return;
            try
            {
                listener.NotificationChanged += Changed;
                listener.NotificationChanged -= Changed;
                Console.WriteLine("Event subscription available");
            }
            catch (Exception e) { Console.WriteLine("Subscription HRESULT: " + e.HResult.ToString("X8")); }
            var all = await listener.GetNotificationsAsync(NotificationKinds.Toast);
            int wechat = 0, qq = 0, missing = 0;
            var known = new HashSet<string>();
            foreach (var item in all)
            {
                try
                {
                    var info = item.AppInfo;
                    string? id = null, label = null, family = null, manifest = null;
                    try { id = info.AppUserModelId; } catch { }
                    try { label = info.DisplayInfo.DisplayName; } catch { }
                    try { family = info.PackageFamilyName; } catch { }
                    try { manifest = info.Id; } catch { }
                    if (string.IsNullOrWhiteSpace(id) && string.IsNullOrWhiteSpace(label)
                        && string.IsNullOrWhiteSpace(family) && string.IsNullOrWhiteSpace(manifest)) missing++;
                    var source = WindowsBridge.MessageSource(id, label, family, manifest);
                    if (source == "微信") wechat++;
                    if (source == "QQ") qq++;
                    if (source != null && !string.IsNullOrWhiteSpace(id)) known.Add(SafeId(id));
                }
                catch { missing++; }
            }
            Console.WriteLine($"Toast centers: total={all.Count}, WeChat={wechat}, QQ={qq}, no-source={missing}");
            if (known.Count > 0) Console.WriteLine("Target IDs: " + string.Join(", ", known));
        }
        catch (Exception e) { Console.WriteLine("Notification access HRESULT: " + e.HResult.ToString("X8")); }
    }

    [StructLayout(LayoutKind.Sequential)] struct PropertyKey { internal Guid Format; internal uint Id; }
    [StructLayout(LayoutKind.Explicit, Size=24)] struct Variant { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public nint String; }
    delegate bool WindowCallback(nint hwnd, nint parameter);
    [DllImport("user32")] static extern bool EnumWindows(WindowCallback callback, nint p);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("kernel32")] static extern nint OpenProcess(uint what, bool inherit, uint pid);
    [DllImport("kernel32")] static extern bool CloseHandle(nint process);
    [DllImport("kernel32", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern int GetApplicationUserModelId(nint process, ref uint size, StringBuilder result);
    [DllImport("shell32")] static extern int SHGetPropertyStoreForWindow(nint hwnd, ref Guid iid, out PropertyStore store);
    [DllImport("ole32")] static extern int PropVariantClear(ref Variant v);

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface PropertyStore
    {
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int GetAt(uint i, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out Variant value);
    }
}
