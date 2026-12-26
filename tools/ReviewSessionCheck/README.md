# ReviewSessionCheck — AD659 第 21、22 项语音复查专项

从任务副本根目录运行：

```powershell
.\tools\ReviewSessionCheck\run.bat
$LASTEXITCODE
```

默认每次在 `tools\ReviewSessionCheck\reports\run-yyyyMMdd-HHmmss-随机标识\` 新建独立目录，不读取旧 DLL、旧报告或旧历史。
退出码：`0` 全部行为断言通过；`1` 至少一条行为断言失败；`4` 工具、构建或基础设施失败。
报告：`report.txt`（逐项实际值）、`cross-domain-report.txt`、`*.exit.txt`、`build-*.log`。

## 行为验证怎么接到正式逻辑

工程用 `ModRoot` 直接编译当前副本的正式源码，不复制、不改写生产算法：

- `A11y/SpeechHistory.cs`、`A11y/HistoryCursor.cs`：内存 200 条、淘汰、并发、稳定 ID、游标、AppDomain 所有权。
- `BM/UI/ReviewMode.cs`：开/关、最近条起点、逐条/20 条/首尾/重读、修饰键吞下、自录保护、Stop。
- `A11yMod/KeyboardPoller.cs`、`A11yMod/KeyTable.cs`：真实按下沿、KeyUp 复位、按住丢弃、整表匹配；由事件集替身送入 `FKey`。键位表用专门的滚轮行/改绑行重建，以模拟默认绑定、移走滚轮键、把 PageUp 分给另一动作。正式键位登记由整工程构建核对；主测试工程里的 `KeyBindings.TryFixedMenuEnter` 是空替身，因为复审先由 `KeyboardPoller → ReviewMode.TryHandleKey` 截获，另由 ControlBoundaryCheck 抽取 F2、F3 分支回放。
- `BM/UI/LoadingTipsSpeaker.cs`：整份正式类，模拟 UMG 卡的标题/富文本、显隐、关屏/开屏事件、每帧泵，保留原 300ms 首屏静默、3 秒残影、`_spoken` 与 `_spokeEver` 状态机。
- `BM/UI/AchievementAnnouncer.cs`：整份正式类，使用真实 `Task.Run` + 配置为 30ms 的合并窗；只替身奖励策略的内容与计时值。真实 500ms 策略和名字清洗由既有 `RewardBoundaryCheck` 覆盖。
- `BM/Battle/DefeatBannerSpeaker.cs`、`BM/Battle/DefeatSpeaker.cs`：整份正式类，模拟原生事件、控件兜底、Boss 配置、连战模式、BannerHold 与击杀登记侧路。

替身只提供设备/引擎/读屏出口：`A11yTolk` 记录“实际交给读屏的原文、interrupt、是否绕闸”，不写历史、不出声；`MonotonicClock` 可精确推进到 4999/5000ms；`BannerHold` 记录横幅原文；`GameFrameTick` 保存正式 `Start` 登记的真实委托并可模拟 `Reset`/Stop 后调用。没有常驻轮询、真实游戏对象或游戏 DLL。

## 当前清单（干净版 68 条）

- `H01…H09`：模拟旧文件字节不变；0/1/19/20/21/199/200/201/401/450 条边界；ID 稳定；5 秒去重与空白；同实例 Stop/重新 Init；同域两个不同 `AssemblyName` 的正式 `SpeechHistory` 热重载；net472 真实 `AppDomain.CreateDomain` 隔离；新进程空历史；8 写×600 + 4 并发快照读者。
- `R01…R14`：空/单/20/45/200 条起点、上下左右、PageUp/PageDown±20 及不足 20 截断、Home/End、Enter 重读、快速连按无 120ms 节流、新增记录不漂游标、当前条被挤出提示、211 次复查朗读不改历史、关闭/Stop 静默、空态新记录。
- `K01…K11`：关门 PageUp/PageDown 进丹药滚轮；开门只翻历史且不进入滚轮回调；Home/End/Enter；Ctrl+Enter 不清；按住自动重复只算一下；快速独立按每下一次；关门恢复；滚轮改到 J；PageUp 再分给另一动作；带修饰键门内吞下不移位。
- `L00…L08`：首开 300ms 静默；普通标题+富文本正文清洗后与播报、记录逐字相同且各一次；无标题；正文隐藏静默；同屏多拍不重复；同一屏换卡；BossRush 旁白仍读但**不记**普通贴士历史；Stop 退订且旧 Tick 委托静默；Stop/Start 单份登记、历史不丢。
- `A01…A06`：单条成就原文/次数；三条合批只一条历史；同 id 多钩子去重；空名/表缺失静默；Stop 后旧延时不出声不写；再次 Start 旧 session/ticket 失效。
- `D01…D07`：Boss 横幅一条；BossRush 一条；事件+控件兜底同拍去重；`DefeatSpeaker` 只保留原侧路，不额外入库；普通小怪只进 SoundHint、历史0；Stop 退订静默；无展示横幅不造空记录。

测试只证明离线替身下的源码行为。真实游戏读屏是否出声、实际按键/手柄到达、原生加载卡、真实成就延迟、真实热重载程序集卸载仍须实机，不能由本报告替代。

## 老师补测

J01 至 J12 检查程序集更换后的去重时钟、同一路径末尾的分隔符、独立目录、改绑按住键的按下与松开、连续启动、旧帧与旧开关屏通知、停止后的迟到初始化、首屏和残影边界、复查日志。J01 让两份程序集的启动时间相差很大，同时给出同一个进程时刻。net472 的跨域探针直接链接正式 MonotonicClock。只有同一应用域共享记录。

运行时会校验正式源码及测试输入指纹，并与 cases.txt 中的 68 个唯一场景名逐一核对。重名报告目录、缺源码、运行中更改输入、漏跑用例都以 4 退出。反向验证请保留独立报告目录，等待干净版复跑结束。

## 反向故障验证

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\ReviewSessionCheck\Tests\run-reverse-validation.ps1
```

