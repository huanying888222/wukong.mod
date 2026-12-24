# BenchMarkSpeechCheck 性能测试结果页统一播报离线检查

第五阶段第 2 项沿用第三阶段的页 74 检查。它验证
`BenchMarkAnnouncer` 读完整段结果后只发布一次 `OnAnnounce`，经 `ModMain` 接线和
`SpeechRouter` 映射后，仍保持原有的整段文本、读取时机、直连/Tolk 回退、横幅、静音、
按键反馈和卸载行为。

本工具单独运行，不改动 `OfflineCheck` 的四套既有检查，也不修改正式源码。

## 直接编译的正式源码

工具直接链接编译以下正式文件，不复制、不手抄性能测试页的读取和拼句算法：

- `csharp\WkAccess\BM\UI\BenchMarkPage.cs`
- `csharp\WkAccess\A11yMod\BenchMarkAnnouncer.cs`
- `csharp\WkAccess\A11y\SpeechRouter.cs`
- `csharp\WkAccess\A11y\PassiveSpeech.cs`
- `csharp\WkAccess\A11y\BannerHold.cs`

`ModMain.cs` 和 `A11yMod\SettingsMenu.cs` 不参与编译，而是由源码检查读取。源码检查会去掉
注释和字符串内容，核对正式接线、来源、订阅次数、先后顺序和退订，不是只在测试里模拟一份
订阅。反向验证时通过 `-p:ModRoot=<仓库外副本>\csharp\WkAccess` 编译同一套测试。

测试直接通过页面通知和 `BenchMarkPage.Poll()` 驱动正式读取；模拟的是游戏页栈、根控件、
文本控件、嵌套 `UUserWidget` 信息行、`GSUIUtil.FindChildWidget`、线程调度和读屏接口。
游戏层的页面类名判断、字段读取和策略层的 `LooksUnfilled`、拼句、20 秒降频和整段发布
都真实运行，没有把预制整句直接塞给语音队列。

## 运行

在仓库根目录执行：

```powershell
.\tools\BenchMarkSpeechCheck\run.bat
$LASTEXITCODE
```

或：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\BenchMarkSpeechCheck\run.ps1
```

默认 `-Mode migrated`。修改前的源码没有 `SpeechSource.BenchMarkResult`，旧版只能使用
`-Mode baseline` 跑行为对照；旧版没有新枚举，测试只用反射查找新来源，避免直接引用导致旧版
编译失败。基线对照要使用修改前源码的独立副本，例如：

```powershell
.\tools\BenchMarkSpeechCheck\run.bat -Mode baseline `
  -ModRoot .\tools\BenchMarkSpeechCheck\reports\baseline-20261221-123415-96ab0e3c\source\csharp\WkAccess
```

基线模式下新路由和正式接线检查明确记为“不适用”。每个场景由父进程另起独立子进程，避免
被动播报静态队列、横幅计时器、读屏替身和防重状态互相影响；场景 25 因此是在新进程的新会话
中运行。报告写到
`tools\BenchMarkSpeechCheck\reports\<时间-随机>\性能测试结果页播报检查报告.txt`，
并保留每个场景的 `case-<编号>.txt`、`git-state.txt` 和源码哈希。

退出码：`0` 全部通过；`3` 场景或源码检查失败；`4` 工具自身无法完成检查。

## 原 25 个场景

