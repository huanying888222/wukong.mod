# SceneClockCheck 场景与输入订阅计时专项

本工具验证 AD659 计时兼容性修复：`SceneMonitor.Polling.cs` 中 `StartFallbackTimer` 的
`gateMs` 与 `OnTick` 的 `gateNowMs` 必须改用 64 位进程内单调毫秒，同时保留原有重试退避、
成功停表、换图放行、卸载重启保护和攻击预警自己的时钟。

## 运行

在副本根目录：

```powershell
.\tools\SceneClockCheck\run.bat
# 退出码：0 全部断言通过；3 行为断言失败；4 构建/输入/工具/报告失败

python -X utf8 .\tools\SceneClockCheck\Tests\reverse.py
# 10 个反向故障逐一在独立临时副本注入；全部检出后清除故障，再跑一次正常版要求退出 0
```

`run.bat` 每次把工具复制到新的临时目录重新构建，不复用旧 DLL；报告写到
`reports\<时间-随机>\SceneClockCheck-报告.txt`，同目录另有 `inputs.sha256.json`（构建前的
正式源码/工具 SHA-256，含 E05 读取的 MenuGate.cs 和 KeyBindings.cs）。程序运行前后再核对输入哈希，变化返回 4。

## 直接链接的正式实现

- `csharp\WkAccess\BM\SceneMonitor.Polling.cs`：整份原样链接（`RetryGate`、`TrySubscribe`、
  `GateTick`、`ResetSubscribeGates`、`PollAttackAlert`、`StartFallbackTimer`、`OnTick` 等）。
- `csharp\WkAccess\A11y\Runtime\MonotonicClock.cs`：整份原样链接；F01 用反射直接调用真实
  `WkAccess.A11y.MonotonicClock.Now` 验证其 Stopwatch 行为。
- `csharp\WkAccess\BM\SceneMonitor.cs`：由 `check.py` 原样抽取 `Start()`/`Stop()` 到临时
  `SceneLifecycle.g.cs`。

测试只替身外部依赖（WkUtils、Poller、Announcer、Timer、FThreading 等）并模拟设备/页面/读屏；
没有在测试里重写 RetryGate 或调度算法。**真实游戏场景识别、真实设备、读屏和真实等待仍需实机验证。**

## 时钟注入（为什么不只是传正数）

C# 的命名空间类型优先于 using：`Harness.cs` 在 `WkAccess.BM` 定义同名 `Environment`、
`MonotonicClock`、`Timer`，所以正式源码里的 `Environment.TickCount` 会绑定到
`SimEnv.TickCountValue`（int，可负、可回绕），`MonotonicClock.Now` 绑定到 `SimEnv.MonoMs`
（long，只前进）。同时 `AttackAlertMonitor.NowMs` 用第三个独立值 `SimEnv.AlertMs`。
反向故障恢复 `Environment.TickCount` 后，测试仍按同一份正式源码在负 TickCount 下回放并失败。

## 场景（51 个）

- A01–A12 首次初始化：开机第 24/25/30/49/50 天、`int.MaxValue` 前后、`int.MinValue` 附近、
  `-1→0`、运行期 `MaxValue→MinValue` 回绕、首次 5 秒延迟/2 秒心跳、世界为空不消耗放行。
- B01–B16 输入组/场景组各 8 档：1000/2000/4000/8000/16000/30000/30000/30000ms，每档
  到期前 1ms 不得重试、恰好到期放行一次、到期后 1ms 放行一次。
- B17–B18 实际心跳节拍（5000 后每 2000ms）下两组失败尝试时刻：
  5000/7000/9000/13000/21000/37000/67000/97000；B19–B20 世界为空不消耗重试。
- C01–C04 成功后连续多拍不重复、换图重新放行一次、新世界对象传入、成功后再次停表。
- D01–D05 正常 Stop、程序集重载后的全新静态重新订阅、旧队列回调迟到、旧 Timer 在新轮启动后
  迟到、重复 Start 不叠加定时器、Stop 后可重建。
- D06–D08 在同一份静态状态下检验成功后重启、最长退避期间重启、同轮重复启动。两轮间不调用 TestReset。
- E01–E05 四个输入闸互不拖累、场景识别映射、攻击预警独立 NowMs、未接管事件时每拍补扫、
  菜单/战斗/剧情状态限制源码表达式未变。
- F01–F02 真实 MonotonicClock 行为、正式源码契约（两个取时入口、真实 Stopwatch、退避表、
  旧回调保护等）。

## 源码边界

- `Harness.cs`：时钟注入 + 外部依赖替身 + `TestReset`（反射清空全部正式 `RetryGate` 的状态）。
- `Program.cs`：51 个场景的断言与报告生成。
- `check.py`：构建隔离、`Start()/Stop()` 抽取、输入哈希核对、退出码。
- `Tests\reverse.py`：10 个故障注入，要求 `exit=3` 且命中指定场景的指定断言；构建失败（4）不算检出。
- 测试不修改生产源码；反向注入只写每次新建的临时副本（csharp/WkAccess 下 *.cs 的副本）。
