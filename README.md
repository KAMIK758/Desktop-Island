# 灵动岛 · Desktop Island v1.6.4

Windows 11 x64 的屏幕顶部桌面工具。悬停预览，单击展开，在音乐、天气、任务和常用工具之间切换。

## 修复悬停展开时 Codex 额度文字短暂模糊

- 常态、悬停预览和点击展开时，Codex 主额度保持同一字号。过渡中只绘制一份文字，按所在屏幕的物理像素对齐，减少“本周剩余”和百分比的重影。
- 预览中途点击或移开鼠标时，文字从当前位置和亮度继续过渡。音乐与 Codex 同时显示时也适用。保留原有的悬停延迟、开合回弹和数字滚动。
- 新增额度笔画与文字清晰度回归测试，覆盖胶囊和瀑布两种外观、双屏缩放以及快速反向操作。详见[构建指南](BUILDING.md#检查额度文字清晰度)。

[本版下载](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.6.4) · [最新稳定版](https://github.com/KAMIK758/Desktop-Island/releases/latest) · [版本记录](CHANGELOG.md) · [项目主页](https://github.com/KAMIK758/Desktop-Island)

## 使用与构建

- 系统要求为 Windows 11 22H2（22621）或更新的 x64 系统。公开安装器由 GitHub Actions 从本标签构建。
- 下载 `Desktop-Island-win-x64.exe` 时请同时核对 `SHA256SUMS.txt` 和 `Install.zh-CN.txt`。自签名安装需要管理员确认，并向所有用户的 TrustedPeople 添加本次构建证书。参阅[安全说明](SECURITY.md)。
- 可安装 .NET 10 SDK 和 PowerShell 7，在源码根目录运行 `pwsh -File ./build.ps1 -PublishOnly`。详情见[构建指南](BUILDING.md)。
- 历史版本的功能、界面和权限可能有差异。请使用对应标签的代码排查问题。

[隐私与权限](PRIVACY.md) · [参与开发](CONTRIBUTING.md) · [第三方组件](THIRD_PARTY.md) · [GPL-3.0-only](LICENSE)

天气由 [Open-Meteo](https://open-meteo.com/) 提供，地名数据来自 [GeoNames](https://www.geonames.org/)。
