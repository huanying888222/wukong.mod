# TravelBoundaryCheck

在隔离副本根目录用 Python 3 和 .NET 8 运行。默认跑全套，每个场景独立进程。

```powershell
.\tools\TravelBoundaryCheck\run.bat --all
.\tools\TravelBoundaryCheck\run.bat --scenario T30
.\tools\TravelBoundaryCheck\run.bat --list
.\tools\TravelBoundaryCheck\run.bat --sources
python -X utf8 .\tools\TravelBoundaryCheck\Tests\reverse.py
```

正常返回 0，行为差异返回 3，构建、输入、场景或报告不完整返回 4。check.py 使用独立临时输出，禁用外部包源，将源码清单嵌入本次构建。请通过 run.bat 运行。可用 --outdir 指定新目录，单例可用 --out 指定新的 JSON 文件。

- T01–08、T34 和 D01 直接运行菜单、跟随、传送、路线读取。T34 暂扣 A 的预载，B 完成后再锁同名目标并放行 A。
- T13–16、T21 测自动转向规则。T22–33、T35 通过正式镜头登记的帧回调联验。CameraTurnKeys 在冻结版仅替换原生键盘读取，Control 修正版直接使用模拟设备边界。正式 NavigationBeacon 使用可控时钟，投给声音设备的方向仅记录。真实 NavMesh、引擎设备、战斗与锁敌事件、游戏线程、语音均为模拟。
- T17、T18 提取 SceneMonitor 开关页、停止、后备计时器的正式方法。接收器和时间由测试替代。验证派发顺序与停止重启后的旧任务，不覆盖页面内部和引擎。
- T09–12 由 RouteFollowCheck 和 RouteCheck 另验，T19–20 由 EndCreditsSpeechCheck 另验，不计入这 31 个场景。
- T36 用正式交互导航、菜单和传送确认入口核对 F3 打开时拒绝新询问，关闭后正常询问，交接保留原锁。设置开关由内存模拟。
- 反向脚本在临时副本注入 19 个行为错误和 5 个工具错误。要求指定场景编译成功、退出 3 且原因匹配，工具错误单独退出 4，最后恢复副本并完整重跑。
