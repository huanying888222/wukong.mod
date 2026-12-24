# ProgressSpeechCheck（打坐与升级奖励统一播报检查）

四三阶段四 3 项四三批（打坐与升级奖励）及其 R01 专项整改的独立离线检查工具。它验证
`PopupSpeaker` 的 60ms 一次性合并计时器、每次排程专属的进度计时凭证、`FlushProgress` 把合并好的整句
交给 `OnProgressAnnounce`，再由 `ModMain` 接线提交
`SpeechRouter.Submit(SpeechSource.ProgressReward, text)`，通道仍由 `PassiveSpeech` 决定。

R01 专项整改只改 `PopupSpeaker.cs` 中进度奖励计时相关逻辑：每次有效变化（含同来源）都作废旧凭证并从
最后一次变化重新等 60ms；游戏线程真正执行回调时再次核对 `_running`、`IsSlotOwner()` 和本次凭证；
`Start` 在重新允许接收前、`Stop` 在停止接收后清理凭证与进度暂存；`FlushProgress` 的拼句、顺序、
日志、复查和事件发布保持不变。

本工具**只在仓库外临时副本中编译和运行**，不启动游戏、不进入 `GameDir`、不读取或写入玩家文件、
不执行普通项目构建、不部署、不提交 Git，也不接触任何远端。

## 直接链接的正式源码

- `csharp\WkAccess\BM\UI\PopupSpeaker.cs`
- `csharp\WkAccess\BM\UI\PopupSpeaker.Progress.cs`（S3/S4）
- `csharp\WkAccess\BM\UI\PopupSpeaker.Drops.cs`（S4）
- `csharp\WkAccess\BM\UI\GuidePopboxSpeaker.cs`
- `csharp\WkAccess\A11y\SpeechRouter.cs`
- `csharp\WkAccess\A11y\PassiveSpeech.cs`
- `csharp\WkAccess\A11y\BannerHold.cs`
- `csharp\WkAccess\A11y\ReflectCache.cs`

`PopupSpeaker` 必须在显式源集合中检查，不能根据文件是否存在自动降级：

| 源集合 | 必须存在的 PopupSpeaker 文件 |
|---|---|
| `S0` | `BM\UI\PopupSpeaker.cs` |
| `S3` | `BM\UI\PopupSpeaker.cs`、`BM\UI\PopupSpeaker.Progress.cs` |
| `S4` | `BM\UI\PopupSpeaker.cs`、`BM\UI\PopupSpeaker.Progress.cs`、`BM\UI\PopupSpeaker.Drops.cs` |

源集合之外的 `PopupSpeaker*.cs` 会被视为不匹配。S3/S4 缺少必需文件、S0 混入拆分文件、或 S3 混入 Drops 文件时，run 脚本、编译目标和程序入口都会明确失败。`run.ps1` 默认 `S4`。

`ModMain.cs` 不整份编译。构建前由 `Generate-ModMainProgressSnippet.ps1` 从 `-p:ModRoot` 指向的
`ModMain.cs` 原文提取本批字段、`Init` 接线和 `DeInit` 退订语句，生成到 `obj` 后再编译执行。
`Init` 接线在测试命名空间里通过同名 `SpeechRouter` 转发器同时记录 `progress-route`，再调用正式
`SpeechRouter.Submit`；因此事件发布次数与模块处理次数可以分开核对。旧版快照没有这些标识时，
生成器输出 `Available=false` 空壳，同一套测试代码仍可按基线模式编译。

这不是运行完整 `ModMain.Init/DeInit`，也不执行其他模块的初始化、停止或热重载。

## 运行方式

从仓库根 `E:\mod` 执行：

```powershell
# 迁移后（默认）
.\tools\ProgressSpeechCheck\run.bat

# 迁移后 S0 快照
.\tools\ProgressSpeechCheck\run.bat migrated S0 "C:\路径\S0\csharp\WkAccess"

# 修改前基线：ModRoot 指向开工前完整源码快照（S0 单文件）
.\tools\ProgressSpeechCheck\run.bat baseline S0 "C:\路径\WkProgressBefore-...\csharp\WkAccess"
```

`run.ps1` 每次都会把工具源码复制到 `%TEMP%\WkProgressBuild-<guid>` 后独立编译，`baseline` 与
`migrated` 因此使用不同目录里的 `bin/obj/DLL`；报告内记录所用测试程序集路径、程序集 SHA-256
和正式源码各文件 SHA-256，避免两次误跑同一个 DLL。

退出码：

