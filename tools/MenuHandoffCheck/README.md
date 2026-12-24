# F2 和 F3 菜单交接回放

在项目根目录运行 tools\MenuHandoffCheck\run.bat。需要本机 Python 3 和 .NET 8 SDK。输出到控制台，返回 0 表示 22 项通过，3 表示行为有差异，4 表示缺少输入、提取不唯一、构建失败或运行中输入发生变化。

脚本直接读取 MenuGate，提取 KeyBindings、SettingsMenu、NavMenu 两份 partial 和 XInputPoller 的相关方法或代码段，在独立临时目录编译。用真实 200 毫秒计时器，把投递到游戏线程的动作拦在内存队列里，主动改变页面和菜单后再执行。每次重建，不加载历史 DLL。

游戏状态、设备输入、站点列表、引擎、改键和语音为替身。测试只覆盖菜单交接、退出、静音状态与延迟归属。实际传送、锁槽和键位分发另跑 TravelBoundaryCheck、NavMenuCheck 和 ControlBoundaryCheck。每个案例的检查点在 Cases.txt。
