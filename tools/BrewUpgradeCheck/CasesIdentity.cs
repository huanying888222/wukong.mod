using WkAccess.A11yMod.Features.Page;

namespace BrewUpgradeCheck;

public static partial class Program
{
    static void RegisterIdentityCases()
    {
        RunCase("D01", "正常 A→B：各自详情、各自状态", "葫芦格 [A:2001/11, B:2101/12]；先 Detail=A(CostNotEnough,不足)；后更新 Detail=B(LongPressAction)；Bag 仅 uid12=true", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            w.AddHulu(2101, "青葫芦", 2102, (3001, 3));
            w.AddHulu(2102, "青葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 11), new DSRoleEquip(2101, 12));
            page.DataStore.GourdDetail = GourdDetail(2001, 11, "CostNotEnough", Cost(3001, 3, 1, false));
            w.Bag.HuluByUid = uid => uid == 12;

            var a = AnnounceFocus(widgets[0], 1);
            Require(a.Original == "老葫芦，1行1格，共4格", "A 原文本: " + a.Original);
            const string expectedA = "老葫芦，1行1格，共4格，材料不足，落伽香藤";
            Require(a.Merged == expectedA, "A 焦点合句: " + a.Merged);

            page.DataStore.GourdDetail = GourdDetail(2101, 12, "LongPressAction", Cost(3001, 3, 3, true));
            var b = AnnounceFocus(widgets[1], 2);
            Require(b.Original == "青葫芦，1行2格，共4格", "B 原文本: " + b.Original);
            const string expectedB = "青葫芦，1行2格，共4格，可升阶";
            Require(b.Merged == expectedB, "B 焦点合句: " + b.Merged);

            var expected = expectedA + " ｜ " + expectedB;
            var actual = string.Join(" ｜ ", TestLog.Speaks);
            Eq(actual, expected);
            return (expected, actual);
        });

        RunCase("D02", "焦点已切到B、详情仍属于A：舍弃旧详情，按当前B的背包允许报可升阶", "葫芦格 [A:2001/11, B:2101/12]；聚焦 B；Detail 仍是 A(CostNotEnough, 落伽香藤不足)；Bag uid12=true", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            w.AddHulu(2101, "青葫芦", 2102, (3002, 2));
            w.AddHulu(2102, "青葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 11), new DSRoleEquip(2101, 12));
            page.DataStore.GourdDetail = GourdDetail(2001, 11, "CostNotEnough", Cost(3001, 3, 1, false));
            w.Bag.HuluByUid = uid => uid == 12;

            var (original, merged) = AnnounceFocus(widgets[1], 1);
            Require(original == "青葫芦，1行2格，共4格", "B 原文本: " + original);
            const string expected = "青葫芦，1行2格，共4格，可升阶";
            Eq(merged, expected);
            No(merged, "材料不足", "旧详情A的材料不足污染了B");
            No(merged, "落伽香藤", "旧详情A的材料名污染了B");
            Eq(string.Join(" ｜ ", TestLog.Speaks), expected, "焦点链实际播报");
            return (expected, merged);
        });

        RunCase("D03", "相同物品编号、不同实例UID：旧实例详情不得用于新实例", "葫芦格 DSRoleEquip(2001,12)；Detail=ItemId2001/Uid11/StateLimit（旧实例）；Bag uid12=true", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 12));
            page.DataStore.GourdDetail = GourdDetail(2001, 11, "StateLimit", Cost(3001, 3, 1, false));
            w.Bag.HuluByUid = _ => true;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，可升阶";
            Eq(actual, expected);
            No(actual, "材料不足", "同编号不同 UID 的旧详情被错误采信");
            return (expected, actual);
        });

        RunCase("D04", "快速连续切换 A、B、C：B 时详情仍旧 A，C 时详情已更新", "葫芦格 [A:2001/11, B:2101/12, C:2201/13]；Detail 序列 A→仍A→C；Bag 仅 uid13=true", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddItem(3002, "火铃草", 2);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            w.AddHulu(2101, "青葫芦", 2102, (3002, 2));
            w.AddHulu(2102, "青葫芦·二阶", 0);
            w.AddHulu(2201, "紫金葫芦", 2202, (3001, 3));
            w.AddHulu(2202, "紫金葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w,
                new DSRoleEquip(2001, 11), new DSRoleEquip(2101, 12), new DSRoleEquip(2201, 13));
            page.DataStore.GourdDetail = GourdDetail(2001, 11, "CostNotEnough", Cost(3001, 3, 1, false));
            w.Bag.HuluByUid = uid => uid == 13;

            var a = AnnounceFocus(widgets[0], 1);
            const string expectedA = "老葫芦，1行1格，共4格，材料不足，落伽香藤";
            Require(a.Merged == expectedA, "A 结果: " + a.Merged);

            var b = AnnounceFocus(widgets[1], 2);
            const string expectedB = "青葫芦，1行2格，共4格，材料不足";
            Require(b.Merged == expectedB, "B 结果: " + b.Merged);
            No(b.Merged, "落伽香藤", "B 不能点名 A 的材料");

            page.DataStore.GourdDetail = GourdDetail(2201, 13, "LongPressAction", Cost(3001, 3, 3, true));
            var c = AnnounceFocus(widgets[2], 3);
            const string expectedC = "紫金葫芦，1行3格，共4格，可升阶";
            Require(c.Merged == expectedC, "C 结果: " + c.Merged);

            var expected = expectedA + " ｜ " + expectedB + " ｜ " + expectedC;
            var actual = string.Join(" ｜ ", TestLog.Speaks);
            Eq(actual, expected);
            return (expected, actual);
        });

        RunCase("D05", "空格子：保持原有“空+行列”，不追加升阶状态", "葫芦页 TileView 第1格 DSRoleEquip(0,0)；页 Detail 保留任意旧值", () =>
        {
            var w = NewWorld();
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(0, 0));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "LongPressAction");
            w.Bag.HuluByUid = _ => true;
            var (_, merged) = AnnounceFocus(widgets[0], 1);
            const string expected = "空，1行1格，共4格";
            Eq(merged, expected);
            Eq(string.Join(" ｜ ", TestLog.Speaks), expected, "焦点链实际播报");
            No(merged, "可升阶", "空格子不得追加状态");
            return (expected, merged);
        });

        RunCase("D06", "占位格子：保持原有空位播报，不追加升阶状态", "葫芦页 TileView 第1格 DataStore=FakePlaceholder；页 Detail 与背包都表现为“可升阶”也不得套用", () =>
        {
            var w = NewWorld();
            var (page, _, widgets) = HuluCells(w, new FakePlaceholder());
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "LongPressAction");
            w.Bag.HuluByUid = _ => true;
            var (_, merged) = AnnounceFocus(widgets[0], 1);
            const string expected = "空，1行1格，共4格";
            Eq(merged, expected);
            No(merged, "可升阶", "占位格不得追加状态");
            No(merged, "老葫芦", "占位格不得念无关物品");
            return (expected, merged);
        });

        RunCase("D07", "页面关闭后重新进入：关闭不出声，重开按新页面/新格子读取", "关页前 老葫芦(uid11,材料不足)；关闭 UI 后调用策略；重新 Show 一个 青葫芦(uid22,可升阶) 的新页面并聚焦", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            w.AddHulu(2101, "青葫芦", 2102, (3001, 3));
            w.AddHulu(2102, "青葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 11));
            page.DataStore.GourdDetail = GourdDetail(2001, 11, "CostNotEnough", Cost(3001, 3, 1, false));
            w.Bag.HuluByUid = uid => uid == 11;
            var before = BrewingForgeCell.Extract(widgets[0]);
            Require(before == "老葫芦，1行1格，共4格", "关页前原文本: " + before);

            w.UI.Close(page);
            GameState.SetOpen((int)EnPageID.HuluStrength, false);
            var closed = PageBrewingUpgradePolicy.AppendUpgradeStatus(widgets[0], before!);
            const string expectedClosed = "老葫芦，1行1格，共4格";
            Require(closed == expectedClosed, "关闭后仍追加了状态: " + closed);
            Require(TestLog.Speaks.Count == 0, "关闭页面本身不应产生播报");

            var (page2, _, widgets2) = HuluCells(w, new DSRoleEquip(2101, 22));
            page2.DataStore.GourdDetail = GourdDetail(2101, 22, "LongPressAction", Cost(3001, 3, 3, true));
            w.Bag.HuluByUid = uid => uid == 22;
            var reopened = AnnounceFocus(widgets2[0], 2);
            const string expectedReopened = "青葫芦，1行1格，共4格，可升阶";
            Require(reopened.Merged == expectedReopened, "重开后的结果: " + reopened.Merged);
            Require(TestLog.Speaks.SequenceEqual(new[] { expectedReopened }), "重开后焦点链播报: " + string.Join("|", TestLog.Speaks));

            var expected = $"关闭后=「{expectedClosed}」 ｜ 重开=「{expectedReopened}」";
            var actual = $"关闭后=「{closed}」 ｜ 重开=「{reopened.Merged}」";
            Eq(actual, expected);
            return (expected, actual);
        });

        RunCase("D08", "其他页面复用相同 BI_GearItem_Forge_C 控件：不追加升阶状态", "栈顶 OtherPage（非升阶页），其 DataStore.WineDetail 与网格 DS 恰好表现为可升阶；控件类名仍 BI_GearItem_Forge_C", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddWine(5001, "仙酿甲", 5002, 2, (3001, 3));
            w.AddWine(5002, "仙酿乙", 5003, 3);
            var page = new OtherPage();
            page.DataStore.WineDetail = WineDetail(5001, 0, "LongPressAction", Cost(3001, 3, 3, true));
            w.UI.Show(page);
            w.Bag.WineById = _ => true;
            // GameState 没有打开 WineStrength/HuluStrength：原提取不补行列；策略也必须因页面类型不符不追加。
            var entry = new FakeEntry { DataStore = new DSRoleWine(5001, 99) };
            var widget = new FakeEntryWidget { CurEntryItemObj = entry };
            var (original, merged) = AnnounceFocus(widget, 1);
            const string expected = "仙酿甲";
            Require(original == expected, "原焦点文本应仅为物品名: " + original);
            Eq(merged, expected);
            No(merged, "可升阶", "其他页面错误追加了升阶状态");
            Eq(string.Join(" ｜ ", TestLog.Speaks), expected, "焦点链实际播报");
            return (expected, merged);
        });

        RunCase("D09", "当前焦点数据缺失：保留原有兜底“空”，不追加状态", "葫芦页打开且背包可见；控件是没有 CurEntryItemObj 字段的 NoEntryWidget", () =>
        {
            var w = NewWorld();
            w.AddHulu(2001, "老葫芦", 2002);
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var page = new UIHuluStrength();
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "LongPressAction");
            w.UI.Show(page);
            GameState.SetOpen((int)EnPageID.HuluStrength);
            w.Bag.HuluByUid = _ => true;
            var widget = new NoEntryWidget();
            var (original, merged) = AnnounceFocus(widget, 1);
            const string expected = "空";
            Require(original == expected, "原提取兜底: " + original);
            Eq(merged, expected);
            No(merged, "可升阶", "焦点数据缺失不得追加状态");
            return (expected, merged);
        });

        RunCase("D10", "旧详情不能污染新格子：焦点回到A时详情仍是B的旧状态限制", "葫芦格 A:2001/11；Detail=ItemId2101/Uid22/StateLimit（旧详情）；Bag uid11=true；配置A可升级", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            w.AddHulu(2101, "青葫芦", 2102, (3001, 3));
            w.AddHulu(2102, "青葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 11));
            page.DataStore.GourdDetail = GourdDetail(2101, 22, "StateLimit", Cost(3001, 3, 1, false));
            w.Bag.HuluByUid = uid => uid == 11;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，可升阶";
            Eq(actual, expected);
            No(actual, "材料不足", "旧详情B的材料不足污染了A");
            return (expected, actual);
        });

        RunCase("D11", "酒品快速切换：焦点B酒品、详情仍为旧A酒品", "酒品格 DSRoleWine(5002,9002)；Detail=ItemId5001/CostNotEnough/落伽香藤不足；WineBag(5002)=true", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddWine(5001, "仙酿甲", 5002, 2, (3001, 3));
            w.AddWine(5002, "仙酿乙", 5003, 3, (3001, 3));
            w.AddWine(5003, "仙酿丙", 0, 4);
            var (page, _, widgets) = WineCells(w, new DSRoleWine(5002, 9002));
            page.DataStore.WineDetail = WineDetail(5001, 0, "CostNotEnough", Cost(3001, 3, 1, false));
            w.Bag.WineById = id => id == 5002;
            var (original, actual) = ExtractAndAppend(widgets[0]);
            Require(original == "仙酿乙，1行1格，共4格", "B 原文本: " + original);
            const string expected = "仙酿乙，1行1格，共4格，可升阶";
            Eq(actual, expected);
            No(actual, "材料不足", "旧详情A污染了酒品B");
            No(actual, "落伽香藤", "旧详情A的材料名污染了酒品B");
            return (expected, actual);
        });

        RunCase("D12", "编号已更新但 DetailActionType 还停在旧 CostNotEnough：实时背包允许优先", "葫芦格 2001/77；配置/详情 ItemId=2001、Uid=77、NextId=2002；DetailActionType=CostNotEnough（未刷新）；CheckHuluCanUpgrade(77)=true", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "CostNotEnough");
            w.Bag.HuluByUid = _ => true;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，可升阶";
            Eq(actual, expected);
            No(actual, "材料不足", "旧 DetailActionType=CostNotEnough 覆盖了实时背包允许");
            return (expected, actual);
        });

        RunCase("D13", "编号已更新但 DetailActionType 还停在旧 LongPressAction：实时背包不允许优先", "葫芦格 2001/77；配置/详情 ItemId=2001、Uid=77、NextId=2002；DetailActionType=LongPressAction（未刷新）；CheckHuluCanUpgrade(77)=false；无材料行", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "LongPressAction");
            w.Bag.HuluByUid = _ => false;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，材料不足";
            Eq(actual, expected);
            No(actual, "，可升阶", "旧 LongPressAction 覆盖了实时背包不允许");
            return (expected, actual);
        });

        RunCase("D14", "DetailActionType 还停在旧 MaxLevel 但配置确有下一阶且背包允许：按下一阶可升阶", "葫芦格 2001/77；配置 NextId=2002 且 2002 存在；DetailActionType=MaxLevel（未刷新）；CheckHuluCanUpgrade(77)=true", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "MaxLevel");
            w.Bag.HuluByUid = _ => true;
            var (_, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，可升阶";
            Eq(actual, expected);
            No(actual, "已满阶", "存在有效下一阶时不得被旧 MaxLevel 判为已满阶");
            return (expected, actual);
        });
    }
}
