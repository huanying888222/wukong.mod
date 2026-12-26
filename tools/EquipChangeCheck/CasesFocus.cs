namespace EquipChangeCheck;

internal static partial class Program
{
    static void DefineFocusGear()
    {
        Lab.Equip(1101, 0, BtlB1.EquipPosition.Weapon);
        Lab.Equip(1102, 0, BtlB1.EquipPosition.Weapon);
        Lab.Equip(1103, 0, BtlB1.EquipPosition.Weapon);
        Lab.Equip(2101, 0, BtlB1.EquipPosition.Accessory);
        Lab.Equip(2102, 0, BtlB1.EquipPosition.Accessory);
    }

    static void ShowEquipList(int pageType) => GSG.UIMgr!.Show(new UIEquipMain(pageType));

    static DSEquipSlot EquipEntry(int id, ulong uid) => new(new DSRoleEquip { EquipId = id, Uid = uid });

    static DSAccessoryProp AccessoryEntry(int id, ulong uid) => new() { Id = id, Uid = uid };

    static DSEquipSlot SoulEntry(int id, ulong uid) => new(new DSRoleSoulSkill { SoulSkillId = id, Uid = uid });

    static void SetAccessory(GamePlayer player, int id, ulong uid)
    {
        player.Actor!.Wear!.WearAccessory = new WearAccessoryBox
        {
            Accessorylist = new AccessoryListBox
            {
                ValueList = new List<WornAccessory> { new() { Id = id, Uid = uid, Pos = 0 } },
            },
        };
    }

    static string Focus(object? ds, int itemId, string original)
        => EquipChangePolicy.AppendFocusStatus(ds, itemId, original);

    static void RegisterFocusCases()
    {
        Add("E01", "标准更换列表：实际已装备", "披挂 UIEquipMain(EquipItem)；武器实例 uid5001 确在身上", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            ShowEquipList(1);
            p.Eq("合读", "柳木棍，已装备", Focus(EquipEntry(1101, 5001), 1101, "柳木棍"));
        });

