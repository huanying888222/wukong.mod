# Black Myth: WuKong - A11y Mod

## route11 无障碍协作测试版

**本分支适用 Windows 64 位，游戏版本 21393610。** 测试基线为上游 1.9.16 的 `efc6f65`。尚未合并后续 1.9.23 和 1.9.24 的变更。

- **玩家**请完整下载本分支并解压，在仓库根目录运行 `Prepare-Route11.cmd`。看到 `Verified 861 files` 后，按[玩家安装与恢复说明](test-build/route11/README.md)操作。无需编译，无需另找地图、加载器或音效。请勿单独下载 Runtime.zip。
- **开发者**请从[route11 构建、改动与复测记录](csharp/docs/route11.md)开始。用本机游戏文件准备引用，构建、测试与安装分开。
- **重点复测**小骊龙内大门、出洞至枕石坪、火铃草和换图后的界面焦点。请注明游戏版本、起点、目标、操作、出错时间和实际结果。提交前去除个人信息，不要上传存档或整个日志目录。

下面是上游原版说明。测试分支采用上方专用入口，原版发布包、构建按钮和版本说明不代表 route11。

> An accessibility mod for "Black Myth: Wukong"
>
> 适用于游戏 <黑神话：悟空> 的无障碍补丁


## Mod 组成

本 Mod 现为 **C# 单一实现**，经加载器框架热加载进游戏：

| 部分 | 目录 | 机制 | 文档 |
|------|------|------|------|
| **C# Mod** | `csharp/` | C# 程序集，基于 [B1CSharpLoader](https://github.com/czastack/B1CSharpLoader) 热加载 | [说明](csharp/README.md) |

> **历史（已废弃）**：早期还有 **UE4SS Mod**（`ue4ss/`，Lua + C++ 插件，基于
> [UE4SS](https://docs.ue4ss.com/) 框架注入）与 **Pak Mod**（`pak/`，UE `.pak` 打包格式）。
> 两者均已停止维护，并于 2026-09-28 从仓库移除：UE4SS 那条最后改动停在 2026-08-29，
> 其 C++ 插件从未编译出成品、从未发布过安装包，功能已全部由 C# 版覆盖。
> 重新采集较费事的界面控件树等资料保留在 [docs/archive-ue4ss/](docs/archive-ue4ss/)。


## Mod 安装

> 注意：MOD 开发中！使用时需要注意保存当前的存档。

安装参考:

- 见 [Releases](https://github.com/wuyu890chat/wukong.mod/releases) 中最新稳定版压缩包内的《安装说明.txt》


## Mod 开发

See: [CLAUDE.md](CLAUDE.md)


## LICENSE

本项目基于 [MIT License](LICENSE)
