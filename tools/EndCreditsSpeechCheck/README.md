# EndCreditsSpeechCheck

第三阶段第 3 项第六批及 214/215 收尾：页 71 片尾演职表统一播报离线专项。

## 覆盖范围

- 直接编译正式 `EndCreditsAnnouncer.cs`、`EndCreditsCatalog.cs`、`GSUIPagePropWatch.cs`、`SpeechRouter.cs`、`PassiveSpeech.cs`、`BannerHold.cs`、`ReflectCache.cs`。
- 构建时由 `Generate-ModMainEndCreditsSnippet.ps1` 提取 `ModMain.cs` 中的字段、Init 接线和 DeInit 退订原句后编译执行。生成代码原样转交每行凭据并调用正式路由。完整加载和卸载仍需实机验证。
- 工具模拟 `GameFrameTick`、页面与目录树、Tolk/NVDA 和设置开关。目录结果由正式 `EndCreditsCatalog.Build` 生成。
- 默认使用 `migrated`。复查 214、215 或读屏切换修前快照时同样使用该模式，通过 `-ModRoot` 指定快照的 `csharp\WkAccess` 目录。`baseline` 仅用于迁移前没有片尾事件的历史版本。

## 运行

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\EndCreditsSpeechCheck\run.ps1 -Mode migrated
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\EndCreditsSpeechCheck\Tests\run-reverse-validation.ps1
```

## 33 个正常用例

原 17 项：201 默认关闭/非片尾页/同页重复构造与首拍；202 数据晚到；203 正式目录生成与同名保留；204 空表收尾；205 直连排队逐行；206 被动/Tolk 忙时跳过；207 无直连备用估时与 800ms 边界；208 能力切换；209 跳过/隐藏与重开；210 关开关/再启用；211 卸载先断输出（仅迁移后）；212 停止不清空无关被动队列；213 重复初始化/Apply（仅迁移后）；216 直连 1717 回退；217 静音；218 横幅占用；219 主动打断不强补。

214 与 215 已转为正常检查。214 覆盖重复安装和停止、保留其他订阅、旧页面与旧帧回调失效。215 覆盖已念完、待播、正在念、备用、静音、降级、开场未逐行，以及同场和跨场同文的撤回顺序。

### 读屏切换

只改变模拟读屏识别结果，保留直连工作线程和待播队列。与 229 的直连失败降级分开验证。

- 230 暂停被动取队，切换后关闭片尾。只撤回有本行凭据的消息，另一来源同文及末尾标记各送达一次。
- 231 由正式横幅逻辑同时暂停主动、被动通道。关片尾再释放横幅，确认没有片尾待播行和抢先暂存的下一行。
- 232 切换后继续播放。上一行排队时索引、文字、字数、凭据和下次播放时间不变。出队后按原节拍续播。
- 233 仅其他来源有待播消息时，片尾仍可按备用节拍前进。

## 源码检查（migrated）

- `SpeechSource` 独立清单：`GuidePopbox=0..BossRushSettlement=8`，九项显式 case 同返唯一 `Passive`，默认 `null`。
- `ModMain` 保存 `_onEndCreditsAnnounce`（`Action<string, SpeechTicket>`），固定提交 `SpeechSource.EndCredits` 并原样转交凭据；先 `-=` 再 `+=`，订阅早于 `EndCreditsAnnouncer.Apply`；DeInit 用同一委托退订清引用。
- `EndCreditsAnnouncer` 每次直连逐行新建 `SpeechTicket`，只经 `OnAnnounce?.Invoke(line, ticket)` 发布一次；无直连备用仍直接 `A11yTolk.Speak(fb, interrupt:false)` 且不产生撤回项；StopCore 只按 `_lastTicket` 精确撤回，不再调用 `TryRemoveQueued(_lastSent)`。
- `Apply`/`Stop` 对称维护安装身份和原委托，页面与帧回调入口分别核对安装/场身份；保留 100/800ms、首句估时与全部播放/清理规则。
- 前五批统一入口接线、奖励格立即通道与共享 `PassiveSpeech.OnIdle` 保留。

## 反向验证

共 23 组、25 个变体。U 删除切换保护，V 保留凭据却抢先提交下一行，W 误用全队忙判断，分别应由 230、231、233 检出。

`Tests\run-reverse-validation.ps1` 在仓库外独立副本逐项注入：来源错写、绕过路由、缺/重复订阅、重复发布、删映射、漏退订/先清后取、模块恢复直接 PassiveSpeech、备用误改 `interrupt:true`、忙时偷行、首句误走路由、跳过后继续发下一行、214 退订/安装身份/场身份失效，以及 215 按文本删第一条、完全不撤回、跨行复用凭据、丢失凭据和清空整队。要求编译成功并命中指定源码诊断或场景失败，退出 3。
