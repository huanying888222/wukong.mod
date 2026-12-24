# RouteFollowCheck 导航跟随离线回放

本工具用于 WkAccess 第四阶段第 2 项导航正式拆分后的回放。它把同一组位置和操作交给正式导航代码，逐拍记录选路、播报、重算、停止和目标交接。它独立运行，未接入 OfflineCheck。

本轮在拆分前复修后完成路线匹配、偏离判断、到达判断和导航运行状态四步拆分，旧的 246 例全部保留。E2.18 改为检查换目标时清掉旧换层记录，B 自己的换层由 E2.29–32 继续验证。新增 26 例的输入见 `Scenarios/ReviewCases.cs`，断言见 `Expectations/ReviewChecks.cs`。

- B1.21–28 覆盖直线长度、起点、900 厘米两侧相邻的单精度坐标，以及首段为斜线时的累计误差。
- E2.25–28 和 E2.34–35 覆盖桥中换向、同向、解锁重启、直接反向起步、弯桥掉头和同目标走到桥尾。换向导致纠偏侧别改变时立即提示，之后同侧且恰好满两秒不重复。
- E2.29–32 对照首次换层、不换层和连续切换。E2.33 核对切换后返回新目标的真实末点。
- D3.12–18 覆盖剧情恢复时跳过两个接力点，最后一段成功、失败、继续原段、主动刷新、问路期间换目标或停后重启。逐拍核对坐标、接力游标、实际路径末点与发起人。

## 运行环境

- Windows；
- .NET 8 SDK；
- Windows PowerShell（自测脚本）；
- 不需要游戏进程、Harmony、Git 或 NuGet 包。

## 两条常用命令

在仓库根目录执行：

```powershell
.\tools\RouteFollowCheck\run.bat
Write-Output $LASTEXITCODE

powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\RouteFollowCheck\Tests\run-self-tests.ps1
Write-Output $LASTEXITCODE
```

`run.bat` 每次先删除旧 DLL，再以 Release 重新构建；构建失败直接返回 4，绝不运行上一次的成功程序。工具默认新建唯一报告目录，不覆盖历史报告。

常用参数：

| 参数 | 说明 |
|---|---|
| `--list` | 列出全部场景编号、组、类别和标题 |
| `--compare <旧报告目录> <新报告目录>` | 只读对照两个目录中的 summary.json 与 behaviors.json。要求子例清单一致。对照模式返回 0 表示轨迹一致，3 表示有差异，4 表示不能比较。两次回放本身的退出码另看各自报告 |
| `--case <编号>` | 只跑一个场景，可重复 |
| `--group <组>` | 只跑一组，可重复 |
| `--timestamp <文本>` | 固定报告中的检查时间，便于两轮逐字节比较 |
| `--out <目录>` | 指定输出目录；目录已存在且非空时拒绝写入 |
| `--keep-temp` | 保留本轮系统临时证据根目录 |
| `--timeout-ms <毫秒>` | 单个子进程超时，默认 120000 |
| `--help`、`-h` | 显示帮助 |

单场景复跑示例：

```powershell
.\tools\RouteFollowCheck\run.bat --case C1.11
.\tools\RouteFollowCheck\run.bat --group D2 --timestamp 固定文本
```

## 退出码

| 退出码 | 含义 |
|---|---|
| `0` | 没有行为异常，也没有已复现的当前源码疑点或压力差异 |
| `3` | 存在行为异常、当前源码疑点复现，或压力实验出现差异 |
| `4` | 工具或证据不全：输入缺失/变化、清单与实现不符、子进程超时、构建失败、结果文件缺失、未约定的寻路请求、漏掉约定调用、观测失效等 |

`3` 不会把疑点写成“通过”，也没有 known-issues 豁免。整改后基线的 8 条当前疑点在报告中单列并仍然返回 3；4 个压力实验只记录观察，不冒充已实机验证。

## 五大类、19 组、246 个场景

按实际子例统计：

| 类别 | 组 | 子例数 |
|---|---|---:|
| A 发起与选路 | A1 起步/失败、A2 正式库、A3 端点与规划器、A4 备用/接力 | 17+5+10+8 |
| B 偏离、换层与重询 | B1 偏离阈值与 9 米精度、B2 重规划、B3 换层、B4 重询/节点/进度 | 28+8+14+10 |
| C 到达和截断续航 | C1 普通与剧情站到达、C2 内置末端闸门、C3 续航 | 11+7+9 |
| D 窄桥与剧情 | D1 四条正式中线和合成中线、D2 纠偏/节流/静默桥、D3 剧情与静默失败 | 7+10+18 |
| E 连续操作 | E1 切换/owner、E2 旧状态与切目标边界、E3 注销/交错、E4 监听器重入、E5 起步返回与剧情恢复 | 3+35+10+4+32 |

