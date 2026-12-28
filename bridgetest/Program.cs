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
        if (args.Contains("--media-demo")) { MediaDemo.Run(); return; }
        Assert("QQ", WindowsBridge.MessageSource("QQ", "QQ") == "QQ");
        Assert("QQ NT", WindowsBridge.MessageSource(@"C:\Sample\Tencent\QQNT.exe", "") == "QQ");
        Assert("WeChat", WindowsBridge.MessageSource(@"C:\Sample\Tencent\WeChat.exe", "") == "微信");
        Assert("WeiXin", WindowsBridge.MessageSource("Tencent.Weixin", "微信") == "微信");
        Assert("QQMusic not chat", WindowsBridge.MessageSource("QQMusic", "QQ音乐") == null);
        Assert("browser not chat", WindowsBridge.MessageSource("QQBrowser", "QQ浏览器") == null);
        Assert("other app skipped", WindowsBridge.MessageSource("sample", "hello") == null);
        Assert("one-field sender privacy", WindowsBridge.FormatMessage("微信", ["私信内容"]) == ("微信","私信内容"));
        Assert("two-field message", WindowsBridge.FormatMessage("QQ", ["演示用户", "测试正文"]) == ("QQ · 演示用户","测试正文"));
        Assert("multi-field", WindowsBridge.FormatMessage("QQ", ["演示用户", "第一行", "第二行"]) == ("QQ · 演示用户","第一行 第二行"));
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
}
