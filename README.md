# 灵动岛 · Desktop Island v1.6.3

Windows 11 x64 的屏幕顶部桌面工具。悬停预览，单击展开，在音乐、天气、任务和常用工具之间切换。

## 修复长期运行时的句柄增长与 Codex 同步问题

- 修复定位指示与界面反复刷新时系统句柄持续增加的问题。任务栏重建后，定位箭头会重新核对使用状态。
- 切换 Codex 账号时，两块屏幕上的旧任务卡片、等待提示、完成光带和最近任务通知会一起清除。保留聊天和倒计时提醒。
- 额度按有效记录的时间更新。较旧的记录晚写入、两条记录之间有大段内容、记录时间略超前时，都能重新选出正确的五小时和周额度。

[本版下载](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.6.3) · [最新稳定版](https://github.com/KAMIK758/Desktop-Island/releases/latest) · [版本记录](CHANGELOG.md) · [项目主页](https://github.com/KAMIK758/Desktop-Island)

## 使用与构建

- 系统要求为 Windows 11 22H2（22621）或更新的 x64 系统。公开安装器由 GitHub Actions 从本标签构建。
- 下载 `Desktop-Island-win-x64.exe` 时请同时核对 `SHA256SUMS.txt` 和 `Install.zh-CN.txt`。自签名安装需要管理员确认，并向所有用户的 TrustedPeople 添加本次构建证书。参阅[安全说明](SECURITY.md)。
- 可安装 .NET 10 SDK 和 PowerShell 7，在源码根目录运行 `pwsh -File ./build.ps1 -PublishOnly`。详情见[构建指南](BUILDING.md)。
- 历史版本的功能、界面和权限可能有差异。请使用对应标签的代码排查问题。

[隐私与权限](PRIVACY.md) · [参与开发](CONTRIBUTING.md) · [第三方组件](THIRD_PARTY.md) · [GPL-3.0-only](LICENSE)

天气由 [Open-Meteo](https://open-meteo.com/) 提供，地名数据来自 [GeoNames](https://www.geonames.org/)。