| 退出码 | 含义 |
|---|---|
| 0 | 普通场景全部通过、迁移版接线/源码检查通过，且 R01（场景 10）得到理想两句 |
| 2 | 普通场景与源码检查全部通过，但 R01 复现为已知三句（保留给修前诊断；修复交付不得停留在此） |
| 3 | 任一普通场景或接线/源码检查失败（新增异常或修复未通过） |
| 4 | 工具自身无法完成（编译失败、参数错误、子进程超时等） |

基线模式下 `OnProgressAnnounce`、`SpeechSource.ProgressReward` 与 `ModMain` 进度接线不存在，
报告中对应「事件发布/模块处理」标为不适用；普通文本、复查、直连/Tolk、队列、静音、横幅和卸载
行为仍按同一组场景核对。

## 报告

每次运行生成 `tools\ProgressSpeechCheck\reports\<时间>-<guid>\`：

- `打坐与升级奖励统一播报检查报告.txt`：汇总、逐组状态、接线/源码检查、每个场景完整输出。
- `case-01.txt` … `case-30.txt`：每个场景独立子进程的输入、预期、实际送达、复查调用、
  事件发布、模块处理、排队/拦截、模拟直连开始与结果、Tolk 实收和次数统计。
- `git-state.txt`：源码根的 Git 状态（快照或临时副本会注明不在独立 Git 仓库）。

`reports/` 已在 `.gitignore` 中；历史报告保留不动。
## 场景覆盖

迁移版有 35 个普通场景，另有 R01 场景 10 单列，共 36 个场景；基线版有 28 个普通场景。旧版场景 14
需要新版事件，R01 专项场景 31 至 36 也要求已迁移源码，基线模式均标为不适用、单列且不计通过。
两版都另测 R01（场景 8 是 P03 正常换来源，场景 10 是相同输入下的延迟回调检查）。

| 组 | 场景 | 覆盖内容 |
|---|---|---|
| 1 完整打坐 | 1-3 | 逆序/换序合并；真实 60ms 一次性定时器；只加经验/灵光点/等级不拼空段 |
| 2 普通升级与过滤 | 4-6 | 原因 1 灵光点+等级+普通经验；原因 105 只交等级；206/不变/下降/未进游戏/失去实例令牌零提交，前后有效对照 |
| 3 合并与分批 | 7-10 | 同来源同窗口覆盖为最后一笔；交出后再得同样 20 仍提交且复查可去重；打坐切升级；升级切打坐；R01 |
| 4 订阅寿命 | 11-14 | 启动数据暂缺后页面激活重订；重复激活不叠加；替换属性对象；提取的 `Init` 接线执行两遍；单独执行提取的 `DeInit` 退订与旁人保留 |
| 5 和掉落互不干扰 | 15-16 | 正式掉落面板读取与进度交错；不假定 60/80 谁先；同种物品再次获得；无效控件不误播；进度无掉落防重键 |
| 6 读屏与打断 | 17-20 | 直连一次；Tolk 一次且 interrupt=true；1717 当前句与剩余队列顺序回退；主动打断不补念、下一条继续 |
| 7 击败横幅 | 21-22 | 正式 `BannerHold` 占用直连、释放后按顺序各一次；占用期间组合停收后迟到释放不唤醒旧内容 |
| 8 设置静音 | 23-24 | 提交时已静音（Tolk 留痕）；入直连队列后静音（开口前留「静音闸挡下」日志）；解静音不补念；下一批正常 |
| 9 快速按键 | 25 | 无横幅时进度句占住直连，连续三个菜单焦点按 interrupt=true、bypassSuppress=true、不绕过横幅进入主动通道；四三项到达时进度仍阻塞 |
| 10 卸载 | 26-30 | 计时器未到期；已投递未执行；已在被动队列；1717 回退已投递未执行；新进程新会话正常播 |
| 11 R01 计时专项 | 31-36 | 反方向升级转打坐；打坐→升级→再打坐；同来源续期换票；同进程 Stop/Start 后旧任务失效；失去实例所有权后旧任务零产出并能重启恢复；连续扣住两份旧任务逐个释放不得撤销最新任务 |

真实运行与外部模拟的边界：

- **正式源码实际运行**：`PopupSpeaker`（属性订阅、三个回调、60ms 合并、计时凭证换取与游戏线程回调校验、
  `Start`/`Stop` 清理、`FlushProgress`、`OnProgressAnnounce` 发布、掉落读取与防重、`TryAnnounce`）、
  `SpeechRouter`、`PassiveSpeech`、`BannerHold`，以及从 `ModMain.cs` 提取后编译的进度字段/接线/退订语句。
- **外部模拟**：游戏数据属性 `GSUIBiProp<T>`、游戏线程队列 `FThreading`、NVDA 直连、Tolk、
  日志、复查记录、页面与掉落控件、设置菜单静音开关。
- **没有运行**：完整 `ModMain.Init/DeInit`、其他模块、真实 NVDA/Tolk 朗读、真实 F3 设置菜单按键、
  真实游戏事件顺序与跨程序集热重载。
- **补充限制**：Tolk 替身只模拟接收、静音、横幅暂存与主动打断通知，不验证真实读屏的排队和听感。
- **R01 专项整改**：修前快照仍允许把严格匹配的 `获得经验120 | 等级提升 | 灵光点 +2` 标为
  「已知问题复现」，场景 10 退出 2；修复后的交付必须得到理想两句 `获得经验120 | 等级提升，灵光点 +2`，
  场景 10 退出 0、完整工具退出 0。若出现其他文本、顺序、次数、旧任务额外交出句数不为零、或样本间隔
  不小于 60ms，均按新增异常或无效样本退出 3。普通场景 31 至 36 使用单独进程；扣住旧任务用
  `WaitNoPump` 加 `FThreading.TakeOnlyForR01()`，不会用清空模拟队列来冒充旧任务未执行。

### 怎样看时序和通道记录

场景 10 在执行旧回调后先数复查调用。只有经验一条时，最后应收到经验和合并升级两句。
已有经验、等级两条时，只有灵光点随后独立送出且三句全部逐字相符，才计作已知拆句。
漏字、改数、乱序、重复、额外直连或其他偏差均不能计作已知问题。迁移是否新增仍要比较两版报告。
场景 15 按本轮实际复查顺序核对发布和 Tolk 实收。场景 19 和 29 核对模拟直连的 1717 返回码。
报告把直连尝试和结果分开，只有 Marked 和 Tolk 实收列入正常完成或实收一栏，静音拦截另列。

## 反向验证

在仓库外用独立临时副本逐组注入故障，每组先构建成功，再要求检查退出 3 并命中指定诊断和场景。
运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\ProgressSpeechCheck\Tests\run-reverse-validation.ps1
```

