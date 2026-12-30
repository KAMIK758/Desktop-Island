# 版本记录

按版本倒序排列。v1.0.0 至 v1.6.0 的历史版本按源码归档顺序导入，之后的版本在对应标签下发布。

## [v1.6.4](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.6.4) · 修复悬停展开时 Codex 额度文字短暂模糊

- 常态、悬停预览和点击展开时，Codex 主额度保持同一字号。过渡中只绘制一份文字，按所在屏幕的物理像素对齐，减少“本周剩余”和百分比的重影。
- 预览中途点击或移开鼠标时，文字从当前位置和亮度继续过渡。音乐与 Codex 同时显示时也适用。保留原有的悬停延迟、开合回弹和数字滚动。
- 新增额度笔画与文字清晰度回归测试，覆盖胶囊和瀑布两种外观、双屏缩放以及快速反向操作。详见[构建指南](BUILDING.md#检查额度文字清晰度)。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.6.4) · [与 v1.6.3 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.6.3...v1.6.4)

## [v1.6.3](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.6.3) · 修复长期运行时的句柄增长与 Codex 同步问题

- 修复定位指示与界面反复刷新时系统句柄持续增加的问题。任务栏重建后，定位箭头会重新核对使用状态。
- 切换 Codex 账号时，两块屏幕上的旧任务卡片、等待提示、完成光带和最近任务通知会一起清除。保留聊天和倒计时提醒。
- 额度按有效记录的时间更新。较旧的记录晚写入、两条记录之间有大段内容、记录时间略超前时，都能重新选出正确的五小时和周额度。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.6.3) · [与 v1.6.2 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.6.2...v1.6.3)

## [v1.6.2](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.6.2) · 同步 Codex 后台任务的最新额度

- 主会话没有新回复时，灵动岛也会从同一账号、同一用户的子任务和后台会话中读取额度。按记录时间更新五小时和周额度，跳过过期记录。
- 后台活动只影响额度。任务列表、等待操作和完成提醒仍只跟踪主会话，切换账号后会清空旧缓存。
- 针对 [Issue #1](https://github.com/KAMIK758/Desktop-Island/issues/1) 增加回归测试，覆盖后台更新、账号切换、乱序写入、额度重置和已打开的双屏预览。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.6.2) · [与 v1.6.1 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.6.1...v1.6.2)

## [v1.6.1](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.6.1) · 统一 Codex 任务完成提醒

- Codex 给出最终答复后，纯文字回复和调用过工具的任务都会显示「Codex 任务完成」，天蓝色光带闪两次。连续检查之间结束的短回复也能识别。
- 同一会话进入等待操作、继续执行或有消息排队时，取消上一轮的完成提醒。取消、失败和勿扰期间的任务不会补报。
- 保留约 2 秒的确认时间。完成卡片与无障碍提示使用相同的文字。启动或重新连接时不补报旧任务。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.6.1) · [与 v1.6.0 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.6.0...v1.6.1)

## [v1.6.0](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.6.0) · 接上另一块屏幕，继续工作

- 针对热插拔、主副屏切换、负坐标和不同缩放重排窗口。空间不足时优先让面板内部滚动。
- 保留输入和阅读位置，改进轮廓反向、媒体切换、列表反馈与水滴合并。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.6.0) · [与 v1.5.2 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.5.2...v1.6.0)

## [v1.5.2](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.5.2) · 水滴合并更自然

- 预览时放大定位图标，与麦克风、摄像头保持相同尺寸。
- 调整合并阶段的外缘绘制和遮挡关系，减少收回过程中的重叠。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.5.2) · [与 v1.5.1 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.5.1...v1.5.2)

## [v1.5.1](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.5.1) · 增加定位使用提示

- Windows 提示定位活动时显示导航箭头，支持麦克风、摄像头、定位三项并排。
- 定位图标只展示状态。三项同时出现时水滴向右扩展，高度不变。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.5.1) · [与 v1.5.0 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.5.0...v1.5.1)

## [v1.5.0](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.5.0) · 开合动画连续过渡

- 调整回弹曲线，快速改变方向时继承当前速度，按剩余距离调整动画。
- 让轮廓、反光、水滴和面板内容的过渡跟随同一段动作。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.5.0) · [与 v1.4.3 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.4.3...v1.5.0)

