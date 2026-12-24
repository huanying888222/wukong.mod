# RewardBoundaryCheck（Reward 组奖励边界专项）

本工具是 Reward 组新建的离线专项：直接链接正式源码的 `PopupSpeaker`（主文件/Progress/Drops）、
`GuidePopboxSpeaker`、`GuideTipSpeaker`、`AchievementAnnouncer`、`AchievementNameFallback`、
`DescText`、`ConfirmSpeaker`、`ReflectCache`、`SpeechRouter`、`PassiveSpeech`、`BannerHold` 与
Reward 策略类，在同一个进程里核对奖励与提示的边界行为。`ModMain` 不整份运行，仍按原方式从传入
源码根提取字段、Init 接线与 DeInit 退订原句编译执行。页面、控件树、游戏线程队列、Tolk/NVDA、
成就表与引导表都是测试替身；替身只在测试项目编译，不写回生产目录。

## 2026-12-24 独立复验版

本次验收使用 migrated 和 S4。原 64 例、已有附加 22 例、整改 6 例和联验 2 例合计 94 例。安装正式 RewardComposition 后运行各场景。ModMain 的安装顺序单独检查，完整入口仍待联验。第 67 页直接链接读取、决策和呈现三份实现。4107 同进程执行物品焦点、普通弹窗、确认框，物品表和详情内容模拟，N/Y 实体按键未运行。4108 在同一进程交错触发第 65、67 页及普通弹窗，校验送达、来源、复查顺序与旧页失效。老版本单文件快照应配套原版工具使用。

## 来源与继承

本工具以既有 `PopupSpeechCheck` 的离线框架为基础，保留其 64 个原检查点与 6 个原有新增用例，
并补上 Reward 组四步的缺口：页 65 两条播报路径、成就名称与合批、确认框、掉落/进度边界、
横幅等待、静音、葫芦并发。原有五套专项的用例数量、退出码与断言强度没有改动。

## 用法

```powershell
# 在本人副本根目录运行（每次复制到仓库外临时目录编译，不覆盖旧报告）
cmd.exe /d /c tools\RewardBoundaryCheck\run.bat

# 只跑一个场景时，先在隔离副本构建工具
dotnet build tools\RewardBoundaryCheck\RewardBoundaryCheck.csproj -c Release -p:NuGetAudit=false -p:UseSharedCompilation=false
dotnet tools\RewardBoundaryCheck\bin\Release\net8.0\RewardBoundaryCheck.dll --case 4001 --mode migrated --root csharp\WkAccess --source-set S4
```

`run.ps1` 默认 `Mode=migrated`、`SourceSet=S4`。源集合 `S0/S3/S4` 仍按 `PopupSpeaker*.cs` 显式检查。
源码根必须是本人冻结副本的 `csharp\WkAccess`，不能指向原工作区或其他学生副本。

## 新增场景（Reward 前缀）

| 编号 | 用例号 | 覆盖点 |
|---|---:|---|
| Reward-R11 | 4001 | 页65 教学条与页面通用路径同进程、同文、先后交换、重复、非 Normal 组、1500ms 边界 |
| Reward-A01 | 4002 | 成就名称读取、内置中文名兜底、开发备注剥离、500ms 合批、重复 id、缺失 id、停止/重启 |
| Reward-P01 | 4003 | 抽出的纯策略直接对边界值：1500ms、占位、掉落键/文案、进度文案、葫芦文案、章节念法 |
| Reward-C01 | 4004 | 确认框标题+正文整句、选项切换反馈、关页后不补念 |
| 4101、4102 | 4101、4102 | 停止前已投递的旧成就失效，同轮两批分别保留 |
| 4103、4104 | 4103、4104 | 同实例换题、单字段变化、瞬间还原、焦点、旧页迟到和两次停止 |
| 4105 | 4105 | 异文两路交换先后、排序、空组与缺节点 |
| 4106 | 4106 | 重复装配、来源、精魄释放与横幅提交 |
| Reward-R01 | 5001 | 两次采集同物（明确退场后同槽再获得） |
| Reward-R02 | 5002 | 相邻空槽保留原始槽位下标（`s1|…`） |
| Reward-R03 | 5003 | 状态暂时读空再恢复，不误判退场也不重播 |
| Reward-R04 | 5004 | 确定退场后同槽复用 |
| Reward-R05 | 5005 | 升级与打坐交替，来源切换先交上一句 |
| Reward-R06 | 5006 | 正式 60ms 参数、窗口内合并、窗口后分开 |
| Reward-R07 | 5007 | 旧合句回调已投递，停止重启后不得领取新批 |
| Reward-R08 | 5008 | 停止重开两轮，各自正常 |
| Reward-R09 | 5009 | 横幅期间掉落留队、关闭后整批送达 |
| Reward-R10 | 5010 | 静音在合批中途开启，事件/复查保留、解静音不补念 |
| Reward-R12 | 5012 | 葫芦回复与普通弹窗并发，互不误清 |
| Reward-Mix | 3001 | 普通弹窗、升级、横幅、掉落与重新启动同进程混合 |
| Reward-Mix2 | 5013 | 击败横幅占用 + 普通弹窗 + 升级 + 掉落 + 战斗状态页24 放行 |

