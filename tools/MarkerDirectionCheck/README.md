# MarkerDirectionCheck（主动扫描和路标声呐方向）

离线专项检查。只在副本内把生产源码链接进临时构建；输出设备、WAV 读取与时间由测试替身提供，不启动游戏、不打开声卡、不调用读屏。

## 一键复跑

从项目根目录运行以下命令。

```powershell
.\tools\MarkerDirectionCheck\run.bat
```

- 正常：标准输出显示 `用例：39/39 通过；观测场景：10`，退出码 **0**。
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
| `csharp/WkAccess/A11y/SpatialBeep.cs` | 新构建直接链接；`PlayMarkerDedicated`、`UpdateMarkerAzimuth`、`StopMarkerDedicated`、`TryInit`、`TryLoadMarkerSample` 全是生产方法。`audio-baseline/SpatialBeep.before.cs` 是开工备份（SHA-256 `cacc3a8a…a691d1`），默认对照时只替换旧版命名空间，`--baseline` 单独运行旧版。 |
| `csharp/WkAccess/A11y/ResidentAudio.cs` | 当前版本的共享音频输出。直接读取混音结果，声卡使用内存替身。 |
| `csharp/WkAccess/BM/Navigation/WaypointSonar.cs` | `run.py` 每次从生产文件生成临时副本，只把 `NowMs` 一行换成 `TestClock.NowMs`；`report/clock-instrumentation.diff` 可核对只有这一行。`Poll`、距离、节拍公式、目标改钉、失效与临时开关逻辑原样执行。 |
| HRTF 数据 | 从副本的 `tools/soundtest2/thirdparty/MITfull/elev0` 复制 144 个真实 WAV 至临时数据目录，经生产 `ReadMonoWav`/`LoadHrirs` 读取。 |
| `lubiao.wav` | 始终读取生产目录的真实文件（PCM16 立体声、35280 帧），经生产 `TryLoadMarkerSample`/`LoadSampleFile` 转成单声道浮点样本。 |

`TestAudioStubs.cs` 只替换 Windows 输出设备（记录 Init/Play/Stop、可读取处于 Play 状态的流）和 `NAudio.Wave.AudioFileReader` 的 PCM16 读取；WAV 文件头读取使用真实 `NAudio.Core 2.2.1`。`TestGameStubs.cs` 只提供位置、地图、暂停与事件壳，不含节拍或音频算法。

## 覆盖

- **Scan-Enemy、Scan-Building、Scan-Interact** 分别从两个版本的真实入口播放，比较 72 个整档方向及 13 个边界角、65% 和 100% 两档音量、不同距离、转向跟随、尾音和结束静音。
- **A01–A22** 检查路标初始方向、角度舍入、跨零转向、音量、距离衰减、切换目标、尾音、非法输入、设备异常和回调分配。
- **A23–A28** 检查重载、停止、分段读取、手柄开关、建筑、换图、交互和旧事件。游戏方位由测试输入给定。
- **P01–P08**：真实 `WaypointSonar.Poll` 在虚拟 33ms 或 12 种抖动帧序列下：3m/30m/100m、150/152/200m 上限、3→150→50→8m 进出、660ms 换目标、495ms 目标销毁后 1320ms 重扫。理论间隔、非发声拍与真正调用 `PlayMarkerDedicated` 的拍点分别记录。
- 全量通过后生成 `samples/*.wav` 和 `azimuth-table.csv`。

## 对照方式

使用 SHA-256 锁定的 v1.8.6 原件。原始扫描声在混音前逐样本比较，混音后按共享输出的 ±1 限幅规则单独比较。路标的实际起声、转向和节拍与旧版对照。F01–F11 逐项修改独立副本，分别验证方向、音量、节拍、换目标、尾音和重载清理等错误能被指定断言检出。