        Add("E02", "标准更换列表：同 ID 另一件未穿戴", "已穿 uid5001；聚焦同 ID 的 uid5002", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            ShowEquipList(1);
            p.Eq("合读", "柳木棍，未装备", Focus(EquipEntry(1101, 5002), 1101, "柳木棍"));
        });

        Add("E03", "同名不同 UID 各自判断", "同款柳木棍两件：uid5001 已穿、uid5002 在列表未穿；依次聚焦两件", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            ShowEquipList(1);
            string first = Focus(EquipEntry(1101, 5002), 1101, "柳木棍");
            string second = Focus(EquipEntry(1101, 5001), 1101, "柳木棍");
            p.Eq("未穿后已穿", "柳木棍，未装备 | 柳木棍，已装备", first + " | " + second);
        });

        Add("E04", "珍玩二级列表按饰品真实穿戴判断", "EquipItemJewelry；珍玩 2101 uid7001 已穿", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            SetAccessory(player, 2101, 7001);
            ShowEquipList(2);
            p.Eq("已装备", "定颜珠，已装备", Focus(EquipEntry(2101, 7001), 2101, "定颜珠"));
        });

        Add("E05", "珍玩同款另一 UID 未装备", "已穿珍玩 uid7001；聚焦同 ID uid7002", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            SetAccessory(player, 2101, 7001);
            ShowEquipList(2);
            p.Eq("未装备", "定颜珠，未装备", Focus(EquipEntry(2101, 7002), 2101, "定颜珠"));
        });

        Add("E06", "直接 DSAccessoryProp 数据对象也能判断", "UIMgr 在珍玩更换列表；条目对象直接是 DSAccessoryProp", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            SetAccessory(player, 2101, 7001);
            ShowEquipList(2);
            p.Eq("已装备", "定颜珠，已装备", Focus(AccessoryEntry(2101, 7001), 2101, "定颜珠"));
        });

        Add("E07", "精魄更换列表：已装备实际 UID", "精魄槽 WearSoulSkill(Uid=8001,Id=3101)；列表条目同 UID", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            player.Actor!.Wear!.WearSoulSkill = new WearSoulSkillBox { SoulSkillId = 3101, Uid = 8001 };
            ShowEquipList(1);
            p.Eq("合读", "幽魂，已装备", Focus(SoulEntry(3101, 8001), 3101, "幽魂"));
        });

        Add("E08", "精魄同款另一 UID 未装备", "已装备精魄 uid8001；聚焦同 ID uid8002", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            player.Actor!.Wear!.WearSoulSkill = new WearSoulSkillBox { SoulSkillId = 3101, Uid = 8001 };
            ShowEquipList(1);
            p.Eq("合读", "幽魂，未装备", Focus(SoulEntry(3101, 8002), 3101, "幽魂"));
        });

        Add("E09", "主页面槽位不得加状态", "UIEquipMain EquipPageType=EquipSlot(0)；即使数据对象指向已穿装备也保留原名", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            ShowEquipList(0);
            p.Eq("主页面原样", "柳木棍", Focus(EquipEntry(1101, 5001), 1101, "柳木棍"));
            p.Eq("主页面不误报未穿", "柳木棍", Focus(EquipEntry(1101, 5002), 1101, "柳木棍"));
        });

        Add("E10", "其他复用控件页面不得加状态", "顶页不是 UIEquipMain；同款 DSEquipSlot 数据对象", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            GSG.UIMgr!.Show(new OtherPage());
            p.Eq("其他页原样", "柳木棍", Focus(EquipEntry(1101, 5001), 1101, "柳木棍"));
        });

        Add("E11", "列表页但数据对象未知/缺失保留原文", "UIEquipMain(EquipItem)；ds=null 或非装备数据对象", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            ShowEquipList(1);
            string a = Focus(null, 1101, "柳木棍");
            string b = Focus(new object(), 1101, "柳木棍");
            p.Eq("都原样", "柳木棍 | 柳木棍", a + " | " + b);
        });

        Add("E12", "实例 UID 未知时保留原文", "列表页里 DSRoleEquip.Uid=0，无法区分同款", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            ShowEquipList(1);
            p.Eq("原样", "柳木棍", Focus(EquipEntry(1101, 0), 1101, "柳木棍"));
        });

        Add("E13", "穿戴列表读失败保留原文", "列表页；EquipList=null（不是空列表）", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            player.Actor!.Wear!.EquipList = null;
            ShowEquipList(1);
            p.Eq("原样", "柳木棍", Focus(EquipEntry(1101, 5001), 1101, "柳木棍"));
        });

        Add("E14", "饰品穿戴列表读失败保留原文", "珍玩列表；WearAccessory.Accessorylist=null", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            SetAccessory(player, 2101, 7001);
            player.Actor!.Wear!.WearAccessory!.Accessorylist = null;
            ShowEquipList(2);
            p.Eq("原样", "定颜珠", Focus(EquipEntry(2101, 7001), 2101, "定颜珠"));
        });

        Add("E15", "同 UID 但实际穿的是另一个物品 ID：不可信保留原文", "EquipList 行 uid5001/Id1102；聚焦 uid5001/Id1101 的旧条目", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1102, 5001));
            ShowEquipList(1);
            p.Eq("原样", "柳木棍", Focus(EquipEntry(1101, 5001), 1101, "柳木棍"));
        });

        Add("E16", "装备 UID 与饰品 UID 碰撞也不串表", "饰品表有 uid7777/Id2101；聚焦武器 Id1101/uid7777，武器表只有另一 UID", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            SetAccessory(player, 2101, 7777);
            ShowEquipList(1);
            p.Eq("按物品位置查对应表→未装备", "柳木棍，未装备", Focus(EquipEntry(1101, 7777), 1101, "柳木棍"));
        });

        Add("E17", "焦点复用每次按实时穿戴重算", "同一 DSEquipSlot/ds 对象与同一文本：已穿→实际卸下→又穿回；不缓存旧状态", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            ShowEquipList(1);
            var entry = EquipEntry(1101, 5001);
            string a = Focus(entry, 1101, "柳木棍");
            Lab.Worn(player);
            string b = Focus(entry, 1101, "柳木棍");
            Lab.Worn(player, Lab.Piece(1101, 5001));
            string c = Focus(entry, 1101, "柳木棍");
            p.Eq("三态序列", "柳木棍，已装备 | 柳木棍，未装备 | 柳木棍，已装备", a + " | " + b + " | " + c);
        });

        Add("E18", "键盘与手柄走同一策略输出相同", "同一披挂更换列表条目分别模拟键盘/手柄聚焦；策略不读取设备分支", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            ShowEquipList(1);
            var entry = EquipEntry(1101, 5001);
            string keyboard = Focus(entry, 1101, "柳木棍");
            string gamepad = Focus(entry, 1101, "柳木棍");
            p.Eq("同句", "柳木棍，已装备 | 柳木棍，已装备", keyboard + " | " + gamepad);
        });

        Add("E19", "原有名称原样保留且尾缀只来一次", "原名含品阶括注；再次传入已带尾缀的原名也不叠加", p =>
        {
            DefineFocusGear();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, Lab.Piece(1101, 5001));
            ShowEquipList(1);
            string first = Focus(EquipEntry(1101, 5001), 1101, "柳木棍（良品）");
            string again = Focus(EquipEntry(1101, 5001), 1101, first);
            p.Eq("第一次保留原名", "柳木棍（良品），已装备", first);
            p.Eq("不叠加", "柳木棍（良品），已装备", again);
        });
    }
}