## [v1.4.3](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.4.3) · 桌面顶边也能唤起

- 桌面、平铺、普通和最大化窗口均可从胶囊正上方触发预览。
- 按各屏缩放独立处理顶边命中，保留最大化窗口下的中键切换。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.4.3) · [与 v1.4.2 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.4.2...v1.4.3)

## [v1.4.2](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.4.2) · 切换至系统截图工具

- 截图按钮调用 Windows 原生截图栏，由系统管理模式、复制和自动保存。
- 开始时同步隐藏各屏灵动岛，取消或完成后恢复。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.4.2) · [与 v1.4.1 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.4.1...v1.4.2)

## [v1.4.1](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.4.1) · 框选截图

- 天气行加入截图键，开始框选前隐藏各屏灵动岛，松开后把选区复制到剪贴板。
- 关闭麦克风、摄像头和截图键的悬停文字，保留无障碍名称。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.4.1) · [与 v1.4.0 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.4.0...v1.4.1)

## [v1.4.0](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.4.0) · 设备状态水滴

- 麦克风、摄像头被使用时在右侧提示，两者同时使用时水滴向右延展。
- 预览可静音可用麦克风或切换摄像头设备。设备级操作可能需要管理员确认。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.4.0) · [与 v1.3.4 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.3.4...v1.4.0)

## [v1.3.4](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.3.4) · 更好点的待查看图标

- 预览页中，单个或一组待查看图标相对于面板居中。
- 图标增至 22，命中范围增至 32 × 32 逻辑像素，按压不改变点击范围。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.3.4) · [与 v1.3.3 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.3.3...v1.3.4)

## [v1.3.3](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.3.3) · 移出后自动收回

- 展开后指针离开 1.5 秒自动收回。移回取消，文件拖放和进度拖动等操作期间暂停。
- 去掉聊天卡片按下和悬停时的浅色背景，保留整行点击范围。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.3.3) · [与 v1.3.2 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.3.2...v1.3.3)

## [v1.3.2](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.3.2) · 精简任务面板

- 移除重复的额度与记录行，保留右上角摘要和详细提示。
- 改善快速横穿、短暂停留和滚轮换页的交互，支持反向滚动返回概览。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.3.2) · [与 v1.3.1 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.3.1...v1.3.2)

## [v1.3.1](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.3.1) · 音乐与 Codex 同屏

- 听歌时可在封面和声波旁查看有效任务额度，支持独立跳转。
- 调整开合动画的刷新节奏，以及连续切换时的过渡。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.3.1) · [与 v1.3.0 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.3.0...v1.3.1)

## [v1.3.0](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.3.0) · 多屏提醒与通知回看

- 增加可选的智能双屏提醒，默认关闭。启用后，消息正文跟随指针所在屏幕。
- 可回看最近十条提醒、右键清除单个应用的标记，并保留未结束的倒计时。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.3.0) · [与 v1.2.12 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.2.12...v1.3.0)

## [v1.2.12](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.2.12) · 最新通知先显示

- 新卡片按各屏共享的接收顺序排列，当前事件决定光带。
- 旧消息的补充正文和界面重绘不会抢走新提醒的位置。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.2.12) · [与 v1.2.11 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.2.11...v1.2.12)

## [v1.2.11](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.2.11) · 同时查看两档额度

- 常态优先显示有效的 5 小时额度，预览可同时显示短周期与周额度。
- 增强完成光效。重启后尝试读取尚未过期的额度记录，并标明历史状态。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.2.11) · [与 v1.2.10 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.2.10...v1.2.11)

## [v1.2.10](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.2.10) · 补齐任务回复提醒

- 已跟踪的工具任务收到最终答复后，用两次天蓝光提示。
- 保留等待操作前的轮次记录，减少回答问题后直接完成时的漏报。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.2.10) · [与 v1.2.9 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.2.9...v1.2.10)

## [v1.2.9](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.2.9) · 天气预览更简洁

- 悬停时只显示当前天气和气温，展开后在天气行查看逐小时降水。
- 调整开合回弹，恢复固定频率的顶边检测和维护。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.2.9) · [与 v1.2.8 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.2.8...v1.2.9)

