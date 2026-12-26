using WkAccess.A11yMod.Features.Page;

namespace BrewUpgradeCheck;

public static partial class Program
{
    static void RegisterUpgradeCases()
    {
        RunCase("B01", "葫芦可升阶", "格 DS: DSRoleEquip(2001,77)；配置 NextId=2002；Detail=LongPressAction；CheckHuluCanUpgrade(uid)=true", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "LongPressAction", Cost(3001, 3, 3, true));
            w.Bag.HuluByUid = _ => true;
            var (original, actual) = ExtractAndAppend(widgets[0]);
            Require(original == "老葫芦，1行1格，共4格", "原焦点文本被改: " + original);
            const string expected = "老葫芦，1行1格，共4格，可升阶";
            Eq(actual, expected);
            return (expected, actual);
        });

        RunCase("B02", "葫芦已满阶（NextId=0、MaxLevel）", "格 DS: DSRoleEquip(2001,77)；配置 NextId=0；Detail=MaxLevel；背包 false；材料行显示不足", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 0, (3001, 3));
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "MaxLevel", Cost(3001, 3, 1, false));
            w.Bag.HuluByUid = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，已满阶";
            Eq(actual, expected);
            No(actual, "材料不足", "满阶不得误报材料不足");
            No(actual, "落伽香藤", "满阶不得报材料名");
            return (expected, actual);
        });

        RunCase("B03", "葫芦材料不足：可见缺料点名", "格 DS: DSRoleEquip(2001,77)；NextId=2002；Detail=CostNotEnough；Bag=false；可见行 落伽香藤 3/1 不足", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "CostNotEnough", Cost(3001, 3, 1, false));
            w.Bag.HuluByUid = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，材料不足，落伽香藤";
            Eq(actual, expected);
            return (expected, actual);
        });

        RunCase("B04", "葫芦受其他游戏状态限制", "格 DS: DSRoleEquip(2001,77)；NextId=2002；Detail=StateLimit；Bag=true；材料行显示不足", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "StateLimit", Cost(3001, 3, 1, false));
            w.Bag.HuluByUid = _ => true;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，当前状态不可升阶";
            Eq(actual, expected);
            No(actual, "材料不足", "状态限制不得被材料判断覆盖");
            No(actual, "，可升阶", "不得报可升阶");
            return (expected, actual);
        });

        RunCase("B05", "酒品可升阶", "格 DS: DSRoleWine(5001,9001)；NextId=5002；Detail=LongPressAction；CheckWineCanUpgrade(5001)=true", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddWine(5001, "仙酿甲", 5002, 2, (3001, 3));
            w.AddWine(5002, "仙酿乙", 5003, 3);
            w.AddWine(5003, "仙酿丙", 0, 4);
            var (page, _, widgets) = WineCells(w, new DSRoleWine(5001, 9001));
            page.DataStore.WineDetail = WineDetail(5001, 0, "LongPressAction", Cost(3001, 3, 3, true));
            w.Bag.WineById = _ => true;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "仙酿甲，1行1格，共4格，可升阶";
            Eq(actual, expected);
            return (expected, actual);
        });

        RunCase("B06", "酒品已满阶（NextId=0、MaxLevel）", "格 DS: DSRoleWine(5001,9001)；配置 NextId=0；Detail=MaxLevel", () =>
        {
            var w = NewWorld();
            w.AddWine(5001, "仙酿甲", 0, 2);
            var (page, _, widgets) = WineCells(w, new DSRoleWine(5001, 9001));
            page.DataStore.WineDetail = WineDetail(5001, 0, "MaxLevel", Cost(3001, 3, 1, false));
            w.Bag.WineById = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "仙酿甲，1行1格，共4格，已满阶";
            Eq(actual, expected);
            No(actual, "材料不足", "满阶不得误报材料不足");
            return (expected, actual);
        });

        RunCase("B07", "酒品材料不足：可见缺料点名", "格 DS: DSRoleWine(5001,9001)；Detail=CostNotEnough；Bag=false；可见行 落伽香藤 3/1 不足", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddWine(5001, "仙酿甲", 5002, 2, (3001, 3));
            w.AddWine(5002, "仙酿乙", 5003, 3);
            var (page, _, widgets) = WineCells(w, new DSRoleWine(5001, 9001));
            page.DataStore.WineDetail = WineDetail(5001, 0, "CostNotEnough", Cost(3001, 3, 1, false));
            w.Bag.WineById = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "仙酿甲，1行1格，共4格，材料不足，落伽香藤";
            Eq(actual, expected);
            return (expected, actual);
        });

        RunCase("B08", "酒品受其他游戏状态限制", "格 DS: DSRoleWine(5001,9001)；Detail=StateLimit；Bag=true；材料行显示不足", () =>
        {
            var w = NewWorld();
            w.AddWine(5001, "仙酿甲", 5002, 2, (3001, 3));
            w.AddWine(5002, "仙酿乙", 5003, 3);
            var (page, _, widgets) = WineCells(w, new DSRoleWine(5001, 9001));
            page.DataStore.WineDetail = WineDetail(5001, 0, "StateLimit", Cost(3001, 3, 1, false));
            w.Bag.WineById = _ => true;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "仙酿甲，1行1格，共4格，当前状态不可升阶";
            Eq(actual, expected);
            No(actual, "材料不足", "状态限制不得被材料判断覆盖");
            return (expected, actual);
        });

        RunCase("B09", "无法读取升阶状态：保留原焦点播报", "格 DS: DSRoleWine(5001,9001)；NextId=5002；Detail=null；BagHelper=null", () =>
        {
            var w = NewWorld();
            w.AddWine(5001, "仙酿甲", 5002, 2);
            w.AddWine(5002, "仙酿乙", 5003, 3);
            var (_, _, widgets) = WineCells(w, new DSRoleWine(5001, 9001));
            w.DisconnectBag();
            var (original, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "仙酿甲，1行1格，共4格";
            Require(original == expected, "原焦点文本被改: " + original);
            Eq(actual, expected);
            No(actual, "可升阶", "无可信状态不得说可升阶");
            No(actual, "材料不足", "无可信状态不得说材料不足");
            return (expected, actual);
        });

        RunCase("B10", "状态限制与材料不足同时存在：状态限制优先", "格 DS: DSRoleEquip(2001,77)；Detail=StateLimit；Bag=false；可见行 落伽香藤 不足", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "StateLimit", Cost(3001, 3, 1, false));
            w.Bag.HuluByUid = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，当前状态不可升阶";
            Eq(actual, expected);
            No(actual, "材料不足", "状态限制不得被判成材料不足");
            No(actual, "落伽香藤", "状态限制下不应报材料名");
            return (expected, actual);
        });

        RunCase("B11", "没查到缺料不能推断可升阶：状态未知、背包不可读、材料行满足", "格 DS: DSRoleEquip(2001,77)；NextId=2002；Detail=Hide；BagHelper=null；可见行 3/3 满足", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "Hide", Cost(3001, 3, 3, true));
            w.DisconnectBag();
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格";
            Eq(actual, expected);
            No(actual, "可升阶", "没有游戏明确肯定证据不得说可升阶");
            No(actual, "材料不足", "没查到缺料不得说材料不足");
            return (expected, actual);
        });

        RunCase("B12", "状态字段无有效值但背包明确允许、下一阶有效：可升阶", "格 DS: DSRoleEquip(2001,77)；NextId=2002；Detail=Hide；CheckHuluCanUpgrade(uid)=true", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "Hide", Cost(3001, 3, 3, true));
            w.Bag.HuluByUid = _ => true;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，可升阶";
            Eq(actual, expected);
            return (expected, actual);
        });

        RunCase("B13", "状态字段无有效值但背包明确不允许、下一阶有效：仅报材料不足", "格 DS: DSRoleEquip(2001,77)；NextId=2002；Detail=Hide；CheckHuluCanUpgrade(uid)=false；无可见材料行证据", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "Hide");
            w.Bag.HuluByUid = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，材料不足";
            Eq(actual, expected);
            No(actual, "落伽香藤", "无法确认缺少哪种材料时不得编造名称");
            No(actual, "还差", "不得报缺口数");
            return (expected, actual);
        });
    }
}
