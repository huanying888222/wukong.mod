using WkAccess.BM.Features.Page;

namespace WkAccess.A11yMod.Features.Page;

internal static class PageComposition
{
    static readonly PageRules Rules = new(new PageItemFocusPolicy(), new PageBagSubTabPolicy(),
        new PageBagFocusEatPolicy(), new PageShopCellPolicy(), new PageSettingsRowPolicy(),
        Patches.GSUIPagePropWatch.FindPage);

    internal static void Install() => PageRules.Install(Rules);
}
