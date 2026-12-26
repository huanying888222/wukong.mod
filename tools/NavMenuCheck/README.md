# NavMenuCheck

`NavMenuCheck` 是导航菜单的回放检查工具，直接编译正式源码并在 net8.0 离线进程中由真实菜单入口驱动。它不启动游戏、不访问 `GameDir`、不部署、不读写玩家数据。当前 `--all` 共 **73** 例：既有 S00–S19 二十例，加 AD659 F2 浏览位置记忆的 A01–F06 五十二例，以及同进程连续回放 `R01-continuous-playback`。

当前正式拆分后的默认源集合是 S2：`NavMenu.cs`、`NavMenu.StoryMenu.cs`、`NavMenu.Teleport.cs`，另显式链接 `AreasData.cs`、`TeleportHelper.cs`。S0/S1 旧版回归时用 `-p:NavMenuStage=S0` 或 `-p:NavMenuStage=S1` 明确指定，不在缺文件时自动降级。

## 正式源码集合

`NavMenuCheck.csproj` 里的集合是显式的：

- 始终包含：`csharp\WkAccess\BM\Navigation\NavMenu.cs`、`AreasData.cs`、`TeleportHelper.cs`
- `NavMenuStage=S0`：只加主文件；`S1`：另加 `NavMenu.StoryMenu.cs`；`S2`（默认）：再加 `NavMenu.Teleport.cs`
- **不要用 `Condition=Exists` 自动回退**；指定了阶段但文件不存在，构建会失败。
- AD659 的浏览记忆仍实现在 `NavMenu.StoryMenu.cs` 内，没有新增生产源文件；新增的 `StoryScenarios*.cs` 是测试源码，由测试工程默认条目编译，不进入生产工程的显式编译清单。

S0/S1 必须配套使用当时版本的菜单和 TeleportHelper。当前新增断言会检出历史错误，旧版构建示例如下。

```powershell
dotnet build .\tools\NavMenuCheck\NavMenuCheck.csproj -c Release -p:NavMenuStage=S0
dotnet build .\tools\NavMenuCheck\NavMenuCheck.csproj -c Release -p:NavMenuStage=S1
```

`run.ps1` 对应环境变量为 `NAVMENUCHECK_STAGE`。仍可用 `NAVMENUCHECK_STORY_SOURCE`、`NAVMENUCHECK_TELEPORT_SOURCE` 或对应的 MSBuild 属性显式覆盖文件路径。正式工程运行时，`NavMenu` 需已经是 `public static partial class`。

构建时会通过 `Generate-SourceHashes.ps1` 把**当前显式源集合**的绝对路径和 SHA-256 编进程序。运行开始时重新计算；源文件缺失、与构建时不一致、运行中发生变化，都会以退出码 4 结束，不会把旧结果当通过。

## 运行

```powershell
.\tools\NavMenuCheck\run.bat
```

`run.bat` 调用 `run.ps1`：先删除旧的 `NavMenuCheck.dll/exe`，再 Release 构建；构建失败或未产生 DLL 返回 4，绝不运行上一次成功的 DLL。构建日志写到系统临时目录并打印路径。

也可以直接调用 DLL：

```powershell
dotnet .\tools\NavMenuCheck\bin\Release\net8.0\NavMenuCheck.dll --list
dotnet .\tools\NavMenuCheck\bin\Release\net8.0\NavMenuCheck.dll --scenario S02-backspace --out <json>
dotnet .\tools\NavMenuCheck\bin\Release\net8.0\NavMenuCheck.dll --all --outdir <报告目录>
dotnet .\tools\NavMenuCheck\bin\Release\net8.0\NavMenuCheck.dll --compare <旧报告目录> <新报告目录>
dotnet .\tools\NavMenuCheck\bin\Release\net8.0\NavMenuCheck.dll --sources
```

`--all` 每个案例启动一个独立子进程，保证静态构造函数、事件订阅、`_lastLineByChapter/_lastStationByChapterLine/_lastLockSlot/_lastBackAt` 等没有跨案例残留。单个案例的进程也是新进程。`StateProbe` 只读探针改为读取生产实际使用的两份会话字典（`LineMemory`/`StationMemory`）；旧的全局 `_lastMenuIndex/_lastLineSel` 已从生产源码删除，不保留测试专用影子状态。`NavTestState.Reset` 如被调用，会用反射清空这两份真实字典完成隔离。

