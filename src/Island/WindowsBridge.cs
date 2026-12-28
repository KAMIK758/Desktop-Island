using System.Windows.Media;
using System.Windows.Threading;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;
using Clipboard = Windows.ApplicationModel.DataTransfer.Clipboard;
using Listener = Windows.UI.Notifications.Management.UserNotificationListener;
using Access = Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus;

namespace Island;

/// <summary>Real Windows signals. Call Start and explicit access requests from the WPF UI thread.</summary>
internal sealed partial class WindowsBridge : IDisposable
{
    public event Action<MediaInfo?>? MusicChanged;
    public event Action<string>? SystemNotice;
    public event Action<string, string>? Message;
    // Available to the UI dispatcher only within the current Message callback.
    public ImageSource? LastMessageIcon { get; private set; }

    readonly CancellationTokenSource _stop = new();
    readonly SemaphoreSlim _notificationWake = new(0, 1);
    Dispatcher? _ui;
    volatile bool _closed;
    volatile bool _quiet;
    long _resumeTicks;
    volatile string _notificationStatus = "未授权";
    public string NotificationStatus => _notificationStatus;

    public void Start(bool allowNotificationRead = true)
    {
        if (_ui != null || _closed) return;
        _ui = Dispatcher.CurrentDispatcher;
        _ = Task.Run(() => MusicLoop(_stop.Token));
        _ = Task.Run(() => SystemLoop(_stop.Token));
        if (allowNotificationRead) _ = Task.Run(() => NotificationLoop(_stop.Token));
    }

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        _stop.Cancel();
    }

    public void SetQuiet(bool value)
    {
        if (_quiet == value) return;
        if (!value) Interlocked.Exchange(ref _resumeTicks, DateTimeOffset.UtcNow.UtcTicks);
        _quiet = value;
        Signal(_notificationWake);
    }

    void Post(Action notify)
    {
        if (_closed || _ui == null || _ui.HasShutdownStarted) return;
        _ui.BeginInvoke(DispatcherPriority.Normal, new Action(() => { if (!_closed) notify(); }));
    }

    static void Signal(SemaphoreSlim wake)
    {
        if (wake.CurrentCount != 0) return;
        try { wake.Release(); } catch (SemaphoreFullException) { }
    }

    public async Task<(string Status, string[] Items)> ReadClipboardAsync()
    {
        const string denied = "无权读取剪贴板，请检查 Windows 隐私设置。";
        const string disabled = "历史记录未开启，按 Win + V 启用。";
        try
        {
            // No ContentChanged handler and no private clipboard database. Text leaves
            // this method unchanged so that pasting preserves indentation and line breaks.
            var history = await Clipboard.GetHistoryItemsAsync().AsTask(_stop.Token);
            if (history.Status == ClipboardHistoryItemsResultStatus.AccessDenied) return (denied, []);
            if (history.Status == ClipboardHistoryItemsResultStatus.ClipboardHistoryDisabled) return (disabled, []);
            if (history.Status != ClipboardHistoryItemsResultStatus.Success) return ("暂时无法读取历史记录。", []);
            var list = new List<string>();
            bool unavailable = false;
            foreach (var item in history.Items)
            {
                if (_closed) break;
                try
                {
                    var content = item.Content;
                    if (!content.Contains(StandardDataFormats.Text)) continue;
                    var text = await content.GetTextAsync().AsTask(_stop.Token);
                    if (!string.IsNullOrEmpty(text)) list.Add(text);
                }
                catch { unavailable = true; } // Another app may have cleared one item.
            }
            if (list.Count != 0) return ("", list.ToArray());
            if (unavailable) return ("记录已更改，请重新打开。", []);
            return (history.Items.Count == 0 ? "剪贴板历史为空。" : "暂无文本记录。", []);
        }
        catch (UnauthorizedAccessException) { return (denied, []); }
        catch { return ("读取失败，请在灵动岛获得焦点后重试。", []); }
    }

    static string Describe(Access value) => value switch
    {
        Access.Allowed => "已授权",
        Access.Denied => "已拒绝，请在 Windows 设置中允许通知访问",
        _ => "未授权"
    };

    public async Task<string> EnableNotificationsAsync()
    {
        try
        {
            var result = await Listener.Current.RequestAccessAsync().AsTask(_stop.Token);
            _notificationStatus = Describe(result);
            Signal(_notificationWake);
        }
        catch (UnauthorizedAccessException) { _notificationStatus = Describe(Access.Denied); }
        catch { _notificationStatus = "通知授权不可用，请使用安装版"; }
        return _notificationStatus;
    }

    // Desktop apps may receive ERROR_NOT_FOUND when subscribing to NotificationChanged.
    // Keep a low-frequency reconciliation path and use shorter polling on those machines.
    void NewNotification(Listener sender, UserNotificationChangedEventArgs args)
    {
        try
        {
            if (!_closed && args.ChangeKind == UserNotificationChangedKind.Added)
                Signal(_notificationWake);
        }
        catch { }
    }

    async Task NotificationLoop(CancellationToken token)
    {
        var recent = new HashSet<(uint Id, DateTimeOffset Created)>();
        while (!token.IsCancellationRequested)
        {
            int retry = 8000;
            Listener? listener = null;
            bool subscribed = false;
            try
            {
                listener = Listener.Current;
                var access = listener.GetAccessStatus();
                _notificationStatus = Describe(access);
                if (access == Access.Allowed)
                {
                    // Never replay the action center's backlog when launched or reauthorized.
                    var since = DateTimeOffset.UtcNow;
                    try { listener.NotificationChanged += NewNotification; subscribed = true; } catch { }
                    while (!token.IsCancellationRequested)
                    {
                        await _notificationWake.WaitAsync(subscribed ? 4000 : 1200, token);
                        access = listener.GetAccessStatus();
                        if (access != Access.Allowed)
                        {
                            _notificationStatus = Describe(access);
                            break;
                        }
                        if (_quiet) continue;
                        var all = await listener.GetNotificationsAsync(NotificationKinds.Toast).AsTask(token);
                        if (_quiet) continue;
                        var now = DateTimeOffset.UtcNow;
                        var cutoff = now.AddSeconds(-6);
                        if (since > now) since = now; // A user corrected the system clock.
                        if (cutoff < since) cutoff = since;
                        recent.RemoveWhere(x => x.Created < cutoff);
                        var fresh = new List<(UserNotification Entry, DateTimeOffset Time)>();
                        foreach (var entry in all)
                        {
                            try
                            {
                                var time = entry.CreationTime;
                                if (time < cutoff || time > now || time.UtcTicks <= Interlocked.Read(ref _resumeTicks)
                                    || !recent.Add((entry.Id, time))) continue;
                                fresh.Add((entry, time));
                            }
                            catch { } // May already have been removed.
                        }
                        // The island merges bursts and keeps the newest preview.
                        foreach (var (entry, time) in fresh.OrderBy(x => x.Time))
                        {
                            if (_quiet || token.IsCancellationRequested) break;
                            try
                            {
                                var info = entry.AppInfo;
                                string? id = null, label = null;
                                try { id = info.AppUserModelId; } catch { }
                                try { label = info.DisplayInfo.DisplayName; } catch { }
                                var source = MessageSource(id, label);
                                if (source == null || listener.GetAccessStatus() != Access.Allowed) continue;
                                // Only inspect the text of current QQ / WeChat messages.
                                var visual = entry.Notification.Visual;
                                var binding = visual.GetBinding(KnownNotificationBindings.ToastGeneric)
                                    ?? visual.Bindings.FirstOrDefault();
                                if (binding == null) continue;
                                var (title, body) = FormatMessage(source, binding.GetTextElements().Select(x => x.Text));
                                ImageSource? icon = null;
                                try
                                {
                                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
                                    limit.CancelAfter(500);
                                    var logo = info.DisplayInfo.GetLogo(new Windows.Foundation.Size(48,48));
                                    icon = await ReadCover(logo, limit.Token, 48);
                                }
                                catch { } // Some classic Win32 programs expose no icon.
                                Post(() =>
                                {
                                    if (_quiet || time.UtcTicks <= Interlocked.Read(ref _resumeTicks)) return;
                                    LastMessageIcon = icon;
                                    try { Message?.Invoke(title, body); }
                                    finally { LastMessageIcon = null; }
                                });
                            }
                            catch { } // An app may remove its own toast at any time.
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch
            {
                _notificationStatus = "通知监听暂不可用";
                retry = 15000;
            }
            finally
            {
                if (subscribed && listener != null)
                    try { listener.NotificationChanged -= NewNotification; } catch { }
            }
            try { await _notificationWake.WaitAsync(retry, token); }
            catch (OperationCanceledException) { break; }
        }
    }

    internal static string? MessageSource(string? appId, string? displayName)
    {
        var name = displayName?.Trim().ToLowerInvariant();
        var id = Path.GetFileName(appId ?? "").Trim().ToLowerInvariant();
        if (id.Contains("qqmusic") || id.Contains("qqbrowser") || id.Contains("qqmail")) return null;
        if (name is "微信" or "wechat" or "weixin" or "微信电脑版" or "微信（电脑版）" ||
            id is "weixin" or "wechat" or "weixin.exe" or "wechat.exe" or "tencent.wechat" or "tencent.weixin" ||
            id.StartsWith("tencent.wechat_", StringComparison.Ordinal) ||
            id.StartsWith("tencent.weixin_", StringComparison.Ordinal)) return "微信";
        if (name is "qq" or "qqnt" or "腾讯qq" or "qq (nt)" or "qq电脑版" ||
            id is "qq" or "qq.exe" or "qqnt" or "qqnt.exe" or "com.tencent.qq" or "tencent.qq" or "tencent.qqnt" ||
            id.StartsWith("tencent.qq_", StringComparison.Ordinal)) return "QQ";
        return null;
    }

    internal static (string Title, string Body) FormatMessage(string app, IEnumerable<string> fields)
    {
        var parts = fields.Select(t => t?.Trim()).Where(t => !string.IsNullOrEmpty(t)).Take(5).ToArray();
        if (parts.Length == 0) return (app, "收到新消息");
        // A single field may contain the entire message. Keep it out of the title so
        // disabling previews also hides such messages.
        if (parts.Length == 1) return (app, parts[0] == app ? "收到新消息" : parts[0]!);
        string title = parts[0] == app ? app : $"{app} · {parts[0]}";
        return (title, string.Join(" ", parts.Skip(1)));
    }
}
