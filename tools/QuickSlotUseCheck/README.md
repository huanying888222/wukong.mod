# QuickSlotUseCheck — 第11项随身物品四槽快捷使用离线专项

## 一键运行

在副本根目录执行：

```powershell
.\tools\QuickSlotUseCheck\run.bat
```

退出码：`0` 全通过；`3` 行为断言失败；`4` 构建、源码指纹、参数或工具错误。报告写到本目录 `reports\<时间>-<标签>-<随机>\`，内含 `build.log`、`run.log`、`results.json`、`inputs.json`、`summary.txt`。构建产物只放该报告的临时 `build` 下，运行完删去；退出前核对被链接的生产/工具源码哈希未变。

`--only D01,G06` 可只跑指定编号（反向验证用）；`--mod-root <另一份独立csharp/WkAccess>` 可指向临时故障副本。工具从不读写真实游戏目录，`FThreading`、`Utils.TryRunOnGameThread` 替身同步执行；没有实际读屏、声卡、设备或敲键。

## 编译了什么

真实链接、不是重写算法：

- `A11yMod/QuickSlotAction.cs`：四方向/原生槽映射、统一 `TryUse`、实时读槽与库存、空/零/读不到/拒绝分支、本次同步注入与令牌、原生冲突临时避让、生命周期。
- `A11yMod/Patches/QuickSlotUsePatch.cs`：Harmony 真挂到两个替身目标；真实两个目标绑定名称来自开工游戏 DLL 反射核对。
- `BM/UI/QuickItemResultReader.cs`、现有 `QuickItemResultPatch.cs`、`QuickItemResultPolicy.cs` 与 `EquipLayout.cs`：用第07/10项现有真实源确认“配置/取消不受影响”和“只有实际背包回调才读一次剩余”。

只替身外部：`FInputActionInstance`/`FInputActionProcessor`/`BUS_PlayerInputActionComp.TryCastConsumeItemSkill`、背包/快捷槽容器、`GSG`、设备/焦点/输入态闸、时间不参与（零定时）、A11yLog/A11yTolk（仅记录文字，不读屏）。`SlotStubs.cs`/`Stubs.cs` 中这些类型绝不进入生产源。

## 两组模式

- 主源（没有镜像适配器）：63 例 `D01–D22`, `G00–G10`, `B01–B04`, `N01–N10`, `V01`, `L01–L15`。直接以同签名测试绑定路由调用 `TryUse` 并设置可选物理键探针；这是学生5未交付核心的替身，不把它说成真实公共入口。
- 完整接线镜像（`_work/wired`，含只在该镜像存在的 `QuickSlotMirrorAdapter.cs`）：额外真实链接镜像的 `KeyTable.cs`、`KeyboardPoller.cs`、临时适配器，72 例 = 63 + `M01–M09`。`M` 从 `BGW_EventCollection` 的 KeyDown/KeyUp 出发，经实际 `KeyboardPoller` 按下沿/重复过滤 → `KeyTable.Match` → 临时适配器 → `QuickSlotAction.TryUse` → Harmony 真实私有原生 Cast → 第10项真实背包后置输出；另验实际改绑、清空、停用、菜单闸和同键原生冲突。`run.py` 发现 `--mod-root` 下存在镜像适配器会自动加 `MIRROR_ADAPTER`。

`_work/wired` 的四个临时键（F5/F6/F7/F9）是镜像离线验证替身，**不是交付默认键**；正式生产四个 ID 的默认绑定仍待玩家/统一绑定核心决定。真实学生2–6 的交付、完整 `ModMain.Init/DeInit`、真实游戏对象与 Harmony IL 落点仍待老师联合实机。

## 反向故障

```powershell
python -X utf8 .\tools\QuickSlotUseCheck\faults.py --evidence-dir <证据目录>
```

每项从干净主生产源复制独立全C#源树，仅注入该故障；先由同一 `run.py` 真正重建（`buildExit=0`），再只跑目标用例，要求退出3、状态 FAIL、消息包含注入的指定断言片段。编译失败、缺依赖、工具错误(4)、旧结果都不算检出。每项之后净源全量 **63/63** 复跑，最后再比较净源哈希。故障清单、注入片断、`build.log`/`run.log`/`results.json` 写到 `evidence\Fxx\`；总账 `reverse-summary.json`。
