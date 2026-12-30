# WkAccess 入口离线检查

在 Windows 上，先按项目流程生成 Debug 和 Release 下的 net472 构建产物。测试脚本使用桌面 .NET Framework 64 位编译器。它只编译独立的探针，工作目录为本目录下的 obj，无需安装模组。

从 csharp 目录运行以下命令。若 GameDll 包含可直接加载的 GSE.ProtobufDB.dll，可省略 -GameBinary。若只有编译用引用程序集，传入本机游戏 21393610 的可执行文件路径，探针会先校验整文件 SHA-256，再只读载入所需的托管程序集到内存。

~~~powershell
$binary = 'D:\Program Files\Steam\steamapps\common\BlackMythWukong\b1\Binaries\Win64\b1-Win64-Shipping.exe'
& .\tests\Loader\Test-Loader.ps1 -GameBinary $binary
& .\tests\Loader\Test-Loader.ps1 -GameBinary $binary -UseLoaderContract
~~~

在 csharp 目录运行 Build-Route11.ps1 并传入 -GameBinary 和 -Rounds 1 可同时准备测试依赖并执行整轮测试。默认从 .route11/CSharpLoader 读取 Mono.Cecil.dll，项目输出提供 CSharpModBase 与 Harmony。第二条命令使用测试包的 CSharpModBase 和 Harmony，检查另一套加载器契约。可用 -Loader 指定参考目录，-GameRefs 指定游戏程序集目录，-Configuration Release 只检查发布产物。

每套构建各启动两个独立的探针进程，分别进行开发模式的 Cecil 内存改名重写和直接加载。检查唯一的 ICSharpMod 入口、构造方法和接口签名、版本常量、托管依赖和嵌入资源。探针读取中文资源，检查玩家包中是否含有旧版入口，并在同一进程中两次生成设置树，检查分组、唯一设置键、无敌模式开关与自动试听注册。

开发模式重写期间禁止 Cecil 从外部程序集读取类型信息，成功时输出 `Cecil rewrite without external assembly files passed`。游戏内置的程序集在开发机上可能恰好存在同名文件，普通桌面测试会因此漏报问题。重写完成后，类型检查依然正常解析依赖。遇到 `MetadataBuilder.GetConstantType` 时先检查新增的外部枚举常量字段。

探针从构建产物读取 47 个普通动作和 8 个持续动作，核对 45 个键盘动作中已有 44 个默认绑定，复查记录默认未分配。逐项检查 6 个世界操作及 F1 页面帮助，验证 N 在游戏世界与物品、剧情页面的分工，并用模组的场景和修饰键规则检查 946 对键盘默认绑定是否冲突。

探针在独立进程内注入临时配置，验证旧键优先、主动清空、跨场景共用和恢复默认。用计数回调检查 19 次按键分发，包含已绑定、未绑定和应由界面拦截的组合。

探针还会检查返回键传入的原生按下值、F2 菜单和奖励规则。提供环境变量 WK_TEST_DROP_ROWS 时读取 48 行本地测试数据。每次在独立测试进程中校验嵌入的 PerfectDodgeV2.4.dll 摘要，使用游戏托管程序集进行两轮六处补丁的挂载和移除，确认独立热键已禁用、重复刷新不会叠加、关闭后状态已清理。

探针不会实例化游戏模组主入口、调用 Init、启动游戏或写入游戏目录。实际读屏接管、原生输入冲突、玩家改键及游戏内操作仍需实测。

## 12 月 29 日　探索和奖励回归

加载检查从构建目录复制导航面和声音到独立探针目录，在隔离进程中创建探索会话。检查中文文本、F2 三个栏目、行旅图、地图数据、声音、界面与战斗接口。不会驱动游戏帧。传入 GameBinary 时通过已校验的游戏内置 GSE.ProtobufDB 读取运行时类型，避免意外加载仅用于编译的引用程序集。

奖励测试默认用两种抽取模式的代表数据。环境变量 WK_TEST_DROP_ROWS 可指定无表头的 48 行制表符文件，各列依次为掉落编号、物品编号、抽取方式、组概率、物品概率、最小数量、最大数量。完整回归使用同目录下的 [drop-fixture.tsv](drop-fixture.tsv)。
