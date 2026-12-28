# 第三方组件与服务

桌面程序、构建脚本和本项目原创图形按 [GPL-3.0-only](LICENSE) 提供。第三方组件保留各自的版权与许可。项目与下列厂商没有隶属或官方背书关系。

| 组件 | 用途 | 来源与条款 |
| --- | --- | --- |
| .NET Runtime、Windows Desktop Runtime、WPF | 自包含 Windows 应用 | [dotnet/runtime](https://github.com/dotnet/runtime)、[dotnet/wpf](https://github.com/dotnet/wpf)。构建时从实际还原的运行包复制许可和第三方声明到 MSIX 内的 `Licenses`。 |
| Windows SDK、WinRT 投影 | Windows API 和打包签名工具 | [Windows SDK 许可](https://aka.ms/WinSDKLicenseURL)。MakeAppx 和 SignTool 仅用于构建。 |
| Open-Meteo | 天气、城市搜索和发行版支持的逐时预报 | [Weather data by Open-Meteo.com](https://open-meteo.com/) · [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) · [API 条款](https://open-meteo.com/en/terms)。应用将天气代码转换为中文及图标，并对温度等数值取整。 |
| GeoNames | Open-Meteo 城市搜索的地点数据 | [GeoNames](https://www.geonames.org/) · [地理编码文档](https://open-meteo.com/en/docs/geocoding-api) |

开源许可适用于本项目的代码。Open-Meteo 公共服务的免费接口另有非商业使用条件与速率限制。商业部署请先安排适合的天气服务或自行托管。

## 图形和名称

应用图标由 `src/Packaging/Draw-Icon.ps1` 绘制。带助手标记的版本使用本项目的双星图形，源文件为 `src/Packaging/Draw-Assistant.ps1`。音乐封面、程序图标等来自用户设备提供的运行时信息。

Windows、微信、QQ、QQ 音乐、ChatGPT、Codex 和其他名称用于说明兼容性，相关商标归各自权利人。仓库首页用于自愿支持项目的收款码不属于程序源码或发行包，也不作为项目图标授权。派生项目请移除该收款码并更新项目链接。
