# PageBoundaryCheck 页面回放

从独立工程副本根目录运行，使用本机 Python 3.10 以上、.NET 8 SDK 和现有本地依赖。不会启动游戏、部署或连接真实读屏。

```powershell
.\tools\PageBoundaryCheck\run.bat
.\tools\PageBoundaryCheck\run.bat --scenario P26
python -X utf8 .\tools\PageBoundaryCheck\Tests\selftest.py
```

每轮在 obj 下分配独立构建目录。编译清单从项目链接条目生成，启动前、执行后和写报告时核对源码、测试文件与 DLL。结果保存在 reports 的独立目录中。退出 0 表示规定的自动用例通过，3 表示断言或行为失败，4 表示输入、构建、漏跑或证据无效。单选不存在或仅由外部联验的用例会退出 4。自测的反向变体均在 obj 的临时副本构建。

## 场景与边界

- P01–P04、P13–P14、P21–P25、P32 覆盖引导页晚填、占位、多入口、同文重开、停止重启、正文先到、遮挡、实例交错和迟到事件。核对发布与复查。实际送达、静音和横幅由 GuideSpeechCheck 模拟。
- P05–P08、P26–P27 运行列表定位、未注册物品兜底、焦点写入、当前名称与详情分派。直接链接正式 UIScreenTextProvider、BagGridLocator 和 BagItemTracker 的焦点部分。PageDevices 替代物品表、最终具体名称与说明查询。没有操作真实键盘和手柄。
- P09–P10、P28–P29 验证商品身份、未知位置、重复格子、材料晚填与购买状态文案。空格比较只验证比较函数，正式商店先处理空格。真实商店的数据表和游戏购买判定需要实机。
- P11–P12、P15、P17、P19–P20、P30–P31、P33 覆盖天赋入口、设置判断、滑块、登录公告、行囊订阅与 600 毫秒边界、天赋换页和迟到销毁。P33 使用正式 LearnTalentAnnouncer 和模拟页面、属性及控件。
- P16、P18 在本工具中标为交接。另跑 tools/SubscriptionCheck/run.bat，检查 S10 的 200 毫秒旧店任务和 S05、S07、S08、S13 的 500 毫秒天赋详情。真实线程、页面和热重载仍需实机。

完整清单为 33 项，其中自动执行 31 项，公共联验 2 项。自测验证 11 项行为故障、11 项工具保护及前后两次正常回放。
