# ChapterAwardSpeechCheck

第三阶段第 3 项第五批：页 53 通关结算统一播报离线专项。

## 覆盖范围

- 直接编译正式 `ChapterAwardAnnouncer.cs`、`SpeechRouter.cs`、`PassiveSpeech.cs`、`BannerHold.cs`、`ReflectCache.cs`。
- 不整份运行 `ModMain.cs`：构建时由 `Generate-ModMainChapterSnippet.ps1` 从传入源码根提取字段、Init 接线、DeInit 退订原句并编译执行。
- 场景模拟 `UIManager`、页 53 控件/DataStore、游戏线程队列、Tolk/NVDA 与 BossRush 共享通知接收方；不访问真实游戏、存档或读屏接口。
- 支持 `baseline`（本批修前）和 `migrated`（本批修后）两种模式，由 `-ModRoot` 指向不同源码快照。

## 运行

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\ChapterAwardSpeechCheck\run.ps1 -Mode migrated
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\ChapterAwardSpeechCheck\run.ps1 -Mode baseline -ModRoot <修前源码根>
```

默认报告写入 `reports\<时间戳-随机>\通关结算统一播报检查报告.txt`。可用 `-ReportRoot` 指向独立证据目录。

## 19 个用例

1. 101：1.5 秒前不提前，到点读数据 store 最终值；重复激活与 Poll 不启第二场。
2. 102：延时期间关闭并立即重开，旧任务不落新页，新场只播新摘要。
3. 103：延时期间在奖励页/结束页/其他页时放弃；页码读取失败按原规则继续。
4. 104：空摘要不发布；数据优先、控件回退、灵光点 0 与空灵蕴格式。
5. 105：无直连时奖励格立即播报；空名、空品质、A A、A B A、非第 3 页。
6. 106：Y 键完整详情、数量与空名保护。
7. 107：第 3 页摘要占用挂起，真实 `OnIdle` 补一次；重复通知和后续文本变化不重补。
8. 108：挂起后玩家先翻格，立即读新焦点，空闲后不补旧件。
9. 109：挂起后被盖/隐藏/卸载，不补错页。
10. 110：第 4 页结束提示每场一次，重开下一场可再读。
11. 111：共享 `PassiveSpeech.OnIdle` 一次唤醒 ChapterAward 与 BossRush 两方，旁听保留。
12. 112：无直连摘要只走 Tolk 一次 `interrupt=true`。
13. 113：NVDA 直连可用摘要 `Marked` 一次，Tolk 零。
14. 114：直连 1717 开口前失败，当前句补 Tolk，后续句顺序不变。
15. 115：静音挡下、解静音不补、新场新句正常。
16. 116：击败横幅占用与页面 24 收起释放，摘要放闸后补一次。
17. 117：主动按键打断不强行补旧摘要，后续新句照常。
18. 118（仅 migrated）：提取的 Init 执行两遍/DeInit 执行两遍，不重复订阅、旁听保留、奖励格仍立即。
19. 119：keep-alive 隐藏恢复与 Poll 不重复起场，新场可再读。

## 源码检查（migrated）

- `SpeechSource` 独立清单当前核对九项名称/顺序/数值：`GuidePopbox=0、ItemDrop=1、BenchMarkResult=2、ProgressReward=3、GeneralPopup=4、ChapterAward=5、EndCredits=6、CombatTracker=7、BossRushSettlement=8`。
- `SelectDelivery` 九个显式 `case` 共用唯一 `Passive` 返回，`default` 仍 `null`；`Submit` 忽略空文本，未知来源警告并拒绝。
- `ModMain` 摘要接线提交 `SpeechSource.ChapterAward`；奖励格仍直接 `A11yTolk.Speak(text, true)`；两条均保存委托并先 `-=` 再 `+=`。
- 共享 `PassiveSpeech.OnIdle` 只有一份，仍先通知 ChapterAward 再通知 BossRush；订阅早于 `SceneMonitor.Start` 与 `ChapterAwardPatch.Apply`。
- `DeInit` 用同一委托退订并清引用；保留 `PassiveSpeech.BeginStop` 在前、`PassiveSpeech.Stop` 在后。
- `ChapterAwardAnnouncer` 保留 1.5 秒延时、场次号、页码早退、挂起清理、立即奖励格与 Y 键详情；`ChapterAwardAnnouncer` 不再直接调用语音出口。
- `SceneMonitor` 保留页面激活通知与后备 Poll，`UIChapterAward` 保留四种事件钩子。

## 反向验证

```powershell
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File .\tools\ChapterAwardSpeechCheck\Tests\run-reverse-validation.ps1
```

仓库外独立副本逐项注入：绕过路由、来源错写、删先退订、漏订阅、重复发布、删路由映射、卸载漏退订/先清后取、奖励格改走被动路由、取消挂起清理、删除共享通知任一接收方、旧场次保护失效、不跳过奖励页、共享空闲空订阅、奖励格漏先退订。要求先编译成功，再命中指定源码诊断与场景失败，退出 3。