故障组：A `FlushProgress` 改回直接 `PassiveSpeech`；B 来源误写 `ItemDrop`；C 删掉 `Init` 先退订；
D 漏掉正式订阅；E `FlushProgress` 重复发布；F 删除 `ProgressReward` 路由映射；G1 漏掉 `DeInit`
卸载退订；G2 退订前提前清空引用；H 交换打坐等级和灵光点顺序；I 删除灵光点对 105 的过滤。
脚本接受 `-SourceSet S0|S3|S4`（默认 `S4`），按阶段复制 PopupSpeaker 源集合并显式传给构建和运行；缺少文件、源集合不匹配或编译失败都不会算作故障检出。S0 时 `FlushProgress` 在主文件，S3/S4 时在 `PopupSpeaker.Progress.cs`。
汇总和每组报告写入 `tools\ProgressSpeechCheck\reports\reverse-validation-<时间>\`。四四批追加 `SpeechSource.GeneralPopup=4` 后，F 组只同步五来源期望文字，原故障位置、特定来源、行为计数和退出码不变。

R01 专项故障另行运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\ProgressSpeechCheck\Tests\run-r01-reverse-validation.ps1
```

该脚本同样接受 `-SourceSet`，默认 `S4`；R01 的 `QueueProgressPart` 锚点在 S0 主文件、S3/S4 的 Progress 文件。

三组最小故障均在仓库外从修后干净副本开始，只注入一处并先确认编译成功：

- A 去掉游戏线程执行时的 CompareExchange 凭证校验（保留 `_running` 与所有权）→ 单测 10 号严格复现三句并退出 2，31 号提前交出，完整检查因普通新增场景失败退出 3。
- B 只在来源切换时更换凭证，同来源续期沿用旧凭证 → 33 号旧任务提前交出并最终拆成两句，完整检查退出 3。
- C 仅去掉游戏线程内失去实例所有权时的拦截（保留运行状态判断、入口过滤与凭证）→ 6 号仍通过，35 号失去所有权后的旧任务仍复查并出声，完整检查退出 3。

汇总写入 `tools\ProgressSpeechCheck\reports\r01-reverse-validation-<时间>\R01反向验证汇总.txt`。

两个反向验证脚本均可用 -OnlyGroup 指定组号或完整组名。未匹配到组时返回非零。

## 待实机验证

- 真实打坐与升级时三项属性到达顺序、游戏线程调度与 60ms 合并实际表现。
- 真实 NVDA/Tolk 的排队、打断与听感；击败横幅与被动队列同时释放时的实际先后。
- 真实 F3 设置菜单静音与快速连续焦点输入。
- 完整 `ModMain.Init/DeInit` 顺序与跨程序集热重载。
