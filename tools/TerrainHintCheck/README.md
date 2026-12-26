# TerrainHintCheck — 第 71 项八处特殊地形提示专项离线回放

## 一键运行

```powershell
.\tools\TerrainHintCheck\run.bat
```

只构建并运行本工具（net8 控制台）。不启动游戏、不调用真实读屏/HID/NVDA、不部署。退出码：0 全部通过；3 有行为断言失败；4 工具/源码指纹/证据失败。每次报告写入 `tools\TerrainHintCheck\reports\run-<本机时间>-<id>\report.txt`；`reports\latest.txt` 指向最近一次报告。

## 链接的真实生产来源

`TerrainHintCheck.csproj` 直接链接 `csharp\WkAccess` 下的 `RouteMarks.cs`、`TerrainHint.cs`、`TerrainHintPolicy.cs`、`RouteFollower.cs/.State/.Arrival/.Deviation/.Matching`、`BundledPathReader.cs`、`RoutePlanner.cs`、`NarrowCenterline.cs`、`AreasData.cs`、`FailureLog.cs`。构建时 `Generate-SourceHashes.ps1` 计算这些源及 `bundled-marks.json` 的 SHA-256 并编入程序；整批结束后重新计算，若中途换了源则退出4。运行报告开头也记录逐文件哈希。

`Models.cs`、`ReplayEngine.cs`、`ReplayRuntime.cs`、`VirtualEnvironment.cs`、`RepoPaths.cs`、`FixtureJson.cs`、`Stubs\*.cs` 是只模拟设备/引擎/时间/输出/既有导航依赖的回放替身，来源于本副本既有 `tools\RouteFollowCheck`；不是第二套寻路、方向、规则或文案算法。`RepoPaths.ToolDir`、A11y 替身与旧检查日志只服务本工具。

## 覆盖

- `L01–L04`：实际 `RouteMarks.LoadBundled` + `AreasData.JsonParser` 读取正式文件；逐字段核对参考八条；旧十二条原文与旧六跳、BYS“跳！”；重复 `LoadBundled`；标记文件缺失/损坏时不猜。
- `G01–G08`：八个真实入口逐点正向、停留、越过/背离、阈外抖动、离开500cm/360cm留滞再回、三阈值刚内/相等/刚外、错图。
- `P01–P04`：零向量/垂直 v/dot=0/入口重合/非有限数/无下一方向；原点玩家有效；空坏点隔离与读屏异常吸收后去重；显式重置/切图复位的留滞边界。
- `I01–I18`：用回放引擎驱动真实 `RouteFollower.StartFollowTo/RequestRepath/Stop` 与 `FollowStep`、正式路线库与游戏帧泵。含八条真实内置路线接近（两条目的地在入口时的到达前提示）、双向石缝反侧、错图、错层181cm、缺玩家、旧声呐锚点、关停重开/旧回调、切目标、主动重询、CG暂停恢复、换目标复位；还核对无新节拍/自动转向调用，旧回调停止后不响应。

`G` 边界断言和 `L01` 旧标记输出是反向故障的指定观察点，见 `Tests\run-reverse-validation.bat`。

R01 至 R05 用真实出口段回放反向来路和正常来路。全量共 39 例、409 条检查。几何对照数据取自同目录 manual-points.json。

## 反向验证

```powershell
.\tools\TerrainHintCheck\Tests\run-reverse-validation.bat
```

每个故障建立本仓根 `.tr\<runid>` 下的短路径独立源码副本，只改一处，先 Release 重新编译（`build_exit=0` 且新 DLL 存在），再用新 DLL 跑指定用例；要求 `test_exit=3` 且日志命中该故障的指定断言。逐故障的构建/测试日志、变更前后文件副本与差异写在 `tools\TerrainHintCheck\reports\reverse-validation-<stamp>-<id>\work\`；临时构建副本在收集证据后删除，随后自动在主副本干净重建并全量复跑。

## 静态几何证据

```powershell
python .\tools\TerrainHintCheck\geometry_report.py
```

从本副本原数据重新计算八条最近路线、切线、落差、正向按下一顶点采样的命中区间并写 `tools\TerrainHintCheck\reports\geometry\`；不改生产数据，不补猜坐标或方向。
