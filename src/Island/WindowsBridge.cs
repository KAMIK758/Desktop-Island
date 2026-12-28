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
    public string? LastMessageSource { get; private set; }

    readonly CancellationTokenSource _stop = new();
    readonly SemaphoreSlim _notificationWake = new(0, 1);
    Dispatcher? _ui;
    volatile bool _closed;
    volatile bool _quiet;
    long _resumeTicks;
    long _lastGrant;
    volatile string _notificationStatus = "未授权";
    volatile string _notificationDetail = "正在检查系统通知权限";
    bool _receivedWeChat;
    public string NotificationStatus => _notificationStatus;
    public string NotificationDetail => _quiet ? "勿扰中，系统通知监听已暂停" : _notificationDetail;

    public void Start(bool allowNotificationRead = true)
    {
        if (_ui != null || _closed) return;
        _ui = Dispatcher.CurrentDispatcher;
        _ = Task.Run(() => MusicLoop(_stop.Token));
        _ = Task.Run(() => SystemLoop(_stop.Token));
        var started = DateTimeOffset.UtcNow;
        if (allowNotificationRead) _ = Task.Run(() => NotificationLoop(started, _stop.Token));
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

    internal static string Describe(Access value) => value switch
    {
        Access.Allowed => "已授权",
        Access.Denied => "已拒绝，请在 Windows 设置中允许通知访问",
        _ => "未授权"
    };

    void AccessChanged(Access value)
    {
        _notificationStatus = Describe(value);
        _notificationDetail = value switch
        {
            Access.Allowed => "正在连接 Windows 通知中心",
            Access.Denied => "Windows 已拒绝通知访问",
            _ => "开启访问后才能读取系统通知"
        };
    }

    void NotificationFailure(Exception error)
    {
        if (error is UnauthorizedAccessException || error.HResult == unchecked((int)0x80070005))
        {
            AccessChanged(Access.Denied);
            return;
        }
        _notificationStatus = "通知监听暂不可用";
        _notificationDetail = $"读取失败 0x{error.HResult:X8} · 自动重试";
    }

    public async Task<string> EnableNotificationsAsync()
    {
        try
        {
            var result = await Listener.Current.RequestAccessAsync().AsTask(_stop.Token);
            if (result == Access.Allowed) Interlocked.Exchange(ref _lastGrant, DateTimeOffset.UtcNow.UtcTicks);
            AccessChanged(result);
        }
        catch (Exception ex) { NotificationFailure(ex); }
        Signal(_notificationWake);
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

    // Only IDs and creation timestamps are retained. The same Windows notification
    // can be observed via an event, a poll and an application rebind.
    internal sealed class NotificationLedger(DateTimeOffset opened)
    {
        readonly Dictionary<(uint, long), byte> _seen = new();
        readonly Queue<(uint, long)> _order = new();
        bool _baseline;
        public void FinishScan() => _baseline = true;

        public bool Candidate(uint id, DateTimeOffset created, DateTimeOffset now)
        {
            var key = (id, created.UtcTicks);
            if (_seen.TryGetValue(key, out var state) && state == byte.MaxValue) return false;
            // A few Win32 senders omit the timestamp. Baseline these on the first
            // successful snapshot, then accept new IDs even without an origin.
            bool missing = created.Year <= 1970;
            if (opened > now) opened = now;
            // After the baseline, allow senders that truncate CreationTime to seconds.
            var lower = _baseline ? opened.AddSeconds(-1) : opened;
            bool valid = missing ? _baseline :
                created >= lower && created >= now.AddSeconds(-20) && created <= now.AddSeconds(2);
            if (!valid) Mark(id, created);
            return valid;
        }

        public void Mark(uint id, DateTimeOffset created, bool metadataUnavailable = false)
        {
            var key = (id, created.UtcTicks);
            if (!_seen.TryGetValue(key, out var attempts))
            {
                if (_order.Count >= 2048) _seen.Remove(_order.Dequeue());
                _order.Enqueue(key);
            }
            // An in-flight toast can briefly have no readable AppInfo. Give it
            // another two polls, then stop reopening that notification.
            _seen[key] = metadataUnavailable && attempts < 2 ? (byte)(attempts + 1) : byte.MaxValue;
        }
    }

    async Task NotificationLoop(DateTimeOffset started, CancellationToken token)
    {
        var ledger = new NotificationLedger(started);
        long resume = 0;
        bool waitForPermission = false;
        long previousGrant = 0;
        while (!token.IsCancellationRequested)
        {
            Listener? listener = null;
            bool subscribed = false;
            try
            {
                listener = Listener.Current;
                var access = listener.GetAccessStatus();
                AccessChanged(access);
                if (access == Access.Allowed)
                {
                    if (waitForPermission)
                    {
                        long grant = Interlocked.Read(ref _lastGrant);
                        ledger = new NotificationLedger(grant > previousGrant ?
                            new DateTimeOffset(grant, TimeSpan.Zero) : DateTimeOffset.UtcNow);
                        waitForPermission = false;
                    }
                    try { listener.NotificationChanged += NewNotification; subscribed = true; } catch { }
                    while (!token.IsCancellationRequested)
                    {
                        access = listener.GetAccessStatus();
                        if (access != Access.Allowed) { AccessChanged(access); break; }
                        if (_quiet)
                        {
                            await _notificationWake.WaitAsync(3000, token);
                            continue;
                        }

                        if (resume != Interlocked.Read(ref _resumeTicks))
                        {
                            resume = Interlocked.Read(ref _resumeTicks);
                            ledger = new NotificationLedger(new DateTimeOffset(resume, TimeSpan.Zero));
                        }

                        // Snapshot immediately. Desktop shells often reject the change
                        // subscription with ERROR_NOT_FOUND. Polling remains available.
                        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
                        limit.CancelAfter(4000);
                        var all = await listener.GetNotificationsAsync(NotificationKinds.Toast).AsTask(limit.Token);
                        if (_quiet || resume != Interlocked.Read(ref _resumeTicks)) continue;
                        var now = DateTimeOffset.UtcNow;
                        var fresh = new List<(UserNotification Entry, uint Id, DateTimeOffset Time)>();
                        foreach (var entry in all)
                        {
                            try
                            {
                                var time = entry.CreationTime;
                                var id = entry.Id;
                                if (ledger.Candidate(id, time, now)) fresh.Add((entry, id, time));
                            }
                            catch { } // Removed between enumeration and access.
                        }
                        ledger.FinishScan();
                        // The merged preview should be the newest member of the batch.
                        var logos = new Dictionary<string, ImageSource?>();
                        foreach (var (entry, id, time) in fresh.OrderBy(x => x.Time))
                        {
                            if (_quiet || token.IsCancellationRequested || resume != Interlocked.Read(ref _resumeTicks)) break;
                            var source = SourceOf(entry, out var available);
                            ledger.Mark(id, time, !available);
                            if (source == null) continue;
                            if (listener.GetAccessStatus() != Access.Allowed) break;
                            if (source == "微信") _receivedWeChat = true;
                            // No text is touched before a recognized app is selected.
                            var (title, body) = ReadMessage(source, entry);
                            if (!logos.TryGetValue(source, out var icon))
                            {
                                try
                                {
                                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                                    deadline.CancelAfter(200);
                                    var logo = entry.AppInfo.DisplayInfo.GetLogo(new Windows.Foundation.Size(48,48));
                                    icon = await ReadCover(logo, deadline.Token, 48);
                                }
                                catch { } // Traditional desktop programs can have no packaged logo.
                                logos[source] = icon;
                            }
                            var generation = resume;
                            Post(() =>
                            {
                                if (_quiet || generation != Interlocked.Read(ref _resumeTicks) ||
                                    _notificationStatus != "已授权") return;
                                LastMessageSource = source;
                                LastMessageIcon = icon;
                                try { Message?.Invoke(title, body); }
                                finally { LastMessageIcon = null; LastMessageSource = null; }
                            });
                        }
                        var method = subscribed ? "系统事件" : "快速轮询";
                        _notificationDetail = method + (_receivedWeChat ? " · 已收到微信系统通知" : " · 尚未收到微信系统通知");
                        await _notificationWake.WaitAsync(subscribed ? 1600 : 650, token);
                    }
                }
                // Permission was not granted. Do not replay the backlog after a later grant.
                waitForPermission = true;
                previousGrant = Interlocked.Read(ref _lastGrant);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                NotificationFailure(ex);
                if (_notificationStatus.StartsWith("已拒绝"))
                {
                    waitForPermission = true;
                    previousGrant = Interlocked.Read(ref _lastGrant);
                }
            }
            finally
            {
                if (subscribed && listener != null)
                    try { listener.NotificationChanged -= NewNotification; } catch { }
            }
            try { await _notificationWake.WaitAsync(2500, token); }
            catch (OperationCanceledException) { break; }
        }
    }

    static string? SourceOf(UserNotification entry, out bool available)
    {
        string? appId = null, name = null, family = null, id = null;
        try
        {
            var info = entry.AppInfo;
            try { appId = info.AppUserModelId; } catch { }
            try { name = info.DisplayInfo.DisplayName; } catch { }
            try { family = info.PackageFamilyName; } catch { }
            try { id = info.Id; } catch { }
        }
        catch { }
        available = !string.IsNullOrWhiteSpace(appId) || !string.IsNullOrWhiteSpace(name)
            || !string.IsNullOrWhiteSpace(family) || !string.IsNullOrWhiteSpace(id);
        return MessageSource(appId, name, family, id);
    }

    static (string Title, string Body) ReadMessage(string source, UserNotification entry)
    {
        try
        {
            var visual = entry.Notification.Visual;
            NotificationBinding? generic = null;
            try { generic = visual.GetBinding(KnownNotificationBindings.ToastGeneric); } catch { }
            var best = (Title: source, Body: "收到新消息");
            foreach (var binding in visual.Bindings.Prepend(generic))
            {
                if (binding == null) continue;
                try
                {
                    var result = FormatMessage(source, binding.GetTextElements().Select(item => item.Text));
                    if (result.Body != "收到新消息" && (best.Body == "收到新消息" || result.Body.Length > best.Body.Length))
                        best = result;
                }
                catch { }
            }
            return best;
        }
        catch { } // Source was confirmed. Missing or nonstandard text still merits a generic alert.
        return (source, "收到新消息");
    }

    // Match exact application identifiers or constrained publisher/product pairs.
    // A toast title is never an identity: QQ Music and browser toasts stay excluded.
    internal static string? MessageSource(string? appId, string? displayName,
        string? packageFamily = null, string? packageApp = null)
    {
        static string Normalize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            string s = Path.GetFileName(value.Trim().Trim('"')).ToLowerInvariant();
            return s.Replace(" ", "").Replace("（", "(").Replace("）", ")");
        }
        static string? Identify(string value)
        {
            // Packaged AUMIDs use <package-name>_<publisher>!<manifest-id>.
            int bang = value.IndexOf('!');
            var app = bang < 0 ? value : value[..bang];
            int sep = app.LastIndexOf('_');
            if (sep > 0 && (bang >= 0 || app.Length - sep == 14)) app = app[..sep];
            if (app.EndsWith(".exe", StringComparison.Ordinal)) app = app[..^4];
            string[] publishers = ["com.tencent.", "tencent.", "tencenttechnologyshenzhenco.ltd.", "tencenttechnologyshenzhenco.ltd"];
            if (app is "com.tencent.mm" or "com.tencent.xin") return "微信";
            foreach (var publisher in publishers)
                if (app.StartsWith(publisher, StringComparison.Ordinal))
                {
                    app = app[publisher.Length..];
                    break;
                }
            return app switch
            {
                "weixin" or "wechat" or "wechatpc" or "weixinpc" or "wechatwin" or "weixinwin"
                    or "wechatdesktop" or "weixindesktop" or "wechatforwindows" or "weixinforwindows"
                    or "tencentwechat" or "tencentweixin" or "微信" or "微信电脑版" or "微信(电脑版)"
                    or "微信windows版" or "微信forwindows" or "微信(wechat)" or "微信(weixin)" => "微信",
                "qq" or "qqnt" or "qqpc" or "qqdesktop" or "qqforwindows" or "qq(nt)" or "tencentqq"
                    or "腾讯qq" or "qq电脑版" or "qq(电脑版)" or "qqwindows版" => "QQ",
                _ => null
            };
        }
        var app = Normalize(appId);
        var family = Normalize(packageFamily);
        var manifest = Normalize(packageApp);
        var name = Normalize(displayName);
        foreach (var value in new[] { app, family, manifest, name })
        {
            var candidate = value.Replace("_", "").Replace("-", "").Replace(".", "");
            if (candidate.Contains("qqmusic") || candidate.Contains("qqbrowser") || candidate.Contains("qqmail")
                || candidate.Contains("qq音乐") || candidate.Contains("qq浏览器") || candidate.Contains("qq邮箱")
                || candidate.Contains("weixinshare") || candidate.Contains("wechatshare") || candidate.Contains("wechatappex")
                || candidate.Contains("wechatwork") || candidate.Contains("wxwork") || candidate.Contains("wecom")
                || candidate.Contains("企业微信")) return null;
        }
        return Identify(app) ?? Identify(family) ?? Identify(manifest) ?? Identify(name);
    }

    internal static (string Title, string Body) FormatMessage(string app, IEnumerable<string> fields)
    {
        var parts = fields.Select(t => t?.Trim()).Where(t => !string.IsNullOrEmpty(t)).ToList();
        while (parts.Count > 1 && (parts[0] == app || app == "微信" && parts[0] is "WeChat" or "Weixin"))
            parts.RemoveAt(0);
        if (parts.Count == 0) return (app, "收到新消息");
        // Never expose a single-field notification as a title when previews are disabled.
        if (parts.Count == 1) return (app, parts[0] == app ? "收到新消息" : parts[0]!);
        return ($"{app} · {parts[0]}", string.Join("\n", parts.Skip(1)));
    }
}
