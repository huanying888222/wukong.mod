# NarrationCheck — 第38/39项离线专项回放

从本工具目录运行 `run.bat`（Windows 一键，自建、暂存素材、运行并写出机器可读结果）。退出码：`0` 全过，`3` 指定断言失败，`4` 工具/环境错误。默认输出 `out\NarrationCheck-report.txt` 与 `out\NarrationCheck-result.json`。

```powershell
.\tools\NarrationCheck\run.bat
.\tools\NarrationCheck\run.bat -Only B07
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\NarrationCheck\faults.ps1
```

## 链接的是哪些真实生产文件

工程 `NarrationCheck.csproj` 直接编译主副本的 `A11y\ResidentAudio.cs`、`StorySounds.cs`、`NarrationAudio.cs`、`NarrationClock.cs`、`NarrationLog.cs`、`DescriptionBank.cs`、`ChapterDescriptions.cs`、`ChapterGaps.cs`，以及 `BM\UI\NarrationStory.cs`、`AudioDescriptionDialogue.cs`、`AudioDescriptionHandler.cs`、`AudioDescriptionChapters.cs`、`A11yMod\NarrationSettings.cs`。子资源用真实 `BM\Locale\SubtitleStrings.resx`、`assets\wkad-zh-Hans` 的四张正式表、旧试听对照表及 663 份 WAV、`tools\audio_description` 三表。没有另写一套口述算法；`--pack` 始终指向真实素材目录。

仅替换外部边界：

- `Stubs.Engine.cs`：游戏类型/界面对象/剧情事实的轻量替身，游戏窗口恒在前台、线程恒为游戏线程；`A11yTolk` 只记录调用，不访问读屏；`A11yLog` 只收集日志。
- `FakeScheduler.cs`：同签名 `GameFrameTick`，并按可注入的 `NarrationClock.Source` 用虚拟毫秒驱动。真实游戏帧泵由主工程既有实现提供；这里只精确控制时间、观察登记/注销，不启动后台生产线程。
- `AudioProbe.cs`：实现 NAudio `IWavePlayer` 的离线设备接收器，不访问声卡；对真实 `NarrationAudio` 输出的 IEEE float 做保真/峰值断言。
- 游戏中的剧情状态、字幕控件和相机由测试桩提供。联合回放直接使用 StoryMediaSignals、NarrationStoryWiring、口述记录、设置和导出代码。

## 用例与口径

默认运行 **53** 项，含 44 个基础用例、4 个共享播放用例和 5 个联合用例。

| 组 | 数量 | 重点 |
|---|---:|---|
| A01–A09 | 9 | 批准索引与五表正文76/152/307/128/预览1逐行；序章76行/7片段；章节固定152行；条件缺口128行；端点307行；663份唯一WAV文件名=SHA256、四表引用双向一致；PCM16/单声道/24kHz、逐条时长、逐一解码并做响度处理后的完整双声道输出（非静音、有限、峰值≤0.92）；打包不含试听索引，保留序章共用录音 |
| B01–B11 | 11 | 非剧情零任务、共享输出静音；序章830/4380ms真实时钟；旁白关闭走现有读屏、旁白开启走共享混音；对白忙避让；对白/字幕开关独立；暂停不误播/不补播；跳过；总开关反复切换后续播；卸载/释放/重入；设备真正保真输出 |
| C01–C10 | 10 | 真实章节 start、条件缺口三段、edge head、暂停中字幕变更使旧缺口失效、变速歧义跳过、第二回310/335/302/330ms非等间隔帧实际回放、Bink帧/媒体时钟确认、章节本地录音输出、暂停/跳过撤销 |
| D01–D11 | 11 | 本组两条F3设置顺序/名称/稳定键/默认值/文案；口述与旁白独立；浏览与切换开关无试听或额外读屏；录音↔文字切换；未安装、忽略旧试听文件、自动句篡改、自动句缺失、设备初始化失败、Stop/Dispose 抛错的隔离/重试/释放 |
| M01–M04 | 4 | 二郎神过场第二句跳过后十秒静音、隐藏字幕及多说话人、主设备失败与断线、声部切换与清理 |
| E01–E03 | 3 | `FeedbackLine` 无订阅者时不拼文本、不写普通日志；订阅时正文为原导出格式允许的单行（≤1024 byte，不含时间戳/换行）；异常订阅者不影响口述 |

`-Only C05` 只运行指定编号并仍写 `selected=1` 报告；适合反向故障定位。

### 联合接线回放

- **J05、J06** 从真实剧情通知到口述、授权记录及模拟桌面导出，覆盖字幕朗读关闭后的对白避让。
- **W01** `StoryMediaSignals.StoryBoundary/Closed`、`StoryEvents` 查询、`CgSpeaker` 相机查询经实际联合订阅适配进入真实处理器、FeedbackLine 和口述输出。
- **W02** `SubtitleSpeaker.StoryCaption(item,true/false)` 的模拟字幕事件驱动条件缺口显示/隐藏配对，任务在片段内才挂上并只输出正文。
- **W03** 重复 `Install` 不叠加（10个剧情信号+字幕2条），`Remove` 清零退订并解绑事实；停用后迟到通知不出声，重新安装恢复。

## 反向故障

`faults.ps1` 对每项新建本副本内 `_fault_runs\<本轮编号>\<Fxx>`，只复制工具源/必要生产文件/必要映射，故障只改副本。先 `dotnet build`（检查 exit0 且 DLL 新鲜），再只运行指定目标；要求 `runExit=3` 且报告含 `FAIL <目标>`。F01/F02 是临时素材副本真删/翻转一字节，其余是临时源代码注入。脚本记录源哈希前后一致并在全部检出后清理故障树。执行后主工具需再干净重建并全量复跑（本交付已做）。

| 故障 | 注入 | 目标断言 |
|---|---|---|
| F01 删除一份输出 | 临时素材副本删除一份被引用WAV | A07 文件/引用完整性 |
| F02 篡改录音 | 同大小翻转最后字节，文件名不变 | A08 生产哈希/读表校验 |
| F03 错时补播 | 取消开场句批准时限 | B08 超时不补 |
| F04 关闭字幕导致抢话 | 固定章节句忽略对白/字幕忙 | B06 对白忙让路 |
| F05 暂停后误播 | 开场局部时钟忽略战斗暂停 | B07 暂停不出声 |
| F06 第六回歧义时误选 | 两套时序跨度误差相等不再返回未决 | C05 必须安全跳过 |
| F07 片段结束任务未撤销 | EndShot只丢引用不注销开场任务 | B05 撤销后登记为0 |
| F08 跳过残音 | 跳过时只撤任务，留下声部 | M01 跳过清空当前旁白 |
| F09 抢话 | 收到有效对白标记后继续旁白 | M02 对白开始时立即停声 |

## 证据边界

NAudio 设备是接收器；没有真读屏、真实声卡、真实游戏线程、真实加载器/热重载或实机画面/时间。`A11yTolk.IsSpeaking` 与字幕通知由替身控制。Windows PowerShell `run.bat` 使用 UTF-8 BOM 的 `.ps1`；直接 `dotnet run` 时须自行传 `--pack` 与 `--mod-root`（后者需有 `descriptions` 子目录）。`out`、`bin`、`obj`、`_fault_runs` 是测试生成物，不属于交付清单。
