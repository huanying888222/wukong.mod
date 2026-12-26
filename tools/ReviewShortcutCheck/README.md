# ReviewShortcutCheck — AD659-05 第 23 项语音复查独立快捷键

在本副本根目录离线运行：

```powershell
.\tools\ReviewShortcutCheck\run.bat
$LASTEXITCODE
```

`run.bat` → `run.ps1` 每次新建 `reports\run-yyyyMMdd-HHmmss-<8位标识>\`，先清旧产物、`-t:Rebuild`，再运行新 DLL。退出码：`0` 全过；`1` 有行为断言失败；`4` 工具/构建/报告完整性错误。`results.txt` 逐项实际值，`results.json` 同内容的机器可读记录；`build.log`、`console.log`、`inputs.sha256`、退出码均保存在报告目录。运行中会复核链接的生产源码/工具源未被改。

## 直接链接的真正生产代码

`ReviewShortcutCheck.csproj` 的 `ModRoot` 默认指向主副本 `csharp\WkAccess`，直接链接：

- `BM/UI/ReviewMode.cs`：真实原复查门及本项新增的幂等 `OpenAtLatest`；原有 `Toggle`、`TryHandleKey`、`Prev/Next/ReadCurrent` 均真。
- `A11yMod/ReviewShortcutAction.cs`：真实 `TryOpen(bool gamepad)` 及互斥/消费判定。
- `A11yMod/ReviewShortcutGamepad.cs`：真实门内手柄适配、按住账、开门同一下抑制。
- `A11yMod/KeyTable.cs`、`A11yMod/KeyboardPoller.cs`：真实键表匹配、修饰键、按下沿/自动重复/前台/改键优先分发。
- `A11y/SpeechHistory.cs`、`HistoryCursor.cs`：真实内存 200 条、稳定 ID、游标、自录边界。

只替换外部环境：`Stubs.cs` 的游戏/Windows 键鼠状态包装、键值（`FKey/EKeys`）、读屏出口（仅记录不发声）、`MonotonicClock`、事件集/游戏线程泵、`SettingsMenu/NavMenu/PlayerAttrMenu/ConfirmSpeaker/MenuGate/KeyCapture` 等互斥状态或未交付组端点。没有复制生产算法另写一份。

主副本测试用 **测试内临时键表项 F9** 接到 `ReviewShortcutAction.TryOpen(false)`，仅用于开发期端到端回放；主副本生产 `KeyBindings` 没有 `kb.menu.history`，默认仍未分配。`K07` 在未登记临时键时实跑 F9 不开门、不回调。`PadDriver` 是设备事件与尚未交付的统一绑定分发替身，按隔离镜像 XInput 的先后次序调用真实 `TryOpen(true)` → `ReviewShortcutGamepad.HandleKey`。

## 隔离镜像模式

临时完整接线镜像存在时（交付时已清理，可依 `patches` 重建）：

```powershell
.\tools\ReviewShortcutCheck\run.bat -ModRoot .\.rkwork\wiring-mirror\csharp\WkAccess -MirrorWired `
  -ReportRoot .\evidence\01-special\final-mirror -RunName final-clean
```

`-MirrorWired` 同时定义 `MIRROR_WIRED` 并自动链接镜像中的 `A11yMod\ReviewShortcutBindingAdapter.cs` 与同签名 `ModBindingCore.MirrorOnly.cs`。设置值经 `ReviewShortcutBindingAdapter.Register` 登记到替身；临时键盘 **F9**、临时手柄 **Gamepad_Special_Left(Back)** 都从“绑定分发 → 委托回调 → 真实 TryOpen/门内适配”到达实际读屏记录桩。仅该模式与 `mirror-only` 文件含临时键，禁止合并生产。

镜像 28 条和主副本 28 条同样要求全部通过；`evidence\01-special\final-{main,mirror}\final-clean\` 是最终原始证据。`evidence\01-special\xinput-replay\` 另外引用真实镜像 `XInputPoller.OnKeyDown/OnKeyUp`：利用 ControlBoundaryCheck 的隔离编译桩，经同签名手柄绑定替身驱动真实本组动作/适配器，核验开门、四方向、A、B、其它键吞下、尾巴、恢复原分发及旧按住复位，12/12（`XR00…XR11`）。该回放只把 ReviewMode 记录桩换成调用计数器来观察入口；复查真实行为仍由主工具 28 条核对。

## 用例清单（28）

`cases.txt` 与报告逐一核对、禁止漏项重名。主工具 `Program.cs` 内可查每项输入和实际断言，摘要如下：

- `K01…K12`：临时键盘入口从最新开始；空表/新条；0→1/200/201 边界；浏览新增不漂移、当前条被挤出；独立双按/重复按住/修饰键不关闭、Ctrl+Enter 不清；PageUp/PageDown/Home/End/Enter 门内不串丹药；未绑定静默；失焦/改键态/消费语义；与 F3/F2、设置/剧情/传送/属性/确认/场景闸门互斥；已有 F3 入口、旧关闭、Start/Stop 热重载和旧门不叠层。
- `S01…S03`：新旧入口同容器同游标；复查播报及翻阅不写历史；6000ms 绕过旧同文去重后重读仍绝不回写。
- `P01…P13`：同签名手柄绑定开门且同一下不二次动作；四方向原菜单习惯；A 重读/B 返回；其它键全吞；未绑定不抢门关分发、旧 F3 门仍可手柄浏览；键盘/F3/快捷开同一门；重复边沿；关门重开最新；关门后方向尾巴不扫描；开门清旧按住账；B 关门同时仍按住方向的全部尾巴；门禁；恢复原分发。

## 反向与警告工具

```powershell
python -X utf8 .\tools\ReviewShortcutCheck\reverse.py
python -X utf8 .\tools\ReviewShortcutCheck\compare_warnings.py
```

`reverse.py` 每次清建 `.rkwork\reverse`，在独立源+工具副本内只注入一处变异；先完整重建必须 exit0 且新 DLL 存在，再运行必须 exit1 且报告里的 `[FAIL] 指定case | 指定token | ...` 命中。七项摘要/完整日志/差异保存在 `.rkwork\reverse\summary`（最终副本存于 `evidence\05-reverse`）；脚本只在七项全检出任一指定行为失败时 exit0。它不改主副本。

`compare_warnings.py` 解析 UTF-16LE 构建日志，把 dotnet 逐条重复列出的同一条折回一次；按相对文件、编号、正文、次数组成多重集比较开工主副本与最终四份构建，不屏蔽警告。位置变化只单列 `position_only_changes`，不计成“内容相同但忽略”。

`before-probe` 是修前实跑探针源（从开工备份原字节的 ReviewMode/KeyboardPoller/KeyTable 编译，只有外部桩）；最终探针报告已归档 `evidence\01-special\before-probe`，不是一键 run.bat 的依赖。
