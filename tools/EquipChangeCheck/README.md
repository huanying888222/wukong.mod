# EquipChangeCheck（AD659 05 / 06 专项行为回放）

只读回放：不启动游戏、不连读屏、不部署。工具把本副本正式源码**直接编译链接**进测试程序，
游戏玩家、穿戴列表、装备/套装配置、UI 页面/条目对象、游戏线程队列只是可配置替身；
没有在工具里另写一套套装判定、UID 对照或拼句规则。

## 直接链接的正式源码

- `csharp/WkAccess/BM/UI/EquipChangeReader.cs`（新增：真实穿戴/实际档位/实例 UID 三态读取）
- `csharp/WkAccess/A11yMod/Features/Page/EquipChangePolicy.cs`（新增：05 档位差量/暂定合句、06 合读）
- `csharp/WkAccess/A11yMod/EquipChangeAnnouncer.cs`（新增：05 基线、受理、游戏线程、启停/轮次）
- `csharp/WkAccess/A11yMod/Patches/EquipChangeResultDecoder.cs`（新增：仅成功结果的标量解码）

- `A11yMod/Patches/EquipChangeResultPatch.cs`、`A11yMod/Patches/UIWeaponBuild.cs`、`BM/UI/WeaponBuildAnnouncer.cs` 均直接链接。
- 从 `B1WidgetExtractors.cs` 唯一提取 `Extract_EquipItem` 编译执行。原文件、提取结果、`ModMain.cs` 和工具输入都有指纹。
  Harmony 注册和调用由替身模拟，按前缀、游戏回调体、后缀执行。详情跟踪只测交出的编号。
  `Tests/contracts.py` 独立检查接线，运行时不依赖学生工作目录。

## 运行

在 Equip 副本根目录：

```powershell
.\tools\EquipChangeCheck\run.bat
.\tools\EquipChangeCheck\run.bat --case A01,C01,E02,W04
python -X utf8 .\tools\EquipChangeCheck\Tests\reverse.py
python -X utf8 .\tools\EquipChangeCheck\Tests\reverse.py --evidence .\delivery\Equip\evidence\reverse
```

退出码：`0` 全部通过；`3` 行为断言失败（或反向故障命中）；`4` 工具/构建/输入/证据失败。
不要用 3/4 当作行为通过。故障版本编译失败不会被算作检出。

`run.py` 每次在 `tools/EquipChangeCheck/obj/equip-*` 独立构建目录编译，构建前后和执行后
核对正式源码、工具源码、工程与 DLL 的 SHA-256；结果写到
`tools/EquipChangeCheck/reports/<时间>-<随机>/results.json` 同目录的 `build-inputs.json`。

## 场景

| 组 | 数量 | 覆盖 |
|---|---:|---|
| A01–A14 | 14 | 1→2、2→3、3→4、4→3、2→1、4→3→2 不重报2、异档 2/6、仅3件档位、无套装、四件同套换一件、全套卸空、重复同档去重、同句多项候选完整集合 |
| B01–B13 | 13 | 启动/停止再启、换图后基线、初次读档/玩家未就绪、焦点前观察、保守首成功基线、换角色、穿戴/配置/计数读取失败≠卸空、旧队列回调失效、停止后提交静默、重复 Start |
| C01–C12 | 12 | 重复应答、失败、超时、取消无回调、延迟旧穿/旧卸、乱序结算、快速连续穿戴、成功无变化、请求 UID/操作类型不符 |
| D01–D08 | 8 | 原生结果解码：成功 UID、非零 Ret、timeout、Res 缺失、两种操作、零 UID、Head 缺失 |
| E01–E19 | 19 | 标准二级更换列表：已装备/未装备、同名不同 UID、珍玩（DSEquipSlot 实际位置）、精魄、主页面原样、其他页面原样、数据对象未知、UID 未知、读取失败、UID/ID 不一致、跨表 UID 碰撞、焦点复用实时重算、键盘/手柄同句、原名不叠加 |
| W01–W10 | 10 | 角色武器列表（UIWeaponBuild + IsInRole=true + ScrollList）已穿/未穿/同名不同 UID、真正铸造 IsInRole=false 原样、武器树原样、UID 不可靠/读取失败/选中 ID 不符/其他页面/玩家缺失原样 |
| T01–T18 | 18 | 穿卸前后同一实例、回调内才更新、请求回收、跨轮、穿戴身份缺失、实际提取器、武器同款切换、分步刷新、树视图与旧页 |
| T19–T21 | 3 | 披挂页面实际分发、双入口去重、其他玩家与错误应答 |

合计 97 个场景、152 条断言。`A09` 的“四件甲换四件乙”是策略层纯比较，专门展示**暂定**多档
候选与顺序；`A07/A13` 是实际受理路径一次发布完整集合（一次 `OnAnnounce`）。

## 与真实读屏的边界

`Stubs.cs` 的 `TestLog.Speaks` 是 `EquipChangeAnnouncer.OnAnnounce` 的模拟订阅者，记录每次
发布的整句和次数。实际 `ModMain` 把该事件接到 `A11yTolk.Speak(text, interrupt:false)`：
同一主读屏通道、不抢断，后续焦点操作仍是抢断式，可以打断它。离线工具不调用真实 Tolk/NVDA/
争渡，不模拟真实键盘/手柄事件、游戏网络线程、原生对象时序或读屏听感。

## 反向故障

`Tests/reverse.py` 定义 F01–F23：高亮即穿戴、重报仍生效两件套、失败仍报、主页面/铸造页/武器树
误加后缀、读取失败误判未装备、Stop 旧轮次复活、延迟旧应答不验 UID、不推进基线、忽略地图身份、
结果解码接收非零 Ret/零 UID、按物品 ID 而非实例 UID。另测同一实例前态、后缀、重启、同款武器、旧页、缺失实例和精魄入口。每个故障在自己的
`obj/f-<轮次>/<F编号>/prod` 正式源码副本注入，先要求编译 exit=0，再要求指定场景 exit=3
且命中指定断言；最后对未注入的当前源码完整复跑 exit=0。

T17 与 T18 直接链接 CraftFocus 和 CraftFocusPolicy，同进程验证铸造、更换、同款实例和跨页迟到。披挂强化转发在本工具使用空替身，详测见 CraftFocusCheck。
