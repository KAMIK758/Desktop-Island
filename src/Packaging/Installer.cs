// .NET Framework on Windows 11. No downloaded bootstrapper, no policy changes.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;

[assembly: AssemblyTitle("灵动岛安装程序")]
[assembly: AssemblyProduct("灵动岛")]
[assembly: AssemblyVersion("1.4.2.0")]

internal static class Installer
{
    internal static X509Certificate2 Certificate;
    internal const string Title = "安装或升级灵动岛";
    internal const string Family = "Local.DesktopIsland_9nkjm8d5jh05e";
    internal static readonly Version TargetVersion = Assembly.GetExecutingAssembly().GetName().Version;

    // Read only the current user's registration. No admin rights or access to application data.
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetPackagesByPackageFamily(string family, ref uint count, IntPtr names, ref uint length, IntPtr buffer);

    internal static Version InstalledVersion()
    {
        uint count = 0, length = 0;
        IntPtr names = IntPtr.Zero, buffer = IntPtr.Zero;
        try
        {
            int result = GetPackagesByPackageFamily(Family, ref count, names, ref length, buffer);
            if (result == 0 && count == 0) return new Version(0, 0);
            if (result != 122 || count == 0 || count > 1024 || length == 0 || length > 1048576) return null;
            names = Marshal.AllocHGlobal((int)count * IntPtr.Size);
            buffer = Marshal.AllocHGlobal((int)length * 2);
            if (GetPackagesByPackageFamily(Family, ref count, names, ref length, buffer) != 0) return null;
            Version found = null;
            for (int i = 0; i < count; i++)
            {
                var full = Marshal.PtrToStringUni(Marshal.ReadIntPtr(names, i * IntPtr.Size));
                var parts = full.Split('_');
                Version v;
                if (parts.Length == 5 && parts[0] + "_" + parts[4] == Family &&
                    parts[2] == "x64" && parts[3] == "" && Version.TryParse(parts[1], out v) &&
                    (found == null || v > found)) found = v;
            }
            return found;
        }
        finally
        {
            if (names != IntPtr.Zero) Marshal.FreeHGlobal(names);
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
        }
    }

    internal static bool IslandRunning()
    {
        try
        {
            System.Threading.Mutex mutex;
            if (!System.Threading.Mutex.TryOpenExisting(@"Local\DesktopIsland.107EA17C",
                System.Security.AccessControl.MutexRights.Synchronize, out mutex)) return false;
            mutex.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException) { return false; }
    }

