# CraftFocusCheck（AD659 第二批学生3：功能15/16专项回放）

只读离线回放：不启动游戏、不连接读屏、不部署、不读写真实游戏目录。工具在 `obj/craft-*` 独立目录构建，
校验链接的正式源码、工具源码、工程文件与执行 DLL 的 SHA-256 后运行；报告写入
`reports/<时间>-<随机>/results.json`，每例有输入、期望整句、实际整句及逐条断言。

## 直接链接的正式源码

- `A11yMod/Features/Page/TransformDetail.cs`（新增，功能15：仅在招式标题前补可听停顿的纯文本逻辑）
- `BM/UI/SpellBuildAnnouncer.cs`（既有正式变身/普通法术详情；新增一处调用）
- `BM/UI/CraftFocus.cs`（新增，功能16：只读页面/候选/实例/选择/可见材料事实）
- `A11yMod/Features/Page/CraftFocusPolicy.cs`（新增，状态优先级、缺料名单与拼句）
- `BM/UI/EquipBuildAnnouncer.cs`、`BM/UI/WeaponBuildAnnouncer.cs`（既有正式焦点播报）
- `A11yMod/Patches/UIWeaponBuild.cs`（既有真实事件钩子，新增对原游戏
  `DSEquipDetail.UpdateDetailActionType` 的后置转发）

游戏页面/数据对象、读屏出口与 Harmony 只是替身；测试没有另写一套状态或停顿算法。
`Fakes.cs` 的假 `DSEquipDetail` 等字段名与索引过的本版游戏元数据核对，故意让未解锁/隐藏/未知/
旧实例/旧动作等状态可由例子的输入直接设置。`Stubs.cs` 的假 Harmony 记录实际注册的五个后置，
`I01/I02` 通过注册下来的真实 postfix 反射走“构造→选中→详情完成”整条回放。

## 运行

在仓库根目录运行下列命令，反向证据目录请使用新名称。

```powershell
python -X utf8 .\tools\CraftFocusCheck\run.py
python -X utf8 .\tools\CraftFocusCheck\run.py --case E15,E16,W17,T03
python -X utf8 .\tools\CraftFocusCheck\faults.py --evidence .\tools\CraftFocusCheck\reports\reverse-01
```

`run.bat` 是 `run.py` 的同等入口。未知编号或不存在的链接源码退出4；用例失败退出3；全过退出0。

## 86 例

| 组 | 编号 | 内容 |
|---|---|---|
| 15 变身法术详情 | T01–T15 | 轻/重击并存、仅一类、正文“再接续重击”、中英文标点与各种引号、空/null/空白、普通法术、已有省略号、既有分段、换行/缩进/标点保留、富文本保留、幂等、去标记后逐字符等于原文；实际 `SpellBuildAnnouncer.GetCurrentDescription` 的变身（含回退正文）与普通法术整句 |
| 16 披挂强化 | E01–E23 | 可强化(实时游戏检查)、未解锁兼缺料、单/多缺料、灵蕴、刚好够、隐藏行、数量未知、未知材料名不反推、已持有可见名、长按动作但实时检查否/异常、动作与检查矛盾、解锁字段缺失、参照件/参照详情隔离、快速 A→B 旧详情/旧动作旧材料、控件复用换新、短窗口去重/超时重进、空格取消待播、Stop/重开旧回调失效、N/Y 原详情、申猴酒/葫芦/炼精不接收、钩子缺失降级 |
| 16 兵器铸造 | W01–W19 | 可铸造、未解锁兼缺料、多缺料+灵蕴去重、刚好够、隐藏行、数量未知、未知名不反推/已持有可见、非 LongPress 不猜可铸造、已拥有 Owned、解锁字段缺失、参照件隔离、快速 A→B、B身份配旧动作/旧材料、实例UID不一致、当前选择还在上一件、列表↔武器树一次播、重复完成/同ID不叠加、共用UIWeaponBuild纯更换绝不报可铸造、N/Y原详情、钩子缺失降级 |
| 接线/生命周期 | I01–I05 | 真实 `WeaponBuildPatch.Apply` 记到五个钩子并设观察标志；经注册后置回放锻造/强化；Stop/重启/重复构造旧回调失效；OnAnnounce 可退订不叠加；原 N/Y 共用详情调用点仍在，新增逻辑无 Timer/Thread/Task/DelayInvoke/Stopwatch 或新读口 |

`Fakes.EquipStage/Fakes.WeaponStage` 的 `Finalize` 表示游戏原
`DSEquipDetail.UpdateDetailActionType` 已执行完的通知；不是计时、不等于实际打开过游戏。
Equip 的 1.5 秒窗口通过反射把测试专用静态时间基线回拨1500ms模拟，无真实等待。

## 补充覆盖

J01–J14 检查树节点、跨页、动作先于材料刷新、状态缺失与变身正文。
S01–S10 直接链接 BM/UI/CraftShopFocus.cs，在披挂铸造页核对商品、配方、灵蕴现价、限购和葫芦分流。
ShopAnnouncer 格子处仅做静态接线核对，未回放整个商店。穿戴在本工具为替身，真实穿戴和铸造逻辑的同进程回放见 EquipChangeCheck 的 T10–T18。

## 反向故障

F01–F19 各自编译独立故障副本，指定用例须退出 3 且目标断言失败。恢复后重新编译，86 例须全部通过。
已有证据目录拒绝覆盖。修前对照为一次性验收证据，保存在教师副本。

## 离线边界

不模拟真实键盘/手柄/NVDA/Tolk、也不运行原生游戏类或 Harmony 原生补丁。离线可证：同一进程回放的
输入→实际正式方法→发声文本/次数、状态优先级、身份核对、幂等与旧回调作废。待实机：
实际 `DSEquipDetail.UpdateDetailActionType` 的 Harmony 注入/调用时序与次数、真实键盘/手柄 N/Y、
各读屏对“……”的停顿听感、实际解锁/材料/强化实时方法/详情对象字段。替身或元数据不能替代这些实机项。
