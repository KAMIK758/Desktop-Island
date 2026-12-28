using Windows.Media;
using Windows.Media.Control;
using Windows.UI.Notifications.Management;
using Island;
using State = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;
using Power = Island.WindowsBridge.Power;

static class Smoke
{
    static int passed;
    static void Assert(string label, bool ok)
    {
        if (!ok) throw new Exception("Failed: " + label);
        Console.WriteLine("PASS " + label);
        passed++;
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Contains("--isolated-media")) { MediaDemo.Run(true); return; }
        if (args.Contains("--media-demo")) { MediaDemo.Run(); return; }
        if (args.Contains("--notification-sources")) { NotificationProbe.Run(); return; }
        if (args.Contains("--notifications-test"))
        {
            NotificationRules(Assert);
            Console.WriteLine($"Passed {passed} notification assertions");
            return;
        }
        Assert("QQ", WindowsBridge.MessageSource("QQ", "QQ") == "QQ");
        Assert("QQ NT", WindowsBridge.MessageSource(@"C:\Sample\Tencent\QQNT.exe", "") == "QQ");
        Assert("WeChat", WindowsBridge.MessageSource(@"C:\Sample\Tencent\WeChat.exe", "") == "微信");
        Assert("WeiXin", WindowsBridge.MessageSource("Tencent.Weixin", "微信") == "微信");
        Assert("QQMusic not chat", WindowsBridge.MessageSource("QQMusic", "QQ音乐") == null);
        Assert("browser not chat", WindowsBridge.MessageSource("QQBrowser", "QQ浏览器") == null);
        Assert("other app skipped", WindowsBridge.MessageSource("sample", "hello") == null);
        Assert("one-field sender privacy", WindowsBridge.FormatMessage("微信", ["私信内容"]) == ("微信","私信内容"));
        Assert("two-field message", WindowsBridge.FormatMessage("QQ", ["演示用户", "测试正文"]) == ("QQ · 演示用户","测试正文"));
        Assert("multi-field", WindowsBridge.FormatMessage("QQ", ["演示用户", "第一行", "第二行"]) == ("QQ · 演示用户","第一行\n第二行"));
        Assert("all notification text",WindowsBridge.FormatMessage("微信",["微信","小林","1","2","3","4","5","6","7"])==("微信 · 小林","1\n2\n3\n4\n5\n6\n7"));
        Assert("blank message", WindowsBridge.FormatMessage("QQ", []) == ("QQ","收到新消息"));
        int Q(State state) => WindowsBridge.Priority(@"C:\Sample\QQMusic\QQMusic.exe", null, state);
        int Music(State state) => WindowsBridge.Priority("Sample", MediaPlaybackType.Music, state);
        Assert("QQ music first", Q(State.Playing) > Music(State.Playing));
        Assert("paused QQMusic behind other playing music", Q(State.Paused) < Music(State.Playing));
        Assert("non-music ignored", WindowsBridge.Priority("Sample", MediaPlaybackType.Video, State.Playing) < 0);
        Assert("unknown unclassified session ignored", WindowsBridge.Priority("Sample", null, State.Playing) < 0);
        Assert("closed session ignored", Q(State.Closed) < 0);
        Power battery = new() { Plugged = 0, Percent = 24 };
        Assert("plug", WindowsBridge.PowerNotice(battery, battery with { Plugged = 1 }) == "已接通电源 · 24%");
        Assert("unplug", WindowsBridge.PowerNotice(battery with { Plugged = 1 }, battery) == "已断开电源 · 24%");
        Assert("low battery", WindowsBridge.PowerNotice(battery, battery with { Percent = 20 }) == "电量低 · 20%");
        Assert("low battery not repeated", WindowsBridge.PowerNotice(battery with { Percent = 20 }, battery with { Percent = 19 }) == null);
        Assert("unknown percent suppressed", WindowsBridge.PowerNotice(battery with { Percent = 255 }, battery with { Percent = 18 }) == null);
        Assert("fully charged", WindowsBridge.PowerNotice(battery with { Plugged=1, Percent=99 }, battery with { Plugged=1, Percent=100 }) == "电池已充满");
        Assert("power API", WindowsBridge.GetSystemPowerStatus(out _));
        Task.Run(async () =>
        {
            using var reader = new WindowsBridge.MuteReader();
            bool valid = reader.Read(true, out var changed).HasValue;
            if (valid)
            {
                Assert("Core Audio baseline", changed);
                await Task.Delay(100);
                Assert("Core Audio same endpoint", reader.Read(true, out changed).HasValue && !changed);
                Assert("Core Audio cached", reader.Read(false, out _).HasValue);
            }
            else Console.WriteLine("No Core Audio default device");
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            Assert("SMTC access", manager != null);
            Console.WriteLine("SMTC sessions " + manager!.GetSessions().Count);
            // NO notification contents or clipboard calls in this test.
            try { Console.WriteLine("Notification access status only: " + UserNotificationListener.Current.GetAccessStatus()); }
            catch (Exception e) { Console.WriteLine("Unpackaged notification status HRESULT: " + e.HResult.ToString("X8")); }
        }).GetAwaiter().GetResult();
        Console.WriteLine($"Passed {passed} assertions");
    }

    static void NotificationRules(Action<string, bool> check)
    {
        const string family = "Tencent.WeChat_123456789abcd";
        check("Weixin 4", WindowsBridge.MessageSource(@"C:\Sample\Weixin\Weixin.exe", null) == "微信");
        check("legacy ID", WindowsBridge.MessageSource("com.tencent.WeChat", null) == "微信");
        check("Chinese desktop name", WindowsBridge.MessageSource(null, "微信（电脑版）") == "微信");
        check("English label", WindowsBridge.MessageSource(null, "WeChat for Windows") == "微信");
        check("package AUMID", WindowsBridge.MessageSource(family+"!App", null) == "微信");
        check("package family", WindowsBridge.MessageSource(null, null, family) == "微信");
        check("manifest alone", WindowsBridge.MessageSource(null, null, null, "Weixin") == "微信");
        check("Tencent package", WindowsBridge.MessageSource("TencentTechnologyShenzhenCo.Ltd.WeChat_123456789abcd!App", null) == "微信");
        check("QQ class", WindowsBridge.MessageSource("QQ", null) == "QQ");
        check("QQNT package", WindowsBridge.MessageSource(null, null, "Tencent.QQNT_123456789abcd") == "QQ");
        check("QQ Music excluded", WindowsBridge.MessageSource("QQ_Music!App", "QQ") == null);
        check("QQ Mail excluded", WindowsBridge.MessageSource("QQ.Mail", "QQ") == null);
        check("QQ Browser excluded", WindowsBridge.MessageSource("com.tencent.qqbrowser", "QQ") == null);
        check("mini-app excluded", WindowsBridge.MessageSource("WeChatAppEx.exe", "微信") == null);
        check("Share extension excluded", WindowsBridge.MessageSource("WeixinShare_123456789abcd!App", "微信") == null);
        check("WeCom excluded", WindowsBridge.MessageSource("WXWork.exe", "企业微信") == null);
        check("third-party tools excluded", WindowsBridge.MessageSource("WeChat_Helper", "微信助手") == null);
        check("unknown excluded", WindowsBridge.MessageSource(null, null) == null);
        check("no payload still visible", WindowsBridge.FormatMessage("微信", []) == ("微信", "收到新消息"));
        check("body can be hidden", WindowsBridge.FormatMessage("微信", ["演示内容"]) == ("微信", "演示内容"));
        check("authorization allowed", WindowsBridge.Describe(UserNotificationListenerAccessStatus.Allowed) == "已授权");
        check("authorization denied", WindowsBridge.Describe(UserNotificationListenerAccessStatus.Denied).StartsWith("已拒绝"));
        check("authorization not requested", WindowsBridge.Describe(UserNotificationListenerAccessStatus.Unspecified) == "未授权");
        var now = DateTimeOffset.UtcNow;
        var ledger = new WindowsBridge.NotificationLedger(now);
        check("no prelaunch backlog", !ledger.Candidate(1,now.AddMilliseconds(-1),now));
        check("unknown timestamp baseline", !ledger.Candidate(2,DateTimeOffset.MinValue,now));
        check("initial real-time delivery", ledger.Candidate(3,now.AddMilliseconds(200),now.AddMilliseconds(350)));
        ledger.Mark(3, now.AddMilliseconds(200));
        ledger.FinishScan();
        check("events polls deduplicated", !ledger.Candidate(3, now.AddMilliseconds(200), now.AddSeconds(2)));
        check("same id replacement", ledger.Candidate(3, now.AddMilliseconds(300), now.AddSeconds(1)));
        check("new id unknown timestamp", ledger.Candidate(4, DateTimeOffset.MinValue, now.AddSeconds(1)));
        check("baseline unknown timestamp remains suppressed", !ledger.Candidate(2,DateTimeOffset.MinValue,now));
        check("coarse sender clock", ledger.Candidate(5,now.AddMilliseconds(-850),now.AddSeconds(1)));
        check("read errors do not drop immediately", ledger.Candidate(6,now,now));
        ledger.Mark(6, now, true);
        check("retry incomplete metadata", ledger.Candidate(6,now,now.AddSeconds(1)));
        ledger.Mark(6, now, true);
        ledger.Mark(6, now, true);
        check("bounded retries", !ledger.Candidate(6,now,now.AddSeconds(3)));
        check("late stale ignored", !ledger.Candidate(7,now,now.AddSeconds(40)));
        var resumed = new WindowsBridge.NotificationLedger(now.AddMinutes(1));
        check("quiet backlog ignored", !resumed.Candidate(8,now.AddSeconds(59),now.AddMinutes(1)));
        check("new after quiet", resumed.Candidate(9,now.AddSeconds(61),now.AddSeconds(62)));
        using var test = new WindowsBridge();
        test.SetQuiet(true);
        check("quiet detail", test.NotificationDetail.Contains("勿扰"));
        test.SetQuiet(false);
        check("resume detail", !test.NotificationDetail.Contains("勿扰"));
    }
}
