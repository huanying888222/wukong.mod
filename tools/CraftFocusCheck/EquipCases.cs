using WkAccess.BM.UI;

namespace CraftFocusCheck;

internal static class EquipCases
{
    static void Said(CheckList c, TestWorld w, string expected)
    {
        c.Expected = expected;
        c.Actual = w.EquipSaid.Count == 0 ? "<静默>" : string.Join(" | ", w.EquipSaid);
        c.Same("实际播报整句/次数", expected, c.Actual);
    }

    public static IEnumerable<TestCase> Create()
    {
        yield return new TestCase
        {
            Id = "E01", Group = "16 披挂强化", Title = "可强化：先静默待详情算完，再一次播‘名称，行列，可强化’",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1101, "披金甲");
                w.Item(2001, "蚕丝");
                var s = w.Equip();
                s.ResetSelect(1101, 77, "LongPressAction", true);
                s.AddCost(2001, 3, 5);
                DSEquipBuild.CanEquipBuildResult = true;
                var cell = s.MakeCell(1101, 77);
                s.Focus(cell);
                c.Input = "格1101/UID77；当前选择同件；详情UID77；LongPressAction；丝5/3；实时可强化";
                c.Same("详情完成前不猜", "0", w.EquipSaid.Count.ToString());
                s.Finalize();
                Said(c, w, "披金甲，1行1格，共4格，可强化");
            },
        };
        yield return new TestCase
        {
            Id = "E02", Group = "16 披挂强化", Title = "未解锁兼缺料：只报未解锁，绝不泄露材料名",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1102, "镔铁甲");
                w.Item(2001, "蚕丝");
                var s = w.Equip();
                s.ResetSelect(1102, 78, "CostNotEnough", false);
                s.AddCost(2001, 3, 0);
                DSEquipBuild.CanEquipBuildResult = false;
                s.Focus(s.MakeCell(1102, 78));
                s.Finalize();
                c.Input = "IsUnlock=false；CostNotEnough；蚕丝0/3";
                Said(c, w, "镔铁甲，1行1格，共4格，未解锁");
                c.True("没有材料名", !w.EquipSaid.Single().Contains("蚕丝"));
            },
        };
        yield return new TestCase
        {
            Id = "E03", Group = "16 披挂强化", Title = "缺单种材料：只报缺少的名字，不报数量或差额",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1103, "青铜甲");
                w.Item(2001, "蚕丝");
                var s = w.Equip();
                s.ResetSelect(1103, 79, "CostNotEnough", true);
                s.AddCost(2001, 5, 2);
                DSEquipBuild.CanEquipBuildResult = false;
                s.Focus(s.MakeCell(1103, 79));
                s.Finalize();
                c.Input = "蚕丝 需要5 已有2 IsEnough=false";
                Said(c, w, "青铜甲，1行1格，共4格，缺少蚕丝");
                var suffix = w.EquipSaid.Single().Substring(w.EquipSaid.Single().IndexOf("，缺少", StringComparison.Ordinal));
                c.True("缺料状态不报数量或差额", !suffix.Any(char.IsDigit), suffix);
            },
        };
        yield return new TestCase
        {
            Id = "E04", Group = "16 披挂强化", Title = "多种缺料+灵蕴：按原顺序去重，只列名称",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1104, "百眼甲");
                w.Item(2001, "蚕丝");
                w.Item(2002, "虎筋");
                var s = w.Equip();
                s.ResetSelect(1104, 80, "CostNotEnough", true);
                s.AddCost(2001, 3, 0, false);
                s.AddCost(1002, 2700, 100, false);
                s.AddCost(2002, 2, 2);
                s.AddCost(2001, 1, 0, false, key: true);
                s.AddCost(1002, 500, 0, false, key: true);
                s.AddCost(2002, 2, 2, key: true);
                DSEquipBuild.CanEquipBuildResult = false;
                s.Focus(s.MakeCell(1104, 80));
                s.Finalize();
                c.Input = "普通行：蚕丝缺、灵蕴缺、虎筋够；关键行：蚕丝缺、灵蕴缺、虎筋够";
                Said(c, w, "百眼甲，1行1格，共4格，缺少蚕丝，灵蕴");
                c.True("虎筋不误报", !w.EquipSaid.Single().Contains("虎筋"));
            },
        };
        yield return new TestCase
        {
            Id = "E05", Group = "16 披挂强化", Title = "材料刚好够且实时可强化：报可强化，不报缺料",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1105, "定风甲");
                w.Item(2001, "蚕丝");
                var s = w.Equip();
                s.ResetSelect(1105, 81, "LongPressAction", true);
                s.AddCost(2001, 3, 3, true);
                s.AddCost(1002, 2700, 2700, true);
                DSEquipBuild.CanEquipBuildResult = true;
                s.Focus(s.MakeCell(1105, 81));
                s.Finalize();
                c.Input = "蚕丝 需要3 已有3 IsEnough=true；灵蕴刚好；LongPressAction；IsCanEquipBuild=true";
                Said(c, w, "定风甲，1行1格，共4格，可强化");
            },
        };
        yield return new TestCase
        {
            Id = "E06", Group = "16 披挂强化", Title = "隐藏行不点名；游戏仍说缺料则只报通用缺少材料",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1106, "金丝甲");
                w.Item(2001, "蚕丝");
                w.Item(2003, "蛛丝");
                var s = w.Equip();
                s.ResetSelect(1106, 82, "CostNotEnough", true);
                s.AddCost(2001, 3, 5, true);
                s.AddCost(2003, 9, 0, false, visible: false);
                DSEquipBuild.CanEquipBuildResult = false;
                s.Focus(s.MakeCell(1106, 82));
                s.Finalize();
                c.Input = "可见蚕丝够；隐藏蛛丝缺（CanVisable=false,Visable=false）";
                Said(c, w, "金丝甲，1行1格，共4格，缺少材料");
                c.True("隐藏蛛丝不泄露", !w.EquipSaid.Single().Contains("蛛丝"));
            },
        };
        yield return new TestCase
        {
            Id = "E07", Group = "16 披挂强化", Title = "持有数量未知不猜缺料名，只接受游戏的通用缺料状态",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1107, "锁子甲");
                w.Item(2001, "蚕丝");
                var s = w.Equip();
                s.ResetSelect(1107, 83, "CostNotEnough", true);
                s.AddCost(2001, 3, -1, false);
                DSEquipBuild.CanEquipBuildResult = false;
                s.Focus(s.MakeCell(1107, 83));
                s.Finalize();
                c.Input = "蚕丝行可见，需求3，OwnNum=-1（数量未知）";
                Said(c, w, "锁子甲，1行1格，共4格，缺少材料");
                c.True("不猜蚕丝", !w.EquipSaid.Single().Contains("蚕丝"));
            },
        };
        yield return new TestCase
        {
            Id = "E08", Group = "16 披挂强化", Title = "界面会把未持有材料名显示为未知时不反推泄漏",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1108, "鱼鳞甲");
                w.Item(2003, "蛛丝");
                var s = w.Equip();
                s.ResetSelect(1108, 84, "CostNotEnough", true);
                s.AddCost(2003, 3, 0, false, showUnknown: false);
                DSEquipBuild.CanEquipBuildResult = false;
                s.Focus(s.MakeCell(1108, 84));
                s.Finalize();
                c.Input = "蛛丝可见行，OwnNum=0，IsShowUnkownItem=false";
                Said(c, w, "鱼鳞甲，1行1格，共4格，缺少材料");
                c.True("未知材料名不播", !w.EquipSaid.Single().Contains("蛛丝"));
            },
        };
        yield return new TestCase
        {
            Id = "E09", Group = "16 披挂强化", Title = "同一材料已持有但不足、界面允许显示名称时照常点名",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1109, "玄铁甲");
                w.Item(2003, "玄铁");
                var s = w.Equip();
                s.ResetSelect(1109, 85, "CostNotEnough", true);
                s.AddCost(2003, 3, 1, false, showUnknown: false);
                DSEquipBuild.CanEquipBuildResult = false;
                s.Focus(s.MakeCell(1109, 85));
                s.Finalize();
                c.Input = "玄铁可见行，OwnNum=1>0，IsShowUnkownItem=false";
                Said(c, w, "玄铁甲，1行1格，共4格，缺少玄铁");
            },
        };
        yield return new TestCase
        {
            Id = "E10", Group = "16 披挂强化", Title = "动作说长按但实时检查为否：不得说可强化，也不凭无缺料推断",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1110, "彩金甲");
                var s = w.Equip();
                s.ResetSelect(1110, 86, "LongPressAction", true);
                DSEquipBuild.CanEquipBuildResult = false;
                s.Focus(s.MakeCell(1110, 86));
                s.Finalize();
                c.Input = "DetailActionType=LongPressAction；IsCanEquipBuild=false；无可见缺料行";
                Said(c, w, "彩金甲，1行1格，共4格");
            },
        };
        yield return new TestCase
        {
            Id = "E11", Group = "16 披挂强化", Title = "实时可强化检查抛异常：读不到就不猜状态",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1111, "凤翅甲");
                var s = w.Equip();
                s.ResetSelect(1111, 87, "LongPressAction", true);
                DSEquipBuild.ThrowOnCanEquipBuild = true;
                s.Focus(s.MakeCell(1111, 87));
                s.Finalize();
                c.Input = "IsCanEquipBuild 抛出 InvalidOperationException";
                Said(c, w, "凤翅甲，1行1格，共4格");
            },
        };
        yield return new TestCase
        {
            Id = "E12", Group = "16 披挂强化", Title = "动作 CostNotEnough 但实时可强化为真、列不出可信缺料名：不误报可强化",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1112, "锁金甲");
                w.Item(2001, "蚕丝");
                var s = w.Equip();
                s.ResetSelect(1112, 88, "CostNotEnough", true);
                s.AddCost(2001, 3, 5, true);
                DSEquipBuild.CanEquipBuildResult = true;
                s.Focus(s.MakeCell(1112, 88));
                s.Finalize();
                c.Input = "CostNotEnough；IsCanEquipBuild=true；可见蚕丝够";
                Said(c, w, "锁金甲，1行1格，共4格，缺少材料");
                c.True("未误报可强化", !w.EquipSaid.Single().Contains("可强化"));
            },
        };
        yield return new TestCase
        {
            Id = "E13", Group = "16 披挂强化", Title = "解锁字段读不到：保持原名，不猜未解锁也不猜可强化",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1113, "素纱甲");
                var s = w.Equip();
                s.ResetSelect(1113, 89, "LongPressAction", null);
                DSEquipBuild.CanEquipBuildResult = true;
                s.Focus(s.MakeCell(1113, 89));
                s.Finalize();
                c.Input = "IsUnlock 字段为 null；LongPressAction；IsCanEquipBuild=true";
                Said(c, w, "素纱甲，1行1格，共4格");
            },
        };
        yield return new TestCase
        {
            Id = "E14", Group = "16 披挂强化", Title = "身上参照件/参照详情绝不参与候选状态或刷新",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1114, "候选甲");
                w.Item(2001, "蚕丝");
                var s = w.Equip();
                s.ResetSelect(1114, 90, "LongPressAction", true);
                s.ResetCompare(9999, 999, "CostNotEnough", false);
                s.Compare.CostItemList.ValueList.Add(new DSCostItem
                {
                    ItemId = new GSUIBiProp<int>(2001),
                    CostNum = new GSUIBiProp<int>(9),
                    OwnNum = new GSUIBiProp<int>(0),
                    IsEnough = new GSUIBiProp<bool>(false),
                });
                DSEquipBuild.CanEquipBuildResult = true;
                var cell = s.MakeCell(1114, 90);
                TestHooks.EquipDetailUpdated(s.Compare);
                c.Same("参照详情刷新不播", "0", w.EquipSaid.Count.ToString());
                s.Focus(cell);
                s.Finalize();
                c.Input = "Select=候选甲/90/LongPressAction/unlocked；Compare=9999/999/CostNotEnough/locked/蚕丝缺";
                Said(c, w, "候选甲，1行1格，共4格，可强化");
                c.True("参照材料不泄露", !w.EquipSaid.Single().Contains("缺少"));
            },
        };
        yield return new TestCase
        {
            Id = "E15", Group = "16 披挂强化", Title = "快速 A→B：焦点已到 B、详情仍旧 A 时静默等待；迟到的 A 完成回调不能替 B 播报",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1201, "旧甲");
                w.AddEquip(1202, "新甲");
                var s = w.Equip();
                s.ResetSelect(1201, 101, "LongPressAction", true);
                DSEquipBuild.CanEquipBuildResult = true;
                var a = s.MakeCell(1201, 101);
                var b = s.MakeCell(1202, 102);
                s.Focus(a);
                s.Finalize();
                c.Same("A正常先播", "旧甲，1行1格，共4格，可强化", w.EquipSaid.LastOrDefault());

                // B 已被聚焦/选中，但 SelectEquipDetail 的编号实例还停在 A。
                s.Focus(b);
                c.Same("B详情仍A时不播A的旧状态", "1", w.EquipSaid.Count.ToString());
                // 即使这时 A 的迟到完成回调到来，也不能完成 B。
                s.Finalize();
                c.Same("迟到A完成回调被忽略", "1", w.EquipSaid.Count.ToString());

                s.ResetSelect(1202, 102, "LongPressAction", true);
                s.Finalize();
                c.Input = "A=旧甲/101 可强化；B=新甲/102，先焦点后详情，A 的迟到完成回调插入其间";
                Said(c, w, "旧甲，1行1格，共4格，可强化 | 新甲，1行2格，共4格，可强化");
            },
        };
        yield return new TestCase
        {
            Id = "E16", Group = "16 披挂强化", Title = "编号已换B但动作/材料还是A的旧值：最终详情未到不拿旧值判断",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1210, "新甲");
                w.Item(2001, "旧材料");
                var s = w.Equip();
                s.ResetSelect(1210, 110, "CostNotEnough", true);
                s.AddCost(2001, 4, 0, false);
                DSEquipBuild.CanEquipBuildResult = true;
                var cell = s.MakeCell(1210, 110);
                s.Focus(cell);
                c.Same("未收到本轮详情完成前不报旧缺料", "0", w.EquipSaid.Count.ToString());
                // 游戏的下一轮刷新替换成本轮动作与成本，随后才发 UpdateDetailActionType。
                s.ResetSelect(1210, 110, "LongPressAction", true);
                s.AddCost(2001, 4, 4, true);
                s.Finalize();
                c.Input = "B身份先到，DetailActionType/材料仍是上轮 CostNotEnough+旧材料；随后游戏刷新完成";
                Said(c, w, "新甲，1行1格，共4格，可强化");
                c.True("没有旧材料名", !w.EquipSaid.Single().Contains("旧材料"));
            },
        };
        yield return new TestCase
        {
            Id = "E17", Group = "16 披挂强化", Title = "控件复用同一位置换新物品（1.5秒内也按新ID/UID识别），两次各播一次",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1220, "前甲");
                w.AddEquip(1221, "后甲");
                var s = w.Equip();
                s.ResetSelect(1220, 201, "LongPressAction", true);
                var cell = s.MakeCell(1220, 201);
                s.Focus(cell);
                s.Finalize();
                var goods = EquipStage.Goods(cell);
                goods.EquipId = 1221;
                goods.Uid = 202;
                s.ResetSelect(1221, 202, "LongPressAction", true);
                s.Focus(cell);
                s.Finalize();
                c.Input = "同一 FakeCell/位置：前甲/201 -> 后甲/202，间隔不足1.5秒";
                Said(c, w, "前甲，1行1格，共4格，可强化 | 后甲，1行1格，共4格，可强化");
            },
        };
        yield return new TestCase
        {
            Id = "E18", Group = "16 披挂强化", Title = "同一格短窗口重复聚焦不叠加；超过1.5秒后重进才按原去重规则再播",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1230, "回纹甲");
                var s = w.Equip();
                s.ResetSelect(1230, 301, "LongPressAction", true);
                var cell = s.MakeCell(1230, 301);
                s.Focus(cell);
                s.Finalize();
                s.Focus(cell);
                s.Finalize();
                c.Same("窗口内仍只一次", "1", w.EquipSaid.Count.ToString());
                EquipStage.AdvanceClock(1500);
                s.Focus(cell);
                c.Same("窗口已过可再播（未重复其余回调）", "2", w.EquipSaid.Count.ToString());
                c.Input = "同格聚焦/完成回调重复两次；模拟时钟前进1500ms再聚焦";
                c.Expected = "两次均：回纹甲，1行1格，共4格，可强化";
                c.Actual = string.Join(" | ", w.EquipSaid);
                c.Seq("重复次数", new[]
                {
                    "回纹甲，1行1格，共4格，可强化",
                    "回纹甲，1行1格，共4格，可强化",
                }, w.EquipSaid);
            },
        };
        yield return new TestCase
        {
            Id = "E19", Group = "16 披挂强化", Title = "等待中的候选遇到空格：取消旧待播，只播当前空格；迟到回调不再补播",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1240, "待播甲");
                var s = w.Equip();
                s.ResetSelect(1240, 401, "LongPressAction", true);
                var a = s.MakeCell(1240, 401);
                s.Focus(a);
                var empty = new FakeCell { CurEntryItemObj = new FakeEntry { DataStore = null } };
                s.Tile.Items.Add(empty.CurEntryItemObj!);
                EquipBuildAnnouncer.NotifyCellFocus(empty);
                s.Finalize();
                c.Input = "A聚焦后详情未完成就移到空格（第1行第2格）";
                Said(c, w, "空，1行2格，共4格");
            },
        };
        yield return new TestCase
        {
            Id = "E20", Group = "16 披挂强化", Title = "Stop后重开新页：旧详情回调失效；通知激活后新格正常可强化",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1250, "旧页甲");
                w.AddEquip(1251, "新页甲");
                var old = w.Equip();
                old.ResetSelect(1250, 501, "LongPressAction", true);
                old.Focus(old.MakeCell(1250, 501));
                EquipBuildAnnouncer.Stop();
                var fresh = w.Equip();
                fresh.ResetSelect(1251, 502, "LongPressAction", true);
                DSEquipBuild.CanEquipBuildResult = true;
                EquipBuildAnnouncer.NotifyPageActivated(EnPageID.EquipBuild);
                var cell = fresh.MakeCell(1251, 502);
                fresh.Focus(cell);
                // 旧页上一轮详情的迟到完成通知：顶层已是新页，详情对象不是新页的候选。
                TestHooks.EquipDetailUpdated(old.Select);
                c.Same("旧回调没有补播旧页", "0", w.EquipSaid.Count.ToString());
                fresh.Finalize();
                TestHooks.EquipDetailUpdated(old.Select);
                c.Input = "旧页 pending -> Stop -> 新页/新对象 NotifyPageActivated(EquipBuild) -> 新格完成 -> 再发旧完成通知";
                Said(c, w, "新页甲，1行1格，共4格，可强化");
            },
        };
        yield return new TestCase
        {
            Id = "E21", Group = "16 披挂强化", Title = "N/Y原有披挂详情完整保留（同一正式GetCurrentDescription）",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1260, "披金甲", "仙品", "防御+10", "套装效果", "效果说明");
                w.Item(2001, "蚕丝");
                var s = w.Equip();
                s.ResetSelect(1260, 601, "LongPressAction", true);
                s.AddCost(2001, 3, 5);
                DSEquipBuild.CanEquipBuildResult = true;
                s.Focus(s.MakeCell(1260, 601));
                s.Finalize();
                var detail = EquipBuildAnnouncer.GetCurrentDescription();
                string expected = "披金甲。仙品。防御+10。套装效果。效果说明";
                c.Input = "焦点播报带状态后立刻走原Y详情方法（N/Y共用）";
                c.Expected = expected;
                c.Actual = detail ?? "<null>";
                c.Same("原详情不改写", expected, detail);
                c.Same("焦点仍只一次", "1", w.EquipSaid.Count.ToString());
            },
        };
        yield return new TestCase
        {
            Id = "E22", Group = "16 披挂强化", Title = "申猴酒/葫芦升阶与炼精页不接收披挂强化详情通知",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var detail = new DSEquipDetail();
                foreach (var page in new GSUIPage[] { new UIWineStrength(), new UIHuluStrength(), new UISoulSkillStrength() })
                {
                    GSG.UIMgr!.Top = page;
                    TestHooks.EquipDetailUpdated(detail);
                }
                GSG.UIMgr!.Top = new UIWineStrength();
                EquipBuildAnnouncer.NotifyCellFocus(new FakeCell());
                c.Input = "顶层 UIWineStrength/UIHuluStrength/UISoulSkillStrength 收到详情完成通知";
                c.Expected = "0";
                c.Actual = w.EquipSaid.Count.ToString();
                c.Same("非强化页静默", "0", w.EquipSaid.Count.ToString());
            },
        };
        yield return new TestCase
        {
            Id = "E23", Group = "16 披挂强化", Title = "详情钩子未挂上时的降级：保留原聚焦名一次，不冒险等待也不附加状态",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(1270, "降级甲");
                var s = w.Equip();
                s.ResetSelect(1270, 701, "LongPressAction", true);
                CraftFocus.DetailUpdatesObserved = false;
                s.Focus(s.MakeCell(1270, 701));
                s.Finalize();
                c.Input = "DetailUpdatesObserved=false，候选其实可强化";
                Said(c, w, "降级甲，1行1格，共4格");
            },
        };
    }
}
