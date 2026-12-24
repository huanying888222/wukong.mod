# DropSpeechCheck 物品掉落统一播报离线检查

第三阶段第 3 项第一批（物品掉落、开箱、采集）的独立检查工具。它验证
`PopupSpeaker` 把一整批掉落文本交给 `OnDropAnnounce` 后，经 `ModMain` 的
`SpeechRouter` 接线，仍保持原有的抓取、防重、攒稿、横幅等待、菜单静音、
读屏备用通道和卸载行为。

本工具单独运行，不改动 `OfflineCheck` 的四套既有检查，也不修改正式源码。

## 直接编译的正式源码

工具直接链接编译以下正式文件，不复制、不手抄掉落合并或防重算法：

- `csharp\WkAccess\A11y\ReflectCache.cs`
- `csharp\WkAccess\A11y\PassiveSpeech.cs`
- `csharp\WkAccess\A11y\BannerHold.cs`
- `csharp\WkAccess\A11y\SpeechRouter.cs`
- `csharp\WkAccess\BM\UI\PopupSpeaker.cs`
- `csharp\WkAccess\BM\UI\PopupSpeaker.Progress.cs`（S3/S4）
- `csharp\WkAccess\BM\UI\PopupSpeaker.Drops.cs`（S4）
- `csharp\WkAccess\BM\UI\GuidePopboxSpeaker.cs`

`PopupSpeaker` 由主文件和按阶段拆出的 partial 文件组成。工具必须显式指定源集合，不能根据文件是否存在自动降级：

| 源集合 | 必须存在的 PopupSpeaker 文件 |
|---|---|
| `S0` | `BM\UI\PopupSpeaker.cs` |
| `S3` | `BM\UI\PopupSpeaker.cs`、`BM\UI\PopupSpeaker.Progress.cs` |
| `S4` | `BM\UI\PopupSpeaker.cs`、`BM\UI\PopupSpeaker.Progress.cs`、`BM\UI\PopupSpeaker.Drops.cs` |

源集合之外的 `PopupSpeaker*.cs` 会被视为不匹配。S3/S4 缺少必需文件、S0 混入拆分文件、或 S3 混入 Drops 文件时，run 脚本、编译目标和程序入口都会明确失败。`run.ps1` 默认 `S4`。

`ModMain.cs` 和 `A11yMod\SettingsMenu.cs` 不参与编译，而是由源码检查读取。源码检查使用
去掉注释和字符串内容后的代码文本，核对正式接线、来源、订阅次数、先后顺序和退订；它不是
“只在测试里模拟一份订阅”的替代品。

反向验证时通过 `-p:ModRoot=<仓库外副本>\csharp\WkAccess` 编译同一套测试，正常使用时不需要传入。
项目排除了 `reports` 目录里的历史源码副本。基线运行请使用包含上述依赖的独立源码树，保留原始备份不动。

## 运行

在仓库根目录执行：

```powershell
.\tools\DropSpeechCheck\run.bat
$LASTEXITCODE
```