## [v1.2.8](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.2.8) · 区分工作、等待和完成

- 识别需要用户处理的 Codex 请求，以不同颜色区分工作、等待、消息和提醒。
- 增加图标跳转、呼吸和切换动效，以及未来几小时的天气与降水概率。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.2.8) · [与 v1.2.7 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.2.7...v1.2.8)

## [v1.2.7](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.2.7) · 任务图标进入摘要

- 为桌面助手增加独立的任务图标，常态和悬停时都能快速识别。
- 公开版使用项目绘制的双星图形，保留原有的任务光带和进度反馈。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.2.7) · [与 v1.2.6 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.2.6...v1.2.7)

## [v1.2.6](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.2.6) · 空闲时的一句问候

- 没有进行中的 Codex 任务时，摘要左侧按时段显示简短问候。
- 桌面助手退出后，问候与当地天气一起显示。各屏幕共用同一句。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.2.6) · [与 v1.2.5 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.2.5...v1.2.6)

## [v1.2.5](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.2.5) · 整行进入播放器

- 点击已暂停歌曲的封面、歌名或旁边的空白，即可进入岛内播放器。
- 把文件拖放区域向上延伸至屏幕顶边，普通点击范围保持不变。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.2.5) · [与 v1.2.4 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.2.4...v1.2.5)

## [v1.2.4](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.2.4) · 滚轮切换音乐和常用应用

- 预览中向下滚动进入播放器，向上滚动访问可自定义的应用列表。
- 支持直接切歌和暂停。中键切换改为短暂动画反馈。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.2.4) · [与 v1.2.3 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.2.3...v1.2.4)

## [v1.2.3](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.2.3) · 最大化窗口的顶边手势

- 胶囊向上补齐最大化窗口的悬停区域，中键可切换当前窗口的摘要与细条。
- 增加 Codex 工作光带，并调整胶囊上下留白。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.2.3) · [与 v1.2.2 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.2.2...v1.2.3)

## [v1.2.2](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.2.2) · 给未读消息选一档亮度

- 未读光带支持柔和、明亮和醒目三档，提供独立效果预览。
- 匹配胶囊、展开面板及瀑布两肩的不同轮廓。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.2.2) · [与 v1.2.1 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.2.1...v1.2.2)

## [v1.2.1](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.2.1) · 回到正在运行的聊天窗口

- 点击消息优先恢复已有窗口，应用收进托盘时尝试通过通知区域唤回。
- 修复悬停时的提醒倒计时，减小重复启动登录窗口的概率。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.2.1) · [与 v1.2.0 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.2.0...v1.2.1)

## [v1.2.0](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.2.0) · 两种轮廓与消息交互

- 常态可选瀑布或胶囊，展开时使用圆角面板。内容自动切换，移除固定天气。
- 支持同联系人消息合并、悬停暂停计时、点击打开应用，以及喝水和久坐提醒。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.2.0) · [与 v1.1.1 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.1.1...v1.2.0)

## [v1.1.1](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.1.1) · 让预览更快一步

- 悬停预览延迟调整为 100 毫秒，点击仍可立即展开。
- 在预览和展开首页同时查看天气与 Codex，听歌时也能查看任务。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.1.1) · [与 v1.1.0 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.1.0...v1.1.1)

## [v1.1.0](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.1.0) · 把灵动岛带到每块屏幕

- 扩展屏各自计算 DPI、居中位置和全屏状态，共享媒体、天气和通知订阅。
- 增加天气固定入口，改善微信与 QQ 消息识别。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.1.0) · [与 v1.0.0 比较](https://github.com/KAMIK758/Desktop-Island/compare/v1.0.0...v1.1.0)

## [v1.0.0](https://github.com/KAMIK758/Desktop-Island/releases/tag/v1.0.0) · 屏幕顶端的桌面助手

- 聚合媒体、Codex 任务、天气与通知，提供文件暂存、系统剪贴板历史和倒计时。
- 从顶部悬停预览，点击进入面板。支持勿扰与全屏隐藏。

[源码](https://github.com/KAMIK758/Desktop-Island/tree/v1.0.0)
