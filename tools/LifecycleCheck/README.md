# LifecycleCheck 使用说明

LifecycleCheck 是 WkAccess 架构优化第一阶段第 3 项和第二阶段第 5 项的离线检查工具，回答三个问题：

1. 同时安装两个模组时，卸载 WkAccess 是否只影响自己的补丁，另一个模组的补丁是否还能工作；
2. 每帧回调已经挂上但还没触发时马上卸载，静默期后旧任务会不会自己又运行；同一进程重新启动后，同一项任务会不会跑两份。
3. 备用线程接管后游戏帧恢复时，普通任务和正在执行的慢任务能否安全交回游戏线程，同一任务会不会重叠执行。

工具只编译、提取并运行正式模组中的相关源码，不执行整套 `ModMain.Init/DeInit`，不启动游戏，不部署，不修改正式源码、路线、语音模块或存档。

## 运行环境

- .NET 8 SDK（工具本身目标为 `net8.0`）；
- 本机 NuGet 缓存中的 `Lib.Harmony 2.3.3` net8.0 程序集，默认路径：
  `%USERPROFILE%\.nuget\packages\lib.harmony\2.3.3\lib\net8.0\0Harmony.dll`；
- 可用环境变量 `LIFECYCLECHECK_HARMONY_DLL` 或 MSBuild 参数 `-p:HarmonyDll=...` 指定其他路径。

构建时会把 `Lib.Harmony` 复制到工具输出目录。运行时报告加载到的程序集版本、路径和 .NET 运行时。

## 两条命令

在仓库根目录执行：

```powershell
.\tools\LifecycleCheck\run.bat
$LASTEXITCODE

powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\LifecycleCheck\Tests\run-self-tests.ps1
$LASTEXITCODE
```

`run.bat` 会先删除旧 DLL，再重新构建并运行；构建失败时不会启动旧程序。`run-self-tests.ps1` 验证工具自身、两次正式检查以及临时副本中的健康和故障对照。

## 七个场景

| 编号 | 做什么 | 健康目标 | 当前预计 |
|---|---|---|---|
| H01 | A 用正式 WkAccess Harmony 实例给共享目标打补丁，B 用独立 ID 给共享和独立目标打补丁，然后执行从 `ModMain.DeInit` 提取的卸载语句 | A 的补丁消失，B 两处补丁保留并各命中一次，原方法仍执行 | 通过（登记项保留） |
| H02 | 同样打补丁，但明确按 A 的 Harmony ID 清理，再按 B 的 ID 清理 | A 消失、B 保留，最后只剩原方法 | 通过（对照场景） |
| T01 | `HookMounted=true`，登记两个任务，`StartDriver` 调用两次，主线程送三帧，取消一项，再等过静默阈值 | 帧内每项按预期执行、回调在送帧线程；静默期无备用线程驱动 | 通过 |
| T02 | `HookMounted=true`，登记任务后 `StartDriver`，全程不送帧 | 静默阈值前无回调，之后备用线程实际驱动并继续执行 | 通过（备用接管正对照） |
| T03 | 与 T02 相同，但启动返回后立刻执行从 `DeInit` 提取的 `StopPump`，之后完整观察至少 12 秒 | 停止后无旧任务回调 | 通过（登记项保留） |
| T04 | 第一轮 `HookMounted=false`，等待备用线程真实触发并停止；同一进程 `Reset` 后第二轮 `HookMounted=true`、登记新任务、`StartDriver` 两次，逐帧核对 | 旧驱动退出、旧任务不再运行；新任务每帧只增加 1 次 | 通过 |
| T05 | `HookMounted=true`、全程无帧直到备用线程实际执行；让慢任务停在门闩上，再在同一轮运行中由主线程送首帧，分别核对普通任务和仍未结束的慢任务 | 首帧交接后普通任务由游戏线程执行；慢任务不重叠，释放后能结束；备用线程不再触发新任务，后续帧继续执行 | 通过 |

每个场景是独立子进程。T04 的两轮在同一进程内完成；T05 的备用线程接管、首帧交接和后续帧也在同一进程、同一轮运行中完成，中途不调用 `StopPump` 或 `Reset`。

## 判定与退出码

工具把健康目标、实际观察、已知问题分类分开记录：

| 退出码 | 含义 |
|---|---|
| 0 | 七个场景全部健康 |
| 2 | 只有 `known-issues.json` 中已登记的已知问题 |
| 3 | 出现任何新增行为异常 |
| 4 | 无法完成可信验证：证据不足、前置条件不成立、超时、子进程失败、提取/构建/哈希/报告失败等 |

上表适用于主程序。完整自测脚本在工具自测通过、两次正式检查均完整、结论一致且均返回 0 或 2 时退出 0。其他情形退出非零。两次比较保留每帧增量、所有者、驱动来源及问题分类，允许时间、线程编号和备用线程回调总次数波动。已修好的缺陷无需再次注入修复，跳过的对照不计入通过数。

主程序聚合优先级为 4、3、2、0。已知问题与新增问题可以同时存在，两边都保留。

当前登记（`known-issues.json` 暂时保留，当前正式基线七个场景均通过）：

