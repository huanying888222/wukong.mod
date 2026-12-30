using b1;

namespace WkAccess.A11yMod;

internal static partial class BindingScene
{
    // 只读入口。部分画面读取页面本身的数据，不依赖可聚焦按钮。
    internal static BindingContext DetailContext(EnPageID id, bool inGame, bool hasFocus)
    {
        bool available = id switch
        {
            EnPageID.Archives or EnPageID.PastMemory or EnPageID.SoundtrackV2 => hasFocus,
            EnPageID.MusicExport => true,
            EnPageID.GuideMain or EnPageID.RoleMeditationPointMain or EnPageID.TakePhoto => inGame && hasFocus,
            EnPageID.Map or EnPageID.ChapterAward or EnPageID.BossRushSettlement
                or EnPageID.BossReChallengeMain or EnPageID.BossIterationsMain => inGame,
            _ => false
        };
        return available ? BindingContext.NativeDetail : BindingContext.None;
    }
}