具体编号、标题和结果在 `--list`、报告和 `behaviors.json` 中。

## 输入、期望和实测分开存放

- **输入**：`Scenarios/` 下的场景脚本和合成数据构造器。运行时会用当前磁盘的正式 `bundled-paths.json` / `bundled-narrow.json` 逐字节副本，或把合成数据写进系统临时目录。`inputs/files/<sha256>.json` 保留实际用到的原始 JSON，`inputs/cases/` 和 `inputs/manifest.json` 保存每个子例的输入清单与哈希。
- **期望**：`Expectations/` 下的检查代码。普通运行只读这些核准断言，不写回、不边跑边改。
- **实测**：`raw/<编号>.json` 为每个子例的原始记录；`behaviors.json` 是机器可比总表；`报告.txt` 是可读报告；`logs/` 是子进程输出。报告目录默认为 `tools\RouteFollowCheck\reports\run-*`。
- **机器比较**：固定 `--timestamp`、文化、时钟、场景顺序和对象编号后，两轮 `behaviors.json` 应逐字节一致。以后换一份正式源码，可只比较行为表和逐拍记录；源码版本与哈希单独列在 `报告.txt` / `source-hashes.txt`，不能把哈希相同当作行为相同。

跨版本时运行 `run.bat --compare 旧报告目录 新报告目录`。只忽略各子例的 SourceFingerprint，输入数据指纹、时间线、事件、原文、检查结果均参与对照。每个变化的场景优先打印第一处时间线差异。运行中发现源码或输入变化时，原回放退出 4。

独立验收增加了 B3.10、B3.11 两例，让高差 300 和 301 厘米的远段与正上方的近段竞争。C2.6、C2.7 分别让玩家离末点 299 和 300 厘米，同时固定离目标 250 厘米。学生初版报告中的 126 例保留。整改第一批保留原 130 例编号，把 A1.7、A1.8、E3.4 转为正常检查，并新增 15 例角色失效、起步身份与失败清理场景；学生交付时共 145 例。

老师补修后保留原编号并新增 E5 的 32 例。第二批新增 18 例 E2（切目标后的重询、高差、末端、等待、窄桥节流）和 6 例等待边界，第三批新增 4 例 D3（静默失败、方向失败短句、接力失败）、3 例静默窄桥和 12 例 B1（9 米精度与多种几何）。复修后共 246 例，242 个普通通过、0 个源码疑点、4 个压力观察，完整回放退出 0。A1.14 改为等第一次有效位置再判断剧情推进。E5.1 至 E5.14 沿用老师隔离复验编号，全部按修复后的目标预约请求。E5.15 至 E5.32 扩展到发起人解锁、连续换目标、备用和接力、剧情距离边界、手动重询、角色失效与有效原点。输入在 Scenarios/StartupRecoveryCases.cs，断言在 Expectations/StartupRecoveryChecks.cs。

E5 在寻路替身已经记录请求、尚未交回结果时插入停止或换目标操作。停止前已经发出的请求和接力提示仍保留。以实际登记、最终路径、目标、信标、事件和语音判定，不以牌面目标名代替路线核对。这些测试不证明实机线程交错的发生频率。

疑点脚本记录旧现象。任一检查不符时按行为异常或证据不全处理。正式修复后应逐例改写为正常场景，核对正常结果及不应再出现的旧行为，相应更新寻路脚本和自测分类数。不能只靠旧现象消失判通过。

## 真实源码复用

项目直接链接编译当前磁盘上的完整文件：

- `csharp\WkAccess\BM\Navigation\RouteFollower.cs`
- `csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs`
- `csharp\WkAccess\BM\Navigation\RouteFollower.Deviation.cs`
- `csharp\WkAccess\BM\Navigation\RouteFollower.Arrival.cs`
- `csharp\WkAccess\BM\Navigation\RouteFollower.State.cs`
- `csharp\WkAccess\BM\Navigation\BundledPathReader.cs`
- `csharp\WkAccess\BM\Navigation\RoutePlanner.cs`
- `csharp\WkAccess\BM\Navigation\NarrowCenterline.cs`
- `csharp\WkAccess\BM\Navigation\AreasData.cs`

真实执行 `LoadBundledPaths`、`StartFollowTo`、`FollowMain`、`ComputeRoute`、`FollowStep`、`FinishFollow`、`RoutePlanner.TryPlan`、`NarrowCenterline.ParseNarrowFile/SetLines/Update/TryAnchor`。工具没有第二套路线解析、选路、投影、到达、偏离、楼层或窄桥算法。