`--fresh-process-probe` 是 D10 的内部子进程入口：不读取旧报告，只输出当前进程的初始模式与两份字典计数（期望 `mode=Idle lineMemory=0 stationMemory=0`），由 D10 在同一进程证明有记忆之后再启动它，用真实新进程证明重启自然清空。

### 退出码

| 码 | 含义 |
|---|---|
| 0 | 全部通过；`--compare` 表示业务记录一致 |
| 3 | 有案例业务断言失败或未执行完预定步骤 |
| 4 | 工具/构建/源码/证据问题（缺文件、构建失败、源码变化、子报告缺失、compare 输入缺失） |
| 5 | 仅 `--compare`：案例集合相同，但 BusinessFingerprint/business JSON 或状态不同 |

## 案例（最终导航源码实测）

| 编号 | 覆盖 |
|---|---|
| S00-smoke | 真实 NavMenu 静态构造；RouteFollower/DefeatSpeaker 订阅数为 1 |
| S01-menu | 两级线路/站点、未知章节/加载失败/无线路、空线路、上下回绕、进站/返回、记住上次、重复确认、长按上、退格返回；站点文本含距离 |
| S02-backspace | 空闲/线路/站点/传送确认态退格；149/150/151ms 严格边界（可控测试时钟）；每步返回值和 `_lastBackAt` |
| S03-locks | 四个锁槽、同名同坐标 A/B 对象身份、CurrentOwner 为空/非当前发起人、到达保留交互锁、手动解锁、UnlockAll、四槽 StopIfOwner 顺序/命中、同槽交接 |
| S04-events | Arrived/AutoStopped/DefeatSpeaker.Defeated；旧到达通知排队后切 B，仅清原目标 |
| S05-teleport-menu | 菜单来源传送请求/选项/取消/跨图/连续确认；真实 TeleportHelper 成功才清菜单；页面强制退出 |
| S06-teleport-locks | 建筑/交互/怪物三种锁定源询问；空槽/非空闲；取消后保留锁和导航；跨图；Shift+Enter 直传；TryTeleportInteractPoint 面板直传 |
| S07-teleport-dynamic | 确认前目标移动、请求时死亡/销毁、确认时玩家消失/死亡/销毁；带 BUC_InteractData 的怪物不走怪物快传；真实 TeleportHelper 成功 |
| S08-teleport-outcomes | 真实 TeleportHelper 失败/未确认/旧任务晚到被 B 取代；失败和未确认不清理导航/锁 |
| S09-teleport-integration | 四槽占用 + 真实 TeleportHelper 确认到达，只有确认到达才由真实菜单清理出发时的四槽；记录四次 StopIfOwner 尝试与 1 次实际命中 |
| S10-station-edges | 可选/隐藏/最后/坐标兜底/距离/备用坐标/到达半径；TryLockStation 解析失败、玩家消失，后续再锁 B |
| S11-stale-indices | 线路站点数变少后旧站点下标回退；线路列表变少后旧线路下标回退 |
| S12–S14 | 延迟的自动停止与普通到达，有无新目标时均核对原槽、最近锁和导航 |
| S15 | 同名同坐标换锁、无发起人、停止后重锁 |
| S16–S18 | 发出一次传送后换站、空槽新锁及新确认框、重开站点表。预载放行时间由测试控制 |
| S19 | 模拟起步失败，检查同槽和跨槽换锁 |

### AD659 F2 浏览位置记忆专项

| 编号 | 覆盖 |
|---|---|
| A01–A10 | 第一次打开、只浏览线路/站点、返回后重进、多次开关、向上/向下/两端循环、浏览后主动确认仍正常导航 |
| B01–B08 | 主线和多条支线分别记忆、反复切换、不同站数、同名站点、只浏览支线不进入、退出重开、返回线路表 |
| C01–C08 | 两章/三章独立、10/20/30 站示例、同线路序号、同名线路、章节未知、切图期间旧菜单、超出新数据范围 |
| D01–D10 | 空线路/空章、单线/单站、无效线路或站点下标、站数缩短、加载失败、距离无法解析、真实新进程清空 |
| E01–E10 | 纯浏览不锁、不自动导航/传送，三种取消传送路径，其它锁/导航/F3/外部入口隔离，闸门拦截，退格与长按返回一致 |
| F01–F06 | 恢复序号、线路名、站名、按当前位置重算距离（且只解析一次）、无重复播报、无额外记忆提示或提示音 |
| R01 | 同一进程连续回放：第一章主线第3站与支线一第2站纯浏览→退出重开→切第二章浏览线路/站→回第一章仍恢复 |

