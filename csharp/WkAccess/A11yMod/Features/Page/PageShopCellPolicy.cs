using WkAccess.BM.Features.Page;

namespace WkAccess.A11yMod.Features.Page;

/// <summary>
/// 商店商品格子的"同一格重复聚焦"判断（从 <c>ShopAnnouncer</c> 提纯，2026-12）。
/// 记住上一次处理的格子身份：物品 ID + 商品条目 ID + 行列。
/// 商店可有两条商品条目卖同一物品（例如相邻两格同物品不同价），只比物品 ID 会把第二格吞掉；
/// 位置任一侧未知（打开商店时的基线）时退化为只比"物品 ID + 商品条目 ID"。
/// 只保存判定所需普通数据，不读页面、不决定拼句与通道。
/// </summary>
internal sealed class PageShopCellPolicy : IShopCellPolicy
{
    public int CurrentItemId { get; private set; } = -1;
    public int CurrentGoodsId { get; private set; } = -1;
    public int CurrentRow { get; private set; } = -1;
    public int CurrentCol { get; private set; } = -1;

    public void Remember(int itemId, int goodsId, int row, int col)
    {
        CurrentItemId = itemId;
        CurrentGoodsId = goodsId;
        CurrentRow = row;
        CurrentCol = col;
    }

    /// <summary>清空判重基准（切分类/重开商店 → 下一次聚焦必播）。</summary>
    public void Forget() => Remember(-1, -1, -1, -1);

    /// <summary>是否与上次处理的格子是同一格（位置未知时只比物品 ID + 商品条目 ID）。</summary>
    public bool SameCellAsLast(int itemId, int goodsId, int row, int col)
    {
        if (itemId != CurrentItemId || goodsId != CurrentGoodsId) return false;
        if (row < 0 || col < 0 || CurrentRow < 0 || CurrentCol < 0) return true;
        return row == CurrentRow && col == CurrentCol;
    }

    public string? BuyHint(PageBuyState status) => status switch
    {
        PageBuyState.SoldOut => "已售罄",
        PageBuyState.Limit => "已达购买上限",
        PageBuyState.Materials => "材料不足",
        _ => null,
    };
}
