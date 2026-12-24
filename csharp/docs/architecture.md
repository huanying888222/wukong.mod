# WkAccess 架构规范

更新日期：2026-12-24
适用范围：`csharp\WkAccess` 当前磁盘源码，版本 `1.8.5`，`dev` 分支 `1f682a4` 加本地工作区
配套清单：[订阅与生命周期清单](订阅与生命周期清单.md)
历史依据：[版本变更记录](版本变更记录.md)

本文同时记录**设计目标**和**当前事实**。目标用“应该”，现状用“目前”；两者不一致时明确写为例外，不把目标当成已经完成。

## 一、设计目标

1. **BM 提供状态和变化通知，A11yMod 决定何时说什么，A11y 只负责通用输出。** 一个功能应由数据层发现变化、策略层决定等待/防重/合句/时机、基础层负责读屏和队列。
2. **一次操作结束时只留一份应有的反馈。** 普通事件使用可取回的委托；重复初始化不叠加；卸载后旧处理不再响应。
3. **一次初始化有明确的本轮身份。** 排队项、延时任务、定时器、游戏线程投递和原生回调先认领本轮；跨过阻塞调用再核对。旧任务不能借新轮的存活标志复活。
4. **关键失败写明第一条，重复同类故障限频。** 能预期的页面销毁、玩家取消、旧会话丢弃安静处理；会中断功能的失败留下稳定模块/动作/阶段/原因/备用动作。
5. **保留玩家听到的规则、按键、路线和落点。** 分层是移动职责，不是重写产品规则。

## 二、当前职责与文件规模

正式源码只统计 `csharp\WkAccess` 下的 `.cs`，不含 `bin`、`obj`、生成物、测试替身和 `B1CSharpLoader`。

| 目录/层 | 文件数 | 顶层逻辑类型数 | 当前职责 |
|---|---:|---:|---|
| `A11y`（含 `UE`、`UI`） | 12 | 18 | 日志、TTS、直接读屏、被动队列、横幅占用、复查记录、通用文本读取、故障限频 |
| `BM`（含 Battle、Diag、Locale、Navigation、UI） | 126 | 128 | 游戏数据、页面/控件解析、路线/传送、战斗追踪和多数页面播报器 |
| `A11yMod`（含 40 个补丁文件） | 70 | 79 | 键盘/手柄、焦点与菜单、导航策略、战斗辅助、Harmony 补丁、性能结果页策略 |
| 根目录 | 3 | 2 | `ModMain`、`BuildInfo`、`GlobalUsings` |
| `Properties` | 1 | 0 | 程序集特性 |
| **开发版合计** | **212** | **227** | |

稳定版按 `WkAccess.csproj` 排除 4 个开发工具文件，并因 `WKA_STABLE` 排除若干类型，构建输入为 208 个 `.cs`、216 个顶层类型；`DevPerf`（`WKA_STABLE;WKA_DEV_PERF`）为 212 个文件、220 个类型。统计按“命名空间 + 顶层类型名”合并 partial，嵌套类型不单独计数。

与 2026-12-24 凌晨的旧报告（210 文件、225 类型）相比，第五阶段第 2 项把 `BM/UI/BenchMarkAnnouncer.cs` 拆为 `BM/UI/BenchMarkPage.cs` 和 `A11yMod/BenchMarkAnnouncer.cs`，文件数和顶层类型各 +1；本轮新增 `A11y/FailureLog.cs` 再 +1 个文件和类型。旧报告的 210/225 不再作为当前值。

## 三、依赖方向：目标与当前事实

目标依赖方向：

```text
组合根 ModMain
   ├──> A11yMod ──> BM ──> A11y
   ├──> BM ──────────────> A11y
   └──> A11yMod ─────────> A11y
```

`A11y` 不依赖 `BM` 或 `A11yMod`；`BM` 不依赖 `A11yMod`；不允许循环依赖。**这是目标，不是当前全貌。**

### 3.1 统计口径