每步记录：操作名、返回值、模式、只读探针的状态（线路/站点下标、两份会话记忆的完整有序快照、待确认对象标签、选项、四锁标签、最近锁、上次退格时刻）、新增播报全文、真实/替身调用。每个案例保留完整 JSON 和文本报告；`BusinessFingerprint` 只覆盖业务记录，不包含进程号、运行时间、源码绝对路径等动态信息。

对象身份用 `ReferenceEquals` 比较，替身和报告用 `landmarkA`、`interactB`、`story#1` 等稳定标签；不使用运行时 `GetHashCode`。

## `--compare`

```powershell
dotnet .\tools\NavMenuCheck\bin\Release\net8.0\NavMenuCheck.dll --compare .\tools\NavMenuCheck\reports\self-tests\<时间>\formal-1 .\tools\NavMenuCheck\reports\self-tests\<时间>\formal-2
```

工具先按当前案例清单核对两边的编号、文件名、预定步骤和实际步骤，重新计算业务指纹，再比较指纹和状态。结果写入新目录的 `compare.txt`。相同返回 0，差异返回 5。缺例、重复、步骤不完整或指纹不符返回 4，双方同时漏掉同一案例也会拒绝。运行 `--all` 时须使用新目录或空目录，防止旧报告混入。

S04 和 S12–S15 检查旧通知只能处理原对象。旧版误清新目标的行为会报错。真实游戏线程是否出现这种延迟还需实机验证。

## 自测

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\NavMenuCheck\Tests\run-self-tests.ps1
```

S0/S1 回归时传显式阶段和需要的额外源：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\NavMenuCheck\Tests\run-self-tests.ps1 `
  -NavMenuStage S1
```

脚本：

1. 用 `run.ps1` 做两次正式运行，再用 `--compare` 逐例比较 BusinessFingerprint。
2. 在系统临时目录创建**隔离副本**，按显式源集合（NavMenu + AreasData + TeleportHelper + 额外 partial）“唯一命中”定位故障文本后注入，构建成功后运行指定案例，要求退出码 3 且失败落在指定步骤：
   - 站点表退格直接退出；
   - 150ms 边界改成 `<=`；
   - 交接改成按同名判断；
   - 取消锁定点传送误清锁；
   - 确认使用旧坐标；
   - 带交互数据的怪物误走怪物快传；
   - 到达清理遗漏交互槽；
   - 到达、自动停止两条路径分别错误地读取执行时的发起人；
   - 传送成功误停新导航，或关闭新菜单。
3. 验证缺源码/构建失败返回 4 且不留下旧 DLL 被运行。
4. 验证运行中修改正式源码会被检测为工具失败（退出码 4）。
5. 反向副本及失败证据保存在 `reports\self-tests\<时间>\reverse\<故障名>\`。

自测的故障定位不是写死 `NavMenu.cs`：它遍历本次显式源集合，要求目标文本在集合中恰好出现 1 次。S1/S2 移动方法后，只要传入新的 StoryMenu/Teleport 源文件，仍按同一机制定位。

### AD659 专项证据脚本

修前复现需要升级前的干净快照。以下示例中 $before 指向保留旧源码及旧工具的工程根目录。日常回归和反向验证无需此快照。输出目录必须是新路径。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\NavMenuCheck\Tests\run-story-before-repro.ps1 -OriginalTool "$before\tools\NavMenuCheck" -OriginalStory "$before\csharp\WkAccess\BM\Navigation\NavMenu.StoryMenu.cs" -OutRoot .\tools\NavMenuCheck\reports\before-repro
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\NavMenuCheck\Tests\run-story-reverse.ps1 -OutRoot .\tools\NavMenuCheck\reports\reverse-verification
```

- `run-story-before-repro.ps1` 用交付中保存的修前工具/修前 `NavMenu.StoryMenu.cs` 快照建独立副本，再放入 `Tests\PreChangeRepro.cs`（正常正式工程通过 `Tests\**\*.cs` 排除），跑 P01/P02 证明“只浏览退出丢失”和“不同线路共用站点下标”确实复现；不改动正式源码。该脚本要求输出目录事先不存在。
- `run-story-reverse.ps1` 为八类故障各建一份独立临时源码副本，先成功编译再跑指定真实入口场景，要求退出码 3 且失败步骤/断言精确命中；随后用正式源码跑同场景及全量 73 例要求通过。它只删自己创建的临时目录，不覆盖旧报告；输出目录也必须不存在。脚本文件带 UTF-8 BOM，供 Windows PowerShell 5.1 正确读取中文。
- `PreChangeRepro.cs` 引用的是修前 `StateProbe.LastMenuIndex/LastLineSel`，只可在上述修前副本编译；当前正式测试工程将其排除。