### 只模拟的边界

- 玩家/角色对象、地图名、朝向、剧情 CG、角色为空/销毁；
- 游戏寻路返回值（正常、空列表、null、单点、截断、异常、备用点）；
- 游戏线程队列。E3.4 在起步调用尚未返回时插入另一方的 Stop，放行回调后才返回。这个顺序用同步嵌套模拟，真实线程是否发生同样交错仍待验证。
- `GameFrameTick` 登记表：首次立刻到期、按实际执行时间加间隔、不补漏帧、按引用注销；
- `A11yTolk`、`A11yLog`、`NavigationBeacon`、`AutoPath`、`RouteMarks`、`RouteRecorder`、`GameFrameTick`、`EnvironmentScanner.AzimuthToWord` 等边界。

时间通过编译期 `global using Environment = VirtualEnvironment` 指向虚拟时钟；工具自身文件、进程和系统时间写 `System.Environment`。

`NavigationBeacon` 是替身，只声称调用和传参正确；窄桥锚点方向由真实的 `NarrowCenterline.TryAnchor` 直接读出。`RouteRecorder` 是开发版记录的替身，记录 `ComputeRoute` 原因、目标、模式和完整点序。

### 不能由本工具证明的事

真实 NavMesh 可走性、真实玩家实际过桥、剧情 CG 恢复后的完整游戏表现、真实 NVDA/Tolk 听感、真实游戏帧线程与竞争、真实跨程序集热重载、完整 `ModMain.Init/DeInit`、真实菜单解锁均待实机。虚拟坐标走完不等于角色能在游戏里自动走完。

## 整改后的当前疑点

当前没有源码疑点，也没有把这些场景写成“通过”以外的分类：

- 第二批的 `E2.2`、`E2.3`、`E2.4`、`E2.6` 和第三批的 `B1.6`、`D2.7`、`D3.7` 均已修复并转为正常检查。
- `E2.5` 用原输入、目标坐标不同、1999/2000/2001 毫秒、左右换侧、出桥再进、换桥和反向通行回放确认：短时间同侧防重复是正常节流，**规则确认，未改生产行为**。

仍有 4 条**仅人为压力实验**（不是 NavMenu 的正常动作）：`E3.2` 强行调用已保存旧委托、`E3.3` 到达监听器内 Stop/Start、`E4.3` 监听器内 StopIfOwner、`E4.4` 监听器内切换目标。它们不冒充真实菜单解锁、真实线程竞争或热重载。

## 自测

`Tests\run-self-tests.ps1` 会在系统临时目录建立副本，验证：

- 同一版本独立跑两轮，`behaviors.json` 逐字节一致；
- 无 `bin`/`obj`/`generated`/历史报告的干净副本可构建并跑通；
- 删除关键输入目录、场景清单漏项、旧 DLL 存在时构建失败，都不会误用旧产物；四个职责文件逐一缺失时构建失败；运行中改动任一职责文件会使本批结果失效；
- 44 个独立行为故障均须先编译成功，原场景健康，变体命中指定失败检查。05、12、17、18、20、25、35、36、39 要求退出 4，同时核对指定的额外或缺失寻路；其余 35 组退出 3。其他工具错误不能算检出。
- 正式库没有真实疑点时，用隔离副本里的可控旧故障探针 `X1.1` 验证：第一轮稳定复现、第二轮在旧故障上再加错播判为行为异常，两轮即使同为退出 3，`--compare` 也能定位到具体时间线和错误文字。另检查无原始报告、无指定差异、夹杂无关工具错误这三种情况不会误判成功。
- 工具自身测试不会改动正式源码、正式 JSON、已有工具或历史报告。当前共 143 项检查，含上述 44 组故障与四个职责文件的缺失、改动保护。

验证证据在本工具 `reports\verification\` 的新唯一目录中；每次自测开始打印具体路径。

## 目录

```text
RouteFollowCheck/
├── README.md
├── RouteFollowCheck.csproj
├── run.bat
├── Program.cs / ReplayEngine.cs / Models.cs ...
├── Stubs/                边界替身
├── Scenarios/            输入脚本、合成数据构造、场景清单
├── Expectations/         核准期望
├── Tests/run-self-tests.ps1
├── reports/              报告、原始记录、输入副本、自测（不入 Git）
└── bin/ obj/             构建输出（不入 Git）
```

本工具不递归复制项目根目录、不跟随 `GameDir` 联接、不启动游戏、不部署、不读写存档或个人配置、不操作公开仓库或远端、不暂存/提交/推送/切分支/reset/clean。
