# ScanRadiusCheck —— 第59项自定义扫描范围离线检查

在副本根目录运行：

```powershell
.\tools\ScanRadiusCheck\run.bat
```

退出码：`0` 全部通过；`3` 行为断言失败；`4` 输入、来源指纹、构建或工具错误。全量清理版 **50/50 通过，失败 0**。正常全量会有一次真实的 60 秒等待，用于验证 `MapBoundsProvider` 既有失败缓存到期后由下一次主动读取恢复，不是轮询。

## 链接/抽取边界

- 直接链接生产源码：`BM/Navigation/ScanRadiusPolicy.cs`、`MapBoundsProvider.cs`、`EnvironmentScanner.cs`，`A11yMod/ScanRadiusSettings.cs`、`WkConfig.cs`。
- run.ps1 默认从当前正式源码抽取以下内容。
  - `SettingsRegistry.cs` 的 `SettingKind`/`SettingDef`/`SettingGroup`、`ApplyLoaded`、`ReadBool`…`CycleNext`（含真实的 `ValueText` 持久化/读句）；
  - `SettingsMenu.cs` 的 `CurrentText`，原样回放 F3 读句；
  - 同时核对接线文本（`Register(nav)`、Cycle 实时读句、白名单、SceneMonitor 换图/卸载失效）。
- 运行前后按 SHA-256 核对 9 份正式输入。正式工程构建仍使用完整真实项目，不使用本工具替身。

## 测试替身（只模拟外部世界）

`TestDoubles*.cs` / `InputDoubles.cs`：游戏引擎/UI 数据对象、地图资产 `LoadObject`、玩家位置、时间/环境计数、WkConfig 独立临时路径、读屏输出捕获。没有任何真实读屏、键盘、手柄、网络或游戏进程。所有扫描候选与地图尺寸都注入内存。

## 场景覆盖（50 例）

- `S59-01`…`S59-15`：默认、全表 F3 浏览、Cycle 首尾循环、固定档持久化往返、自动档只保存 0、旧配置无键、越界/错误类型、删除配置/重复初始化恢复默认；建筑自动读句实时随图。
- `S59-E-30/60/100/150/200/300`：怪物真实 `ScanEnemies` 路径，逐档内/等于/外，其他两类半径不变。
- `S59-I-50/100/150/200/300`：真实 `ScanInteractables` 的 ECS 全量分支；`S59-I-supplement` 清单补充与去重；`S59-I-fallback` 图标字典兜底在150档读取120/150；`S59-I-fallback-only-empty` 保留“仅前两路为空才兜底”。
- `S59-B-auto-small/regular/large`：真实 `ScanBuildings`，地图 3-4-5 尺寸下自动分别夹到 80 / 精确 140 / 夹到 400；`S59-B-fixed-100…500` 全固定档（含固定 500 不被 400 截断）；`S59-B-merge` 两来源去重；`S59-B-cross-fixed-auto` 固定500跨图后切回自动按新图80。
- `S59-M-fail-150`：大图400→换图后当前图直接资产读取失败→150（同时放了仍可加载的旧候选图10作诱饵，自动档不得拿它的140）；`S59-M-cache-60s`：失败后同身份60秒内不重试，到期后下一次读取才重算140；`S59-M-identity-recover`：`levelId=-1` 但地图名恢复时立即重算；`S59-M-same-id-reload`：同编号重载由预加载失效 hook 重读。
- `S59-T-boundary-success` / `S59-T-autofail-unchanged`：真实 `MapBoundsProvider.IsSameMap` 成功与自动失败后仍按原传送边界判定（3500米在边界内、4500米外；活实体放行）。建筑自动缓存与传送边界缓存分开。
- `S59-X-no-scan-on-setting`：仅调设置/读菜单时，怪物/交互/地标枚举调用始终0、无锁定回调；`S59-X-source-guard`：六处距离比较都用本次局部生效半径，新增文件无定时器、线程、任务、订阅、输入注入，BM 策略不直接发声。

补测覆盖无效尺寸和地图名称先于关卡编号更新。无可用数据时返回 150 米。

## 反向故障验证

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\ScanRadiusCheck\Tests\run-reverse-validation.ps1
```

反向脚本从当前源码复制六个独立变体，结果在本工具 reports 目录下。