| 组 | 编号 | 场景 | 当前结果 |
|---|---|---|---|
| 1 占位、晚填和超时 | 1 | 设计占位页超过 20 秒反复 Poll 零提交，只警告一次；填入真数据只读一次；500/300/1000ms 节奏 | 通过 |
| 1 | 2 | 空标题不读，填真标题后只提交一次 | 通过 |
| 1 | 3 | 空平均帧率不读，填真值后只提交一次 | 通过 |
| 1 | 4 | 有效标题配 24 帧和设计时间戳也能读，重复激活和反复 Poll 不重播 | 通过 |
| 2 整段文字 | 5 | 最小样例整句逐字比对，空格和句号一致 | 通过 |
| 2 | 6 | 完整样例：顺序、CPU/GPU 兜底、提示、画质 0/15、系统 0/6、空行和占位行、嵌套读取 | 通过 |
| 3 生命周期 | 7 | 未填好就关页，随后进入有效页只读真正结果，不迟报 | 通过 |
| 3 | 8 | 切走后不迟报。同一份 62 帧结果放在页号为 74 的错页不读，换回正确页面只读一次 | 通过 |
| 3 | 9 | 已读后同页不重读；明确关页重入，同值可再读一次 | 通过 |
| 3 | 10 | 没有激活通知、页已在栈顶时，Poll 可以补读 | 通过 |
| 3 | 11 | 根控件缺失或失效不报，恢复后正常读 | 通过 |
| 3 | 12 | 普通关页不清被动队列，已提交结果仍能送达 | 通过 |
| 4 读屏兼容 | 13 | NVDA 直连可用：只直连一次，不走 Tolk | 通过 |
| 4 | 14 | 直连不可用：Tolk 只接一次 | 通过 |
| 4 | 15 | 直连返回 1717：当前结果与后续两条无关消息按顺序回退，不丢不重 | 通过 |
| 4 | 16 | 玩家主动打断在念结果不补读，下一条正常 | 通过 |
| 5 击败横幅 | 17 | 真实 `BannerHold` 占用时结果与无关被动都不抢话，正常放行后顺序各一次 | 通过 |
| 5 | 18 | 占用时按模块顺序卸载，释放旧横幅回调后旧结果不得被唤醒 | 通过 |
| 6 设置静音 | 19 | 提交时已静音：事件发布但被拦，不补念；同页不重读，新一轮可播 | 通过 |
| 6 | 20 | 结果在直连队列等待时静音，真实 `BannerHold` 正常放行也丢弃；解静音不补念 | 通过 |
| 7 快速按键 | 21 | 无横幅时连续三个菜单焦点及时进入主动通道；第三项到达时被动结果仍在飞 | 通过 |
| 8 重复接线与卸载 | 22 | 同一轮接线执行两遍：旧版记录额外播报，新版只留一份模块处理函数；观察订阅保留 | 通过 |
| 8 | 23 | `BeginStop` 后释放旧队列，结果零送达 | 通过 |
| 8 | 24 | 已投递的 Tolk 回调在停止后执行，旧内容零出声 | 通过 |
| 8 | 25 | 新进程新会话，重新初始化后仍能正常播报 | 通过 |

## 新增的同进程与时机检查

正式模式共 33 例。26 在超过 500ms 但下一拍前关页。27 连续重启三次，页面一直开着。
28 计数两层订阅和旁听，恢复旧页面委托。29 旧直连阻塞后跨轮失败，新句仍在播。
30 恢复旧备用和空闲通知。31 从路由逐个提交九种来源。32 两轮横幅互相隔离。
33 单模块重接时保留别人的队列。新增场景代码在 `RestartScenarios.cs`。
检查使用正式页面事件与策略订阅。模拟外层游戏线程检查机会，未执行完整加载器和整个 ModMain。
旧版 baseline 模式只跑 1–25，显式传旧副本时才启用历史单文件布局。正式模式不会自动回退。

### 第三阶段历史对照


用同一套测试代码、相同输入分别运行修改前快照和迁移后源码：

- 修改前（`baseline`）**25/25**；修改后（`migrated`）**25/25**。
- 正常场景的 OnAnnounce 原文、次数、直连/Tolk 文本、顺序、打断参数、静音和悬挂结果一致；
  唯一行为差异是场景 22：旧版连续接线两遍产生 **2 次**模块处理和语音送达，新版使用
  `_onBenchMarkAnnounce ??=` 与“先 `-=` 再 `+=`”，只产生 **1 次**。
- 旧版已有路由器，尚未登记性能测试来源。场景 22 单独记录旧版重复接线产生的额外播报。
- 迁移后额外运行 23 项接线/源码检查，核对 `SpeechSource` 名称/顺序/数值、当前九个来源（含第三批 ProgressReward、第四批 GeneralPopup、第七批 CombatTracker、第八批 BossRushSettlement）共同映射为
  `Passive`、空文本/未知来源、`ModMain.Init` 保存处理函数、来源、订阅次数、位置和
  `DeInit` 退订、清引用、顺序；同时确认引导、掉落、通关/Boss 结算、奖励格、`OnIdle` 和
  `SettingsMenu.Speak` 参数未被顺手改动。

