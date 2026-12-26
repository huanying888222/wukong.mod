# NativeUnbindCheck — 第26项原生 Delete 单项清空离线回放

## 一键运行

在主副本根目录：

```powershell
.\tools\NativeUnbindCheck\run.bat -ReportDir .\evidence\final\special
```

不带参数也可以；默认报告写到 `tools\NativeUnbindCheck\reports\<日期-时间>\results.json`。

- 退出 `0`：全部判点通过；退出 `3`：至少一条行为断言失败；退出 `4`：编译、工具或回放器自身故障。
- `-Before`：同一设备/同一输入，按基线“未挂载适配、未接公共入口”的等价状态回放对照。
- `-ModRoot <WkAccess目录>`：直接链接该完整镜像/临时副本里的本组生产文件。接线镜像验收必须用这个参数或运行镜像内同一工具。
- 每次构建使用 `obj\run-<guid>` 独立产物目录；`results.json` 保存前/后五份链接生产源哈希、运行程序集哈希、每条断言和总数。

## 真实代码与替身边界

项目直接链接本组五份真实生产文件（见 csproj）：`NativeKeyModel`、`NativeKeyText`、`NativeKeySettings`、`NativeKeyUnbound`、`Patches/NativeKeySettingsPatch`，并用真实 Harmony 2.3.3 应用全部实际挂点。没有改写、转录或另写一套清空判定。

替身只在 `Stubs.cs`：UE 的 `FName/FKey/FText/UWidget`、声音/日志接收器、单调时钟、窗口前台、游戏线程投递，以及原生改键页的对象模型（`FInputSettingTracker.FKeyboardTracker`、`VISettingKeyConfigItem`、`UISettingInputKeyBoard` 等）。原生冲突、ReplaceKey、Apply、取消和恢复默认在替身里保留真实调用顺序，并提供拒绝、抛错、部分写入、刷新失败等可注入状态。读屏只记录 `A11yTolk.Speak` 的文本、抢断参数与次数，不调用 Tolk/声卡。

本工具不单独链接公共入口五个改动文件；它们由完整接线镜像的 Release/Debug 构建、三项原回归和源码差异审计验证。专项按真实键盘入口调用 `NativeKeySettings.SuppressModKey`/`ReleaseKey`，按真实焦点钩子调用 `OnFocus`，再观察引擎/读屏/原生对象。

## 断言轮廓

- 挂载、焦点读句与去重；页面隐藏、后台、无焦点行、非 Delete 键、卸载态均不接管。
- 精确当前行、同名不同 id、同一动作多列、全行刷新事件顺序、界面“未绑定”与隐藏旧键帽、无提前保存。
- 两个及以上空项互不冲突，`None` 两个冲突重载/计数正确；实际冲突、系统跨域、同域重复键与保存阻止/放行。
- 锁定、禁用、`ChangeType=1`、隐藏根/按钮、旧分类行、分类切换、排队后切换/换焦点/隐藏/卸载。
- 丢失 KeyUp 的陈旧按住账、失焦与原生页隐藏后的恢复：不会永久吞 Delete，也不额外发提示。
- 弹窗、blocking 状态、捕获态下 Delete 作为新键、捕获拒绝保持与异常退出；MOD 按键不抢。
- 原生清空拒绝、抛错前/后部分写入、刷新抛错：映射、显示、读屏和线程静态白名单范围均恢复。
- 清空→保存→重进→重绑→保存→再进；清空→取消→再进；恢复默认；多空项与真冲突共存。
- 本地化动作名与原词条兜底；不清空时核心原语 `NativeKeyModel` 的冲突域/文案规则。

正反证据、首错与逐项撤回见交付说明 `00-交付说明.md`。
