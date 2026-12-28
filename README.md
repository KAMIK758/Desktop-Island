# 灵动岛 · Desktop Island v1.5.1

Windows 11 x64 的屏幕顶部桌面工具。悬停预览，单击展开，在音乐、天气、任务和常用工具之间切换。

## 增加定位使用提示

- Windows 提示定位活动时显示导航箭头，支持麦克风、摄像头、定位三项并排。
- 定位图标只展示状态。三项同时出现时水滴向右扩展，高度不变。

[本版下载](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.5.1) · [最新稳定版](https://github.com/KAMIK758/Desktop-Island/releases/latest) · [版本记录](CHANGELOG.md) · [项目主页](https://github.com/KAMIK758/Desktop-Island)

## 使用与构建

- 系统要求为 Windows 11 22H2（22621）或更新的 x64 系统。公开安装器由 GitHub Actions 从本标签构建。
- 下载 `Desktop-Island-win-x64.exe` 时请同时核对 `SHA256SUMS.txt` 和 `Install.zh-CN.txt`。自签名安装需要管理员确认，并向所有用户的 TrustedPeople 添加本次构建证书。参阅[安全说明](SECURITY.md)。
- 可安装 .NET 10 SDK 和 PowerShell 7，在源码根目录运行 `pwsh -File ./build.ps1 -PublishOnly`。详情见[构建指南](BUILDING.md)。
- 历史版本的功能、界面和权限可能有差异。请使用对应标签的代码排查问题。

[隐私与权限](PRIVACY.md) · [参与开发](CONTRIBUTING.md) · [第三方组件](THIRD_PARTY.md) · [GPL-3.0-only](LICENSE)

天气由 [Open-Meteo](https://open-meteo.com/) 提供，地名数据来自 [GeoNames](https://www.geonames.org/)。
