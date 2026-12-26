# BrewUpgradeCheck（AD659 功能 02 / 03 专项回放）

只读回放：不启动游戏、不连接读屏、不部署。工具**直接链接**本 Brew 副本的正式生产源码，
游戏页面、配置表、背包、读屏只是替身；没有在工具里另写一套判定/拼句算法。

## 直接链接的正式源码

- `BM/UI/BrewingUpgradeReader.cs`（新增，读游戏事实）
- `BM/UI/BrewingForgeCell.cs`（新增，原 `Extract_GearItemForge` 原样搬出）
- `A11yMod/Features/Page/PageBrewingUpgradePolicy.cs`（新增，决定/拼句）
- `BM/UI/BagItemTracker.cs`、`BM/UI/BagGridLocator.cs`、`BM/UI/NpcInteractAnnouncer.cs`（既有正式实现）
- `A11yMod/UIFocusBuffer.cs`、`A11yMod/UIFocusSpeaker.cs`、`A11yMod/UIFocusTracker.cs`（既有正式焦点链）
- `BM/UI/B1WidgetExtractors.cs`、`A11yMod/Patches/BUI_Button.cs`、`A11yMod/KeyBindings.cs` 的接线用源码静态断言核对（E08、E09、T21）。

## 运行

在 Brew 副本根目录：

```powershell
python -X utf8 .\tools\BrewUpgradeCheck\run.py
python -X utf8 .\tools\BrewUpgradeCheck\run.py --case A02,D02,E10
python -X utf8 .\tools\BrewUpgradeCheck\faults.py --evidence .\delivery\Brew\evidence\faults
```

`run.py` 每次在 `obj/brew-*` 独立构建目录编译，执行前后校验链接源码、工具源码、工程文件与
DLL 的 SHA-256；报告写入 `reports/<时间>-<随机>/results.json`（每例含输入、期望整句、实际整句、通过/失败）。
`faults.py` 为 F01–F15 各建独立 `obj/faults/<轮次>/<编号>/prod` 正式源码拷贝、注入故障、
先要求编译 exit=0，再要求目标场景 exit=3 且命中指定断言；最后对恢复正常源码的完整 82 例重跑 exit=0。

## 场景

| 组 | 编号 | 内容 |
|---|---|---|
| A 酒品槽位 | A01–A12 | 增加/不变/减少/满阶/下一阶缺失/当前缺失/真实0/读失败/葫芦页/泡制页/仅下一阶可信/下一阶读取失败 |
| B 升阶状态 | B01–B13 | 葫芦与酒品各自可升阶、满阶、材料不足、StateLimit；读不到保留原文；状态限制压过材料；不凭“没查到缺料”推断 |
| C 材料 | C01–C11 | 单/多材料、灵蕴、全部满足、持有数未知、隐藏、未解锁、背包为空、名字无法解析、不报缺口数、仅报材料不足 |
| D 焦点与身份 | D01–D14 | A→B、焦点先到详情仍旧、同编号不同 UID、快速 A→B→C、空/占位、重开、别的页面复用控件、焦点数据缺失、旧详情污染、酒品旧详情、ActionType/成本行异步滞后时实时背包优先 |
| E 原有行为 | E01–E11 | 名称/行列/品质/材料数量/升级效果/葫芦饮数/描述保留；N/Y 入口保留；焦点一次 Speak 合句；详情槽位只出现一次 |
| T 边界及接线 | T01–T21 | 隐藏与问号材料、条目复用、延迟切换、同款不同实例、背包失效、未知数量、空行、状态合句与通知顺序 |

共 82 例。未指定用例时验证全量编号集合。筛选中混入未知编号或缺少源码时退出 4。
N/Y 请求同时取得详情和本次酒品的槽位数据。优先按游戏立即选中的格子核对延迟更新的面板。确认面板滞后时仅读当前名称及能确认的槽位，不挂延时任务。
当前离线边界：不模拟真实键盘/手柄输入、不执行游戏原生代码、不接 NVDA/Tolk；真实加载器/游戏字段时序/读屏听感由老师实机确认。