使用本机 Roslyn 语义模型统计，统计的是**当前工作区**，不是 2026-12-22 的旧报告：

- 计入显式类型名、`var` 推断出的类型、成员访问所归属的类型；排除注释、字符串、单纯 `using` 和同名枚举成员。
- “文件数”是一个源文件里至少出现一次目标顶层类型的真实代码引用；“目标类型数”是目标层被引用的顶层类型数；“组合数”是文件×目标类型的去重组合；“引用行”不去重，只用于说明体量。
- 开发版包含全部源码；稳定版使用 `WKA_STABLE`；`DevPerf` 使用 `WKA_STABLE;WKA_DEV_PERF`。不把旧报告的 `52/82/150` 当作当前值。

### 3.2 跨层依赖当前值

| 方向 | 开发版 文件/类型/组合 | 稳定版 文件/类型/组合 | 说明 |
|---|---:|---:|---|
| A11y → BM | 1 / 2 / 2 | 1 / 2 / 2 | 只有 `A11y/UI/UIScreenTextProvider.cs`，见 4.2 |
| A11y → A11yMod | 0 / 0 / 0 | 0 / 0 / 0 | 基础层不反向依赖策略层 |
| BM → A11y | 111 / 13 / 252 | 100 / 13 / 230 | 包括日志、读屏、横幅、复查、故障日志等 |
| BM → A11yMod | 31 / 17 / 57 | 28 / 17 / 52 | 真实反向依赖，见 4.3 |
| A11yMod → BM | 53 / 90 / 158 | 53 / 83 / 150 | 方向允许，但策略层仍贴着大量具体玩法类型 |
| A11yMod → A11y | 66 / 8 / 103 | 66 / 8 / 103 | 方向允许 |
| 组合根 → BM / A11yMod / A11y | 68 / 50 / 10 个目标类型 | 61 / 50 / 10 | `ModMain` 是唯一组合根 |

与旧报告相比，当前多出 `A11y/FailureLog.cs`，A11y 文件数从 11 变为 12，类型从 17 变为 18。`A11yMod → BM` 当前开发版是 **53 个文件、90 个目标类型、158 个组合**；稳定版是 53/83/150。旧数字只能作为历史。

### 3.3 直接播报仍在 BM、ModMain 和 A11yMod

直接调用 `A11yTolk.Speak` 的开发版/稳定版数量：

| 调用方 | 开发版 | 稳定版 | 备注 |
|---|---:|---:|---|
| BM | 114 行 / 46 文件 | 94 行 / 41 文件 | 这是本阶段最大的分层例外 |
| A11yMod | 67 行 / 13 文件 | 67 行 / 13 文件 | 多数是按键/即时反馈，不能简单改成排队 |
| 组合根 | 15 行 / 1 文件 | 15 行 / 1 文件 | `ModMain` 的即时反馈和延迟回调 |
| A11y 内部 | 7 行 / 3 文件 | 7 行 / 3 文件 | `A11yTolk` 自身、`PassiveSpeech`/`BannerHold` 回退路径 |
| **合计** | **203 行** | **183 行** | 不把这一项当成“已统一” |

### 3.4 七对真实双向类型引用

当前仍是七对。它们是**编译期类型互相引用**，不是已经证明的运行时递归调用：

1. `NavMenu ↔ MenuGate`
2. `NavMenu ↔ SettingsMenu`
3. `NavMenu ↔ GameTargetLock`
4. `NavMenu ↔ CameraTurnKeys`
5. `RouteFollower ↔ AutoPath`
6. `NavigationBeacon ↔ AutoPath`
7. `SceneMonitor ↔ GlobalFsmStatePatch`

## 四、各层规则与已登记例外

### 4.1 A11y

