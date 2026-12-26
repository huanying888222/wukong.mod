# StartupAccessCheck（AD659 第 33、35 项专项）

本工具只在本任务副本内离线运行，不读取游戏目录、不启动游戏、不发送系统按键。

## 复跑

在副本根目录执行：

```powershell
.\tools\StartupAccessCheck\run.bat
```

默认在 `tools\StartupAccessCheck\reports\<时间>-<短ID>\专项报告.txt` 产出报告，退出码：

- `0`：42 个行为用例全部通过；
- `3`：有断言未通过（反向故障验证期望此码）；
- `4`：构建失败、找不到 Harmony 引用或工具无法可信执行。

可选参数：`-ModRoot <本副本的 csharp\WkAccess>`、`-Out <报告路径>`、`-HarmonyDll <0Harmony.dll>`。
反向注入请使用 `Tests\run-reverse-validation.ps1`。共 10 个变体，每个均需编译成功并命中指定用例的指定断言。常规入口强制重新构建，检查前后核对输入，拒绝 `-SkipBuild`。

新增场景覆盖公告父页更换、列表更新、关闭、重启后旧页迟到、标题恢复输入与解除订阅，以及原生确认页遮挡时的编译结束。

## 直接链接的正式源码

- `BM/UI/StartupAccess.cs`
- `A11yMod/StartupAccessAnnouncer.cs`
- `A11yMod/Patches/StartupAccessPatch.cs`
- `A11y/ReflectCache.cs`
- `BM/UI/LoginNoticeAnnouncer.cs`（只用来核对原存档标记提示保留）

`Tests/Stubs.cs` 提供相同签名的 `MonotonicClock`、原生页面/公告视图/PSO 管理器、确认与页面账、读屏记录器与输入替身。
`Lib.Harmony 2.3.3` 把正式补丁挂到这些替身方法上，再触发替身的原生回调；不是把正式方法复制到测试里。

## 证据边界

离线能证明：回调挂点、数据身份、整句内容、次数、虚拟时刻、静默场景、启停与旧回调隔离。
离线不能证明：实际游戏线程时序、Hot reload 跨程序集释放、真实读屏/副语音、真实键盘/手柄或页面实机可达性。
这些列在交付说明的待实机项，不以本工具通过代替。
