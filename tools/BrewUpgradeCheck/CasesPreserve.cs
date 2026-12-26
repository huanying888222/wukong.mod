using WkAccess.A11yMod.Features.Page;

namespace BrewUpgradeCheck;

public static partial class Program
{
    static void RegisterPreserveCases()
    {
        RunCase("E01", "原名称保留：焦点合句仍以物品名开头", "葫芦格 老葫芦 可升阶；原焦点文本=「老葫芦，1行1格，共4格」", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 77));
            page.DataStore.GourdDetail = GourdDetail(2001, 77, "LongPressAction", Cost(3001, 3, 3, true));
            w.Bag.HuluByUid = _ => true;
            var (original, actual) = ExtractAndAppend(widgets[0]);
            const string expected = "老葫芦，1行1格，共4格，可升阶";
            Require(original == "老葫芦，1行1格，共4格", "原焦点文本: " + original);
            Eq(actual, expected);
            Require(actual.StartsWith("老葫芦，", StringComparison.Ordinal), "物品名称丢失: " + actual);
            return (expected, actual);
        });

        RunCase("E02", "原行列保留：第2格仍报 1行2格，共4格", "葫芦格列表 [第1格, 第2格 青葫芦]；聚焦第2格可升阶", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddHulu(2001, "老葫芦", 2002, (3001, 3));
            w.AddHulu(2002, "老葫芦·二阶", 0);
            w.AddHulu(2101, "青葫芦", 2102, (3001, 3));
            w.AddHulu(2102, "青葫芦·二阶", 0);
            var (page, _, widgets) = HuluCells(w, new DSRoleEquip(2001, 11), new DSRoleEquip(2101, 12));
            page.DataStore.GourdDetail = GourdDetail(2101, 12, "LongPressAction", Cost(3001, 3, 3, true));
            w.Bag.HuluByUid = uid => uid == 12;
            var (original, actual) = ExtractAndAppend(widgets[1]);
            const string expected = "青葫芦，1行2格，共4格，可升阶";
            Require(original == "青葫芦，1行2格，共4格", "原焦点文本: " + original);
            Eq(actual, expected);
            Require(actual.Contains("1行2格，共4格", StringComparison.Ordinal), "行列丢失: " + actual);
            return (expected, actual);
        });

        RunCase("E03", "原品质保留：真实详情整句仍含 上品", "真实 NpcInteractAnnouncer.GetCurrentDetailText（Wine 详情替身：名/品质/描述/效果/材料）→ AppendWineSlot", () =>
        {
            var (_, _, original, final) = FullWineDetail();
            Require(original == WineOriginal, "修前原详情: " + original);
            Eq(final, WineFinal);
            Require(final.Contains("上品", StringComparison.Ordinal), "品质丢失: " + final);
            return (WineFinal, final);
        });

        RunCase("E04", "原有材料数量保留：仍念 需要落伽香藤，持有1，需要3，材料不足", "真实 GetCurrentDetailText 的 CostItemList 读取；在末尾追加槽位", () =>
        {
            var (_, _, original, final) = FullWineDetail();
            Require(original == WineOriginal, "修前原详情: " + original);
            Eq(final, WineFinal);
            Require(final.Contains("需要落伽香藤，持有1，需要3，材料不足", StringComparison.Ordinal), "原有材料数量/不足文本丢失: " + final);
            return (WineFinal, final);
        });

        RunCase("E05", "原升级效果保留：仍念 升级效果，效果一。效果二", "真实 ReadUpgradeEffectText 读取 EffectDescList；在末尾追加槽位", () =>
        {
            var (_, _, original, final) = FullWineDetail();
            Require(original == WineOriginal, "修前原详情: " + original);
            Eq(final, WineFinal);
            Require(final.Contains("升级效果，效果一。效果二", StringComparison.Ordinal), "升级效果丢失: " + final);
            return (WineFinal, final);
        });

        RunCase("E06", "葫芦饮数保留：真实葫芦详情仍念 饮数4，升阶后5，且不追加槽位", "真实 GetCurrentDetailText（Gourd 详情替身：名/品质/饮数/材料/描述）→ AppendWineSlot", () =>
        {
            var (_, _, original, final) = FullGourdDetail();
            Require(original == GourdOriginal, "真实葫芦原详情: " + original);
            Eq(final, GourdOriginal);
            Require(final.Contains("饮数4，升阶后5", StringComparison.Ordinal), "饮数丢失: " + final);
            No(final, "泡酒物槽位", "葫芦页不得追加泡酒物槽位");
            return (GourdOriginal, final);
        });

        RunCase("E07", "原有描述保留：真实详情仍含 此酒醇厚", "真实 GetCurrentDetailText（Wine）→ AppendWineSlot 末尾追加", () =>
        {
            var (_, _, original, final) = FullWineDetail();
            Require(original == WineOriginal, "修前原详情: " + original);
            Eq(final, WineFinal);
            Require(final.Contains("此酒醇厚", StringComparison.Ordinal), "描述丢失: " + final);
            return (WineFinal, final);
        });

        RunCase("E08", "键盘 N 详情入口保留：N→OnDescKey→SpeakCurrentItemDescription→AppendWineSlot→同一次 Speak", "静态核对 KeyBindings.cs 的 N 接线 + 真实 GetCurrentDetailText/AppendWineSlot 详情整句", () =>
        {
            var src = ReadProd("A11yMod/KeyBindings.cs");
            SourceHas(src, "KeyTable.Add(\"kb.speak.itemDesc\", \"念物品描述\", EKeys.N, OnDescKey);", "键盘 N 注册");
            SourceHas(src, "static void OnDescKey()", "OnDescKey 入口");
            SourceHas(src, "SpeakCurrentItemDescription();", "OnDescKey 共用详情方法");
            SourceHas(src, "A11yTolk.Speak(PageBrewingUpgradePolicy.AppendWineSlot(npcDetail!, wineSlots), interrupt: true);", "N/Y 共用详情出口接策略");
            Count(src, "A11yTolk.Speak(PageBrewingUpgradePolicy.AppendWineSlot(npcDetail!, wineSlots), interrupt: true);", 1, "详情出口 Speak 次数");
            var (_, _, original, final) = FullWineDetail();
            Require(original == WineOriginal, "修前原详情: " + original);
            Eq(final, WineFinal);
            return (WineFinal, final);
        });

        RunCase("E09", "手柄默认 Y→统一分发→SpeakCurrentItemDescription→AppendWineSlot→同一次 Speak", "核对默认绑定、动作分发和共用入口，回放真实详情整句", () =>
        {
            var src = ReadProd("A11yMod/KeyBindings.cs");
            var catalog = ReadProd("A11yMod/ModBindingCatalog.cs");
            var actions = ReadProd("A11yMod/BindingActions.cs");
            var start = catalog.IndexOf("Add(\"kb.speak.itemDesc\",", StringComparison.Ordinal);
            Require(start >= 0, "缺少物品详情动作");
            var end = catalog.IndexOf(");", start, StringComparison.Ordinal);
            Require(end > start, "详情绑定不完整");
            SourceHas(catalog[start..end], "defaultPad: P(\"Y\", BindingGesture.Tap)", "详情默认手柄 Y 单击");
            Require(System.Text.RegularExpressions.Regex.IsMatch(actions,
                @"case ""kb\.speak\.itemDesc"":\s*KeyBindings\.BindingSpeakCurrentItemDescription\(\);\s*return true;"),
                "详情动作必须调用共用入口并消费按键");
            SourceHas(src, "BindingSpeakCurrentItemDescription() => SpeakCurrentItemDescription();", "详情动作共用入口");
            Count(src, "Utils.RegisterGamePadBind(CSharpModBase.Input.GamePadButton.Y, SpeakCurrentItemDescription);", 0, "不得重复注册旧 Y 回调");
            SourceHas(src, "static void SpeakCurrentItemDescription()", "N/Y 共用详情方法");
            SourceHas(src, "A11yTolk.Speak(PageBrewingUpgradePolicy.AppendWineSlot(npcDetail!, wineSlots), interrupt: true);", "N/Y 共用详情出口接策略");
            Count(src, "A11yTolk.Speak(PageBrewingUpgradePolicy.AppendWineSlot(npcDetail!, wineSlots), interrupt: true);", 1, "详情出口 Speak 次数");
            var (_, _, original, final) = FullWineDetail();
            Require(original == WineOriginal, "修前原详情: " + original);
            Eq(final, WineFinal);
            return (WineFinal, final);
        });

        RunCase("E10", "焦点状态与原名称合句：只产生一次 Speak，且移动焦点不读槽位", "Wine 格 5001/9001 可升阶；走正式 UIFocusBuffer→UIFocusSpeaker，检查 TestLog.Speaks", () =>
        {
            var w = NewWorld();
            w.AddItem(3001, "落伽香藤", 3);
            w.AddWine(5001, "仙酿甲", 5002, 2, (3001, 3));
            w.AddWine(5002, "仙酿乙", 5003, 3);
            var (page, _, widgets) = WineCells(w, new DSRoleWine(5001, 9001));
            page.DataStore.WineDetail = WineDetail(5001, 0, "LongPressAction", Cost(3001, 3, 3, true));
            w.Bag.WineById = _ => true;
            var (original, merged) = AnnounceFocus(widgets[0], 1);
            const string expected = "仙酿甲，1行1格，共4格，可升阶";
            Require(original == "仙酿甲，1行1格，共4格", "原焦点文本: " + original);
            _lastExpected = expected;
            _lastActual = string.Join(" ｜ ", TestLog.Speaks);
            Require(TestLog.Speaks.Count == 1, $"焦点状态被拆成多次语音或未出声：Speaks.Count={TestLog.Speaks.Count} [{string.Join(" | ", TestLog.Speaks)}]");
            Eq(merged, expected);
            Eq(TestLog.Speaks[0], expected, "单次焦点播报");
            No(string.Join(" | ", TestLog.Speaks), "泡酒物槽位", "仅移动焦点不得自动朗读槽位");
            No(string.Join(" | ", TestLog.Speaks), "材料不足", "可升阶时不得带材料不足");
            return (expected, merged);
        });

        RunCase("E11", "N/Y 详情按需输出：一次 Speak 的整句里槽位只出现一次", "FullWineDetail 的真实详情整句 → AppendWineSlot → 模拟 KeyBindings 的这一次 A11yTolk.Speak", () =>
        {
            var (_, _, original, final) = FullWineDetail();
            Require(original == WineOriginal, "修前原详情: " + original);
            TestLog.Speaks.Clear();
            WkAccess.A11y.A11yTolk.Speak(final, interrupt: true);
            Require(TestLog.Speaks.Count == 1, "详情应只有一次 Speak: " + TestLog.Speaks.Count);
            Eq(final, WineFinal);
            Count(final, "泡酒物槽位", 1, "详情整句槽位出现次数");
            Count(final, "升阶后3", 1, "升阶后数量出现次数");
            Require(TestLog.Speaks[0] == final, "Speaks[0] 与最终整句不一致");
            return (WineFinal, final);
        });
    }
}
