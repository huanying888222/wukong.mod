# QuickItemResultCheck（AD659 第二批学生2：07 / 10 随身物品）

离线行为专项。正式源文件直接链接进测试程序集；用本组替身提供游戏对象、配置表、事件入口和读屏输出，使用真实 Harmony 挂载替身，不启动游戏、不注入真实输入、不附游戏 DLL 或 bin/obj。

## 复跑

在 `仓库` 根目录：

```powershell
.\tools\QuickItemResultCheck\run.bat
```

- 退出码：`0` 全通过；`3` 行为断言失败；`4` 构建、输入哈希或工具失败。
- 默认在 `tools\QuickItemResultCheck\reports\<时间>-run-<随机>\` 新建报告：`build.log`、`run.log`、`results.json`、`inputs.json`、`summary.txt`。构建输出放在报告子目录并在记录 DLL 哈希后清理；不会复用旧 DLL。
- `inputs.json` 列出 5 个直接链接的正式源文件、工具源文件 SHA-256、新构建 DLL SHA-256，并验证构建前后/运行前后源码未变。
- 可选 `--only A01,B04` 仅调试用；反向验证会只跑指定用例。正式验收不要带 `--only`。
- 测试项目是 net8.0，引用已由本仓依赖还原的 `Lib.Harmony 2.3.3`（net8 资产）；生产项目仍按任务严格用 net472 构建。

当前 98 例（IDS 连续但方向矩阵按循环登记，统计以 `results.json` 为准）：

- `A01–A23`：07 配置/取消单测；`A24–A47`：四方向分别覆盖改配、取消、失败、放弃/只看、重复回包、换场景旧回包。
- `B01–B30`：10 的 5→4、1→0、连续、补货后再用完、跨物品交错、数量不变、异常数量、读失败不伪造0、实际余量不符、重复通知、非使用原因、非耗材、非玩家、新档旧回调、换世界、同名不同物品、仅切格、打断；`B31–B32`：两条原生原因的设备路线模拟。
- `E01–E07`：未挂载原方法照常、重复 Apply 不叠加、Stop 后静默、Stop 后重新 Apply、停用窗口旧通知、新回合相同扣减、坏回包不抛。

## 反向故障

```powershell
python -X utf8 .\tools\QuickItemResultCheck\faults.py
```

每个故障单独复制 5 个正式源文件到 `tools\QuickItemResultCheck\_fault_runs\<run>\<Fxx>`；注入→新构建退出 0→只跑指定用例退出 3 且命中预期断言→从干净源码新构建并完整复跑 98/98→清理本次临时副本。`--evidence-dir` 保存每项注入说明、构建/运行日志、恢复摘要和 `faults-summary.json`。共 18 项。

## 联验补充
T01–T12 核对流水、命令、缺行、非法或矛盾槽位、跨重启和读档回调、名称补齐。ModMain 在选格钩子之后挂载，在 EndLifecycle 后停止。真实加载器、同步顺序、按键和读屏待实机。
