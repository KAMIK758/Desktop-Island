# 安全说明

推荐使用最新稳定版本。历史标签供学习与回归，可能仍有已知问题。

## 核对安装包

1. 从本项目 [Releases](https://github.com/KAMIK758/Desktop-Island/releases) 选择版本，同时下载 `Desktop-Island-win-x64.exe`、`SHA256SUMS.txt` 和 `Install.zh-CN.txt`。
2. 用 PowerShell 运行 `Get-FileHash .\Desktop-Island-win-x64.exe -Algorithm SHA256`，与发布页文件摘要、校验文件比对。来源可疑或摘要不一致时不要运行。
3. 对照同一发布页的证书 SHA-256 与安装界面。不同构建会使用不同的自签名证书。同一渠道的校验值只能辅助核对文件，不能独立证明发布者身份。
4. 只有理解并接受影响才同意安装。安装器经管理员确认后把该证书写入本地计算机的 **TrustedPeople**，影响所有账户。不要把它加入根证书库，也不要为此关闭系统防护。如果不愿更改证书信任，可以[仅编译主程序](BUILDING.md)。

卸载应用不会自动清理其他版本的信任记录。确认所有账户不再依赖某个版本后，用对应安装程序的“移除此版本证书”功能核验并移除。不要按显示名批量删除证书。

[微软的 MSIX 签名说明](https://learn.microsoft.com/en-us/windows/msix/package/signing-package-overview)

## 报告问题

如项目的 Security 页面提供私密报告入口，请优先使用。若入口不可用，请先在 Issues 请求私下联系，不要公开利用细节、用户文件、截图中的私密信息或访问凭据。

维护者只应在检查提交和目标标签后手工启动正式发布。请勿加入长期签名私钥或个人访问令牌。
