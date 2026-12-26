namespace EquipChangeCheck;

internal static partial class Program
{
    static UIWeaponBuild WeaponPage(bool inRole = true, int pageType = 0)
    {
        var page = new UIWeaponBuild(inRole, pageType);
        GSG.UIMgr!.Show(page);
        return page;
    }

    static void SelectWeapon(UIWeaponBuild page, int itemId, ulong uid)
    {
        var detail = page.Store.EquipDetailCompare.SelectEquipDetail;
        detail.GoodsId.Value = itemId;
        detail.ItemId.Value = itemId;
        detail.Uid.Value = uid;
    }

    static string WeaponSuffix(UIWeaponBuild page, int itemId, string original)
        => EquipChangePolicy.AppendWeaponSwitchStatus(page, itemId, original);

    static void RegisterWeaponCases()
    {
        Add("W01", "角色武器更换列表：选中已穿实例", "UIWeaponBuild DataStore.IsInRole=true、ScrollList；Seleсt Uid=5001 已在 Weapon 槽", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            var page = WeaponPage(inRole: true, pageType: 0);
            SelectWeapon(page, 1101, 5001);
            p.Eq("合读", "柳木棍，已装备", WeaponSuffix(page, 1101, "柳木棍"));
        });

        Add("W02", "角色武器更换列表：同款另一 UID 未穿", "已穿 uid5001；选中同 ID 的 uid5002", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            var page = WeaponPage(inRole: true, pageType: 0);
            SelectWeapon(page, 1101, 5002);
            p.Eq("合读", "柳木棍，未装备", WeaponSuffix(page, 1101, "柳木棍"));
        });

        Add("W03", "角色武器更换列表：同名不同 UID 可分别判断", "已穿 uid5001；页面选中先 uid5002 后改 uid5001", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            var page = WeaponPage(inRole: true, pageType: 0);
            SelectWeapon(page, 1101, 5002);
            string a = WeaponSuffix(page, 1101, "柳木棍");
            SelectWeapon(page, 1101, 5001);
            string b = WeaponSuffix(page, 1101, "柳木棍");
            p.Eq("两件分别判断", "柳木棍，未装备 | 柳木棍，已装备", a + " | " + b);
        });

        Add("W04", "兵器铸造页不加状态", "同 UIWeaponBuild、同武器名，但 DataStore.IsInRole=false（真正铸造）", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            var page = WeaponPage(inRole: false, pageType: 0);
            SelectWeapon(page, 1101, 5001);
            p.Eq("铸造提示原名原样", "柳木棍", WeaponSuffix(page, 1101, "柳木棍"));
        });

        Add("W05", "角色武器页的武器树不是更换列表", "IsInRole=true 但 WeaponBuildPageType=1（WeaponTree）", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            var page = WeaponPage(inRole: true, pageType: 1);
            SelectWeapon(page, 1101, 5001);
            p.Eq("树视图原样", "柳木棍", WeaponSuffix(page, 1101, "柳木棍"));
        });

        Add("W06", "武器页 UID 不可信保留原文", "角色列表但 SelectEquipDetail.Uid=0", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            var page = WeaponPage(inRole: true, pageType: 0);
            SelectWeapon(page, 1101, 0);
            p.Eq("原样", "柳木棍", WeaponSuffix(page, 1101, "柳木棍"));
        });

        Add("W07", "武器页穿戴列表读取失败保留原文", "角色列表、UID=5001，但 EquipList=null", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            player.Actor!.Wear!.EquipList = null;
            var page = WeaponPage(inRole: true, pageType: 0);
            SelectWeapon(page, 1101, 5001);
            p.Eq("原样", "柳木棍", WeaponSuffix(page, 1101, "柳木棍"));
        });

        Add("W08", "武器选中 ID 与本次名称身份不符保留原文", "页面选中 GoodsId/ItemId=1102，但传入 itemId=1101/原名柳木棍", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1102, 5001));
            var page = WeaponPage(inRole: true, pageType: 0);
            SelectWeapon(page, 1102, 5001);
            p.Eq("原样", "柳木棍", WeaponSuffix(page, 1101, "柳木棍"));
        });

        Add("W09", "非 UIWeaponBuild 页面不加状态", "任意复用 WeaponBuildAnnouncer 的其他页面对象", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            GSG.UIMgr!.Show(new OtherPage());
            p.Eq("原样", "柳木棍", EquipChangePolicy.AppendWeaponSwitchStatus(new OtherPage(), 1101, "柳木棍"));
        });

        Add("W10", "角色武器列表的列表页但未登录/玩家缺失", "IsInRole=true、ScrollList、UID=5001，但 GSG.GamePlayer=null", p =>
        {
            DefineFocusGear();
            GSG.GamePlayer = null;
            var page = WeaponPage(inRole: true, pageType: 0);
            SelectWeapon(page, 1101, 5001);
            p.Eq("原样", "柳木棍", WeaponSuffix(page, 1101, "柳木棍"));
        });
    }
}
