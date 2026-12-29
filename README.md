<p align="center">
  <img src="docs/preview.svg" width="100%" alt="灵动岛 Desktop Island，在 Windows 屏幕顶部查看音乐、任务和天气。示意图使用虚构信息。">
</p>

<h1 align="center">灵动岛 · Desktop Island</h1>

<p align="center">
  <a href="https://github.com/KAMIK758/Desktop-Island/releases/latest"><strong>下载 Windows 版</strong></a> ·
  <a href="#快速上手">快速上手</a> ·
  <a href="CHANGELOG.md">30 个版本</a> ·
  <a href="BUILDING.md">从源码构建</a> ·
  <a href="#支持项目">支持项目</a>
</p>

灵动岛把常看的信息放在 Windows 11 屏幕顶端。听歌时看任务进度，切换窗口时留意下一条提醒，想操作时把鼠标移过去即可。

**Windows 11 x64**　·　**C# / WPF / .NET 10**　·　[GPL-3.0-only](LICENSE)

## 安装

1. 在[最新发布页](https://github.com/KAMIK758/Desktop-Island/releases/latest)下载 `Desktop-Island-win-x64.exe`、`SHA256SUMS.txt` 和 `Install.zh-CN.txt`。系统需要 Windows 11 22H2（22621）或更新版本，安装器自带运行时。
2. 在下载目录用 PowerShell 执行 `Get-FileHash .\Desktop-Island-win-x64.exe -Algorithm SHA256`，核对发布页和校验文件中的摘要。
3. 退出旧版，运行安装器，核对证书 SHA-256。安装后从开始菜单打开「灵动岛」。位置与通知授权可按需选择。

> [!IMPORTANT]
> 每次构建使用独立的自签名证书，Windows 可能显示未知发布者。确认安装后，证书会加入本地计算机的 **TrustedPeople**，影响所有账户。请先阅读[安全与卸载说明](SECURITY.md)。如果不想更改信任设置，可以[仅编译主程序](BUILDING.md)。

## 快速上手

| 想做什么 | 操作 |
| --- | --- |
| 看一眼状态 | 把指针移到岛上或正上方的屏幕顶边，停留约 100 毫秒。 |
| 切歌、暂停 | 预览时向下滚动进入播放器，直接点击控制键。播放软件需支持 Windows 媒体会话。 |
| 启动常用应用 | 在预览里向上滚动。应用列表可以自行编辑。 |
| 看更多信息 | 单击展开，再将指针停在天气行查看未来几小时的降水概率。移出面板约 1.5 秒后自动收回，按 Esc 可立即收回。 |
| 让出标题栏 | 在最大化窗口预览时按鼠标中键，在常驻摘要和细条之间切换。 |
| 临时中转文件 | 把文件拖到岛上，再拖到目标程序。暂存的是原文件路径，成功复制后自动移出列表。 |
| 截图 | 点预览天气行旁的截图键。各屏灵动岛会暂时隐藏，由 Windows 截图工具处理选区和保存。 |

## 常用功能

- **音乐和 Codex**　同时查看播放状态与任务摘要。存在有效数据时，常态优先显示 5 小时额度，预览可同时查看周额度。任务状态来自本地桌面记录，数据格式变化可能影响识别。
- **消息**　同一联系人连续消息合并，悬停暂停收回，点击可打开对应应用。微信或 QQ 没有提供正文时可能只显示新消息提示。智能双屏提醒默认关闭。
- **多显示器**　各屏独立适配缩放、位置、全屏与最大化状态。可以选择瀑布或胶囊外观。全屏时隐藏常驻界面，保留事件提醒。
- **设备状态**　麦克风、摄像头或定位正在使用时，右侧水滴会随状态展开。预览支持输入静音和摄像头设备开关。摄像头切换可能需要管理员权限，定位箭头只显示状态。
- **日常工具**　支持系统剪贴板历史、倒计时、喝水与久坐提醒、勿扰、最近通知和天气城市选择。

### 光带在提示什么

🟣 Codex 执行中　 🟠 等待你处理　 🟢 新消息　 🔵 任务完成　 🔴 倒计时结束　 🟡 喝水或活动

同时发生多个事件时，当前卡片决定光带颜色。短时提醒结束后，会回到仍然有效的状态。

从 [v1.6.1](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.6.1) 起，Codex 正常给出最终答复后，灵动岛会留出约 2 秒等候后续操作。若同一会话没有继续执行或排队，卡片会显示「Codex 任务完成」，天蓝色光带闪两次。纯文字回复也适用。等待确认、取消、失败或勿扰时不会发出完成提醒。

## 隐私

通知内容和任务名可能出现在共享屏幕上。天气查询会把保留一位小数的经纬度发送给 [Open-Meteo](https://open-meteo.com/)，城市搜索会发送输入的城市名。使用前请了解[数据来源与各项权限](PRIVACY.md)。

## 源码与版本

[全部发布](https://github.com/KAMIK758/Desktop-Island/releases) · [版本对照表](docs/versions.md) · [更新记录](CHANGELOG.md) · [开发指南](BUILDING.md) · [参与贡献](CONTRIBUTING.md)

仓库包含 v1.0.0 至 v1.6.0 的 29 份历史源码快照，以及从 v1.6.1 开始的后续更新。历史版本按顺序集中导入，提交时间记录整理时间。每个版本的公开安装包均由 GitHub 托管的 Windows 环境从对应标签独立构建。

项目使用 [GNU GPL 第 3 版](LICENSE)。第三方运行库、商标和天气服务各自的许可与条款见[第三方说明](THIRD_PARTY.md)。本项目为独立开发的桌面工具。

## 支持项目

如果灵动岛对你有帮助，欢迎点亮 Star、[反馈问题](https://github.com/KAMIK758/Desktop-Island/issues) 或提交改进。也可以通过支付宝自愿支持开发。所有功能均可免费使用。

<p align="center">
  <img src="docs/support.png" width="212" height="212" alt="使用支付宝扫码，自愿支持灵动岛项目">
  <br />
  <sub>支付宝扫码 · 请核对收款方后再确认</sub>
</p>
