using WkAccess.BM.UI;
using WkAccess.A11yMod.Features.Page;
using BtlB1;
namespace BtlB1 { public enum EquipPosition { Head, Upwear, Arm, Foot, Hulu, Weapon } }
namespace ResB1 { public enum ItemType { Spirit } }
public class UIEquipShop : GSUIPage {}
public class UIShop : GSUIPage {}
public class DSGoodsItem
{
    public int ShopId=5;
    public GSUIBiProp<int> Id=new(77), ItemId=new(100);
    public bool IsSellType;
}
public class CostParam { public bool IsShowUnkownItem=true; }
public class Recipe
{
    public int ItemId=100;
    public record Cost(int Id,int Num);
    public Cost[] CostItem={new(201,5),new(202,2),new(201,5)};
}
public class MaterialBag
{
    public Dictionary<int,int> Counts = new(){{201,2},{202,2},{1002,4}};
    public int GetBagItemNum(int id)=>Counts[id];
}
public class PriceHelper { public int CalcItemSellPrice(Recipe cfg,int num)=>7*num; }
public static class DSShop
{
    public enum ECheckBuyStat { CanBuy, MatNotEnough, HasLimit, GoodsNotEnough, InitFail }
    public static ECheckBuyStat State;
    public static ECheckBuyStat CalBuyStat(int shop,int goods) => shop==5 && goods==77 ? State : ECheckBuyStat.InitFail;
}
namespace CraftFocusCheck
{
    internal static class ShopCases
    {
        public static IEnumerable<TestCase> Create()
        {
            string[] names={"能铸造","材料和灵蕴同时缺少，去重且不念够的","刚好够灵蕴","葫芦仍走原提示",
                "普通商店不改","售罄与限购沿用旧提示","商品与物品不一致","旧页回调","未知材料隐藏真名","原焦点分支只接一次"};
            for(int n=1;n<=names.Length;n++)
            {
                int i=n;
                yield return new TestCase {Id=$"S{i:00}", Group="披挂铸造",Title=names[i-1],Body=(c,repo)=>{
                    using var w=new TestWorld(); w.AddEquip(100,"甲"); w.Item(201,"蚕丝"); w.Item(202,"铁");
                    var page=i==5 ? (GSUIPage)new UIShop() : new UIEquipShop();
                    GSG.UIMgr!.Top=page;
                    DSShop.State=DSShop.ECheckBuyStat.MatNotEnough;
                    GameDBRuntime.Recipe=new Recipe();
                    DSCostItem.DefaultParam=new();
                    var goods=new DSGoodsItem();
                    string Read()=>CraftFocusPolicy.Suffix(CraftShopFocus.Read(page,goods,77,100)) ?? "沿用";
                    string expected="沿用";
                    switch(i){
                        case 1: DSShop.State=DSShop.ECheckBuyStat.CanBuy; expected="可铸造"; break;
                        case 2: expected="缺少蚕丝，灵蕴"; break;
                        case 3: GSG.GamePlayer!.BagHelper.Counts[1002]=7; expected="缺少蚕丝"; break;
                        case 4: GameDBRuntime.Equips[100].EquipPosition=EquipPosition.Hulu; break;
                        case 5: break;
                        case 6: DSShop.State=DSShop.ECheckBuyStat.HasLimit; c.Same("限购","沿用",Read());
                            DSShop.State=DSShop.ECheckBuyStat.GoodsNotEnough; break;
                        case 7: GameDBRuntime.Recipe.ItemId=999; break;
                        case 8: GSG.UIMgr.Top=new UIEquipShop(); break;
                        case 9: DSCostItem.DefaultParam.IsShowUnkownItem=false; GSG.GamePlayer!.BagHelper.Counts[201]=0;
                            expected="缺少灵蕴"; break;
                        case 10:
                            var src=File.ReadAllText(Path.Combine(repo,"csharp/WkAccess/BM/UI/ShopAnnouncer.cs"));
                            var needle="CraftShopFocus.Read(topPage, goods, goodsId, itemId)) ?? ReadBuyHint(goods)";
                            c.True("单次接线",src.Split(needle).Length==2 && src.IndexOf(needle)>src.IndexOf("if (isEquipShop)")
                                && src.IndexOf(needle)<src.IndexOf("OnAnnounce?.Invoke(forgeText)"));
                            goods.IsSellType=true; break;
                    }
                    c.Input=names[i-1]; c.Expected=expected; c.Actual=Read(); c.Same("铸造提示",expected,c.Actual);
                    DSCostItem.DefaultParam=new(); GameDBRuntime.Recipe=null;
                }};
            }
        }
    }
}