- 保留通用日志 `A11yLog`、读屏出口 `A11yTolk`、被动队列 `PassiveSpeech`、直连 `NvdaDirect`、横幅占用 `BannerHold`、复查 `SpeechHistory`、统一来源路由 `SpeechRouter`。
- `PassiveSpeech` 以 `Session` 表示一轮；`BeginStop` 先关收口、清队列、唤醒线程；`Stop` 再释放看门狗并清原生回调。`Start` 复用已有存活会话时不清队列，新一轮重新探测直连能力。
- `FailureLog` 只记录稳定键和异常类型/返回码，不记录异常消息、玩家路径、存档、读屏全文。同一键 30 秒内只写首次，同键在下一窗口再报、恢复或容量淘汰时补记重复次数。最多 128 个键，无定时器。
- `SpeechRouter` 当前把九个来源都映射为 `Passive`。它不另建队列、计时、静音判断或读屏选择。

### 4.2 已登记的 A11y → BM 例外

`A11y/UI/UIScreenTextProvider.cs` 直接引用 `BagItemTracker`（含 `UpdateFromDataStore`）和 `B1WidgetResolvers`。这不是“已分层完成”：

- 它会影响 N 键和手柄 Y 的当前物品信息，以及部分未注册物品/设置值的兜底文本。
- 删除这条兜底会改变玩家行为；删除 `UpdateFromDataStore` 还会让部分条目只读到上一件物品。
- 当前**保留并明确登记**，不把它算作基础层依赖 BM 的许可。后续若迁移，应先把“读文本”和“更新玩家物品状态”拆成两个契约，并另行实机确认。

### 4.3 BM 的反向依赖与直接输出

当前 BM 仍有 31 个文件直接引用 17 个 A11yMod 类型（7 对双向类型在上文）。原因集中在：

- 导航、镜头、锁定、菜单门、设置菜单、补丁之间共享静态状态；
- 页面/输入/战斗辅助需要通知策略层；
- 部分播放器类仍直接选择读屏出口。

这不算“BM 已只提供数据”。后续迁移应优先处理经常改动且能形成单向边的流程，不顺势大拆导航、弹窗和掉落。

### 4.4 A11yMod

- `BenchMarkAnnouncer` 是本阶段唯一真正把“何时读、占位判断、等待、重试、只读一次、拼句、发布”集中到策略层的来源。
- 其余八个来源的**文本生成、合并、防重、复查和停止判断仍在 BM**；`ModMain` 只负责把它们的 `OnAnnounce` 固定来源接到 `SpeechRouter`。
- 设置菜单、导航菜单、弹窗回退和战术提示仍有大量直接 `A11yTolk.Speak`。它们是“按键/即时反馈”，不等于应改成被动队列。

### 4.5 Harmony 补丁

- 补丁类统一在 `A11yMod/Patches/`。
- `ModMain.Init` 先按固定 Harmony Id 和历史 Id `UnpatchAll`，再 `PatchAll`、逐类 `Apply`；`DeInit` 按本模组 Id 卸载。
- 原生桥、游戏对象和反射入口不可能用本仓静态分析穷尽。热重载是否复用程序集、原生回调是否跨程序集释放，仍需实机验证。

## 五、事件订阅与生命周期

完整表见 [订阅与生命周期清单](订阅与生命周期清单.md)。正文只列需要长期遵守的结论。

### 5.1 `ModMain` 的 25 处接线

当前 `ModMain.Init` 有 25 处真实事件接线，全部先取旧引用/先 `-=` 再 `+=`（或复用保存的委托）。`DeInit` 均有对应退订。25 处包括：

- 本轮任务书点名的 14 处：3 个方法型处理函数、2 个特殊反馈、9 个菜单/来源 `OnAnnounce`；
- 另外 11 处：引导弹窗、掉落、性能结果、进度、通用弹窗、章节奖励（两路）、被动空闲、Boss 挑战结算、片尾、战斗追踪。

普通重复 Init 不应叠加订阅。已由 `tools/SubscriptionCheck` 的 S01–S06 实测：

- 首次初始化、连续初始化两次/三次、卸载一次/两次、同进程连续三轮；
- 旧详情委托重接后不得借新轮存活标志出声；
- 订阅动作同步发出首条时，处理器已经接好；
- 旁听者在卸载后仍保留。

