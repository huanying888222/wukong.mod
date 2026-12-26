# NarrationFeedbackCheck（AD659-04 学生3 · 第40项）

## 一键离线复跑

在 `Feedback` 根目录（或双击 `run.bat`）运行：

```powershell
.\tools\NarrationFeedbackCheck\run.bat
if ($LASTEXITCODE -ne 0) { throw "NarrationFeedbackCheck 失败，保留结果后排查" }
```

默认把机器可读结果写到本工具 `.work\last\results.json`，可读摘要写到同目录 `results.txt`，构建/来源分别见 `build.log`、`provenance.json`。也可传 `--out <目录> --work <临时构建目录>`。Windows PowerShell 5.1、.NET 8 SDK、Python 3.12；全部构建/临时测试目录都在本副本内。

退出码：`0` 全过；`3` 至少一个断言失败（`results.json.cases[].status=fail`、`failureToken` 给出首个失败断言）；`4` 找不到源、抽取失败、构建失败或工具启动失败。没有把失败改跳过，也没有旧程序复用：每次先删当前 bin 并 `-t:Rebuild`，运行前校验生成源来路。

## 究竟跑了什么

- **直接链接本组真实生产文件**：`BM/UI/NarrationFeedback.cs`、`BM/UI/NarrationFeedbackArchive.cs`、`A11yMod/NarrationFeedbackSettings.cs`。写入、额度、去授权、ZIP 字节、相对时间、流式白名单、异步代次全部是生产代码自身，不是同算法副本。
- **真实的公共机制/接线源**：直接链接镜像里的 `KeyTable.cs`、`KeyConfig.cs`、`NarrationFeedbackBridge.cs` 与同签名发布端替身；`run.py` 从已打线的 `SettingsRegistry.cs` 用源码块定位精确抽取 `SettingDef/Group`、实际 `ReadBool/ReadInt/ReadCycle/ValueText/CycleText/SpeakValue/ToggleBool/SetBool/ApplyLoaded` 方法和 `BuildNarrationFeedbackMenu` 方法，从 `KeyBindings.cs` 抽取实际登记的 `KeyTable.Add("kb.menu.descriptionExport…")` 语句，生成到 `.work` 的 `*.g.cs` 再编译执行。从 `--source-root` 给的反向故障镜像抽取同一位置，所以故障版本也经真实入口。
- 默认没有 `--source-root` 时，`run.py` 从**当前主副本**读取三份新生产文件与原始键表/持久化，加上 `WiringReplay` 小夹具组装 `.work\replay-source`。夹具只含两份镜像新增文件及两份已打线的公共文件；它不交付成生产源、不复制 reference/整套工程。
- **仅替身**：`A11yTolk`（记录文字/是否抢断）、`FThreading.RunOnGameThread`（内存队列，测试手动泵）、`WkConfig`（内存键值，供真实 `KeyConfig`/抽取的设置读写调用）、`FKey/EKeys`、`A11yLog`；`AudioDescriptionHandler` 只保留 `internal static event Action<string>? FeedbackLine` 与一个只给检查调用的发布入口。正式联合由学生2真实发布者替换它，绝不合并替身。
- 不启动游戏、不加载真实 DLL、不投屏/读屏/声卡、不访问网络或真实桌面。所有文件位置都在本副本 `.work` 的模拟 mod/desktop；需要“目录不可写”时只对本次临时目录施加/撤销 `icacls` 拒绝写，需要 junction 时只在本副本临时目录 `mklink /J` 并在 finally 删除。

## 覆盖（35 个顶层用例；每个子样例都实际调用生产入口）

