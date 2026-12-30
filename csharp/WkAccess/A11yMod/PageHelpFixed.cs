using WkAccess.BM.UI;
using WkAccess.BM.Navigation;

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
                // World actions remain inactive while the settings overlay owns input.
                // Resolve each device separately against the real binding catalog.
                foreach (var action in ModBindingCore.Actions)
                {
                    if (action.Id == "kb.menu.settings" || action.Id == "kb.menu.descriptionExport") continue;
                    if (gamepad ? !action.SupportsGamepad : !action.SupportsKeyboard) continue;
                    if (!BindingScene.Allows(action.Id, gamepad, BindingContext.World)) continue;
                    var row = M(action.Id, "游戏中，" + action.Name, 100);
                    row.ShowUnbound = true;
                    a.Add(row);
                }
                break;
            case PageHelpOverlay.Review:
                if (gamepad)
                {
                    a.Add(L("十字键上", "上一条", 10));
                    a.Add(L("十字键下", "下一条", 20));
                    a.Add(L("十字键左", "上一分类", 21));
                    a.Add(L("十字键右", "下一分类", 22));
                    a.Add(L("A", "重读当前条", 50));
                    a.Add(L("B", "关闭复查", 60));
                }
                else
                {
                    a.Add(L("↑", "上一条", 10));
                    a.Add(L("↓", "下一条", 20));
                    a.Add(L("←", "上一分类", 21));
                    a.Add(L("→", "下一分类", 22));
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
                    a.Add(M("kb.ui.playerAttr", "关闭人物属性", 30));
                }
                else
                {
                    a.Add(L("↑", "上一项属性", 10));
                    a.Add(L("↓", "下一项属性", 20));
                    a.Add(M("kb.ui.playerAttr", "关闭人物属性", 30));
                    a.Add(L("退格", "返回披挂", 31));
                }
                break;
            case PageHelpOverlay.StorySelect:
                if (NavMenu.StoryForHelp is not { } story) break;
                a.Add(L(gamepad ? "十字键上" : "↑", "上一项", 10));
                a.Add(L(gamepad ? "十字键下" : "↓", "下一项", 20));
                if (story.HorizontalHelp is { } horizontal) a.Add(L(gamepad ? "十字键右" : "←或→", horizontal, 30));
                if (story.HasDetails) a.Add(M("kb.speak.itemDesc", "查看详情", 35));
                if (story.CanConfirm) a.Add(L(gamepad ? "A" : "回车或E", "确认", 40));
                if (!gamepad) a.Add(L("退格", story.AtRoot ? "退出剧情与收集" : "返回上一级", 50));
                a.Add(M("kb.menu.story", "退出剧情与收集", 60));
                break;
            case PageHelpOverlay.StoryTeleportConfirm:
                if (gamepad)
                {
                    a.Add(L("十字键左", "选取消", 10));
                    a.Add(L("十字键右", "选确认", 20));
                    a.Add(L("A", "确认传送", 30));
                    a.Add(L("B", "取消传送", 40));
                    a.Add(M("kb.menu.story", "取消传送", 50));
                }
                else
                {
                    a.Add(L("←", "选取消", 10));
                    a.Add(L("→", "选确认", 20));
                    a.Add(L("回车", "确认传送", 30));
                    a.Add(L("退格", "取消传送", 40));
                    a.Add(M("kb.menu.story", "取消传送", 50));
                }
                break;
        }
        return a.ToArray();
    }
}