- `LC-UNPATCH-OTHER`（H01）：A 的正式无范围卸载调用误删 B 的补丁；
- `LC-PUMP-AFTER-STOP`（T03）：停止后等待中的监测仍可能启动备用线程并执行旧任务。

已知问题不能只凭场景号、固定日志、固定线程名、版本号或异常总数放行。H01 必须看到 B 补丁卸载前真实存在且命中、卸载后消失且不再命中；T03 必须看到无帧、启动后立即停止、没有再次启动、完整观察窗口内出现备用线程实际回调。只有警告日志、只有线程名或只有状态字段，都不算实际回调。

T03 分开核对停止前、停止过程中和停止返回后的回调，并用原始事件核对各时点的计数。首次备用线程回调必须在静默期届满后才符合已知问题。提前启动并持续运行属于新增异常。单独出现的其他线程异常会另行列出。T04 的停止前运行次数保留在动态记录中。

## 源码提取

- `SourceGen` 使用 .NET SDK 自带的 Roslyn 语法树解析 `ModMain.cs`；
- 从 `namespace WkAccess` 的 `class WkAccess` 提取 `HarmonyId`、`LegacyHarmonyIds`、`_harmony` 的字段定义；
- 从无参实例方法 `Init` 提取 `GameFrameTick.Reset()`、`GameFrameTick.StartDriver()`，从 `DeInit` 提取 `GameFrameTick.StopPump()` 和 `_harmony.UnpatchAll(...)`；
- 生成最小桥接类并编译，只执行从正式方法体提取的入口语句；
- 无参 `UnpatchAll()` 与限定 `UnpatchAll(HarmonyId)` 都原样保留；删除、无法识别的接收对象、多个冲突调用、分支、提前返回、局部函数、无法识别的参数都会明确提取失败并使构建退出 4；
- 注释、字符串和当前稳定版未启用的条件编译分支不参与定位。

如果方法内的同名局部变量可能改变调用对象或参数，提取器会拒绝构建。提取清单记录真实卸载语句的字符位置和长度，自测脚本会先比对源码哈希，再在副本中替换该语句。无参数和带 HarmonyId 的两种写法都能定位。

构建时记录参与编译/提取的源文件路径和 SHA256；运行时再次核对。源码缺失、变化或构建过期时停止，不运行旧程序。

`GameFrameTick.cs` 和 `BuildInfo.cs` 是直接链接编译的正式源码。`GameFrameTickPatch.cs` 只核对哈希，不编译；工具用自己的测试代码显式设置 `HookMounted`，不执行真实补丁挂接。

## 真实源码与替身边界

- 真实：`GameFrameTick.cs` 的线程、计时、锁、登记表、所有权、启动/停止逻辑；从 `ModMain` 提取的字段、初始化和卸载语句；真实 `Lib.Harmony 2.3.3`；真实 .NET 线程和计时。
- 替身：`A11yLog` 只把 Info/Warning/Error 记入事件；`HookMounted` 由测试置位；帧由测试主线程调用 `OnFrame()` 模拟；Harmony 只给工具自己定义的测试方法打补丁。
- 没有执行：整套 `ModMain.Init/DeInit`、真实游戏补丁挂接、Mono/net472 运行时、热重载/多程序集交接、真实读屏/音频和玩家按键。正式模组目标为 net472，离线结果不能替代游戏内验证。

## 报告与证据

默认路径：

- 主报告：`tools\LifecycleCheck\reports\生命周期检查报告.txt`
- 原始事件和控制台日志：`tools\LifecycleCheck\reports\events\`
- 完整自测汇总：`tools\LifecycleCheck\reports\verification\verification-summary.txt`
- 两次正式检查：`formal-1.txt`、`formal-2.txt`、对应的 `.console.txt` 与 `run1-events\`、`run2-events\`
- 临时副本实验：`fault-*.txt`、`fault-*-run.console.txt`、`fault-*-build.console.txt`、`fault-*-reports\`

报告只写到本工具的 `reports` 目录。主程序拒绝目录联接、符号链接和硬链接。自测脚本复制副本报告时逐级检查归档路径，遇到已有硬链接时只替换归档文件名，保留外部文件内容。工具不会递归清空旧报告。主报告使用 UTF-8 带 BOM 的中文纯文本，先给结论，再列证据和原始事件。

## 自测覆盖

`Tests\run-self-tests.ps1` 会：

- 构建工具并运行 `--self-test` 判断逻辑测试；
- 完整运行两次正式检查并比较稳定判定（忽略检查时间和动态记录）；
- 在系统临时目录的最小副本中验证：
  - 限定卸载范围；
  - 注释、字符串、多行排版、当前稳定版未启用的条件编译分支和其他方法中的同名调用；
  - 停止后监测失效；
  - 两种健康对照同时生效；
  - 重复回调故障；
  - 移除单项防重入保护后 T05 检出慢任务重叠、T03 仍通过；
  - 报告路径、硬链接、目录联接保护；
  - 过期构建、缺失源码、缺失场景、子进程无结果；
  - 各提取失败类型和缺失 Harmony 依赖；
- 只清理本次创建的临时目录；不递归清空用户旧报告。
