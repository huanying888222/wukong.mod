using BtlB1;

namespace WkAccess.BM.UI;

/// <summary>披挂铸造按焦点商品的原生判定与配方取数。右侧详情可能还在显示上一件。</summary>
internal static class CraftShopFocus
{
    internal static CraftFocusFacts? Read(GSUIPage page, object? entry, int goodsId, int itemId)
    {
        try
        {
            if (page.GetType().Name != "UIEquipShop" || !ReferenceEquals(page, GSG.UIMgr?.GetStackTopUIPage())
                || entry is not DSGoodsItem goods || goods.IsSellType || goods.ShopId <= 0
                || goodsId <= 0 || goods.Id.Value != goodsId || itemId <= 0 || goods.ItemId.Value != itemId)
                return null;
            var cfg = GameDBRuntime.GetShopItemDesc(goodsId);
            if (cfg == null || cfg.ItemId != itemId) return null;
            var slot = GameDBRuntime.GetEquipDesc(itemId)?.EquipPosition;
            if (slot != EquipPosition.Head && slot != EquipPosition.Upwear &&
                slot != EquipPosition.Arm && slot != EquipPosition.Foot) return null;

            var state = DSShop.CalBuyStat(goods.ShopId, goodsId);
            if (state != DSShop.ECheckBuyStat.CanBuy && state != DSShop.ECheckBuyStat.MatNotEnough) return null;
            var facts = new CraftFocusFacts {
                Page = CraftFocusPageKind.ArmorForge, IdentityConfirmed = true, CandidateId = itemId,
                IsUnlock = true, Action = state == DSShop.ECheckBuyStat.CanBuy ? "LongPressAction" : "CostNotEnough"
            };
            if (state == DSShop.ECheckBuyStat.CanBuy) return facts;
            // 与 DSEquipDetail.UpdateCostItem 一致，一件的材料在前，实际灵蕴价在后。
            var player = GSG.GamePlayer;
            if (player?.BagHelper == null || player.ShopHelper == null) return facts;
            void Add(int id, int need, bool money)
            {
                if (id <= 0 || need <= 0) return;
                int own = player.BagHelper.GetBagItemNum(id);
                if (own < 0 || own >= need) return;
                facts.Costs.Add(new CraftCostFacts {
                    ItemId = id, CostNum = need, OwnNum = own, Visible = true, IsEnough = false,
                    ShowUnknown = DSCostItem.DefaultParam.IsShowUnkownItem,
                    Name = money ? "灵蕴" : BagItemTracker.ResolveItemName(id)
                });
            }
            foreach (var cost in cfg.CostItem)
                if (cost != null) Add(cost.Id, cost.Num, false);
            Add(GameDBRuntime.GetItemIdByType(ResB1.ItemType.Spirit), player.ShopHelper.CalcItemSellPrice(cfg, 1), true);
            return facts;
        }
        catch { return null; }
    }
}
