# ControllerTableCheck（AD659-05 学生4 第27项）

零轮询、纯离线的本组专项回放。**不是实机验收**：外部游戏控件/页面/输入/焦点/读屏/保存均用 `Stubs.cs` 替身；生产代码直接链接 `ModRoot` 下的五份本组源文件，由真实 Harmony 挂载后从真实入口/焦点/按键事件驱动到输出。

## 一键复跑（修后 / 主副本生产新文件）

在工作副本根目录：

```powershell
.\tools\ControllerTableCheck\run.bat
```

- 退出码 `0`＝全部断言通过；`3`＝有失败；构建失败为 dotnet 非零。
- 输出：屏幕 PASS/FAIL；`tools\ControllerTableCheck\reports\final\results.json`（UTF-8、机器可读，含 `passed/failed/results/trace/script` 与源文件哈希）。
- 只链接 `NativeKeyText.cs`（沿用基线）及本组新增 `NativeGamepadKeyList.cs`、`NativeGamepadSettings.cs`、`PadTableRuntime.cs`、`Patches\PadTablePatch.cs`。不链接主副本的公开原件；主副本这些新文件“可编译、功能未在公开入口触发”，完整接线在镜像。
- 最近一次主副本结果：**460/460，failed=0，exit=0**。五份源执行前后 SHA-256 一致。
- 需要 .NET 8 运行时/ SDK 与已缓存 `Lib.Harmony 2.3.3`，不需要游戏路径/游戏进程/真实设备。

链接完整接线镜像生产源码：

```powershell
$m = (Resolve-Path .\work\wired\csharp\WkAccess).Path
$out = Join-Path $PWD 'work\ctc-wired-build\'
dotnet build .\tools\ControllerTableCheck\ControllerTableCheck.csproj -c Release -t:Rebuild -p:ModRoot=$m "-p:BaseOutputPath=$out" -p:NuGetAudit=false -p:UseSharedCompilation=false
dotnet "$out\Release\net8.0\ControllerTableCheck.dll" --mod-root $m --report-dir .\work\final\ctc-wired
```

## 覆盖编号

`results.json` 的 `Id` 可机器筛选：`G` 挂载/插行/幂等（起点 `G01-three`）；`M` 焦点只念名、导航（`M01-focus-name` 等）；`N` 原生控制器行/对换/禁改/设备/迟到；`R` 两份只读表、分类、键盘/手柄往返、只读拒绝、返回和按住账；`H` 第三入口未绑定/false/异常/true 接管、Return、重绑、解绑、隐藏；`L` 池回收/重建/部分失败/卸载/重载；`A` 全表逐条往返、84条×2、8分类。
共 460 条，其中特意用实际 `Browse` 对 84 条×2 表逐行往返检查（`A-T1-*`/`A-T2-*` 与 `A-rt-*`）。

`trace` 记录读表关键状态；`script` 是修前/修后同输入脚本的修后输出（见 `Before\`）。

## 修前对照

`Before\BeforeProbe.csproj` **只链接未修改的基线 `BUI_Button.cs` 快照**（H_FocusEnter），其它为外部空桩；不含本组新模块/算法。修前脚本同修后 `RunReplayScript`：原生末行聚焦 → 下方向 → 确认。

```powershell
dotnet run -c Release --project .\tools\ControllerTableCheck\Before\BeforeProbe.csproj -p:NuGetAudit=false -- --report-dir .\work\final\before
```

修前实测（`--exit 0`）：原生 4 行、新增入口 0；聚焦末行原文 1 条“手柄振动，关闭。”；下方向仍留 nativeLast、无新增表播报、原生导航调用 1；确认仍激活原生末行 1 次、无表/无屏蔽；原生保存 0。
修后同输入：4 原生 + 3 入口；聚焦仍读同一原文；下方向焦点进入 `newEntry` 并仅念“手柄类型一按键表”；确认进入只读表并屏蔽原页，原生末行激活增量 0；原生保存 0。两份 `script` 字段逐行同构。

## 反向注入

`reverse_validate.py` 对当前 `csharp\WkAccess` 的五份生产源逐项在 `tools\ControllerTableCheck\.work\reverse\Fxx\src` 独立复制、单点改坏、`-t:Rebuild` 到独立 `out`（构建 exit0 且新 DLL 存在才算编译成功），再运行该 DLL，要求**指定断言**在报告中失败且退出非零。7 项：F01 重复插行→`G01-three`；F02 聚焦自动展开→`M01-focus-name`；F03 类型二读成类型一→`R28-type2-light`；F04 对换后仍报旧值→`N04-swap-new`；F05 A 同时触发原生行→`R17-a-readonly`；F06 返回焦点错位→`R21-esc`；F07 未接编辑器假报成功→`H01-unbound`。

```powershell
python -X utf8 .\tools\ControllerTableCheck\reverse_validate.py
```

最近一次：`REVERSE_RESULT total=7 attempted=7 detected=7 exit=0`。全量摘要与逐项编译/运行日志在交付 `evidence\reverse-validation`。试跑教训：初版故障 F02 只让焦点打开只读表仍会在“未绑定第三入口”的重复聚焦上递归崩溃，因无报告不算检出；已把该故障限制到前两行入口使其仍能产出指定行为失败报告，旧试跑日志一并留痕。

## 边界

`Stubs.cs` 只替身外部引擎/原生存储形状；真实游戏的 UMG 克隆/滚动/池布局、热重载与真实手柄/读屏必须实机验收。`Before\BaselineSnapshot\BUI_Button.cs` 是开工基线原件副本，仅用于对照，不是待应用补丁。`work\wired` 中 `PadTableMirrorEditor.cs`、`PadTableDependencyStub.cs` 属镜像/旧工具测试替身，不在生产补丁或主副本。
