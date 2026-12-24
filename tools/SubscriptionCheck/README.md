# SubscriptionCheck

第五阶段第 3 项事件订阅检查。它核对 `ModMain` 点名的 14 处接线：重复初始化、安装/卸载、同进程重启、旧详情任务和订阅动作同步发首条。

## 运行

```powershell
.\tools\SubscriptionCheck\run.bat
$LASTEXITCODE

powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\SubscriptionCheck\Tests\run-reverse-validation.ps1
$LASTEXITCODE
```

默认报告写到 `reports\<时间-随机>\订阅检查报告.txt`。`run.bat` 先构建再运行；构建失败返回 4，不运行旧 DLL。指定 `-Out` 时须使用新文件。`-SkipBuild` 只接受与当前正式输入、工具文件和模块路径相符的 DLL。构建或运行期间发现输入变化、输出漏掉场景或已有报告同名时返回 4。只有核对完的报告才会从 `.partial` 改为正式文件。

## 真实执行与替身

- 构建时从当前 `ModMain.cs` 提取 14 处字段、Init 接线、DeInit 退订、三个处理方法、`BeginLifecycle`/`EndLifecycle` 和 `OnLearnTalentDetail` 原文，生成到 `obj`。
- 真实执行：14 处接线/退订、三个处理方法、本轮编号、旧详情判定。
- 替身：14 个事件发布者的订阅表、读屏、游戏线程、协议页滚动、灵光点概览和亮度文本。
- 额外源码检查覆盖：`LoginNoticeAnnouncer.Start`、`PageHintDetector.Stop`、`LearnTalentAnnouncer.Stop`、`BagTab/BagSubTab.Unbind`、`CloudMoveGate.Stop`、`DaShengMode.Stop`、`CombatGate.Reset`、`AttackAlert` 重订、`TeleportPreloader.Abort`、`B1WidgetExtractors`/`TalentSpellLayout` 的 150ms 任务、`EnvironmentScanSpeaker`/`TalentOverviewSpeaker` 轮次、`NavMenu.Stop`。

## 场景

- S01 首次初始化：14 处各一次业务响应、旁听仍在。
- S02 连续初始化两次/三次：订阅仍是一份模块处理函数。
- S03 卸载一次/两次：旧业务为零，旁听保留；重新启用恢复。
- S04 同进程连续重启三轮。
- S05 旧详情委托重接后调用：A 不借新轮存活标志出声，B 每轮一次。
- S06 订阅动作同步发首条：处理器先接好。

- S07 在详情已经投递时停止并重启。旧任务不发声，新任务只发一次。
- S08 在 500 毫秒等待过程中重启。仅在提取的测试副本加入同步信号，正常路径保留原等待。
- S09 编译正式登录公告文件，检验旧回调、新公告、健康提示、重复启停和投递失败后重试。
- S10 提取商店开关与延时方法，模拟关店或卸载后重开。旧回调不能抢先确认，正常焦点先确认后也不重复播报。
- S11 提取战斗订退和扫描入口，覆盖同对象重订、换对象连续失败、迟到回调、重新接管和停止。记录是否进入获取敌人列表的分支，未连接真实战斗对象。
- S12 模拟接线中断后重试，核对业务响应和旁听者。

- S13 在同一轮中让甲详情先进入游戏线程队列，再关甲开乙。实际执行的公共处理方法只允许读乙。这里替代页面版本，页面真实版本变更另见 PageBoundaryCheck 的 P33。
- 商店的四个方法仍从正式源码提取，判重使用真实 PageShopCellPolicy。设置滑条松手事件在 ModMain 的注册、先退后订与卸载顺序由源码检查覆盖。

## 反向验证

共 12 组。L 组撤销游戏线程执行前的天赋页面检查，必须由 S13 检出。新增的三组分别让旧公告复活、让旧店抢先确认、让战斗事件失效后仍阻止扫描。原有 8 组覆盖漏退订（Init/DeInit）、重复订阅、漏接首条、先清引用后退订、错误对象、清空旁听、旧延时复活。每组都要求构建成功、退出码 3，并命中对应报告文字。证据在 `reports\reverse-*\反向验证汇总.txt`。

## 退出码

- `0`：行为、源码检查通过。
- `3`：行为或源码检查失败。
- `4`：构建/工具/输入失败。

## 边界

没有执行整个 `ModMain`、真实游戏线程、真实页面对象或加载器。真实跨程序集热重载、真实页面构造时序和读屏听感仍需实机。
