# 从源码构建

## 环境

- Windows 11 x64，内部版本 22621 或更新。
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) 与 [PowerShell 7](https://github.com/PowerShell/PowerShell/releases)，建议使用最新稳定补丁版本。
- 首次还原需要访问 NuGet。打包脚本还会下载固定版本的微软 Windows SDK BuildTools 并验证包摘要和工具签名。

请在对应标签的源码根目录打开 PowerShell 7。只想阅读或修改界面时，可以先单独编译主程序。

```powershell
dotnet build ./src/Island/Island.csproj -c Release
pwsh -NoProfile -File ./build.ps1 -PublishOnly
```

第二条命令生成独立的 win-x64 目录，并输出实际位置。直接运行其中的 Island.exe 不需要导入打包证书。依赖 MSIX 身份的系统功能可能受限。测试前请从托盘退出另一个正在运行的版本。

## 运行测试

```powershell
dotnet run --project ./codextest/CodexTest.csproj -c Release
dotnet build ./bridgetest/BridgeTest.csproj -c Release
dotnet build ./nativetest/NativeTest.csproj -c Release
```

第一条命令默认使用测试数据。另两条仅编译集成测试工具。请先阅读对应目录下的 `Program.cs` 再运行桌面测试。部分模式会操作窗口、系统媒体、通知、设备或读取本地会话状态，适合独立的测试账户。不要上传含个人信息的输出。

### 历史版的合成测试

旧标签的测试会连续写入等长的临时会话文件。文件系统可能把两次写入标为同一时刻，使缓存读取到前一条测试数据。从 v1.6.1 开始，标签内自带 `codextest/FixtureClock.cs`，每次合成写入都使用不同的文件时间。发布流程直接运行这套测试。对更早的标签，流程只在临时测试副本中补充这个辅助类，保留原有断言、应用源码和安装脚本。

需要在本地复现时，准备一份单独解压的历史版源码。在主分支根目录运行以下命令，将示例相对路径换成该源码的位置。临时测试目录会留在历史源码副本里。

```powershell
./.github/scripts/Test-Archive.ps1 -Source ../Desktop-Island-1.6.0
```

### 检查额度文字清晰度

从 v1.6.4 起，可以在开启系统动画、使用常规对比度的 Windows 桌面运行下面的测试。程序在当前各屏幕上创建隐藏窗口，使用虚构任务和额度。测试只渲染自己的窗口，不截取真实桌面，也不接管鼠标。

```powershell
dotnet build ./src/Island/Island.csproj -c Release -o ./publish/test-app
dotnet build ./nativetest/NativeTest.csproj -c Release -o ./publish/test-tools
$target = (Resolve-Path ./publish/test-app/Island.dll).Path
$runner = (Resolve-Path ./publish/test-tools/NativeTest.exe).Path
foreach ($mode in 'quota-ink','clarity','handoff') {
    $dir = New-Item -ItemType Directory -Path "./publish/check-$mode" -Force
    Push-Location $dir.FullName
    try {
        & $runner $target "--rhythm-$mode"
        if ($LASTEXITCODE) { throw "检查未通过 $mode" }
    } finally { Pop-Location }
}
```

- `quota-ink` 以每块屏幕上的常态额度为基准，检查过渡中的笔画、字号、像素对齐和亮度。测试含周额度、五小时与周额度同显、音乐与 Codex 共存等场景。
- `clarity` 检查标题、额度、歌曲和天气文字在预览开合时是否出现叠字、缩放或残留。
- `handoff` 检查快速移入、移出时的亮度连续性及点击范围。

各组结果分别保存在 `publish/check-*/native-reports/check.log`。如需查看模拟画面，可先在当前 PowerShell 会话设置 `$env:ISLAND_TEST_PREVIEW_FRAMES = '1'`，前两组测试会在对应的报告目录输出 PNG 样本。

### 检查账号切换和定位指示

v1.6.3 增加隔离测试。在 Windows 桌面从仓库根目录执行以下命令。测试会创建临时窗口和本地测试报告，使用虚构的账户、任务、通知和任务栏，不会请求位置坐标。

```powershell
dotnet build ./src/Island/Island.csproj -c Release -o ./publish/test-app
$target = (Resolve-Path ./publish/test-app/Island.dll).Path
dotnet run --project ./nativetest/NativeTest.csproj -c Release -- $target --signals
dotnet run --project ./nativetest/NativeTest.csproj -c Release -- $target --location-replay
dotnet run --project ./nativetest/NativeTest.csproj -c Release -- $target --location-lifetime
```

最后一项持续约两分钟。它在任务栏图标变化和双屏额度更新期间比较预热后与末段各 15 次采样的句柄中位数，同时核对任务栏重连、无关图标干扰和释放后的行为。请逐项运行，并在下一次运行前保留需要的 `native-reports/check.log`。

## 构建本地安装程序

```powershell
pwsh -NoProfile -File ./build.ps1
```

脚本从干净的发布目录创建自包含程序，生成 MSIX 并进行签名，校验文件后运行安装器的 `--verify-only`。这一步不会安装应用或导入信任。Windows 自带的 .NET Framework 编译器用于生成安装引导程序。

- `dist/Desktop-Island-win-x64.exe` 是自包含的安装器。
- `dist/Install.zh-CN.txt` 记录该次构建的校验值、证书信息与卸载步骤。
- `packaging/` 为中间目录。仅在构建时需要的一次性私钥在签名后清理，构建被强行终止时请检查是否有残留。不要提交或打包整个工作目录。

每次签名都会改变文件摘要。可重复执行构建步骤，不保证两次生成的安装包逐字节相同。手动安装前请先看[证书和系统影响](SECURITY.md)。

## 版本与来源

每个 `vX.Y.Z` 对应一份独立历史源码快照，按语义版本顺序整理后集中导入。提交时间代表公开整理时间。各版沿用对应应用实现，重写了发布说明和构建输出，清理了本地路径、测试样本、旧签名记录等，并在适用的版本换用原创助手图形。打包所需的发布目录、用户偏好、个人图标和真实使用记录均不在源码中。公开安装器由 GitHub 的临时 Windows 环境从对应标签构建。

维护者可在主分支查看 [发布工作流](https://github.com/KAMIK758/Desktop-Island/tree/main/.github/workflows)。设计变更请同时更新应用项目、应用清单及安装程序中的版本。
