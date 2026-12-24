# CombatTrackerSpeechCheck

第三阶段第 3 项第七批：战斗追踪统一播报离线专项。

## 覆盖范围

- 直接编译正式 CombatTracker.cs、SpeechRouter.cs、PassiveSpeech.cs、BannerHold.cs、ReflectCache.cs。
- ModMain 不整份运行：构建时提取 _onCombatTrackerAnnounce 字段、Init 接线与 DeInit 退订原句后编译执行。
- 战场门闸、敌人列表、血条、玩家/目标位置、方位格式与时间源由可控替身模拟；CombatTracker 的闸门、选怪、命中账、距离/高差、忙时跳过与计数均运行正式代码。
- 算法场景仍可直接调用 `CombatTracker.Poll`；定时器场景由 `TryInit` 建立正式定时器并取得启动身份，测试实际调用正式 `TimerTick` 入口，再由测试泵控制 `FThreading` 的游戏线程任务。修前源码没有 `TimerTick` 时，测试兼容层按旧定时器 lambda 原样重放投递逻辑。生产定时器必须调用 `TimerTick` 由源码检查核对。

## 运行

SSSpowershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\CombatTrackerSpeechCheck\run.ps1 -Mode migrated
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\CombatTrackerSpeechCheck\run.ps1 -Mode baseline -ModRoot <修前源码根>
SSS

## 16 个正常用例

301 全前置闸/清场/再进；302 目标选择与暗条/环境/尸体/交战前提；303 近期命中 4500/1200 边界与过期回 Boss；304 高差 3m 上下边界；305 模拟 3 秒投递与 2000ms 补扫；306 六种忙/闸每拍跳过且不延迟重放、只报新位置；307 提交后横幅占用与放行；308 Stop 前已投递 Poll 静默、重启与开关轮次；309（仅 migrated）重复 Init/DeInit 与旁听；310 旧表投递后 Stop/重建，旧任务零扫描、新表不同目标一次扫描一次提交；311 计数、击杀、换目标、脱战清零；312 直连 Marked 与来源；313 主动打断不强补与 1717 回退；314 旧定时器回调不能借用新启动身份；315 不停表只关/开设置的轮次失效与重复切换；316 投递前/执行前分别撤销身份并核对直连计数。

## 源码检查（migrated）

- SpeechSource 九项独立清单 GuidePopbox=0..BossRushSettlement=8，九项显式 case 同返唯一 Passive，默认 null。
- ModMain 保存 _onCombatTrackerAnnounce，先 -= 再 +=，来源固定 CombatTracker，订阅早于 CombatTracker.TryInit；DeInit 用同一委托退订清引用且早于 CombatTracker.Stop。
- CombatTracker 只把最终出口换成 OnAnnounce?.Invoke(text)，保留全部门闸、QuietEnough 四判据、选怪/命中/距离/高差/名字、3000/2000/3.0/4500/1200 常量与比较符、扫描/播报/命中计数；模块不再直接调用 PassiveSpeech.Announce。
- TryInit 只建立一份 3000ms 定时器并保存启动身份；TimerTick 在投递前和游戏线程执行前两次核对启动身份与开关轮次；Stop 先失效启动身份，再停表、递增轮次并复位；SetEnabled(false) 只递增开关轮次，重新打开沿用当前定时器。
- SettingsRegistry、CgSpeaker、BattleDamageMonitor、DefeatSpeaker 外部接线保留。

## 反向验证

`Tests\run-reverse-validation.ps1` 在仓库外独立副本逐项注入：来源错写、绕过路由、缺/重复订阅、重复发布、删映射、漏退订/先清后取、模块恢复直接 PassiveSpeech、去掉忙时跳过返回、忙时延迟重放、错误移动播报计数、删除导航菜单让位闸，以及去掉投递前保护、去掉执行前保护、关闭时不递增开关轮次。要求编译成功并命中指定源码诊断或场景失败，退出 3。
