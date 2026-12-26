# MarkerDirectionCheck（第 51 项·路标声呐方向）

离线专项检查。只在副本内把生产源码链接进临时构建；输出设备、WAV 读取与时间由测试替身提供，不启动游戏、不打开声卡、不调用读屏。

## 一键复跑

从项目根目录运行以下命令。

```powershell
.\tools\MarkerDirectionCheck\run.bat
```

- 正常：标准输出显示 `用例：36/36 通过；观测场景：10`，退出码 **0**。
- 行为断言失败：仍写完整报告，退出码 **3**。
- 构建、数据、工具错误：退出码 **4**。
- 默认报告在 `tools\MarkerDirectionCheck\reports\<时间>-<uuid>`；也可用 `python -X utf8 tools\MarkerDirectionCheck\run.py --out <新目录>`。
- 单例：`python -X utf8 tools\MarkerDirectionCheck\run.py --case A05 --out <新目录>`。
- 修前快照：`python -X utf8 tools\MarkerDirectionCheck\run.py --baseline --out <新目录>`，只跑 `P01..P08`（8/8）。
- 全量失败注入、每例独立编译/断言、最后干净重建：`python -X utf8 tools\MarkerDirectionCheck\faults.py --out <证据目录> --final-out <干净全量目录>`。成功退出 0；有故障未检出退出 3；工具错误退出 4。
- 逐字段对照两份时间序列：`python -X utf8 tools\MarkerDirectionCheck\compare.py --before <修前目录> --after <修后目录> --out <对照目录>`。一致退出 0。

## 链接了哪些真实代码

| 真实源码 | 使用方式 |
|---|---|
| `csharp/WkAccess/A11y/SpatialBeep.cs` | 新构建直接链接；`PlayMarkerDedicated`、`UpdateMarkerAzimuth`、`StopMarkerDedicated`、`TryInit`、`TryLoadMarkerSample` 全是生产方法。`audio-baseline/SpatialBeep.before.cs` 是开工备份（SHA-256 `cacc3a8a…a691d1`），`--baseline` 时只链接它。 |
| `csharp/WkAccess/A11y/MarkerDirection.cs` | 新构建直接链接；方向组、首块定角、连续插值、短弧、单发尾部及全部增益计算都走这里。 |
| `csharp/WkAccess/BM/Navigation/WaypointSonar.cs` | `run.py` 每次从生产文件生成临时副本，只把 `NowMs` 一行换成 `TestClock.NowMs`；`report/clock-instrumentation.diff` 可核对只有这一行。`Poll`、距离、节拍公式、目标改钉、失效与临时开关逻辑原样执行。 |
| HRTF 数据 | 从副本的 `tools/soundtest2/thirdparty/MITfull/elev0` 复制 144 个真实 WAV 至临时数据目录，经生产 `ReadMonoWav`/`LoadHrirs` 读取。 |
| `lubiao.wav` | 始终读取生产目录的真实文件（PCM16 立体声、35280 帧），经生产 `TryLoadMarkerSample`/`LoadSampleFile` 转成单声道浮点样本。 |

`TestAudioStubs.cs` 只替换 Windows 输出设备（记录 Init/Play/Stop、可读取处于 Play 状态的流）和 `NAudio.Wave.AudioFileReader` 的 PCM16 读取；FFT 与 wave 头读取使用真实 `NAudio.Core 2.2.1`。`TestGameStubs.cs` 只提供位置、地图、暂停与事件壳，不含节拍或音频算法。

## 覆盖

- **A01–A22**：真实入口与已知方位脉冲；72 个整数方向、非整角/负角/绕圈、512 抽头尾部、首块目标方向、同角/相邻/跨零更新、音量/距离曲线、0 静音、停后重开、换目标无残留、旧对象迟到更新、非法输入、重复初始化/缺文件/设备部分失败、首读前更新、音频回调零托管分配、文件头静音。
- **A23–A28** 覆盖播放中重新初始化成功和失败、关声异常释放、非整块读取、手柄开关、建筑、换图、交互、旧目标事件和重启。游戏方位由测试输入给定，设备用内存替身。F10 与 F11 分别撤销重载清理和停声异常释放。
- **P01–P08**：真实 `WaypointSonar.Poll` 在虚拟 33ms 或 12 种抖动帧序列下：3m/30m/100m、150/152/200m 上限、3→150→50→8m 进出、660ms 换目标、495ms 目标销毁后 1320ms 重扫。理论间隔、非发声拍与真正调用 `PlayMarkerDedicated` 的拍点分别记录。
- 全量正常时另写本报告目录的 `samples/*.wav`、`azimuth-table.csv`、`first-block-090-samples.csv`、`switch-90-to-95.csv`、`switch-359-to-1.csv`。这些仅是离线文件，不启动设备。

## 数值口径

FFT 单精度乘加与测试侧直接时域卷积存在约 `1e-4` 量级的舍入差（相对峰值约 -67 dB），因此逐样本数值对照容差为 `3e-4`。左右方向、ILD、未取整、短弧、首块直达、增益比、块间方向、帧数等另有独立硬断言，不依赖该容差。F01–F11 的失败详情与变更 diff 保存在反向验证各子目录。

`--baseline` 只用于证明开工旧实现与同一修后时间序列一致；旧实现没有新方向断言，所以修前模式只跑 P01–P08。修前/修后音频方向对照在 A05/A06 中同时使用未改的旧 `SpatialPingProvider` 作为同进程对照。
