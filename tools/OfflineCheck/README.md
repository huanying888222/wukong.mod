# OfflineCheck 统一离线检查

在仓库根目录执行这一条命令，会依次跑完路线、语音、卸载隔离与调度器停止、传送结果四套离线检查：

```powershell
.\tools\OfflineCheck\run.bat
$LASTEXITCODE
```

也可以从其他工作目录，用这个批处理的绝对路径调用。脚本从自身位置定位仓库，不需要手动进入四个工具目录，也不会等待按键或弹窗。

加入 TeleportCheck 后，本机实测约 5 到 7 分钟。看到某一套开始后，等它结束才会打印下一行进度。每套默认最多运行 1200 秒。必要时可以用 `.\tools\OfflineCheck\run.bat -SuiteTimeoutSeconds 600` 只调整本轮的单项超时。

运行结束时，控制台最后一行会打印总报告的绝对路径，例如：

```text
tools\OfflineCheck\reports\20261220-182519-d4ce47a2\离线检查总报告.txt
```

每次运行都在 `tools\OfflineCheck\reports\` 下新建“时间 + 随机后缀”的独立目录，不清空旧报告。目录中保存：

- `离线检查总报告.txt`：本次总报告。
- 每套的 `完整自测标准输出.txt`、`完整自测标准错误.txt`。
- 每套的完整 `reports\` 副本：自测汇总、两次正式报告、原始事件、故障对照日志和证据。

## 先看哪里

打开总报告后，最先看前面几行：

```text
本轮验收通过，四套检查均已完成，没有发现新增异常。
模组仍有已知问题和路线警告。正式检查综合状态 2（仅有已知问题或警告），统一入口退出 0。
路线　286 条中加载 285 条，未加载 1 条，警告 9 条。
语音　8 个场景已完成，未发现已知问题或新增异常。
卸载与调度器　7 个场景已完成，未发现已知问题或新增异常。
传送　20 个场景已完成，未发现已知问题或新增异常。
```

这些数字从本次结果读取，不是写死的通过条件。

### “验收通过”为什么仍有已知问题

这里有两层结果：

1. **模组当前行为**：四套正式检查的综合状态。`0` 表示通过；`2` 表示只有已登记问题或警告；`3` 表示出现新增异常；`4` 表示未能完成可信检查。综合时按 4、3、2、0 的优先级取值。
2. **本轮完整验收**：统一入口的退出码。`0` 表示四套完整自测都执行完、自测和正式报告一致、没有新增异常；`1` 表示验收未通过或未完成。

因此，总入口退出 `0` 表示“本轮检查可信、没有新增异常”，**不表示模组没有已知问题**。已知问题、路线警告和新增异常是不同概念：

- 已知问题会按标识列出，例如路线未加载的 `known-skipped-route-260`；`PS-DIRECT-CURRENT-LOST`、`LC-UNPATCH-OTHER`、`LC-PUMP-AFTER-STOP` 等登记定义仍保留用于回归识别。
- 路线几何警告是警告，不等于 9 个已经确认的缺陷。
- LifecycleCheck 中 H01 的两处补丁丢失只算一个已知根因 `LC-UNPATCH-OTHER`；T03 的多条旧回调只算一个根因 `LC-PUMP-AFTER-STOP`。
- LifecycleCheck 的 T05 检查备用线程接管后游戏帧恢复的普通任务和慢任务交接，并核对同一任务不会重叠执行。
- TeleportCheck 当前没有登记已知问题；它的 20 个场景覆盖成功、失败、未确认、补踢、落空保底、固定偏移、交互点、怪物快速传送和旧任务被取代。
- 某条已知问题以后修好、已知数量减少时，汇总不会因此拒绝通过。

### 没通过时先看哪个文件

按总报告里的顺序看：

1. **“二、未通过原因”**：每一条都写明套名和具体原因。
2. **“三、依赖与运行环境”**：依赖缺失、版本不符或超时会单列，不应误判成正式模组的新缺陷。
3. **该套的 `完整自测标准错误.txt`**：脚本运行错误通常最先出现在这里。
4. **该套的 `完整自测标准输出.txt`** 和 `reports\verification\verification-summary.txt`：看工具自身测试和完整自测状态。
5. **两次正式报告**：正式行为状态、已知/新增问题、警告和场景状态以它们为准。

`fault-*` 文件和完整自测控制台里的 `3`、`4` 是故障对照故意制造的，不是正式检查失败。本工具判断正式结果时只读取本轮两份指定正式报告和自测汇总，不从控制台日志里搜关键字或数字。

## 单独复查

在仓库根目录，可以单独运行四套工具的完整自测：

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\RouteCheck\Tests\run-self-tests.ps1
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\SpeechCheck\Tests\run-self-tests.ps1
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\LifecycleCheck\Tests\run-self-tests.ps1
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\TeleportCheck\Tests\run-self-tests.ps1
```

