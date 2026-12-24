using System;

namespace WkAccess.A11y;

/// <summary>
/// 统一播报来源（第三阶段第 2、3 项）。
/// 当前登记 <see cref="GuidePopbox"/>、<see cref="ItemDrop"/>、<see cref="BenchMarkResult"/>、<see cref="ProgressReward"/>、<see cref="GeneralPopup"/>、<see cref="ChapterAward"/>、<see cref="EndCredits"/>、<see cref="CombatTracker"/> 与 <see cref="BossRushSettlement"/>；
/// 后续迁移一个场景就增加一项，
/// 由 <see cref="SpeechRouter.SelectDelivery"/> 统一决定走哪条播报路线。
/// </summary>
public enum SpeechSource
{
    /// <summary>页 67 单页面引导弹窗（<c>GuidePopboxSpeaker</c>）的标题、正文和按键引导。</summary>
    GuidePopbox,

    /// <summary>
    /// 页 16 掉落主界面（<c>UIMDropMain</c>）的物品掉落、开箱和采集整批文本。
    /// 由 <c>PopupSpeaker</c> 从面板槽位读取并合并后提交，不从提示音或触发事件猜物品。
    /// </summary>
    ItemDrop,

    /// <summary>
    /// 页 74 性能测试结果页（<c>UIBenchMark</c>）的整段结果文本。
    /// 由 <c>BenchMarkAnnouncer</c> 读完整段后发布一次，不拆句、不改数字格式。
    /// </summary>
    BenchMarkResult,

    /// <summary>
    /// 打坐与升级奖励整句（<c>PopupSpeaker.FlushProgress</c>）。
    /// 由 <c>ModMain</c> 订阅 <c>OnProgressAnnounce</c> 后提交，不拆句、不改合并和复查逻辑。
    /// </summary>
    ProgressReward,

    /// <summary>
    /// 通用弹窗整段文本（<c>PopupSpeaker.TryAnnounce</c>）。
    /// 由 <c>ModMain</c> 订阅 <c>OnPopupAnnounce</c> 后提交，不拆句、不改防重和复查逻辑。
    /// </summary>
    GeneralPopup,

    /// <summary>
    /// 页 53 通关结算摘要与结束提示（<c>ChapterAwardAnnouncer.OnAnnounce</c>）。
    /// 由 <c>ModMain</c> 订阅后提交；奖励格仍走独立的 <c>OnItemChanged</c> 立即通道。
    /// </summary>
    ChapterAward,

    /// <summary>
    /// 页 71 片尾演职表直连排队模式下的逐行文本（<c>EndCreditsAnnouncer.OnAnnounce</c>）。
    /// 由 <c>ModMain</c> 订阅后提交；无直连时的 0.8 秒备用节奏仍直接走 Tolk(interrupt:false)。
    /// </summary>
    EndCredits,

    /// <summary>
    /// 战斗追踪整句方位提示（<c>CombatTracker.Poll</c> 通过全部闸门后发布）。
    /// 由 <c>ModMain</c> 订阅后提交；忙时跳过的拍不发布、不补播。
    /// </summary>
    CombatTracker,

    /// <summary>
    /// Boss 挑战结算（复战/连战，页 92）：摘要、奖励格、数据页共用同一被动出口。
    /// 由 <c>ModMain</c> 订阅 <c>BossRushSettlementAnnouncer.OnAnnounce</c> 后提交。
    /// </summary>
    BossRushSettlement,
}

/// <summary>统一播报入口决定的播报时机。</summary>
public enum SpeechDelivery
{
    /// <summary>
    /// 交给 <see cref="PassiveSpeech"/>：NVDA 直连可用时进入被动队列，否则由它退回
    /// <see cref="A11yTolk"/>。设置菜单静音和击败横幅占用都由底层现有逻辑处理。
    /// </summary>
    Passive,
}

/// <summary>
/// 统一播报入口（第三阶段第 2、3 项）。
///
/// <para>调用方只提交"播报来源 + 文本"，不自己选择 <see cref="A11yTolk"/> 或
/// <see cref="NvdaDirect"/>。本类按 <see cref="SpeechSource"/> 查路线：当前
/// <see cref="SpeechSource.GuidePopbox"/>、<see cref="SpeechSource.ItemDrop"/>、
/// <see cref="SpeechSource.BenchMarkResult"/>、<see cref="SpeechSource.ProgressReward"/>、
/// <see cref="SpeechSource.GeneralPopup"/>、<see cref="SpeechSource.ChapterAward"/>、
/// <see cref="SpeechSource.EndCredits"/>、<see cref="SpeechSource.CombatTracker"/> 与
/// <see cref="SpeechSource.BossRushSettlement"/> 都走
/// <see cref="SpeechDelivery.Passive"/>，
/// 由 <see cref="PassiveSpeech.Announce"/> 决定入队还是走 Tolk 备用通道。</para>
///
/// <para><b>边界</b>：不直接调用 <see cref="NvdaDirect"/>；NVDA 直连、直连失败后的
/// Tolk 回退、菜单静音和横幅占用全部继续复用现有通道，不在本入口另写一套。</para>
/// </summary>
public static class SpeechRouter
{
    /// <summary>
    /// 提交一条播报。空文本直接忽略。未知来源只留一条警告，不让异常穿过游戏事件回调。
    /// </summary>
    public static void Submit(SpeechSource source, string? text) => Submit(source, text, null);

    /// <summary>提交一条播报，并可携带仅用于精确撤回的被动队列凭据；普通来源继续使用单文本入口。</summary>
    public static void Submit(SpeechSource source, string? text, SpeechTicket? ticket)
    {
        if (string.IsNullOrEmpty(text)) return;

        var delivery = SelectDelivery(source);
        if (delivery == null)
        {
            A11yLog.Warning($"[SpeechRouter] 未登记的播报来源 {source}，未播报");
            return;
        }

        switch (delivery.Value)
        {
            case SpeechDelivery.Passive:
                PassiveSpeech.Announce(text!, ticket);
                break;
        }
    }

    /// <summary>
    /// 当前路线表。返回 <c>null</c> 表示来源未登记，调用方应忽略并留痕。
    /// <para>第三阶段后续迁移的来源在这里显式加一行，不在各功能模块里自行决定通道。</para>
    /// </summary>
    public static SpeechDelivery? SelectDelivery(SpeechSource source)
    {
        switch (source)
        {
            case SpeechSource.GuidePopbox:
            case SpeechSource.ItemDrop:
            case SpeechSource.BenchMarkResult:
            case SpeechSource.ProgressReward:
            case SpeechSource.GeneralPopup:
            case SpeechSource.ChapterAward:
            case SpeechSource.EndCredits:
            case SpeechSource.CombatTracker:
            case SpeechSource.BossRushSettlement:
                return SpeechDelivery.Passive;
            default:
                return null;
        }
    }
}