### 时间字段和防重

`BenchMarkAnnouncer` 使用 `Environment.TickCount`。工具先通过反射核对正式常量
`SettleMs=500`、`RetryMs=300`、`GiveUpMs=20000`，再只调整 `_startTick` 和 `_lastTryTick`
来模拟已过时长；不设置 `_read`，不改 `_dumped`，不手动重置任何防重/已读状态，也不调用
`BenchMarkAnnouncer.Stop()` 来制造“新页”。同一进程后续场景通过真实关闭/重入页面或独立子进程
重新开始。

## 源码检查

`migrated` 模式额外检查当前工作区：

- `SpeechRouter` 的 `SpeechSource` 当前依次为 `GuidePopbox=0`、`ItemDrop=1`、`BenchMarkResult=2`、`ProgressReward=3`、`GeneralPopup=4`、`ChapterAward=5`、`EndCredits=6`、`CombatTracker=7`、`BossRushSettlement=8`；
  `SelectDelivery` 把九者明确列在同一组 `case` 中返回 `Passive`，默认仍返回 `null`；`Submit`
  仍忽略空文本、未知来源留痕后返回，只有一个 `PassiveSpeech.Announce` 出口，没有新队列、
  计时、去重、静音判断或读屏选择。
- `ModMain` 复用 `_onBenchMarkAnnounce`；`Init` 在掉落订阅之后、`SceneMonitor.Start()` 之前，
  用同一个保存的处理函数先 `-=` 再 `+=`，来源为 `SpeechSource.BenchMarkResult`；原来的直接
  `PassiveSpeech.Announce` 接线已移走且没有第二处订阅。
- `DeInit` 第一条仍是 `PassiveSpeech.BeginStop()`；在 `SceneMonitor.Stop()` 之前用同一处理函数
  退订并清空引用；`SceneMonitor.Stop()`、`BenchMarkAnnouncer.Stop()`、`PassiveSpeech.Stop()`
  各保留一次且顺序不变；被动通道先启用，结果处理函数接好后才启动策略监听，未清空其他订阅者。
- `BenchMarkAnnouncer` 仍只有原有 `OnAnnounce` 声明和一次整段发布，没有 `SpeechRouter`、
  `SpeechSource` 或直接 `PassiveSpeech.Announce`。
- `SettingsMenu.Speak` 仍是 `interrupt: true, bypassSuppress: true`，没有额外绕过横幅。

> 第三阶段第 3 项第四批追加 `SpeechSource.GeneralPopup=4` 后，本工具的源码检查按五个来源核对；
> 第三批与 2026-12-21 的历史报告原样保留，仍对应当时的来源状态。

## 真实源码与替身边界

真实运行的是 `BenchMarkAnnouncer` 的页面类名判断、根/嵌套控件读取、占位判断、字段拼句和
整段发布，`SpeechRouter` 的路由，`PassiveSpeech` 的队列、直连/Tolk 回退、静音和卸载保护，
`BannerHold` 的占用与正常放行。

替身只模拟外部环境：

- 游戏页面栈、页面根控件、`UTextBlock`、`UUserWidget` 信息行、`GSUIUtil.FindChildWidget`、
  `GSG.UIMgr` 和 `FThreading`；
- `NvdaDirect` 的探测、开始/完成、1717/取消返回和阻塞；
- `A11yTolk` 的静音、横幅 hold 队列、`interrupt`/`bypassSuppress`/`bypassBannerHold` 记录；
- `SettingsMenu` 只模拟三个菜单选项的主动通道输出：直接按 `SettingsMenu.Speak` 的
  `interrupt=true, bypassSuppress=true` 调用，**没有执行真实 F3 设置菜单输入逻辑**。
- 场景 17、18、20 使用真实 `BannerHold` 的直连占用路径。`A11yTolk` 替身虽然有静音和
  横幅暂存记录，但本批没有把它当作真实 Tolk 行为或真实读屏队列的证明。
