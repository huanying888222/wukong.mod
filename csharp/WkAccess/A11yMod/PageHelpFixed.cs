using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

internal enum PageHelpOverlay
{
    None,
    Settings,
    Review,
    PlayerAttributes,
    StorySelect,
    StoryTeleportConfirm,
}

/// <summary>
/// Controls verified from this copy's own F2/F3/review/attribute input code. These are MOD-layer
/// facts, not guesses about native game prompts. Key IDs are resolved live by PageHelpAction;
/// literal keys below are the fixed in-menu navigation already consumed by our own handlers.
/// </summary>
internal static class PageHelpFixed
{
    static PageHelpOffer L(string key, string action, int priority) => new()
    { Id = "fixed:" + key + ":" + action, Kind = PageHelpKeyKind.Literal, Key = key, Action = action, Priority = priority };
    static PageHelpOffer M(string actionId, string action, int priority) => new()
    { Id = actionId, Kind = PageHelpKeyKind.ModAction, Key = actionId, Action = action, Priority = priority };

    internal static PageHelpOffer[] Build(PageHelpOverlay layer, bool gamepad, bool canPreviewSound)
    {
        var a = new List<PageHelpOffer>();
        switch (layer)
        {
            case PageHelpOverlay.Settings:
                if (canPreviewSound)
                {
                    // 试听已列入可改键范围；两套帮助都向核心取最新有效绑定，不再钉死手柄 LT。
                    a.Add(M("kb.sound.preview", "试听当前提示音", 0));
                }
                if (gamepad)
                {
                    a.Add(L("A", "确认或查看说明", 10));
                    a.Add(L("十字键上", "上一项", 20));
                    a.Add(L("十字键下", "下一项", 21));
                    a.Add(L("十字键左", "减少或上一选项", 30));
                    a.Add(L("十字键右", "增加或下一选项", 31));
                    a.Add(L("B", "返回上一级", 40));
                }
                else
                {
                    a.Add(L("回车", "确认或查看说明", 10));
                    a.Add(L("↑", "上一项", 20));
                    a.Add(L("↓", "下一项", 21));
                    a.Add(L("←", "减少或上一选项", 30));
                    a.Add(L("→", "增加或下一选项", 31));
                    a.Add(L("退格", "返回上一级", 40));
                    a.Add(L("Esc", "关闭设置菜单", 41));
                    a.Add(M("kb.menu.settings", "关闭设置菜单", 42));
                }
                break;
            case PageHelpOverlay.Review:
                if (!gamepad)
                {
                    a.Add(L("↑", "上一条", 10));
                    a.Add(L("↓", "下一条", 20));
                    a.Add(L("PageUp", "向更早翻二十条", 30));
                    a.Add(L("PageDown", "向更新翻二十条", 31));
                    a.Add(L("Home", "最早一条", 40));
                    a.Add(L("End", "最新一条", 41));
                    a.Add(L("回车", "重读当前条", 50));
                    a.Add(L("退格", "关闭复查", 60));
                    a.Add(L("Esc", "关闭复查", 61));
                }
                break;
            case PageHelpOverlay.PlayerAttributes:
                if (gamepad)
                {
                    a.Add(L("十字键上", "上一项属性", 10));
                    a.Add(L("十字键下", "下一项属性", 20));
                    a.Add(L("L3", "关闭人物属性", 30));
                }
                else
                {
                    a.Add(L("↑", "上一项属性", 10));
                    a.Add(L("↓", "下一项属性", 20));
                    a.Add(M("kb.ui.playerAttr", "关闭人物属性", 30));
                }
                break;
            case PageHelpOverlay.StorySelect:
                if (gamepad)
                {
                    a.Add(L("十字键上", "上一项", 10));
                    a.Add(L("十字键下", "下一项", 20));
                    a.Add(L("十字键左", "重播当前项", 30));
                    a.Add(L("十字键右", "传送询问", 31));
                    a.Add(L("A", "确认", 40));
                    a.Add(L("B", "返回上一级", 50));
                    a.Add(L("长按十字键上", "退出剧情菜单", 60));
                }
                else
                {
                    a.Add(L("↑", "上一项", 10));
                    a.Add(L("↓", "下一项", 20));
                    a.Add(L("→", "传送询问", 30));
                    a.Add(M("kb.menu.confirm", "确认", 40));
                    a.Add(L("退格", "返回上一级", 50));
                    a.Add(M("kb.menu.story", "退出剧情菜单", 60));
                }
                break;
            case PageHelpOverlay.StoryTeleportConfirm:
                if (gamepad)
                {
                    a.Add(L("十字键左", "选取消", 10));
                    a.Add(L("十字键右", "选确认", 20));
                    a.Add(L("A", "确认传送", 30));
                    a.Add(L("B", "取消传送", 40));
                    a.Add(L("长按十字键上", "取消传送", 50));
                }
                else
                {
                    a.Add(L("←", "选取消", 10));
                    a.Add(L("→", "选确认", 20));
                    a.Add(M("kb.menu.confirm", "确认传送", 30));
                    a.Add(L("退格", "取消传送", 40));
                    a.Add(M("kb.menu.story", "取消传送", 50));
                }
                break;
        }
        return a.ToArray();
    }
}
