using WkAccess.A11y.UI;
using WkAccess.BM;

namespace WkAccess.BM.UI;

/// <summary>
/// 申猴葫芦/酒升阶格子的原有焦点文本（AD659 原样搬出，行为不变）。
/// 从 B1WidgetExtractors.Extract_GearItemForge 搬到这里只为了让专项回放能直接链接
/// 这段正式生产方法；入口仍由 B1WidgetExtractors 注册为 BI_GearItem_Forge_C。
/// 有物品 → 名字 + 行列；空格子 → "空" + 行列（2026-08-29 加行列，格式与行囊/商店一致）。
/// </summary>
public static class BrewingForgeCell
{
    public static string? Extract(UUserWidget w)
    {
        try
        {
            var ds = BagItemTracker.TryGetEntryDataStore(w);
            var itemId = BagItemTracker.TryGetIdFromDataStore(ds);
            // 行列：按葫芦页/酒页各自持有的 DataStore 认领 TileView（2026-08-29）
            string? pos = null;
            if (GameState.IsPageOpen((int)EnPageID.HuluStrength)
                || GameState.IsPageOpen((int)EnPageID.WineStrength))
            {
                var loc = BagGridLocator.LocateFocusedIn(w, "DSHuluStrength", "DSWineStrength");
                if (loc != null) pos = $"{loc.Value.Row}行{loc.Value.Col}格，共{loc.Value.Cols}格";
            }
            if (itemId > 0)
            {
                BagItemTracker.UpdateFromEquipEntry(itemId);
                var itemName = B1WidgetResolvers.ResolveEquipNameById(itemId)
                               ?? BagItemTracker.ResolveItemName(itemId);
                if (itemName != null) return pos == null ? itemName : $"{itemName}，{pos}";
                return pos == null ? "升阶物品 [??]" : $"升阶物品 [??]，{pos}";
            }
            if (ds != null) return pos == null ? "空" : $"空，{pos}";
            return UIScreenTextProvider.FindAnyText(w) ?? (pos == null ? "空" : $"空，{pos}");
        }
        catch { }
        return UIScreenTextProvider.FindAnyText(w) ?? "空";
    }
}
