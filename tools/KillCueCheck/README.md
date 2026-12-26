# KillCueCheck — 第 50 项击杀提示音效离线专项

## 一键复跑

```powershell
# 在仓库根目录运行
.\tools\KillCueCheck\run.bat
```

只做离线编译/运行，不启动游戏、不播放真实设备、不调用真实读屏。依赖仓库已有的 .NET SDK 与本机
NAudio 2.2.1 缓存（`%USERPROFILE%\.nuget\packages\naudio.core|naudio.winmm\2.2.1`），不下载依赖。

- 报告写到 `tools\KillCueCheck\reports\<时间>-<后缀>\KillCueCheck-报告.txt`，旁有 `build.log`、`source-inputs.txt`。
- 退出码：`0` 全过；`3` 有失败断言；`4` 工具/构建/输入错误。77 个专项：`selected=77 passed=77 failed=0 exit=0`。
- 需要单测一个用例时，可先让脚本完成一次构建，再直接运行
  `dotnet tools\KillCueCheck\bin\Release\net8.0\KillCueCheck.dll --filter A01 --source-root <csharp\WkAccess>`。

## 设置菜单来源

默认直接编译当前源码的 SettingsMenu.cs，并从 SettingsRegistry.cs 抽取所需类型和方法。C08 在同一配置里关闭击杀提示、返回导航辅助、把建筑扫描设为固定 500 米并重载。扫描策略链接正式源码，自动地图值由替身提供。

## 真实代码与替身边界

直接编译生产源码：`KillCueAudio.cs`、`KillCueFacts.cs`、`KillCueSignal.cs`、`KillCueSettings.cs`、
`KillCueRuntime.cs`、`KillCuePolicy.cs`、`DefeatSpeaker.cs`、`WkConfig.cs`、已接线 `SettingsMenu.cs`，
以及上段抽取的注册表方法。测试走真实的 `Evt_BGW_BeKilled` 订阅/委托、`DefeatSpeaker` 转交、
`BGUIsEnemyTeam` 敌我判断调用、归属图遍历、方位换算、去重/场景重置、设置 Bool 读写、WkConfig JSON
落盘/重读、菜单 `OnDown/OnEnter/OnBack` 导航、NAudio WAV 解码、HRIR 卷积与真实混音器。

替身只在边界：`GameStubs.cs` 模拟引擎 actor/controller/world、游戏事件集和敌我函数、读屏/日志、
与第 50 项无关的旧模块；`AudioProbe.RecordingWavePlayer` 只模拟声卡设备并从真实 `KillCuePcmProvider`
读取实际输出 PCM。`Cases.Settings.cs` 把菜单每键防抖时戳归零（只控制时间），不绕过任何导航/判定。
`Cases.Direction.cs` 用独立重算的 HRIR 参考核对写出样本；`AudioProbe.ExpectedDirectional` 不参与生产判断。

## 专项分组

- A01–A24：玩家本体/控制器/Instigator/InstigatorController/Owner/分身的归属、正/反例、链深 8/9、环、缺失、抛错；旧分支保留。
- B01–B10：一次死亡重复回包、同名不同实例、范围三杀、原生地址复用 ABA、换世界/地图/关卡、同场景换角色、旧世界对象、独立冷却。
- C01–C07：缺项默认开、真实 F3 菜单三级进出、落盘重载、坏配置默认、关时记实体重开不补响、播放中关闭只清本路、Runtime 重启仍关。
- D01–D21：正前/右/左/后 HRIR，听者 Yaw，同点/高度差/NaN/Infinity/Yaw 异常/控制器缺失的普通音回退，HRIR 或 WAV 缺失/损坏、设备 Init/Play 失败及恢复、普通立体声样本保真、尾音完整与限幅。
- E01–E09：未接线实际形态、Boss 旧三路仍一条、重复 Init、Runtime 重启释放旧设备、Stop 后旧委托、重订后的旧闭包 token、Stop 幂等与 Dispose 抛错、关闭不毁设备、零复查零朗读。

## 反向故障注入

```powershell
python tools\KillCueCheck\faults.py --evidence-dir <证据目录>
```

`faults.py` 为每个错误单独复制 `tool + 最小生产输入树` 到 `_fault_runs\...`，只改一处源文本，先编译
（必须 exit 0 且产出新 DLL），再只跑指定行为用例（必须 exit 3 且 FAIL 命中预期片段），随后删除该树，
从干净副本重建并跑全量 77/77。共 12 项：F01 小怪过滤之后、F02 删归属、F03 漏分身、F04 同名合并、
F05 关闭仍响、F06 方向未知丢音、F07 误写复查、F08 漏减听者 Yaw、F09 换图不清账、F10 旧回调 token 不校验、F11 空闲音频不结束、F12 旧会话误用新入口。
`change.txt` 有源文件前后 SHA-256、旧/新片段；`faults-summary.json` 有各退出码/哈希/目标断言/恢复结果。
运行结束清 `_fault_runs`，证据留在传入的交付目录。

## 其余脚本

- `extract_menu.py <csharp\WkAccess> <生成文件>`：切片并写 provenance。
- `compare_warnings.py baseline candidates...`：从 MSBuild 日志读取 Windows PowerShell 的 UTF-16 或 UTF-8；
  按文件、CS 编号、正文、原始出现次数比较多重集；行/列位移单列（镜像 ModMain 下移 2 行是预期接线）。

本工具不改现有 `tools/CombatTrackerSpeechCheck`、`ReviewSessionCheck`（仅其 csproj 多链接一个无依赖的
`KillCueSignal.cs`，单列交付）、`SubscriptionCheck` 的断言/观察项；未新增或修改游戏 DLL。
