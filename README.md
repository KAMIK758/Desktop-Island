# 灵动岛 · Desktop Island v1.6.2

Windows 11 x64 的屏幕顶部桌面工具。悬停预览，单击展开，在音乐、天气、任务和常用工具之间切换。

## 同步 Codex 后台任务的最新额度

- 主会话没有新回复时，灵动岛也会从同一账号、同一用户的子任务和后台会话中读取额度。按记录时间更新五小时和周额度，跳过过期记录。
- 后台活动只影响额度。任务列表、等待操作和完成提醒仍只跟踪主会话，切换账号后会清空旧缓存。

[本版下载](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.6.2) · [最新稳定版](https://github.com/KAMIK758/Desktop-Island/releases/latest) · [版本记录](CHANGELOG.md) · [项目主页](https://github.com/KAMIK758/Desktop-Island)

## 使用与构建

- 系统要求为 Windows 11 22H2（22621）或更新的 x64 系统。公开安装器由 GitHub Actions 从本标签构建。
- 下载 `Desktop-Island-win-x64.exe` 时请同时核对 `SHA256SUMS.txt` 和 `Install.zh-CN.txt`。自签名安装需要管理员确认，并向所有用户的 TrustedPeople 添加本次构建证书。参阅[安全说明](SECURITY.md)。
- 可安装 .NET 10 SDK 和 PowerShell 7，在源码根目录运行 `pwsh -File ./build.ps1 -PublishOnly`。详情见[构建指南](BUILDING.md)。
- 历史版本的功能、界面和权限可能有差异。请使用对应标签的代码排查问题。

[隐私与权限](PRIVACY.md) · [参与开发](CONTRIBUTING.md) · [第三方组件](THIRD_PARTY.md) · [GPL-3.0-only](LICENSE)

天气由 [Open-Meteo](https://open-meteo.com/) 提供，地名数据来自 [GeoNames](https://www.geonames.org/)。