每条命令执行完都会输出该套的自测汇总。它们会在各自工具的 `reports\verification\` 中重新写验证结果，**运行前若要保留该目录里的旧记录，请先另存**。统一入口不会改这些原目录，它会把结果复制到自己的新运行目录。

`RouteCheck\run.bat` 不带参数运行时会在结束后暂停等待按键。本统一入口不调用子工具的 `run.bat`，而是调用四套工具的完整自测脚本。

## 依赖和检查方法

本工具不安装依赖。只使用本机已有的 Windows PowerShell、Git、.NET 8 SDK、本机 NuGet 缓存中的 Harmony 2.3.3 和 Windows PowerShell 自带的 `Get-FileHash`。

### Windows PowerShell

必须在 Windows PowerShell 5.1（Desktop）中运行。`run.bat` 会固定调用系统目录的 Windows PowerShell。

```powershell
powershell.exe -NoProfile -Command "$PSVersionTable.PSVersion.ToString()"
```

### Git

RouteCheck 的完整自测需要读取临时 Git 仓库状态；统一入口也会用 Git 读取原仓库的分支、提交和工作区状态。

```powershell
git --version
```

### .NET 8 SDK

四套工具和目标为 `net8.0`；统一入口要求 `dotnet --list-sdks` 中能看到 `8.x` SDK。

```powershell
dotnet --list-sdks
```

### Harmony 2.3.3

LifecycleCheck 需要本机 NuGet 缓存中的 `Lib.Harmony 2.3.3` net8.0 程序集，默认路径为：

```text
%USERPROFILE%\.nuget\packages\lib.harmony\2.3.3\lib\net8.0\0Harmony.dll
```

检查：

```powershell
Test-Path "$env:USERPROFILE\.nuget\packages\lib.harmony\2.3.3\lib\net8.0\0Harmony.dll"
```

也可以用环境变量 `LIFECYCLECHECK_HARMONY_DLL` 指向其他同名版本。实际加载到的版本和路径会写进报告。

### Get-FileHash

从 PowerShell 7 或其他终端调用时，`run.bat` 会让本次启动的 Windows PowerShell 优先加载自己的系统模块，避免不同版本互相干扰。这个调整仅对本次运行有效，不会修改系统设置。

RouteCheck 和 SpeechCheck 的现有脚本会用到 `Get-FileHash`。统一入口会在实际启动的 Windows PowerShell 中检查该命令：

```powershell
powershell.exe -NoProfile -Command "Get-Command Get-FileHash"
```

缺少其中任何依赖时，本工具不会安装它们，而会在总报告的“依赖与运行环境”和“未通过原因”中写明缺少什么。此时对应检查应视为“未完成”，不能据此判断正式模组出现了新缺陷；先补齐环境再重跑。

### 如果构建特别慢

在受限终端里，如果多次构建都多等约 20 秒，可以从仓库根目录用下面的命令做一次对照。它只对本次检查关闭 C# 编译器共享，不改变系统设置。验收副本用时约 4 分 23 秒。不同机器耗时会有差别。

```powershell
cmd.exe /d /c 'set "UseSharedCompilation=false" && tools\OfflineCheck\run.bat'
$LASTEXITCODE
```

## 隔离和保留证据

统一入口按当前工作区的内容复制一份最小运行副本到系统临时目录：只复制四套工具的源码、项目文件、脚本、已知清单、RouteCheck 的 `Tests\Fixtures`、LifecycleCheck 的 `SourceGen`、TeleportCheck 的场景/样本文件和本题需要的正式输入文件。路线检查的正式输入现在还包括 `csharp\WkAccess\BM\Navigation\BundledPathReader.cs` 和 `csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs`，与 `RouteFollower.cs`、`AreasData.cs` 和 `bundled-paths.json` 一起复制并核对运行前后 SHA-256。不复制原仓库 `.git`，不复制 `bin`、`obj`、`generated`、`reports`、旧 DLL 或其他输出；必要时只在副本中执行 `git init -q`，不提交、不设远端。

四套完整自测在副本中依次运行，各用一个独立的 Windows PowerShell 子进程。某套缺少文件或失败时，只要条件允许，仍继续后面的检查。

每套优先用 Windows 作业对象管理本次启动的进程。超时后只结束该套进程及其后代。作业对象不可用时，按本轮子进程的 PID 调用 `taskkill /T /F`。若系统拒绝终止进程，总报告会提示无法确认清理结果。请按本次运行时间和副本路径核实，避免按进程名批量结束其他程序。

每轮开始和结束都会核对：

- 复制到副本的正式输入和工具文件是否与源文件内容一致；
- 原仓库正式输入的运行前/运行后哈希；
- 原仓库分支、提交和工作区状态；
- `OfflineCheck`、RouteCheck、SpeechCheck、LifecycleCheck、TeleportCheck 已有报告是否被增删改；
- 当前批次的输出路径是否为新建的独立目录。

原仓库正式输入在本轮运行期间发生变化时，报告会注明本批结果已过期。输出目录（包括 `reports`）如果是目录联接或符号链接，本工具拒绝写入；不会原地截断已存在的文件，也不会递归清空旧 `reports`。临时目录只在确认位于系统临时目录、名称由本工具生成后才清理。

总报告顶部的“原仓库版本”来自原仓库本身；各套子报告里的“仓库根目录”“工具目录”等路径指向本轮运行副本。总报告和证据路径指向原仓库下的本轮证据目录。

## 测试样本和边界

路线匹配、语音送达、补丁所有权、启动/停止和回调时序、传送结果分别由四套工具判断，本工具不重写检测算法，也不修复正式模组缺陷。

离线检查不能证明：

- 游戏内路线实际可走、NavMesh 寻路和实机导航正常；
- 真实 NVDA 桥、真实 Tolk/读屏的听感和朗读完成情况；
- 游戏线程时序、真实按键打断；
- 热重载、多程序集交接、Mono/net472 运行环境；
- 完整 `ModMain.Init/DeInit` 或实机补丁挂接。
- 真实游戏内传送落点、交互提示、转向、空间提示音或导航菜单清理效果。

这些仍需要实机验证。本工具不部署、不启动或关闭游戏、不读写存档、不调用真实读屏、不修改正式源码或各套工具，也不接入发布流程。

### 两份报告看起来一样也可能有问题

统一入口会先逐份核对报告，再比较两次结论。比如两份语音报告都写着 8/8，但其中一项换了编号，或者最后一个场景的原始事件没有写完，入口会拒绝通过。路线报告中的加载条数、正反向、单向和边界统计也要对得上。基础统计、端点匹配、单向限制或边界检查确实发现新问题时，会保留正式状态 3。

若将来修改了子工具的场景编号、章节名或报告格式，需要同步检查 `Summary.ps1` 和汇总自测样本。已知问题修好后允许减少，不需要改成固定数量。

## 汇总逻辑自测

不重跑四套真实工具，直接用小型样本和模拟套件验证汇总调度和失败分支：

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\OfflineCheck\Tests\run-self-tests.ps1
```

