# LockHealthCheck AD659 48/49 原生锁敌与血量提醒专项

本工具只在本副本的 `tools\LockHealthCheck\.work` 下每次重新复制、编译并运行；不读游戏目录、不启动游戏、不出声。退出码：0=88/88 且来源审计通过；3=行为/来源审计失败；4=构建、输入或工具失败。

## 一键复跑

```powershell
# 在仓库根目录运行
$env:PYTHONUTF8='1'
.\tools\LockHealthCheck\run.bat
# 新报告在 tools\LockHealthCheck\reports\<时间-随机>-clean\
python -X utf8 .\tools\LockHealthCheck\Tests\reverse.py
# 7 个错误各用独立生产源副本；全部后自动重跑干净全量
```

`run.py` 把顶层 `.cs/.csproj` 复制到新临时目录，以 `-p:ModRoot=` 直接链接以下正式源重编译；记录输入 SHA-256、构建/运行日志、逐例时间线、逐句发声与调用计数，构建或运行期间输入改变即判工具失败。

- `csharp\WkAccess\BM\Battle\NativeLockObserver.cs`：真实观察器、48 归属/去重、49 目标订阅生命周期。
- `csharp\WkAccess\BM\Battle\LockedEnemyHealthSubscription.cs`：真实 `BUC_AttrContainer` 绑定/解绑与属性回调过滤。
- `csharp\WkAccess\A11yMod\Features\Control\LockHealthPolicy.cs`：真实档位、静默基线、每命每档、句子和读屏出口。
- `csharp\WkAccess\A11yMod\Patches\NativeLockInputPatch.cs`：真实 Prefix/Postfix/Finalizer 处理器；离线由 Harness 的设备路由显式按 Harmony 生命周期调用这套真实处理器。Harmony 替身只记录 `Apply` 能按全名找到两个动作挂点，不声称在离线里执行了真实游戏 IL 重写。

`Stubs.cs` 只模拟外部设备/引擎对象/时序/输出：键鼠与手柄都只是路由标签，汇入游戏的 `BUIACameraLock` / `BUIAAxisCameraLockSwitchTarget` 两个原生动作语义。`Harness.cs` 的 `Sim` 按反编译的 `BGUFuncLibInput.BGUInputCameraLockTarget`（手动锁时是解锁开关、无目标则清空）、`OnTrySwitchCameraLockTarget`（仅手动锁且真选到目标才切换）、`OnCameraLockTarget`（提交 Manual/自动镜头可走同路）、`GSBindList`（先改值后通知）和 `OnClearCameraLock` 回放。它不是游戏运行器。

## 覆盖与数字

- HP01–HP06 覆盖默认双关、语音与音效独立、50% 和 20% 的声音边界、直接击杀、初锁残血及重新开启不补报。其余语音回放明确打开播报。
- EnemyRadar.cs 和 EnemyHealthAlerts.cs 同样链接生产源码。HealthAudioProbe.cs 只记录送入音轨的文件和增益，真实 WAV 解码与混音另见 SoundMenuCheck。

- **A01–A22 阈值/档位/去重**：50/25/10 略高、相等、略低；100→9→0；100→0；初锁 20→10；初锁各档静默；回血不重置记忆、更深的首次档仍可报；每档一次；跨多档只报最终最深档且浅档以后不补；Hp/HpMax 非有限/负/零上限/超上限/首坏值/首可靠值；最大值改变；非血量属性；重复通知；空名兜底。
- **B01–B22 原生锁敌名字与来源**：键鼠、手柄首次锁定；两种换敌；失败/无目标；再次按键解锁；初始化已锁；自动镜头写 Manual；仅 Auto 软目标；同一敌人换部位；同名异体；跟随开关关/开；MOD 主动锁/回锁/解锁；玩家动作内嵌套程序化改目标；原生抛错 Finalizer；CG/非游戏中；Auto 软目标 A 首次手动锁定 A 要报、Auto A 手锁 B 报；解锁后重锁同敌。每次只有实际有效换敌才调用 `AnnounceLocked`。
- **C01–C23 订阅/生命周期**：只订当前目标一份；换敌先退后订；同名异体独立历史；A→B→A 快切；旧回调切换后/旧目标死亡后/换玩家后/换图后静默；退订抛错后旧委托为静默墓碑；绑定前/添加后抛错清理；首次读数失败；三重清锁幂等；零血立即退订；销毁旧命与新命；换玩家、换世界集合；重复初始化；Stop；空闲和失败后读血计数不变；非敌对/死敌不绑；普通敌人和 Boss 同规则。

报告里的时间线逐拍列出：当前目标对象哈希、实际生效的属性监听（对象名×处理器数）、玩家目标通知有效数、换角通知有效数、已发声数、累计绑定/退订次数。`results.json` 还保存每句 `interrupt`。语音用例检查 `interrupt=true`。

## 反向

`Tests\reverse.py` 对每个故障新建 `tools\LockHealthCheck\.work\faults-<run>\<F>\WkAccess` 独立生产副本，只改该副本；保存 `mutation.diff`、`fault.json`、构建日志、运行日志、`results.json`。只有编译 exit 0、行为 exit 3、指定用例 `Passed=false` 且错误文本命中预先指定断言才记 `hit=true`。10 个故障全部检出后从正式主源再建干净版跑全量，必须 88/88、退出 0。

| 编号 | 目标用例 | 注入错误 |
|---|---|---|
| F01 | B08 | 自动镜头写 Manual 被误当玩家动作补报名字 |
| F02 | B17 | 玩家动作内嵌套 MOD 程序化改目标仍归给玩家 |
| F03 | A09 | 初锁 20% 不静默记档而补报当前档 |
| F04 | A07 | 一击跨多档把跳过的浅档逐档连报 |
| F05 | A12 | 回血时清空已达档位，下一轮同一档重报 |
| F06 | C05 | 切换后旧目标回调仍被接受并发声（撤旧订阅活门与当前来源双重核对） |
| F07 | C09 | 绑定时读失败当满血基线，首个可靠回调误报受伤 |
| F08 | HP02 | 危急音提前到 25% |
| F09 | HP02 | 关闭语音时也关闭音效 |
| F10 | HP01 | 忽略语音开关 |

补测覆盖入图补挂、换角色与旧回调、销毁、嵌套动作和切回时首次有效读数静默。

## 边界

离线只能证明纳入源码的逻辑、替身语义下的调用顺序/次数/文本、以及源码不存在新增轮询结构。真实 Harmony IL 重写、真实 UE 回调线程/重入、在线延迟提交、真实读屏引擎与实机对象回收须老师现场确认。