`Reward-R13` 至 `Reward-R16` 由既有通关/Boss 专项直接验证，旧工具用例数量保持不变：

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File tools\RewardBoundaryCheck\Tests\run-settlement-replay.ps1
```

| 编号 | 既有工具 / 用例 | 覆盖点 |
|---|---|---|
| Reward-R13 | ChapterAwardSpeechCheck 103 | 通关结算摘要延时期间翻页/切页/页码异常 |
| Reward-R14 | BossRushSettlementSpeechCheck 402 | Boss 奖励格 A A 不重念、A B A 保留、翻页再回 |
| Reward-R15 | ChapterAwardSpeechCheck 117 | 结算时玩家主动打断：旧摘要不强补、后续新句照常 |
| Reward-R16 | ChapterAwardSpeechCheck 109 | 页面关掉后才收到空闲通知：OnIdle 不得补错页 |

## 反向故障验证

`Tests\run-reverse-validation.ps1` 在仓库外独立副本中逐组注入一处故障，编译后运行指定场景：

| 组 | 注入 | 命中场景 |
|---|---|---|
| A | 未知/读空槽位状态提前当退场清键 | Reward-R03 |
| B | 明确退场永不释放防重键 | Reward-R01 |
| C | 删掉旧合句回调的进度凭证校验 | Reward-R07 |
| D | 通关奖励格改走被动排队 | ChapterAwardSpeechCheck 105 |
| E | 错误拦截 Boss 奖励乙 | BossRushSettlementSpeechCheck 402 |
| F | 仅拦截从乙回到甲的一次播报 | BossRushSettlementSpeechCheck 402 |
| G | 把合句时间改成 600ms | 5006 |
| H | 允许旧成就串入新轮 | 4101 |
| I | 跳过已读页面的新题面 | 4103 |
| J | 拒绝教学组前查询节点 | 4001 |

脚本逐组核对具体失败原因，末尾在未注入的正式源码上复跑同一场景。只有十组均检出且十次恢复复跑均为 0 时才成功。
结算脚本要求四个指定场景全部执行且结果匹配。行为失败退出 3，构建或执行证据错误退出 4，清单错位直接报错。

## 报告与退出码

- 0：正常检查点全部通过，接线/源码检查通过。
- 2：登记待裁决旧现象（由沿用来的原用例决定）。
- 3：场景失败或源码检查失败。
- 4：工具错误（缺文件、构建失败等）。

报告落在 `tools\RewardBoundaryCheck\reports\<时间>-<随机码>\`；反向验证与结算回放各自落在
`reports\reverse-validation-*`、`reports\settlement-replay-*`。所有报告只读，不覆盖旧目录。

results.json 按编号保存结果、输出、时间线与前后指纹。比较时保留相对顺序，另看实际计时。运行入口还会在构建前和完成后核对输入，必须同时核对入口退出码。工作区输入有变化时本轮不可采用。

## 边界说明

- 本工具只核对离线行为，不启动游戏、不部署、不访问真实游戏目录。
- 页 65 的普通弹窗路径与教学条路径都保留；工具记录两路原始输出，不做跨路径文字去重。
- 第 27 页确认框按原 200ms 窗口合并连续变化。超过此窗口的分次填充、真实按键、击败横幅事件与热重载仍需实机确认。