### 5.2 点名的 14 处

| 类别 | 项 | 当前处理 |
|---|---|---|
| 方法型 | `PageHintDetector.OnPageEnter` → `OnPageHintEnter` | 先 `-=`，再 `+=`；DeInit 退订并 `Stop` 页面 prop |
| 方法型 | `BagTabAnnouncer.OnTabEnter` → `OnBagTabEnter` | 先 `-=`，再 `+=`；DeInit 退订并 `Unbind` |
| 方法型 | `LearnTalentAnnouncer.OnDetailReady` → 本轮闭包 | 委托保存本轮编号；DeInit 退订并 `Stop` |
| 特殊反馈 | `EditionAwardSpeaker.OnItemChanged` | 保存字段，先退旧，再复用/新订 |
| 特殊反馈 | `SliderPageDetector.OnSliderEnter` | 保存字段，先退旧，再复用/新订 |
| 九个 `OnAnnounce` | `Shop`、`SoulCollect`、`WeaponBuild`、`EquipBuild`、`Farm`、`SoulSkillStrength`、`Alchemy`、`LearnLegacyTalent`、`BagSubTab` | 每项保存字段，先退旧，再复用/新订；DeInit 逐项退订并清空 |

`LearnTalentAnnouncer` 的 500ms 详情任务分三处核对本轮编号：任务入口、延时后投递前、游戏线程真正执行前。`DeInit` 先换编号再拆线；不能只检查全局 `_alive`，因为同程序集再次 Init 会把 `_alive` 置真。

### 5.3 模块内部订阅

已补齐/确认的关键退订：

- `PageHintDetector.Stop` 退 `IsShowing` prop，并复位本轮启动对账标志。
- `LearnTalentAnnouncer.Stop` 退四个 prop，复位本轮启动对账标志；内部 500ms 复查有独立轮次号。
- `BagTabAnnouncer.Unbind`、`BagSubTabAnnouncer.Unbind` 退 `WorkingTab`。
- `LoginNoticeAnnouncer` 按 400ms 定时器身份判断回调归属，重复 Start 保留当前等待。Stop 作废旧任务。
- `ShopAnnouncer` 在关店或卸载时更新编号，已排队的旧任务不能确认新店的标签或灵蕴。
- `CloudMoveGate.Stop`、`DaShengMode.Stop` 作废旧看门/校验任务。
- `B1WidgetExtractors.Stop`、`TalentSpellLayout.Stop` 作废 150ms 延迟任务。
- `TeleportPreloader.Abort` 递增轮次；等待任务在最终播报前再次核对。
- `CombatGate.Reset` 先退旧 BGW/BGS/Boss 表事件再清引用；`AttackAlertMonitor` 换事件集时按引用退旧订新。接线失败时恢复原有节流扫描，重试成功后交回事件。
- `EnvironmentScanSpeaker`、`TalentOverviewSpeaker` 启停都会换轮次；`NavMenu.Stop` 作废 300ms 延迟播报。

### 5.4 卸载顺序

固定顺序仍是：

1. `PassiveSpeech.BeginStop()` 先作废旧队列，不能等横幅、退订和落盘；
2. 关闭本轮编号，拆 `ModMain` 的 14/25 处事件；
3. 拆各来源内部事件、定时器、页面 prop、补丁；
4. `BannerHold.Stop` 不放开旧队列；
5. 最后 `PassiveSpeech.Stop()` 释放看门狗和原生回调。

不能为了“干净”清空全部队列、强制 GC、固定睡眠或每帧轮询；那会误伤旁听者或新任务。

### 5.5 发布者清空事件的边界

`GuidePopboxSpeaker.Stop` 只置 `_active=false` 并清防重，不再把 `OnAnnounce` 整体置空。订阅由 `ModMain` 按自己的委托退订，发布者不能顺手删掉其他程序的旁听者。

