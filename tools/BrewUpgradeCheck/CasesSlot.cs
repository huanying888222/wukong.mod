namespace BrewUpgradeCheck;

public static partial class Program
{
    static void RegisterSlotCases()
    {
        Slot("A01", "酒品槽位增加：2→3", w =>
        {
            w.AddWine(5001, "仙酿甲", 5002, 2, (3001, 3));
            w.AddWine(5002, "仙酿乙", 5003, 3, (3001, 3));
            ShowWineSlotPage(w, 5001);
        }, WineOriginal, WineOriginal + "。泡酒物槽位2，升阶后3");

        Slot("A02", "酒品槽位不变：2→2，只报一次", w =>
        {
            w.AddWine(5001, "仙酿甲", 5002, 2);
            w.AddWine(5002, "仙酿乙", 5003, 2);
            ShowWineSlotPage(w, 5001);
        }, WineOriginal, WineOriginal + "。泡酒物槽位2");

        Slot("A03", "酒品槽位减少：3→2（按真实配置报）", w =>
        {
            w.AddWine(5001, "仙酿甲", 5002, 3);
            w.AddWine(5002, "仙酿乙", 5003, 2);
            ShowWineSlotPage(w, 5001);
        }, WineOriginal, WineOriginal + "。泡酒物槽位3，升阶后2");

        Slot("A04", "当前已经满阶：NextId=0，只报当前3", w =>
        {
            w.AddWine(5001, "仙酿甲", 0, 3);
            ShowWineSlotPage(w, 5001);
        }, WineOriginal, WineOriginal + "。泡酒物槽位3");

        Slot("A05", "下一阶配置缺失：只报当前2", w =>
        {
            w.AddWine(5001, "仙酿甲", 5002, 2);
            ShowWineSlotPage(w, 5001);
        }, WineOriginal, WineOriginal + "。泡酒物槽位2");

        Slot("A06", "当前配置缺失：不追加任何槽位", w =>
        {
            ShowWineSlotPage(w, 5001);
        }, WineOriginal, WineOriginal);

        Slot("A07", "真实槽位数量为零：0→2", w =>
        {
            w.AddWine(5001, "仙酿甲", 5002, 0);
            w.AddWine(5002, "仙酿乙", 5003, 2);
            ShowWineSlotPage(w, 5001);
        }, WineOriginal, WineOriginal + "。泡酒物槽位0，升阶后2");

        Slot("A08", "当前配置读取失败：不把失败报成0", w =>
        {
            w.AddWine(5001, "仙酿甲", 5002, 2);
            w.AddWine(5002, "仙酿乙", 5003, 3);
            w.ThrowWineDesc(5001);
            ShowWineSlotPage(w, 5001);
        }, WineOriginal, WineOriginal);

        Slot("A09", "葫芦升阶页不追加泡酒物槽位", w =>
        {
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var page = new UIHuluStrength();
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "CostNotEnough", Cost(3001, 3, 1, false));
            w.UI.Show(page);
            GameState.SetOpen((int)EnPageID.HuluStrength);
        }, GourdOriginal, GourdOriginal);

        Slot("A10", "泡制页面不追加泡酒物槽位", w =>
        {
            w.UI.Show(new UISoakingMain());
            GameState.SetOpen((int)EnPageID.SoakingMain);
        }, "泡制页原有详情", "泡制页原有详情");

        Slot("A11", "当前数量读取失败、下一阶可信：明确报下一阶", w =>
        {
            var cfg = w.AddWine(5001, "仙酿甲", 5002, 2);
            cfg.ThrowOnItemListCount = true;
            w.AddWine(5002, "仙酿乙", 5003, 3);
            ShowWineSlotPage(w, 5001);
        }, WineOriginal, WineOriginal + "。升阶后泡酒物槽位3");

        Slot("A12", "下一阶配置读取失败：仅报当前2", w =>
        {
            w.AddWine(5001, "仙酿甲", 5002, 2);
            w.AddWine(5002, "仙酿乙", 5003, 3);
            w.ThrowWineDesc(5002);
            ShowWineSlotPage(w, 5001);
        }, WineOriginal, WineOriginal + "。泡酒物槽位2");
    }

    static void Slot(string id, string title, Action<BrewWorld> setup, string original, string expected)
    {
        RunCase(id, title, $"栈顶 UIWineStrength/WineDetail；原详情整句=「{original}」；按 N/Y 出口把原句传入 AppendWineSlot", () =>
        {
            var world = NewWorld();
            setup(world);
            NpcInteractAnnouncer.GetCurrentDetailText(out var slots);
            var actual = WkAccess.A11yMod.Features.Page.PageBrewingUpgradePolicy.AppendWineSlot(original, slots);
            Eq(actual, expected);
            if (expected == WineOriginal || expected == GourdOriginal || expected == "泡制页原有详情")
                No(actual, "泡酒物槽位", "不应追加槽位");
            if (id == "A02")
            {
                Count(actual, "泡酒物槽位", 1, "槽位相同只应出现一次");
                No(actual, "升阶后2", "槽位相同不得重复报升阶后数量");
            }
            if (id == "A08")
            {
                No(actual, "泡酒物槽位0", "读取失败不得报成0");
                No(actual, "升阶后", "读取失败不得报下一阶");
            }
            if (id == "A07")
                Require(actual.Contains("泡酒物槽位0", StringComparison.Ordinal), "真实0必须照实播报");
            return (expected, actual);
        });
    }
}