- 没有运行整个 `ModMain`；行为测试的接线按正式写法模拟，`ModMain` 和 `SettingsMenu` 由
  源码检查读取。`SceneMonitor` 的外层后备定时器也没有运行，测试直接调用 `Poll()`，因此
  不能据此声称实机每 300ms 必读一次。

不能据此声称：真实游戏两次进页的时间、控件加载时序、外层 2 秒调度、真实 NVDA/Tolk 听感、
真实菜单按键、完整 `ModMain.Init/DeInit`、跨程序集热重载或多读屏软件差异。这些标记为待实机验证。

## 修改前基线与修改后结果

- 开工快照（当前工作区原样副本、哈希、Git 状态）：
  `reports\baseline-20261221-123415-96ab0e3c\`；其中三个任务书指纹与核对值一致：
  `ModMain.cs=5840c1b78be218596b6d8918704571504d918e9c472bd6c9f4b285a0013042ff`、
  `SpeechRouter.cs=3d211d8f836b5da9cf1daf863dd42ef60a65fb9e7ffc5632fa7fde36ac35f04b`、
  `BenchMarkAnnouncer.cs=123ddbea6017bdb1f59484b51b49f6ba2265487d1479639dba7975fc574a69c0`。
- 修改前基线（同一最终测试代码跑旧快照）：
  `reports\20261221-124339-4c052406\性能测试结果页播报检查报告.txt`
- 迁移后最终专项：
  `reports\20261221-124605-7389756a\性能测试结果页播报检查报告.txt`
- 反向验证：`reports\reverse-validation-20261221-124614\反向验证汇总.txt`，见下节。

## 反向验证

在仓库外独立副本中每次只改坏一处；每组都先编译成功，再运行完整 `migrated` 检查。要求检查
退出码为 3，并命中指定诊断。原交付报告对应前八组。独立验收后扩为十七组，全部检出才退出 0。

1. 把正式处理函数改回直接 `PassiveSpeech.Announce`：声音不变，正式接线检查必须失败。
2. 把来源错写成 `ItemDrop`。
3. 把来源错写成 `GuidePopbox`。
4. 删掉 `Init` 的先退订 `-=`。
5. 在 `Init` 额外重复订阅一次 `+=`。
6. 删除 `SpeechSource.BenchMarkResult` 的路由映射。除映射缺失诊断外，核对场景 5 发布一次、处理一次、两个通道均未收到。
7. 删掉 `Init` 的正式订阅 `+=`。
8. 删掉 `DeInit` 的卸载退订 `-=`。
9. 只按页号识别。场景 8 必须检出错误页面实际发布并送达一次。
10. 把菜单打断参数改成 false，仅在注释里保留原调用。检查必须识别真正执行的参数。
11. 取出处理函数之前就清空引用。即使退订语句仍在，也必须检出。
12. 遗漏共享通道重启。
13. 重复订阅页面变化事件，防重可能掩盖实际重复调用。
14. 旧备用消息只检查新一轮是否存活。
15. 未启动页面策略监听。
16. 漏掉旧定时任务保护。
17. 把结果等待时间缩短到 300ms。

脚本还核对每次构建退出 0、报告目录和诊断文本。故障注入只发生在仓库外临时副本，复制报告后
已删除临时副本。执行方法：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\BenchMarkSpeechCheck\Tests\run-reverse-validation.ps1
```

## 文件与产物

- 工具源码：`BenchMarkSpeechCheck.csproj`、`Program.cs`、`Scenarios.cs`、`TestModel.cs`、
  `SourceChecks.cs`、`Stubs.cs`、`GameStubs.cs`；
- 入口：`run.bat`、`run.ps1`；
- 反向验证：`Tests\run-reverse-validation.ps1`；
- 生成物（已忽略）：`bin\`、`obj\`、`reports\`；
- 主报告：`reports\<时间-随机>\性能测试结果页播报检查报告.txt`；
- 基线快照：`reports\baseline-*\`；
- 反向验证：`reports\reverse-validation-*\反向验证汇总.txt`。
