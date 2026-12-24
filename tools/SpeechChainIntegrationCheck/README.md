# SpeechChainIntegrationCheck

第三阶段第 3 项四批收尾：九个语音来源混合通道核对。

- 直接编译正式 SpeechRouter.cs、PassiveSpeech.cs、BannerHold.cs、ReflectCache.cs。
- 九来源 GuidePopbox..BossRushSettlement 逐项通过 SpeechRouter.Submit 进入同一被动通道；各模块自身文本生成与事件入口在八套专项工具中验证。
- 混合夹入：玩家按键（Tolk 主动）、击败横幅（正式 BannerHold 直连哨子占用）、静音闸、单条 `SpeechTicket` 凭据清理、显式 BeginStop/Stop。
- 核对：九句不因按键/横幅/静音互相清队列；横幅占用期间被动队列暂停；放闸后九句按原顺序送达；凭据清理只删本行，同文旁听仍保留；显式卸载才清空停线程。

运行：`.\tools\SpeechChainIntegrationCheck\run.bat`（退出码0）。
