# SoundMenuCheck（AD659 第四批第 41 项）

一键离线回放，不链接游戏程序集、不打开真实声卡或读屏。

```powershell
# 在独立工作副本根执行；主副本保留公共原件，默认自动使用 work\wired\csharp\WkAccess
.\tools\SoundMenuCheck\run.bat
# 指定已接线的源码根；只跑修后时可加 -NoBefore；需要干净重建时加 -Rebuild
.\tools\SoundMenuCheck\run.bat -ModRoot .\work\wired\csharp\WkAccess -OutDir .\work\my-run -NoBefore -Rebuild
```

每次输出目录包含：`console.log`（逐条 PASS/FAIL、`RESULT checks=… passed=… failed=… exit=…`）、`SoundMenuCheck.json`（同结果的机器可读报告）、`build.log`；成功时还自动运行独立修前探针，结果在 `before-baseline/BeforeProbe.json` 与 `before-console.log`。

## 直接使用的真实生产文件

- `A11y/SpatialBeep.cs`、`A11y/KillCueAudio.cs`、`A11y/MarkerDirection.cs`、`A11y/SoundCueState.cs`：真实样本选择、HRTF/路标方向渲染、音量和混音器；`WaveOutEvent`/`AudioFileReader` 是内存设备/文件替身，只记录输入输出流。
- `A11yMod/Sounds/*.cs`、`A11yMod/SettingsMenu.cs`、`A11yMod/KillCueSettings.cs`、`WkConfig.cs`、`BM/Navigation/ScanRadiusPolicy.cs`、`A11yMod/ScanRadiusSettings.cs`：真实注册条目、键位读写、菜单层级/提示/试听收尾、落盘。
- `SettingsRegistry.cs`：由 `prepare.py` 精确抽取真实 `SettingKind/SettingDef/SettingGroup` 与 `ApplyLoaded`/读写/tail 方法并记录 SHA-256；未重写这些算法。生产 `SettingsRegistry.Build` 的接线由镜像完整 Release/Debug 构建和 `Cases.Source.cs` 的接线存在性检查验证。
- 游戏/输入/读屏/其他模块只由 `TestStubs.cs`、`ExtraStubs.cs`、`AudioStubs.cs` 提供同签名替身；例如 `NavigationBeacon`、`WaypointSonar`、`AttackAlertMonitor` 只记录设置落点，`A11yTolk` 只记录朗读文本，`FKey/EKeys` 仅对应六个键。`TestStubs.cs` 沿用既有 KillCueCheck 的基线替身并只改沙盒目录名。
- 剧情音端口由 `StoryReceiver` 测试接收器实现，只记录开关、音量、Preview/StopPreview 调用；它不产生声音。正式剧情播放器属于学生 1，未在此重写。

## 修前对照

`Before/` 是独立项目：只编译 `Before/Snapshot/` 中的原件快照（哈希来自本任务 `delivery/Sounds/evidence/pre-edit-originals`，`MarkerDirection.cs` 是未改基线依赖），不引用修后 `Cases.*.cs` 或新实现。它实跑相同 F3/下/下/回车/回车 输入并截取相同默认输入的三段 PCM 指纹。完整运行成功时自动对照；也可单独运行 `Before\run.bat -Fixtures <SoundMenuCheck bin\Release\net8.0\fixtures>`（需先由主工具准备 fixtures）。

## 反向故障

```powershell
tools\SoundMenuCheck\Tests\run-reverse-validation.bat -RunName trial
```

每个故障各复制一份临时生产源码到 `tools\SoundMenuCheck\.work\reverse\<编号>\src`，只改一处，`-Rebuild` 强制重新编译；脚本检查 DLL 新鲜时间、报告已产生、进程非零，并确认指定断言编号出现在 `failures`。证据在 `delivery\Sounds\evidence\reverse-validation`。这不是正式源码改动。

## 生成与清理

`Generated/`、`bin/`、`obj/`、`reports/`、`.work/` 都是工具运行产物，不交付。只清理本目录下这些固定子目录；不要清工作区其他文件。正式运行前会按当前源码重生成抽取件并重建。