### 5.6 明确的例外与未完成项

- `NavMenu` 的静态构造函数直接订阅 `RouteFollower.Arrived`、`RouteFollower.AutoStopped`、`DefeatSpeaker.Defeated`，包一层匿名转发，未保存可退订委托。它利用“静态构造每个程序集只跑一次”避免同程序集重复；旧程序集残留时依赖旧 `RouteFollower`/旧 `DefeatSpeaker` 已停止。作为生命周期例外保留，不能把这写成“所有事件都可退订”。
- `LearnTalentPropPatch`、`ChapterAwardPropPatch` 代码存在，但 `ModMain` 当前只调用 `PageShowPropPatch.Apply`。页面 30 的学习天赋页内换格仍走页面激活/2 秒 `Poll` 备路；页面 53 由 `ChapterAwardPatch` 和 `Poll` 兜底。启用前需要实机确认 `DSSpellDetail` 的 store 取法，不能只加一行 `Apply` 就当成已验证。
- 页 65 的 `GuideTipSpeaker` 与 `PopupSpeaker` 都被列为读口候选；当前没有“同一条被读两遍”的实机证据，因此不加全局去重。
- `FarmAnnouncer` 的 700ms、`AlchemyAnnouncer` 的 600ms、`ConfirmSpeaker` 的 200ms 定时器在 Stop 时 Dispose，但回调自身尚未单独保存本轮编号。静态盘点把它们列为后续验证点，不改现有播报顺序。
- `PopupSpeaker` 换葫芦容器、`SummonKeeper`/`SkillCdMonitor`/`InvisibleMonitor` 等 BPS/BGS 换 pawn 订阅，部分只按布尔标志退订，尚未全部改为按事件集对象引用比较。列为换图实机验证点。
- 本仓没有 `B1CSharpLoader` 加载器源码，无法仅凭源码判定真实加载器是否在同一程序集再次 `Init`。所有“同程序集重启”结论来自离线模型；跨程序集、原生桥复用和真实热重载仍需实机。

## 六、性能结果页（页 74）的完整链路

这是“数据、策略、接线、输出”分工的当前基准：

1. **数据/变化通知：** `BM/UI/SceneMonitor` 转发页面激活/关闭；`BM/UI/BenchMarkPage` 识别页 74、读取控件字段、判断占位、提供检查机会。外层仍沿用启动约 5 秒首查、之后约 2 秒检查，不新建定时器。
2. **策略：** `A11yMod/BenchMarkAnnouncer` 负责最早 500ms、300ms/1000ms 探测下限、20 秒降频、占位判断、每页只读一次、标题兜底和整段拼句，最后只发布一个 `OnAnnounce`。
3. **接线：** `ModMain` 先 `PassiveSpeech.Start()`，再保存/先摘再订 `BenchMarkAnnouncer.OnAnnounce` 到 `SpeechRouter.Submit(SpeechSource.BenchMarkResult, text)`，最后 `BenchMarkAnnouncer.Start()`；这样结果处理先接好，再启动页面监听。
4. **输出：** `SpeechRouter` 把 `BenchMarkResult` 固定映射为 `Passive`；`PassiveSpeech` 选 NVDA 直连或 Tolk，`NvdaDirect`/`A11yTolk` 负责实际开口；`BannerHold` 和静音闸仍保留。
5. **停止：** `DeInit` 第一条 `PassiveSpeech.BeginStop()`；随后退掉 `BenchMarkAnnouncer.OnAnnounce`；拆页面监听、`SceneMonitor.Stop()`、`BenchMarkAnnouncer.Stop()`；`BannerHold.Stop()` 不放开旧队列；最后 `PassiveSpeech.Stop()` 释放资源和原生回调。普通关页只清页面监听/防重，不清共享队列。

## 七、另外八个来源

九个来源指：引导弹窗、物品掉落、性能结果、进度奖励、通用弹窗、章节奖励、片尾、战斗追踪、Boss 挑战结算。除性能结果外，其余八个的**策略和时机仍主要在 BM**：