## 替身与模拟边界

真实执行：

- `NavMenu.cs`（真实菜单入口、锁槽、确认、退格、清理、四槽顺序）。
- `AreasData.cs`（真实 `NormalizeName` 等；测试不调用文件加载）。
- `TeleportHelper.cs`（真实结果链、真实 `Task.Delay` 时序、真实 `NavMenu.CaptureTeleportCleanup` 保存的清理动作）。
- .NET 的 `Task.Run`、`DateTime.UtcNow`、`Task.Delay`。

替身：

- `RouteFollower`：只记录 `StartFollowTo/StopIfOwner/Stop/CurrentOwner/IsFollowing/TrySpeakBeaconPoint/SpeakHeadingGuide`，提供 `Arrived/AutoStopped` 手动触发；不寻路、不讲话、不启动每帧泵。`RaiseArrived/RaiseAutoStopped` 先触发事件再清 owner，模拟正式 `FinishFollow` 顺序。
- `StoryData`：合成章节/线路/站点和可控 `ResolveStation`；`GetLines` 保留正式“无 lines 时 Route 包成主线”的回退。
- `EnvironmentScanner`：扫描结果由测试设置；`AzimuthToWord`/`FormatAliveTarget` 按正式文本规则实现；不枚举真实 actor。
- `EnvironmentScanSpeaker`、`SettingsMenu`、`MenuGate`、`KeyTable`、`GameTargetLock`、`CameraTurnKeys`、`GameFrameTick`：最小记录/可配置替身；不实现真实页面、键位、原生锁定、镜头或定时器。
- `MapBoundsProvider`：由测试配置同图/跨图结果，并记录 `trustedCoords`；不读取地图资产。
- `WaypointSonar`、`WorldEntityScanner`、`SpatialBeep`、`A11yTolk`、`A11yLog`：记录/可配置替身；不接入真实读屏或音频。
- `BUC_InteractData`、`BUC_UnitBarInfoData`、`BUS/BPS` 事件集、`BGU_*`：纯 C# 替身；需要事件可手动触发；不连接游戏程序集。
- `InteractLanding`、`TeleportPreloader`、`BGUFuncLibActorTransformCS`：可配置落点/预载/移动；`BGUSetActorLocation` 只移动 FakePawn/FakeActor。测试不把假的传送结果当成到达；到达必须由真实 `TeleportHelper` 核验并调用真实 `NavMenu.OnTeleportArrived`。
- 测试时钟：在 `WkAccess.BM.Navigation` 命名空间放入同名 `Environment` 类型遮蔽 `System.Environment`，只提供 `TickCount`，用来精确测 149/150/151ms。判断表达式未改。
- 游戏线程：`FThreading.RunOnGameThread` 默认立即执行；排队模式下手动 `FlushQueued`，用于“旧 Arrived 回调排队后切 B”的压力观察。

未覆盖/已知缺口：

- 不链接真实 `RouteFollower`，因此导航起步失败、寻路失败、真实到达/自动停止产生逻辑不在本工具验证范围，由 `RouteFollowCheck` 和真机负责。
- `MapBoundsProvider` 内部“地图未知/候选资产加载失败”等分支不真实执行，只验证菜单传给它的坐标/名称/`hasLiveActor`/`trustedCoords` 和返回值处理。
- `GameTargetLock` 原生锁定、`SettingsMenu`/`MenuGate` 真实页面判断、`CameraTurnKeys`、真实读屏、真实输入和键位不执行；`OnDownLongPress` 只验证到委托替身，不验证原生锁定成功/失败分支。
- `NavMenu.SpeakTarget` 的 300ms `Task.Run` 延迟播报路径未作为本工具重点；工具运行真实任务，若后续加入该路径需要额外等待。
- 预加载的实际游戏流送、交互锚点算法、真实移动接口和落地物理不验证。

## 构建警告

当前构建 0 错误、1 条既有警告：

```
NavMenu.cs: warning CS8604: BUC_InteractData?.GetReadOnlyData<BUC_InteractData>(AActor actor) 的 actor 可能为 null
```

该警告来自正式源码，未修改正式源码去消除它。