    internal static Stream Resource(string name)
    {
        Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream == null) throw new InvalidDataException("缺少内嵌文件 " + name);
        return stream;
    }

    static string Hash(Stream contents)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(contents)).Replace("-", "");
    }

    static void Verify()
    {
        using (var stream = Resource("Island.cer"))
        using (var bytes = new MemoryStream())
        {
            stream.CopyTo(bytes);
            bytes.Position = 0;
            if (Hash(bytes) != Pinned.Certificate) throw new InvalidDataException("签名证书校验失败。");
            Certificate = new X509Certificate2(bytes.ToArray());
            if (Certificate.HasPrivateKey || Certificate.Subject != "CN=Desktop Island Local")
                throw new InvalidDataException("签名证书无效。");
        }
        var outer = new X509Certificate2(X509Certificate.CreateFromSignedFile(Application.ExecutablePath));
        if (!outer.Equals(Certificate)) throw new InvalidDataException("安装程序与安装包的签名证书不匹配。");
        using (var inner = Resource("Island.msix"))
        {
            if (Hash(inner) != Pinned.Package) throw new InvalidDataException("安装包 SHA-256 校验失败。");
            inner.Position = 0;
            using (var zip = new ZipArchive(inner, ZipArchiveMode.Read))
            {
                foreach (string path in new[]{"Island.exe","AppxManifest.xml","AppxBlockMap.xml","AppxSignature.p7x"})
                    if (zip.GetEntry(path) == null) throw new InvalidDataException("安装包缺少文件 " + path);
                using (var manifest = zip.GetEntry("AppxManifest.xml").Open())
                {
                    var doc = new XmlDocument { XmlResolver = null };
                    doc.Load(manifest);
                    var id = (XmlElement)doc.GetElementsByTagName("Identity")[0];
                    var app = (XmlElement)doc.GetElementsByTagName("Application")[0];
                    if (id == null || id.GetAttribute("Name") != "Local.DesktopIsland" ||
                        id.GetAttribute("Publisher") != Certificate.Subject || id.GetAttribute("ProcessorArchitecture") != "x64" ||
                        id.GetAttribute("Version") != TargetVersion.ToString() ||
                        app == null || app.GetAttribute("Id") != "Island" || app.GetAttribute("Executable") != "Island.exe")
                        throw new InvalidDataException("安装包身份或版本不匹配。");
                }
                using (var sig = zip.GetEntry("AppxSignature.p7x").Open())
                using (var data = new MemoryStream())
                {
                    if (sig.ReadByte() != 'P' || sig.ReadByte() != 'K' || sig.ReadByte() != 'C' || sig.ReadByte() != 'X')
                        throw new InvalidDataException("安装包签名格式错误。");
                    sig.CopyTo(data);
                    var cms = new SignedCms();
                    cms.Decode(data.ToArray());
                    if (cms.SignerInfos.Count != 1 || !Certificate.Equals(cms.SignerInfos[0].Certificate))
                        throw new InvalidDataException("安装包签名证书不匹配。");
                    cms.CheckSignature(true); // integrity only, no changes to Windows trust
                }
            }
        }
    }

    internal static bool Trusted()
    {
        using (var store = new X509Store(StoreName.TrustedPeople, StoreLocation.LocalMachine))
        {
            store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            foreach (var existing in store.Certificates)
                if (existing.Equals(Certificate) && Hash(new MemoryStream(existing.RawData)) == Pinned.Certificate) return true;
        }
        return false;
    }

    static int TrustDialog(bool remove)
    {
        if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("此步骤需要管理员权限。");
        string action = remove ? "从本机的“受信任人”移除此证书？" : "将此自签名证书加入本机的“受信任人”？";
        string body = remove ? "请先卸载使用此证书的灵动岛。此操作会影响本机所有用户对此签名的信任。"
            : "本机所有账户均会信任此证书签发的应用包。仅在确认安装程序来源可靠时继续。此操作不修改根证书库。";
        if (MessageBox.Show(action + "\n\n" + body + "\n\nDesktop Island Local\n证书 SHA-256\n" + Pinned.Certificate,
            "灵动岛 · 证书管理", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return 2;
        using (var store = new X509Store(StoreName.TrustedPeople, StoreLocation.LocalMachine))
        {
            store.Open(OpenFlags.ReadWrite | OpenFlags.OpenExistingOnly);
            if (remove)
            {
                if (Trusted()) store.Remove(Certificate);
            }
            else if (!Trusted()) store.Add(Certificate);
        }
        return Trusted() != remove ? 0 : 3;
    }

    internal static bool ChangeTrust(bool remove)
    {
        var info = new ProcessStartInfo(Application.ExecutablePath, remove ? "--remove-trust" : "--trust");
        info.WorkingDirectory = Environment.SystemDirectory;
        info.Verb = "runas";
        info.UseShellExecute = true;
        using (var elevated = Process.Start(info))
        {
            elevated.WaitForExit();
            return elevated.ExitCode == 0 && Trusted() != remove;
        }
    }

    internal static string Deploy()
    {
        if (!Trusted()) throw new InvalidOperationException("尚未信任此安装包的签名。");
        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
        Directory.CreateDirectory(directory);
        string name = Path.Combine(directory, "DesktopIsland-" + Guid.NewGuid().ToString("N") + ".msix");
        bool created = false;
        try
        {
            using (var source = Resource("Island.msix"))
            using (var target = new FileStream(name, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                source.CopyTo(target);
            }
            // Keep the validated file open against writes and replacements until Windows has deployed it.
            using (var locked = new FileStream(name, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (Hash(locked) != Pinned.Package) throw new InvalidDataException("临时安装包校验失败。");
                string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                string command =
                    "[Console]::OutputEncoding=[Text.Encoding]::UTF8; $ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue';" +
                    "try {Add-AppxPackage -Path $env:ISLAND_MSIX; " +
                    "$pkg=Get-AppxPackage -Name 'Local.DesktopIsland' | Where-Object PackageFamilyName -eq '" + Family + "' | Select-Object -First 1; " +
                    "if(!$pkg -or $pkg.Version -ne [version]'" + TargetVersion + "'){throw 'Installed package identity or version mismatch'}; Write-Output $pkg.PackageFamilyName} " +
                    "catch {Write-Output $_.Exception.Message; exit 1}";
                var opts = new ProcessStartInfo(ps, "-NoLogo -NoProfile -NonInteractive -Command \"" + command + "\"");
                opts.WorkingDirectory = Environment.SystemDirectory;
                opts.UseShellExecute = false;
                opts.CreateNoWindow = true;
                opts.RedirectStandardOutput = true;
                opts.RedirectStandardError = true;
                opts.StandardOutputEncoding = Encoding.UTF8;
                opts.StandardErrorEncoding = Encoding.UTF8;
                opts.EnvironmentVariables["ISLAND_MSIX"] = name;
                using (var proc = Process.Start(opts))
                {
                    var error = proc.StandardError.ReadToEndAsync();
                    string result = proc.StandardOutput.ReadToEnd().Trim();
                    proc.WaitForExit();
                    if (proc.ExitCode != 0)
                    {
                        string details = (result + Environment.NewLine + error.Result).Trim();
                        if (details.Length > 1400) details = details.Substring(0, 1400);
                        throw new InvalidOperationException("Windows 未完成安装。请退出已运行的灵动岛，确认 Windows 允许安装此应用后重试。\n\n" + details);
                    }
                    if (result != Family) throw new InvalidOperationException("未能确认升级结果，请在系统设置中检查已安装的版本。");
                    return Family;
                }
            }
        }
        finally
        {
            if (created) { try { File.Delete(name); } catch (IOException) {} catch (UnauthorizedAccessException) {} }
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        bool check = args.Length == 1 && args[0] == "--verify-only";
        try
        {
            Verify();
            if (check) return 0;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 1 && (args[0] == "--trust" || args[0] == "--remove-trust"))
                return TrustDialog(args[0] == "--remove-trust");
            if (args.Length != 0) return 4;
            if (Environment.OSVersion.Version.Build < 22621)
                throw new PlatformNotSupportedException("灵动岛需要 Windows 11 22H2（22621）或更高版本。");
            Application.Run(new InstallerWindow());
            return 0;
        }
        catch (Exception ex)
        {
            if (!check) MessageBox.Show(ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return ex is CryptographicException ? 5 : (ex is InvalidDataException ? 6 : 1);
        }
    }
}

internal sealed class InstallerWindow : Form
{
    readonly Button install = new Button();
    readonly Button remove = new Button();
    readonly Label status = new Label();
    readonly Version previous = Installer.InstalledVersion();
    bool busy;
    string family;
    internal InstallerWindow()
    {
        SuspendLayout();
        Text = Installer.Title;
        AutoScaleDimensions = new SizeF(96,96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(484,361);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        BackColor = Color.FromArgb(23,25,30);
        ForeColor = Color.White;
        Font = new Font("Microsoft YaHei UI", 10);
        var mint = Color.FromArgb(110,240,199);
        var muted = Color.FromArgb(196,201,211);
        var mark = new PictureBox { Bounds = new Rectangle(23,24,60,60), Image = Image.FromStream(Installer.Resource("Logo150.png")), SizeMode = PictureBoxSizeMode.Zoom };
        Controls.Add(mark);
        Controls.Add(new Label { Bounds = new Rectangle(94,21,352,38), Text = "灵动岛", Font = new Font(Font.FontFamily,19,FontStyle.Bold) });
        Controls.Add(new Label { Bounds = new Rectangle(96,60,350,25), Text = "Windows 11   /   x64     ·     " + Installer.TargetVersion.ToString(3) + "  离线安装", ForeColor = muted });
        Controls.Add(new Label { Bounds = new Rectangle(26,103,432,76), ForeColor = muted, Text =
            "本版使用新自签名证书。经管理员同意后加入本机的\n“受信任人”。所有账户都会信任该证书签发的应用包。\n旧证书会保留。请先核对新证书指纹。" });
        Controls.Add(new Label { Bounds = new Rectangle(26,182,428,21), ForeColor = muted, Text = "Desktop Island Local   ·   证书 SHA-256" });
        Controls.Add(new TextBox { Bounds = new Rectangle(29,207,425,22), BorderStyle = BorderStyle.None, BackColor = BackColor, ForeColor = mint,
            ReadOnly = true, TabStop = false, Font = new Font("Consolas",8.3f), Text = Pinned.Certificate });
        status.Bounds = new Rectangle(26,235,432,49);
        status.ForeColor = muted;
        Controls.Add(status);
        remove.Bounds = new Rectangle(23,300,142,38);
        remove.FlatStyle = FlatStyle.Flat;
        remove.FlatAppearance.BorderSize = 0;
        remove.Text = "移除此版本证书";
        remove.ForeColor = muted;
        remove.Click += async delegate { await RunStep(true); };
        Controls.Add(remove);
        install.Bounds = new Rectangle(306,299,151,40);
        install.FlatStyle = FlatStyle.Flat;
        install.FlatAppearance.BorderSize = 0;
        install.BackColor = mint;
        install.ForeColor = Color.FromArgb(13,29,25);
        install.UseVisualStyleBackColor = false;
        install.Font = new Font(Font.FontFamily,10,FontStyle.Bold);
        install.Click += async delegate { await RunStep(false); };
        Controls.Add(install);
        FormClosing += delegate(object sender, FormClosingEventArgs evt) { if (busy) evt.Cancel = true; };
        if (previous != null && previous >= Installer.TargetVersion) family = Installer.Family;
        UpdateActions();
        ResumeLayout(false);
        PerformLayout();
    }
    void UpdateActions()
    {
        bool trusted = Installer.Trusted();
        bool upgrade = previous != null && previous.Major > 0;
        install.Text = family != null ? "打开灵动岛" : (trusted ? "" : "信任并") + (upgrade ? "升级" : "安装");
        install.Enabled = !busy;
        remove.Visible = family == null && trusted && !busy;
        if (family != null)
            status.Text = previous != null && previous >= Installer.TargetVersion ?
                "已安装 " + previous.ToString(3) + "，无需重复安装。" :
                "安装完成。也可以在开始菜单搜索“灵动岛”。";
        else if (upgrade)
            status.Text = "已安装 " + previous.ToString(3) + "，升级将保留本地设置。\n请从托盘退出旧版，无需卸载。";
        else status.Text = previous == null ? "如已安装旧版，请从托盘退出后再继续。无需卸载。" :
            trusted ? "已信任证书。请先卸载应用再移除证书。" : "已验证内嵌安装包，可随时关闭以取消。";
    }
    async Task RunStep(bool deleting)
    {
        if (busy) return;
        if (family != null)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(family, @"^Local\.DesktopIsland_[a-z0-9]{13}$"))
                try { Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                                    @"shell:AppsFolder\" + family + "!Island"); } catch {}
            Close();
            return;
        }
        try
        {
            busy = true;
            UpdateActions();
            if (!deleting && Installer.IslandRunning())
            {
                MessageBox.Show(this, "请先在任务栏托盘右键灵动岛，选择“退出灵动岛”，再点击安装或升级。\n退出会清空暂存和最近通知。1.2 及更早版本的倒计时也会结束，原文件不受影响。",
                    Installer.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (deleting || !Installer.Trusted())
            {
                status.Text = "等待管理员确认…";
                if (!await Task.Run(() => Installer.ChangeTrust(deleting)) || deleting) return;
            }
            status.Text = "正在安装，请稍候…";
            family = await Task.Run(() => Installer.Deploy());
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            if (ex.NativeErrorCode != 1223) MessageBox.Show(this, ex.Message, Installer.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Installer.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { busy = false; UpdateActions(); }
    }
}