| 来源 | BM 侧类 | 当前策略位置 | 退出/例外 |
|---|---|---|---|
| 引导弹窗 | `GuidePopboxSpeaker` | 读文本、占位判断、内容防重、复查仍在 BM；只把整句交给 `OnAnnounce` | `Stop` 保留旁听者 |
| 物品掉落 | `PopupSpeaker.Drops` + `PopupSpeaker` | 合句、防重、横幅等待、窗口任务仍在 BM | 仍直接调用 A11yTolk 的旧路径未迁移 |
| 进度奖励 | `PopupSpeaker.Progress` | 60ms 合句、任务移除与页面判断仍在 BM | 同左 |
| 通用弹窗 | `PopupSpeaker` | 选页、占位、阻塞提示和防重仍在 BM | 同左 |
| 章节奖励 | `ChapterAwardAnnouncer` | 摘要/页面由 BM 产生；奖励格仍直接 `A11yTolk.Speak` | `OnItemChanged` 不走被动队列 |
| 片尾 | `EndCreditsAnnouncer` | 逐行发布、队列凭据、无直连退回 Tolk 的 0.8 秒节奏仍在 BM | 逐行凭据精确撤回 |
| 战斗追踪 | `CombatTracker` | 3 秒节奏、忙闲让路、文本生成仍在 BM | 只把整句交给 `OnAnnounce` |
| Boss 挑战结算 | `BossRushSettlementAnnouncer` | 摘要/奖励/数据页、等被动念空仍在 BM | 与章节奖励共用 `PassiveSpeech.OnIdle` 转发 |

后续迁移应一次只搬一个来源，先搬“等待/占位/防重/拼句”中的一条完整边界，再用该来源专项和共享通道专项一起验证。不要只把 `BM` 的事件改叫 `A11yMod`，否则只是换了一层转发。

## 八、测试与证据入口

- 订阅/卸载/旧详情/同步首条：`tools\SubscriptionCheck`（S01–S12，含详情重启、登录、商店、战斗和接线中断重试）。
- 共享通道：`tools\SpeechCheck`、`tools\GuideSpeechCheck`、`tools\BenchMarkSpeechCheck`、`tools\DropSpeechCheck`、`tools\ProgressSpeechCheck`、`tools\PopupSpeechCheck`、`tools\ChapterAwardSpeechCheck`、`tools\EndCreditsSpeechCheck`、`tools\CombatTrackerSpeechCheck`、`tools\BossRushSettlementSpeechCheck`、`tools\SpeechChainIntegrationCheck`。
- 导航/菜单/传送：`tools\RouteFollowCheck`、`tools\NavMenuCheck`、`tools\TeleportCheck`。
- 生命周期/调度：`tools\LifecycleCheck`；统一入口：`tools\OfflineCheck`。
- 故障首条、限频和设置菜单异常恢复见 `tools\FailureLogCheck`。

## 九、下一步迁移顺序（未自行勾选计划）

1. 先把当前物理结果页链路的“先接结果、再挂监听、先停收、再拆线、最后释放通道”固定为模板，再选一个来源迁移完整策略边界。
2. 优先迁移能被单一专项覆盖、无玩家行为争议的来源；导航、传送、通用弹窗仍按原计划暂缓，避免一次改动多个高风险流程。
3. 迁移前先补本轮身份和旁听保留测试；迁移后同时比较文字、顺序、次数、最终状态、被动队列和停止顺序，不只看通过数。
4. 页面 30/53 的 prop 主路由后续专项实机确认后再启用；不把已知未注册的补丁算成当前行为。

## 十、仍然待实机

实际 F3/手柄输入、页 74 两次激活与晚填、页 65 是否同文双读、真实 NVDA/Tolk 和不同读屏软件、真实加载器是否复用程序集、原生 SSML 回调、真实地图过桥/落点、真实菜单与设置页触发时序，都未由离线检查替代。
