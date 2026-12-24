# BossRushSettlementSpeechCheck

第三阶段第 3 项第八批：Boss 挑战结算（复战/连战，页 92）统一播报离线专项。

## 覆盖范围

- 直接编译正式 BossRushSettlementAnnouncer.cs、ChapterAwardAnnouncer.cs、SpeechRouter.cs、PassiveSpeech.cs、BannerHold.cs、ReflectCache.cs。
- ModMain 不整份运行：构建时提取 _onBossRushSettleAnnounce 字段、Init 接线、DeInit 退订与共享 PassiveSpeech.OnIdle 原句后编译执行。
- 页面控件树、数量清单、数据 helper、顶层页/管理器、Tolk/NVDA 直连为可控替身；BossRushSettlementAnnouncer 的全部摘要/数据页/奖励/Y键/事件与轮询/等待摘要逻辑运行正式代码。
- 事件模式用真实游戏回调入口模拟构造、销毁、数据就位、阶段收尾、奖励焦点；备用模式使用真实 System.Threading.Timer 测 500ms 首延迟、200ms 间隔与连续缺页3次退出。外部 Poll 与内部计时分开记录。

## 运行

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\BossRushSettlementSpeechCheck\run.ps1 -Mode migrated
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\BossRushSettlementSpeechCheck\run.ps1 -Mode baseline -ModRoot <修前源码根>
```

## 15 个正常用例

401 摘要组合/占位过滤/一场一次；402 奖励焦点 A A、A B A、翻页再回与摘要先补；403 Y键详情三分支；404 直连占用→OnIdle、无直连估时上下限、一次性延时与OnIdle竞争、两次空闲；405 15项数据/百分比/法术法宝化身技/控件回退/占位；406 事件无定时器 vs 备用500/200/3次与Poll；407 共享 OnIdle 同时唤醒页53、页92各一次；408 快速离页重开不串场；409（仅 migrated）重复 Init/DeInit 与来源固定；410 奖励通道现状对照（直连 FIFO / 无直连 Tolk 打断）；411 静音与横幅暂存/放闸；412 顶层页判断与外部 Poll。

413 直接编译正式 UIBossRushSettlement.cs。用替身模拟游戏方法和 Harmony，执行 Apply、Hook 及五个后置回调，分别缺少五个目标中的一个时都要进入备用轮询并只念一次摘要。

414 录入按键打断摘要、奖励直连失败及下一件奖励，核对回退次数和顺序。415 在摘要和奖励已入队时打开静音，模拟连续三次菜单焦点，核对解除静音后只播新奖励。以上不涉及真实补丁安装、F3 按键或外部读屏。

## 源码检查（migrated）

- SpeechSource 九项 GuidePopbox=0..BossRushSettlement=8，九个显式 case 同返唯一 Passive，默认 null。
- ModMain 保存 _onBossRushSettleAnnounce，先 -= 再 +=，固定提交 SpeechSource.BossRushSettlement，订阅早于 BossRushSettlementPatch.Apply；DeInit 同一委托退订清引用且早于 Stop；共享 PassiveSpeech.OnIdle 仍只一份且先通知页53再通知页92。
- BossRushSettlementAnnouncer 保留唯一 OnAnnounce 与统一 Speak 出口；摘要/数据页/奖励均经此事件；保留摘要优先、数据页等摘要、_lastAwardKey 只比上一件（A-B-A 重复）、无整页去重、格子不带数量、15项数据与占位过滤。
- 事件模式不起表；备用500/200/3次；外部 Poll 仅非活动时启动；五钩子与 SetEventHooks(ok) 在补丁中保留。

## 反向验证

N、O、P 分别模拟忽略某一钩子失败、直连失败丢掉当前奖励和漏掉出队时的静音复查。应分别被 413、414、415 检出。

Tests\run-reverse-validation.ps1 在仓库外独立副本逐项注入：绕过路由、来源错写、缺/重复订阅、漏退订/先清后取、重复发布、删映射、取消奖励焦点先补摘要、恢复整页去重、数据页提前读、事件模式重复开定时器、奖励格改 Tolk 立即通道。要求编译成功并命中指定源码诊断或场景失败，退出 3。