脚本为每个故障新建自己的源码、测试工程副本（只在副本中改一处），先确认 `build-main.exit.txt` 为 `exit_code=0`，再要求主程序返回值 `1` 且报告中命中指定用例；最后在主工程复跑干净版必须 `0`。不把编译失败、缺文件、旧 DLL 或工具异常算命中。证据在 `reports/reverse-validation/<stamp>/summary.txt` 与各故障 `.txt/.log`；脚本成功退出 `0`。

| 故障 | 变异 | 编译 | 主程序返回值 | 指定断言（命中） |
|---|---|---:|---:|---|
| F01 | `MaxEntries=201`，多留第 201 条 | 0 | 1 | `H02-Boundaries-…` |
| F02 | Ctrl 修饰时误清共享内存历史 | 0 | 1 | `K05-CtrlEnterDoesNotClear` |
| F03 | PageUp/PageDown 跳过复查分发，落入滚轮行 | 0 | 1 | `K02-Review-PageUpOnlyHistory-NoWheel` |
| F04 | `ReviewMode.Speak` 先写回 `SpeechHistory` | 0 | 1 | `R12-SelfSpeechNeverRecorded` |
| F05 | `DefeatSpeaker` 的普通击杀也写历史 | 0 | 1 | `D05-OrdinaryKill-SoundHintOnly-NoHistory` |
| F06 | 退回程序集内计时 | 0 | 1 | J01 |
| F07 | 松手串入原改绑动作 | 0 | 1 | J05 |
| F08 | 旧帧回调生效 | 0 | 1 | J07 |
| F09 | 旧关屏通知生效 | 0 | 1 | J08 |
| F10 | 成就遗漏 | 0 | 1 | A01 |
| F11 | 普通贴士遗漏 | 0 | 1 | L01 |

F03 的替身把“进入丹药格动作”和“最终实际注入”分开计数：默认/改绑到 J 的滚轮行只证明调用到动作；生产 `MouseHoldKeys.Allowed` 原本就因 `ReviewMode.IsOpen` 压住注入，未改它。修后正式路由在匹配键位表前就截获这两个物理键，干净测试断言的是**连滚轮动作回调都不进入**。
