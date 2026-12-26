# PageHelpCheck — AD659 第17、32项离线专项

从本独立副本根运行 `.\tools\PageHelpCheck\run.bat -Rebuild`。它用本机 .NET 8 SDK 构建一个 net8 控制台程序，直接链接我们交付的四个生产文件，报告写入 `tools\PageHelpCheck\out\main\PageHelpCheck.json`，控制台同目录为 `console.log`。退出码：0=全过；1=行为断言失败；4=构建/工具错误。该工具不启动游戏、不访问真实控制器、声卡或读屏；`A11yTolk`、`FKey`、`KeyTable.KeyName`、测试用事实源均在本目录测试桩中，绝不进入生产程序集。

## 直接链接的生产文件

- `BM/UI/PageHelpModels.cs`：被动事实、按键来源与优先级的数据形状。
- `A11yMod/PageHelpAction.cs`：显式查询、单条状态机、实时重新解析、隔离回调、读屏与退出。
- `A11yMod/PageHelpInput.cs`：真实 `FKey` 适配器及帮助接管的按下/松开账。
- `A11yMod/PageHelpFixed.cs`：从本副本 F2/F3/复查/属性菜单输入代码逐项核对的固定操作表。

生产另有 `BM/UI/PageHelpFacts.cs`：真实游戏提示池捕获、原生绑定读取、MOD 界面判别与临时输入隔离。它依赖游戏/Harmony类型，只在主副本与镜像完整编译中验证，不由本 net8 工具直接链接；普通 H 用例只替换事实源与输出边界。

主副本普通模式共 **104** 条 H 断言。临时完整镜像另链接镜像专用 `PageHelpBindingMirror.cs`（同签名学生5替身），加 **W01–W08**，共 **112** 条。镜像专用文件不在 `files/`，最终清理时随镜像删除。

## 用例索引

| 编号 | 目的 |
|---|---|
| H01–H21 | 首次只一条“按键＋动作”、逐条上下、首尾不绕回、Home/End、退出静默；非主动查询零读取零播报；帮助内其他键和修饰键吞下、松开不透传 |
| H30–H39 | 首条优先级、隐藏/不可用过滤、操作ID与同文去重、空表“暂无可用操作”、淘汰非界面、清理空白换行 |
| H50–H60 | 同焦点可用性/文字变化现场刷新、页面复用/焦点失效/弹窗变化退出、公开 Close 后无旧表、事实源异常或 null 不打开/不播/不执行底层 |
| H70–H88 | 注入的 MOD 键查询、键盘↔手柄独立视图、切换只播设备和当前一条、绑定改到 F7 或清空即时反映、查询抛错只跳过该条 |
| H100–H110 | 当前绑定打开后迟到松开、整轮浏览含 F1/E/Enter/Tab 零底层执行、Esc 退出后的松开、重复初始化清账、手柄 B/A/十字键 |
| H120–H139 | 从真实固定表取 F3 试听/确认/退格、复查键盘与空手柄表、F2 键盘/手柄各条、改绑后 E→G、L3 保留 |
| H200–H210 | 原生页先隔离后朗读；拒绝隔离不打开不念旧行；Close/Stop 只释放自己一次的块；重复 TryOpen、读屏抛错、重复初始化、关闭后 Handle 无操作 |
| Before | `Before\BeforeProbe.csproj` 不链接任何本项生产代码：同一 15 个输入事件在修前基线全部透传、0 朗读、0 消费、不打开；是缺功能对照，不冒充运行旧实现 |
| W01–W08 | 只在完整临时镜像：实际 `PageHelpBindingMirror` 同签名替身从 F10/临时手柄绑定进入 `TryOpen`，经实际 `PageHelpInput` 翻听/切设备/关闭，至实际固定表输出；仍不是游戏实机 |

`PageHelpCheck.json` 含 `checks/passed/failed/exitCode/productionSha256/failureIds/observations/traceForBeforeAfter`。`traceForBeforeAfter` 是固定15步的听感对照；最终主报告见 `delivery/Help/evidence/quickcheck/`，同输入修前见 `delivery/Help/evidence/before/BeforeProbe.json`。

## 反向故障

```powershell
& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\PageHelpCheck\faults.ps1
```

脚本只在 `tools/PageHelpCheck/.faults` 的独立临时副本复制四个纯生产源，逐个注入 F01–F07，强制 `-t:Rebuild`，验证新 DLL 的 LastWriteTimeUtc、编译成功、退出码非零且报告 `failureIds` 含指定目标。它不改主副本生产源，结束后删除变异树并检查前后四个 SHA-256 相等。不要改 `$ErrorActionPreference`、删目标断言或用旧 DLL 重跑代替。完整结果见 `delivery/Help/evidence/faults/faults-summary.json`。

## 接线镜像

`run.ps1 -ModRoot <mirror>\csharp\WkAccess -MirrorRoot <mirror> -Wired -Rebuild` 用 `IncludeMirrorAdapter=true` 定义 `MIRROR_ADAPTER`，只在该次工具编译中附加镜像专用替身。最终工作副本已清理 `_mirror`；镜像产生的 112 项报告存 `delivery/Help/evidence/wiring/PageHelpCheck.json`。老师实机联合入口应遵守 `02-接线补丁与老师操作.md`，不要把临时 F10/Back 或替身文件带入成品。

普通主副本文件是唯一交付源。完成后停止使用工具；`bin/obj/out` 是临时构建物，不属于交付。
