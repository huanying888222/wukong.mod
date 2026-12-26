# StatusOnsetCheck 四灾与特殊状态专项

直接链接正式策略文件 A11yMod/Features/Control/StatusOnsetPolicy.cs 和状态来源文件 `csharp/WkAccess/BM/Battle/StatusOnset.cs`，用替身模拟 `BUS_GSEventCollection`、`BGW_EventCollection`、`BPS_GSEventCollection`、角色、Buff 实例、数据行、游戏时钟之外的事件时序和读屏出口。替身不会读取真实游戏目录，也不启动游戏。

## 正常回放

在副本根目录：

```powershell
.\tools\StatusOnsetCheck\run.bat
# 退出码：0 全部断言通过；3 行为/源码审计断言失败；4 构建、输入或工具失败
```

`run.bat` 调用 `run.py`，把工具复制到本目录 `.work` 下的新临时目录，用 `-p:ModRoot=` 指向正式源重新构建；报告写到 `reports/<时间-随机>/`，不复用旧 DLL。`report.txt` 逐用例列出每一拍实际输出；`subscriptions.tsv`/`results.json` 记录各事件的订阅调用、成功落表、退订调用、成功移除及有效监听数；`source-audit.txt` 是“无新增定时器/线程/任务/帧泵/OnTick/Poll/while”的源码补充对照。

报告目录可显式给出，便于把故障版与干净版分开保存：

```powershell
python -X utf8 .\tools\StatusOnsetCheck\run.py --report-dir .\tools\StatusOnsetCheck\reports\my-clean
```

## 回放边界

- 直接执行正式 `StatusOnset.Start/TryInit/Stop` 和真实事件处理代码。游戏侧只发模拟通知；模拟通知按反编译确认的顺序：异常先置最终状态再发 `Evt_OnTrigerAbnormalFinalEffect`，先清最终状态再发 `Evt_AbnormalRemoved`；另模拟字典新增、最后移除、整表清空。只有识别出的延迟项才在等待期间监听效果触发通知，周期伤害不作为首次生效。
- 710xxx 只是替身行号，**不是游戏 BuffID**。真实数据表行、数字 ID、本地化文本还需现场采集；报告不把替身结果说成真机结果。
- 替身读屏 `A11yTolk.Speak` 只记录文本和参数，不实际发声；真实 NVDA/争渡/保益等、原生回调线程和游戏对象销毁时序仍需实机。

## 原有 32 个行为用例和新增 16 个边界用例

| 编号 | 覆盖 |
|---|---|
| `F43-*` ×4 | 中毒/着火/冰冻/雷蛰：未生效（只积累）→首次最终效果→刷新重复→持续扣血拍→解除→解除后再生效；逐步核对输出、订阅与停止后退订。 |
| `F45-*` ×3 | 魔音/金光阵/熔岩灼伤：免疫未进字典→实际新增→续时/叠层/重复通知→持续拍→最后解除→再次实际新增。 |
| `B-Abnormal`、`B-Special` | 初始化/重新绑定时已有状态不补报；解除后再发生才报。 |
| `C-Abnormal`、`C-Special` | 不同状态并存，各自独立；一种解除或刷新不吞并其他。 |
| `I-Abnormal`、`I-Special` | 免疫/未生效：通知到达但当前状态不成立、或字典无实例时不报；真实生效后才报。 |
| `N-Special` | `bActive=false`、`DelayTime>0`（延迟到点无通知时不补查）、过期实例不报；有效实例才报。 |
| `U-Unrelated` | 没有对应身份但效果组相似的减益、无关环境地表、免疫文案、正面、不可读提示均不报；不按近似效果猜。 |
| `M-*` ×3 | 同语义两种 BuffID + 同 ID 多层次的组合：第二实例不重报；只掉一层不解除；第一实例最后移除但第二仍在时不解除；最后解除清账；重送通知不重报；再新增才报。 |
| `T-Variant` | 带富文本、魔音贯耳/魔音入耳、描述式魔音/金光阵/熔岩灼伤变体归为同一提示名。 |
| `NP-NonPlayer` | 非当前操控角色的事件不绑定、不播报；当前角色独立正常。 |
| `L-MapChange`、`L-Seamless`、`L-TeleportBaseline` | 换图/无缝过渡开始退旧、就绪订新、新角色已有状态不补报、旧对象已排队回调静默、只留一份监听；传送落地以真实状态重做基线。 |
| `R-RepeatedInit` | 同一对象重复 Start/TryInit 不叠加监听、不重置基线、只报一次。 |
| `P-Actor-1..4` | 角色四类订阅逐一在“写入后抛错”，验证已装处理器全部撤回、无输出、之后由已有换角就绪事件重新订阅恢复。 |
| `P-PlayerRoot`、`P-SceneRoot` | 换角/场景两类根订阅部分失败：失败组全撤，独立成功组不受误伤；复用另一个已有生命周期事件补齐。 |
| `S-StopRestart`、`S-StopWhileUnsubFails` | Stop 两次、停止后旧已排队回调失效、重开不叠且旧回调仍失效；某类退订抛错不阻断其余退订。 |
| J 系列 ×16 | 换角色、事件集替换、清空、错报、迟到、延迟与异常回滚，具体见下文。 |

每个用例最后额外断言 `Stop` 后全部替身事件的有效监听为 0。

## 反向故障验证

```powershell
python -X utf8 .\tools\StatusOnsetCheck\Tests\reverse_validation.py
# 或：.\tools\StatusOnsetCheck\Tests\run-reverse-validation.bat
# 退出码：0 全部独立故障均检出且干净复跑通过；4 工具/构建/检出不符合要求
```

24 个故障各自复制正式源到 `tools/StatusOnsetCheck/.work/faults-<run>/<故障编号>/WkAccess/`，只改该独立副本；调用 `run.py --mod-root` 独立重建。报告在 `tools/StatusOnsetCheck/reports/reverse-validation-<run>/`：每个故障必须有 `build_exit=0`、`test_exit=3`、`results.json` 的目标用例失败且错误文本命中该故障预先指定的断言；全部之后对干净正式源再跑一次，要求退出 0、48/48、FAILED=0。`summary.txt`、`summary.tsv`、`summary.json` 记录逐项返回值、目标用例与实际失败断言；每个故障目录保留 `mutation.diff`、`report/`。

反向集：刷新重复报（四灾/特殊各一）、解除误开口（四灾/特殊各一）、解除漏清导致再生效哑火（两种）、旧对象仍播、未最终生效仍报、非激活/延迟实例被当生效、仅有通知无实例也报、初始化已有状态被补报、重复初始化叠加、部分订阅不回滚、停止不退订、换图不退旧、多实例部分移除过早清账、仅凭相似效果组把无关减益猜成魔音。

新增 16 个 J 系列用例覆盖换角及场景旧通知、同角色更换事件集、整表清空、解除时数据缺失、同名误报、层数和身份、无关日志、延迟生效和取消、数据晚到及部分订阅失败。R18–R24 分别验证说明误报、清空漏处理、过图重挂、周期误报、零层、事件集失效和并行延迟项取消。

## 结果口径

上述都是离线回放。可离线证实的是：事件订阅/撤回、去重与解除账、角色代际隔离、基线静默、替身语义下的分类与读屏文本/次数。**不能**由此宣称真实 BuffID、实际游戏行文案/效果参数、所有真实战斗事件顺序、实际读屏发声或实机无丢事件已确认；这些列在交付说明的待实机项。