| 范围 | 用例 | 要点 |
|---|---|---|
| 授权/生命周期 | A01–A08 | 无配置默认关、旧邀请/旧标记忽略、显式 F3 开提示、持久 true/false 重启、只有 true 缺额度不重建、关闭即停、关闭后 F8 导出旧记录、同轮暂停恢复不花新额度、Record 自行复核停止/新轮 |
| 白名单/额度/故障 | P01–P07 | 普通日志/配置/存档/绝对路径/字段夹带逐类拒绝；控制字符与超长拒绝；512 正好、第 513 拒；额度损坏或满不改写；30 会话只增字节；目录不可写不把异常抛回口述且重启恢复；运行时非法行 fail-closed |
| 导出/ZIP | C01–C16 | 空导出；真实 writer 全格式回读、标准 stored ZIP、相对时间/正文精确、重复未变；F3/F8 同实现；旧的从未授权日志可显式导出而不加入；文件/路径白名单；跨午夜 671ms；半 UTF-8 尾片不截断；非法/损坏/513 行/超2MiB/31文件拒绝；错误目标；源/桌面 junction 拒绝；同名损坏旧包不改、新包加随机后缀；模拟桌面只读失败不伤口述；同帧 F8+F3 单飞；旧 UI 回调与新会话、旧在途 worker 两种迟到场景 |
| 设置/键位 | E01–E04 | 默认 F8 是普通可改键项、与 F3 动作同一委托；改 F9 后旧 F8 立即和重启后失效、提示读实际绑定；实际 `FirstOverlap` 冲突检测；共享组顺序/只追加本组两/重复注册幂等 |

`results.txt` 每个用例保留观察值（例如提示原文、ZIP 文件名、重复标志、边界数字）。检查不比较私有预期拼出的整段日志；它调用真实写/读/导出入口，从真实文件和真实 STUB 输出断言。

## 反向故障与修前对照

配套脚本：

```powershell
python .\tools\NarrationFeedbackCheck\faults.py --mirror <本副本内已打线的完整隔离镜像> --out <故障证据目录>
python .\tools\NarrationFeedbackCheck\before_probe.py --out <修前证据目录>
```

`faults.py` 逐项复制完整镜像，一处最小变异；先对故障副本完整 `dotnet build -t:Rebuild`（Debug、隔离参数、`no-game` 不存在）并记退出码，再用 `run.py --source-root <故障副本>` 从头重建检查器并跑全量。全量退出码必须为 `3` 且 `results.json` 同时命中指定 case 与 failureToken，才记 `detected=true`；编译失败/工具失败/无 token 都不算。七项是：F01 缺配置自动开、F02 导出偷开、F03 关后继续写、F04 夹带普通日志、F05 非授权路径入包、F06 改键后旧 F8 仍触发、F07 旧回调在新会话报成功。交付的 `evidence/reverse-verification` 是实际运行结果；故障临时副本用完不交付。

`compare_warnings.py --root <Feedback>` 用于把开工/收尾主副本与镜像四个双版构建原始日志按任务书“文件、编号、正文、次数”比较多重集，并把纯行号移动单列（不屏蔽警告）；`evidence/04-final-integrity/warnings-comparison.*` 是它的实跑结果。

`before_probe.py` 实跑**开工原始键表/键位持久化**的未接线/修前探针：从基线 `KeyBindings.cs` 只抽默认 `EKeys.F8` 的实际登记行（0 行），编译运行 `BeforeProbe.csproj` 后 `KeyTable.Match(F8)=null`，同时记录未接线主副本设置/入口无本组引用。此功能是纯新增、没有修前旧实现，因此修前事实是“无入口/无订阅/无文件”；不是把缺功能的预期失败算通过。修后同一组输入（无配置首次、F8、反馈事件）由 A01/A03/C04 等实跑：F8 已是新动作但不偷开；主动开启才订阅；不主动开启永远不产生记录。

## 证据边界

这里模拟了读屏出口、游戏线程投递、桌面/文件位置、损坏与不可写、旧发布端。没有实跑：游戏内真实 F3 子组导航与焦点、实际按键事件/前台/过场接管、学生2 真实 `FeedbackLine` 发射时机/频率/内容/线程、真实 Tolk/NVDA 是否按 `interrupt:false` 排后、真实桌面临时文件/杀软/磁盘满/断电、热重载加载器与残留程序集。自定义 stored ZIP 由 .NET `ZipFile` 回读，另外用 Python `zipfile.testzip()` 做外部 CRC/结构复核；游戏/读屏/桌面效果仍需实机验收。