该脚本运行 52 项检查。它先用独立样本核对场景身份、明细、路线统计、传送问题和退出状态，再用临时模拟套件验证全健康、只有警告、已知问题减少、新增异常、只有一份报告、报告截断、两次结果矛盾、脚本非零但报告写通过、脚本返回 0 但报告含新增、未知退出码、场景缺失、单套超时、子进程树终止范围、报告目录联接、旧报告与硬链接保护、含中文空格路径和外部工作目录。模拟套件只写小型样本报告，不调用真实四套检查，也不会递归启动本自测。

结果保存在 `tools\OfflineCheck\reports\self-tests\<时间>-<随机>\`，脚本最后会打印 `verification-summary.txt` 路径。当前自测脚本不改正式输入；原仓库 Git 状态前后应一致。

## 文件与产物

```text
tools\OfflineCheck\
├── run.bat                    统一入口，保留退出码，不暂停
├── run.ps1                    调度、隔离复制、超时、证据保存和报告生成
├── Summary.ps1                只读汇总判断逻辑
├── Tests\run-self-tests.ps1   小型样本和模拟套件自测
├── README.md                  本说明
├── 工作报告.md                第 4 项开发与验证记录
├── .gitignore                 忽略 reports/
└── reports/                   每次运行的结果、证据和自测结果（不入 Git）
```

当前 v1.8.5 正式模组在本机基线为：路线 286 条中加载 285 条、1 条已知未加载、9 条几何警告；语音 8 个场景全部通过；卸载与调度器 7 个场景全部通过，H01/T03 登记项暂留但当前未复现；传送 20 个场景全部通过，没有已知问题。这些数字只用于说明当前状态，不是写死的验收条件；实际结果以每次运行的总报告和正式报告为准。
