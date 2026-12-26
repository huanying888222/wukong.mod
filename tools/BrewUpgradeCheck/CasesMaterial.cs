namespace BrewUpgradeCheck;

public static partial class Program
{
    static void RegisterMaterialCases()
    {
        RunCase("C01", "缺少一种材料：点名 落伽香藤", "葫芦格 2001/77；Detail=CostNotEnough；Bag=false；可见行 落伽香藤 需求3 持有1 IsEnough=false", () =>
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

        RunCase("C02", "缺少多种材料：按配置/行顺序列出", "葫芦格；可见行 落伽香藤 3/1 不足、火铃草 2/0 不足；Bag=false", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddItem(3002, "火铃草", 2);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3), (3002, 2));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "CostNotEnough",
                Cost(3001, 3, 1, false), Cost(3002, 2, 0, false));
            w.Bag.HuluByUid = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，材料不足，落伽香藤、火铃草";
            Eq(actual, expected);
            return (expected, actual);
        });

        RunCase("C03", "缺少灵蕴：固定名 灵蕴", "葫芦格；配置与可见行 ItemId=1002 需求500 持有100 不足；Bag=false", () =>
        {
            var w = NewWorld();
            w.AddHulu(2001, "老葫芦", 2002, (1002, 500));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "CostNotEnough", Cost(1002, 500, 100, false));
            w.Bag.HuluByUid = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，材料不足，灵蕴";
            Eq(actual, expected);
            return (expected, actual);
        });

        RunCase("C04", "材料全部满足：可升阶", "葫芦格；Detail=LongPressAction；Bag=true；可见行 落伽香藤 3/3 IsEnough=true", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "LongPressAction", Cost(3001, 3, 3, true));
            w.Bag.HuluByUid = _ => true;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，可升阶";
            Eq(actual, expected);
            No(actual, "材料不足", "材料满足不应报材料不足");
            return (expected, actual);
        });

        RunCase("C05", "材料持有数量未知：不猜0，仍可凭背包明确允许报可升阶", "葫芦格；Detail=Hide；Bag=true；可见行 落伽香藤 需求3，OwnNum=null、IsEnough=null", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "Hide", Cost(3001, 3, null, null));
            w.Bag.HuluByUid = _ => true;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，可升阶";
            Eq(actual, expected);
            No(actual, "落伽香藤", "持有数未知不得点名缺料");
            No(actual, "材料不足", "持有数未知不得当成0");
            return (expected, actual);
        });

        RunCase("C06", "隐藏材料不泄露名字：只列可见缺料", "葫芦格；隐藏行 落伽香藤 CanVisable=false 且不足；可见行 火铃草 2/0 不足；Bag=false", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddItem(3002, "火铃草", 2);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3), (3002, 2));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "CostNotEnough",
                Cost(3001, 3, 1, false, canVisable: false), Cost(3002, 2, 0, false));
            w.Bag.HuluByUid = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，材料不足，火铃草";
            Eq(actual, expected);
            No(actual, "落伽香藤", "隐藏材料名泄露");
            return (expected, actual);
        });

        RunCase("C07", "未解锁材料不泄露名字：可见但游戏本身显示未知", "葫芦格；行 落伽香藤 CanVisable=true、IsShowUnkownItem=false、背包不存在该物品；Bag=false", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "CostNotEnough",
                Cost(3001, 3, 0, false, canVisable: true, showUnknown: false));
            w.Bag.ItemExists = _ => false;
            w.Bag.HuluByUid = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，材料不足";
            Eq(actual, expected);
            No(actual, "落伽香藤", "未解锁材料名泄露");
            return (expected, actual);
        });

        RunCase("C08", "背包对象暂时为空：不把读不到当持有0，不点名", "葫芦格；BagHelper=null；Detail=CostNotEnough；行 落伽香藤 需求3 持有0/IsEnough=false（默认值）", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "CostNotEnough", Cost(3001, 3, 0, false));
            w.DisconnectBag();
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，材料不足";
            Eq(actual, expected);
            No(actual, "落伽香藤", "背包不可读不得凭行内默认值点名");
            No(actual, "可升阶", "背包不可读不得推断可升阶");
            return (expected, actual);
        });

        RunCase("C09", "材料名称无法解析：只报材料不足", "葫芦格；配置/行 ItemId=3999 无名字；需求2 持有0 不足；Bag=false", () =>
        {
            var w = NewWorld();
            w.AddHulu(2001, "老葫芦", 2002, (3999, 2));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "CostNotEnough", Cost(3999, 2, 0, false));
            w.Bag.HuluByUid = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，材料不足";
            Eq(actual, expected);
            No(actual, "3999", "不得把内部编号念出来");
            No(actual, "[??]", "不得念占位符");
            return (expected, actual);
        });

        RunCase("C10", "不计算、不追加材料缺口数量", "葫芦格；可见行 落伽香藤 3/1 不足、火铃草 2/0 不足；断言最终整句只有名字", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddItem(3002, "火铃草", 2);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3), (3002, 2));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "CostNotEnough",
                Cost(3001, 3, 1, false), Cost(3002, 2, 0, false));
            w.Bag.HuluByUid = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，材料不足，落伽香藤、火铃草";
            Eq(actual, expected);
            const string prefix = "老葫芦，1行1格，共4格，";
            var suffix = actual.Substring(prefix.Length);
            foreach (var forbidden in new[] { "还差", "还缺", "缺少", "拥有", "总共", "需要", "持有", "个", "余" })
                No(suffix, forbidden, "材料缺口数量泄露");
            Require(!suffix.Any(char.IsDigit), "材料结论里出现数字（疑似缺口/数量）: " + suffix);
            return (expected, actual);
        });

        RunCase("C11", "持有数未知但游戏明说材料不足：只报材料不足、不点名", "葫芦格；Detail=CostNotEnough；Bag=false；可见行 落伽香藤 需求3 OwnNum=null IsEnough=null", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "CostNotEnough", Cost(3001, 3, null, null));
            w.Bag.HuluByUid = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，材料不足";
            Eq(actual, expected);
            No(actual, "落伽香藤", "持有数未知时无法确认缺少哪种材料，不得点名");
            return (expected, actual);
        });
    }
}