或：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\DropSpeechCheck\run.ps1
```

等价地显式指定源集合和源码根：

```powershell
.\tools\DropSpeechCheck\run.ps1 -Mode migrated -SourceSet S4 -ModRoot "E:\mod\csharp\WkAccess"
.\tools\DropSpeechCheck\run.ps1 -Mode migrated -SourceSet S0 -ModRoot "C:\路径\S0\csharp\WkAccess"
```

显式指定源集合：

```powershell
.\tools\DropSpeechCheck\run.bat migrated S0 "C:\路径\S0\csharp\WkAccess"
.\tools\DropSpeechCheck\run.bat migrated S4
```

默认 `-Mode migrated`，同时运行原 23 个场景、13 个重复获得整改场景、6 个无效控件场景和接线/源码检查。修改前的源码没有
`SpeechSource.ItemDrop` 和 `PopupSpeaker.OnDropAnnounce`，只能使用 `-Mode baseline`
只跑行为对照；基线模式下新路由和新接线检查明确记为“不适用”。基线对照要使用修改前源码的独立副本。

每个场景由父进程另起独立子进程，避免被动播报静态队列、计时器和读屏替身互相影响；
第 23 个场景因此是在新进程的新会话中运行。报告写到
`tools\DropSpeechCheck\reports\<时间-随机>\物品掉落播报检查报告.txt`，并保留每个场景的
`case-<编号>.txt`、`git-state.txt` 和源码哈希。

退出码：`0` 全部通过；`3` 场景或源码检查失败；`4` 工具自身无法完成检查。

## 原 23 个场景

| 组 | 编号 | 场景 | 当前结果 |
|---|---|---|---|
| 1 普通掉落和重复通知 | 1 | 空面板不报；同一奖励多次敲门只提交/播报一次；数量不重复乘号 | 通过 |
| 2 连续获得多件 | 2 | 小件、中件、精魄同批逐字、顺序、分隔符和数量 | 通过 |
| 2 | 3 | 前一批已提交后再来一批；页面激活窗口触发也能交 | 通过 |
| 2 | 4 | 面板在 80ms 攒稿前消失，已攒内容仍只交一次 | 通过 |
| 3 同种物品再得 | 5 | 槽位隐藏时其他槽仍活动，复用原槽后仍能再报 | 通过 |
| 3 | 6 | 全部槽位空过后复用原槽（整改前复现的旧缺陷） | 通过（整改后） |
| 4 页面挡住 | 7 | 教学横幅在屏时未提交，关闭后整批只交一次 | 通过 |
| 4 | 8 | 20 秒保险到点提交并警告，随后关页不重复 | 通过 |
| 5 击败横幅 | 9 | 真实 `BannerHold` 占用时两句都不抢话，放行按提交顺序 | 通过 |
| 5 | 10 | 上层 20 秒保险先提交、下层仍占用；卸载取代放行时零次 | 通过 |
| 6 设置静音 | 11 | 提交前已静音：丢弃并留复查调用，解静音不补念、新消息可播 | 通过 |
| 6 | 12 | 已入被动队列后静音：开口前拦下，静音期间放行不出声 | 通过 |
| 6 | 13 | 内容还在页面层等待时静音：不提交，解静音后关页才播 | 通过 |
| 7 快速按键 | 14 | 被动占用时模拟连续三个菜单选项，末项及时进入主动通道 | 通过 |
| 7 | 15 | 玩家主动打断当前掉落不补播，后续消息继续 | 通过 |
| 8 读屏兼容 | 16 | NVDA 直连可用：整批直连一次，不重复走 Tolk | 通过 |
| 8 | 17 | NVDA 直连不可用：Tolk 只接一次 | 通过 |
| 8 | 18 | 1717 直连失败：当前句与剩余队列按原顺序合并回退 | 通过 |
| 9 接线和卸载 | 19 | 按 `ModMain` 写法重复接线两遍：一批只收到一次 | 通过 |
| 9 | 20 | 卸载后 80ms 合并计时回调恢复：不得提交旧内容 | 通过 |
| 9 | 21 | 卸载后已排队被动消息恢复：不得直连或转 Tolk | 通过 |
| 9 | 22 | 卸载后已投递的 Tolk 备用回调恢复：不得出声 | 通过 |
| 9 | 23 | 新进程新会话：重新初始化后仍可正常播报 | 通过 |

场景 6 在整改前观察到全空后仍保留 `s0|获得龙胆×1`。检查依据是两次获得应分别完整提交并播报一次。
中间全空时不播，第二次重复通知不重播。分别核对复查 Add 调用、迁移后的事件和备用通道实际收到的
文本、次数及打断参数。键值只用于诊断。整改后确认退场会清理对应槽位的旧键，复查列表自身的
5 秒同文去重仍可能让最终显示只留一行，因此判定看每次 Add 调用。

## 新增 13 个重复获得整改场景

| 编号 | 场景 | 当前结果 |
|---|---|---|
| 24 | 小件 HideComplete 后全空复用原槽，再次获得仍播报 | 通过 |
| 25 | 小件 Min 后全空复用原槽，再次获得仍播报 | 通过 |
| 26 | 同一份物品多次通知只播一次；连续空通知不误清、不重复 | 通过 |
| 27 | 其他槽仍活动时只清退场槽，不误清其他槽的防重键 | 通过 |
| 28 | 中件灵蕴在 Min 与 HideComplete 后复用，各再播报一次 | 通过 |
| 29 | 精魄 CurItemID 明确复位 0 后再获得，仍能播报 | 通过 |
| 30 | 小件状态暂时读空后恢复，不重播（含其他槽活动） | 通过 |
| 31 | 中件状态暂时读空后恢复，不重播（含其他槽活动） | 通过 |
| 32 | 精魄 ID 读取失败保留防重；明确读到 0 才允许再报 | 通过 |
| 33 | 空槽位不导致索引错位；无效控件及缺页不盲目清键 | 通过 |
| 34 | 横幅占用时两份相同龙胆之间确认全空，关闭后两份都保留 | 通过 |
| 35 | NVDA 直连通道：同种物品两次获得各播报一次 | 通过 |
| 36 | Tolk 备用通道：同种物品两次获得各播报一次 | 通过 |

场景 24–36 全部从面板输入走到真实 `PopupSpeaker` 抓取和防重，不在测试里直接删除防重键。
`DropKnock` 只在面板无活动内容且仍有旧键时调用清理：小件和中件只按明确的
`Min`/`HideComplete`、精魄只按明确读到的 `CurItemID==0` 清对应前缀；状态读空、未知、
对象缺失、小件控件无效和读取失败都保留。活动抓取路径同样只清明确终态，空槽位保留真实下标。

## 无效中件和精魄控件（场景 37–42）

中件和精魄也继承游戏控件。即使控件失效，托管字段仍可能保留可读取的值。
本组通过面板数据属性和部件通知测试。工具按实际接收的整批文本与次数判定结果。

- 37、38 模拟无效中件残留 HideComplete 或无效精魄残留 ID 0。有效控件恢复同一份奖励时，备用通道应只收到一次。
- 39、40 同时出现有效的人参，直连应依次收到原奖励和人参，恢复同份奖励时不得再报。
- 41、42 模拟失效后仍残留 Show 或正数 ID。失效期间人为设置的 999 和 77 不得提交。
- 每个场景最后再用有效控件确认退场。下一份相同奖励必须正常播出。

以上是离线模拟的判定标准，实际结果见当次报告。游戏是否会在失效期间发出这些通知仍需实机确认。

## 记录内容

每个场景记录：

- 面板输入（属性变化、部件写完、页面激活窗口）；
- 整批提交的日志和复查记录 `Add` 调用，以及复查记录最终是否显示；
- 直连开始/完成、实际交给 Tolk 的整句、静音拦截、横幅占用；
- 被动队列、页面层待念队列和已抓键（仅用于定位，不能代替行为断言）。

复查记录替身区分 `history-call`（每次 Add 调用）和 `history-add`（5 秒同文本去重后的显示记录）。

## 源码检查

`migrated` 模式额外检查当前工作区：

- `PopupSpeaker` 声明独立的 `OnDropAnnounce`，`FlushPendingDropSpeech` 只发布一次、无
  `PassiveSpeech.Announce` 直接兜底；`FlushProgress` 保留一次 `SpeechHistory.Add` 后恰好发布一次
  `OnProgressAnnounce`，不直接选通道、不走掉落事件（第三批迁移）；`TryAnnounce` 只发布一次 `OnPopupAnnounce?.Invoke(text)`，不混掉落、进度或直接路由，
  `MDropMain` 早退保留；整个 PopupSpeaker 类没有直接 `PassiveSpeech.Announce`（第四批迁移）。
  源集合中的全部 PopupSpeaker partial 文件分别屏蔽注释/字符串后参与整类计数；方法签名跨文件唯一命中，重复定义直接失败。
- `SpeechRouter` 的 `SpeechSource.ItemDrop` 明确映射到 `Passive`，没有第二套队列、计时器、
  去重、静音判断或读屏选择。
- `ModMain` 用保存的 `_onDropAnnounce` 先 `-=` 再 `+=`，来源为 `ItemDrop`，位于
  `SceneMonitor.Start()` 之前；`DeInit` 第一条仍是 `PassiveSpeech.BeginStop()`，掉落退订在
  `SceneMonitor.Stop()` 之前并清引用，保留后面的 `PassiveSpeech.Stop()`；没有再启动或停止
  `PopupSpeaker`，也没有清掉其他订阅者。
- `GuidePopbox` 仍只发布原有事件，`SettingsMenu.Speak` 仍是
  `interrupt: true, bypassSuppress: true`，没有被本批改动或迁移。

## 真实源码与替身边界

真实运行的是 `PopupSpeaker` 的面板读取、槽位防重、确认退场清理、80ms 攒稿、横幅判断、整批提交，
`SpeechRouter` 的路由，`PassiveSpeech` 的队列、直连/Tolk 回退和静音，`BannerHold` 的占用与
正常放行，以及 `GuidePopboxSpeaker` 的清理函数。

替身只模拟外部环境：

- 游戏页面、掉落槽位、中件/精魄数据、数据属性和 `GSG.UIMgr`；
- `NvdaDirect` 的探测、开始/完成、1223/失败 1717 返回和阻塞；
- `A11yTolk`、`SpeechHistory`、`FThreading` 和日志；
- 设置菜单只模拟三个按键选项的主动通道输出；**没有执行真实菜单输入逻辑**。
- 场景 8 和 10 等待真实的 20 秒保险到点。场景 4 在 80ms 合并回调前关闭面板。

不能据此声称已验证：真实 NVDA/Tolk 听感、真实游戏掉落面板与采集时序、真实 F3 菜单按键、
完整 `ModMain.Init/DeInit`、跨程序集热加载和多读屏软件差异。这些标记为待实机验证。

## 反向验证

六组隔离副本的反向验证见 `reports\reverse-validation-20261221-112228\反向验证汇总.txt`（报告目录中的
`reverse-validation-*` 为每次运行重新生成）：

- 把掉落恢复为直接调用 `PassiveSpeech`：源码检查失败，运行场景也收不到掉落发布；
- 把 `ModMain` 的 `ItemDrop` 误写成 `GuidePopbox`：源码检查检出真实来源错误；
- 删去初始化中的退订：源码检查检出 `-=`/`+=` 次数和绑定关系错误；
- 重复发布一次：源码检查与行为场景都检出重复；
- 取消 `ItemDrop` 路由映射：源码检查和大多数掉落场景检出漏播；
- 漏掉正式订阅：源码检查检出断线。

第三批另加 I 组，故意让进度奖励重复发布。即使掉落行为全部正常，源码检查也应报出两次引用。
执行 `Tests\run-reverse-validation.ps1` 时，原 A 至 F 组与新增 I 组共七组，必须各自编译成功、检查退出码为 `3` 且命中对应的源码诊断。
脚本接受 `-SourceSet S0|S3|S4`（默认 `S4`），按阶段复制正确文件、显式传给构建和运行；缺少文件、源集合不匹配或编译失败都不会算作故障检出。
单凭场景 6 失败不能判定故障已检出。全部检出时脚本退出 0，漏检或编译失败时非零。
这里编译的是专项工具和链接的源码，ModMain 仅做静态检查。故障注入只发生在仓库外的临时副本，
复制报告后已删除临时副本。

本次整改另有两组反向验证，使用 `Tests\run-fix-reverse-validation.ps1`（同样接受 `-SourceSet`，默认 `S4`），最终结果见
`reports\fix-reverse-validation-20261221-112228\反向验证汇总.txt`：

- 撤销正式退场清理调用：原场景 6 与新增复用场景重新失败；
- 把未知状态误当成已经退场：重复播报场景会检出恢复后的重播。

脚本要求每组先编译成功，再命中指定的场景失败。原有六组接线反向验证保持不变。

## 文件与产物

- 工具源码：`DropSpeechCheck.csproj`、`Program.cs`、`Scenarios.cs`、`TestModel.cs`、
  `SourceChecks.cs`、`SourceSet.cs`、`Stubs.cs`、`GameStubs.cs`；
- 入口：`run.bat`、`run.ps1`；
- 生成物（已忽略）：`bin\`、`obj\`、`reports\`；
- 主报告：`reports\<时间-随机>\物品掉落播报检查报告.txt`；
- 反向验证：`reports\reverse-validation-*\`。
