using WkAccess.BM.UI;

namespace CraftFocusCheck;

internal static class WeaponCases
{
    static void Said(CheckList c, TestWorld w, string expected)
    {
        c.Expected = expected;
        c.Actual = w.WeaponSaid.Count == 0 ? "<静默>" : string.Join(" | ", w.WeaponSaid);
        c.Same("实际播报整句/次数", expected, c.Actual);
    }

    static WeaponStage One(TestWorld w, int id, string name)
    {
        w.AddEquip(id, name);
        var s = w.Weapon();
        s.Built();
        return s;
    }

    public static IEnumerable<TestCase> Create()
    {
        yield return new TestCase
        {
            Id = "W01", Group = "16 兵器铸造", Title = "可铸造：兵器列表/树通用选中回调，等本轮详情动作完成后只播一次",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15001, "柳木棍");
                s.ResetSelect(15001, 0, "LongPressAction", true);
                s.Candidate(15001, isBuilt: false);
                s.Selection();
                c.Same("详情动作完成前不猜", "0", w.WeaponSaid.Count.ToString());
                s.Finalize();
                c.Input = "UIWeaponBuild(IsInRole=false) 列表；选中15001，详情LongPressAction，IsUnlock=true";
                Said(c, w, "柳木棍，可铸造");
            },
        };
        yield return new TestCase
        {
            Id = "W02", Group = "16 兵器铸造", Title = "缺多种材料与灵蕴：只按原顺序去重列名称，不报差额",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15002, "铜云棒");
                w.Item(2001, "蚕丝");
                w.Item(2002, "虎筋");
                s.ResetSelect(15002, 0, "CostNotEnough", true);
                s.AddCost(2001, 3, 0, false);
                s.AddCost(1002, 2700, 100, false);
                s.AddCost(2002, 2, 2);
                s.AddCost(2001, 1, 0, false, key: true);
                s.AddCost(1002, 500, 0, false, key: true);
                s.AddCost(2002, 2, 2, key: true);
                s.Candidate(15002);
                s.Selection();
                s.Finalize();
                c.Input = "CostNotEnough；蚕丝缺/灵蕴缺/虎筋够（关键行重复）";
                Said(c, w, "铜云棒，缺少蚕丝，灵蕴");
                c.True("不报数字", !w.WeaponSaid.Single().Substring(w.WeaponSaid.Single().IndexOf("缺少", StringComparison.Ordinal)).Any(char.IsDigit));
            },
        };
        yield return new TestCase
        {
            Id = "W03", Group = "16 兵器铸造", Title = "未解锁兼缺料：只报未解锁，材料名与成本都不泄露",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15003, "兽王棍");
                w.Item(2001, "蚕丝");
                s.ResetSelect(15003, 0, "CostNotEnough", false);
                s.AddCost(2001, 3, 0, false);
                s.Candidate(15003);
                s.Selection();
                s.Finalize();
                c.Input = "IsUnlock=false；CostNotEnough；蚕丝缺";
                Said(c, w, "兽王棍，未解锁");
                c.True("无材料名", !w.WeaponSaid.Single().Contains("蚕丝"));
            },
        };
        yield return new TestCase
        {
            Id = "W04", Group = "16 兵器铸造", Title = "材料刚好够并处于长按铸造动作：报可铸造而非缺料",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15004, "金箍棒");
                w.Item(2001, "蚕丝");
                s.ResetSelect(15004, 0, "LongPressAction", true);
                s.AddCost(2001, 3, 3, true);
                s.AddCost(1002, 2700, 2700, true);
                s.Candidate(15004);
                s.Selection();
                s.Finalize();
                c.Input = "LongPressAction；蚕丝3/3；灵蕴2700/2700";
                Said(c, w, "金箍棒，可铸造");
            },
        };
        yield return new TestCase
        {
            Id = "W05", Group = "16 兵器铸造", Title = "隐藏材料行不列名，只报游戏明确给出的缺料状态",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15006, "飞龙棍");
                w.Item(2001, "蚕丝");
                w.Item(2003, "蛛丝");
                s.ResetSelect(15006, 0, "CostNotEnough", true);
                s.AddCost(2001, 3, 5, true);
                s.AddCost(2003, 9, 0, false, visible: false);
                s.Candidate(15006);
                s.Selection();
                s.Finalize();
                c.Input = "可见蚕丝够；隐藏蛛丝缺";
                Said(c, w, "飞龙棍，缺少材料");
                c.True("隐藏行不泄露", !w.WeaponSaid.Single().Contains("蛛丝"));
            },
        };
        yield return new TestCase
        {
            Id = "W06", Group = "16 兵器铸造", Title = "材料数量未知不猜名字，且仅由游戏 CostNotEnough 得通用缺料",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15007, "蟠龙棍");
                w.Item(2001, "蚕丝");
                s.ResetSelect(15007, 0, "CostNotEnough", true);
                s.AddCost(2001, 3, -1, false);
                s.Candidate(15007);
                s.Selection();
                s.Finalize();
                c.Input = "蚕丝需求3，OwnNum=-1；CostNotEnough";
                Said(c, w, "蟠龙棍，缺少材料");
                c.True("不点名蚕丝", !w.WeaponSaid.Single().Contains("蚕丝"));
            },
        };
        yield return new TestCase
        {
            Id = "W07", Group = "16 兵器铸造", Title = "界面隐藏未知材料名时不从物品ID反推；玩家已持有可见名字时照常点名",
            Body = (c, _) =>
            {
                string first;
                using (var w = new TestWorld())
                {
                    w.Item(2003, "玄铁");
                    var s1 = One(w, 15008, "方天画戟");
                    s1.ResetSelect(15008, 0, "CostNotEnough", true);
                    s1.AddCost(2003, 3, 0, false, showUnknown: false);
                    s1.Candidate(15008);
                    s1.Selection();
                    s1.Finalize();
                    first = w.WeaponSaid.Single();
                }
                c.Same("未知材料不报名字", "方天画戟，缺少材料", first);

                string second;
                using (var w2 = new TestWorld())
                {
                    w2.Item(2003, "玄铁");
                    var s2 = One(w2, 15009, "方天画戟");
                    s2.ResetSelect(15009, 0, "CostNotEnough", true);
                    s2.AddCost(2003, 3, 1, false, showUnknown: false);
                    s2.Candidate(15009);
                    s2.Selection();
                    s2.Finalize();
                    second = w2.WeaponSaid.Single();
                }
                c.Input = "同一可见行 IsShowUnkownItem=false：OwnNum=0 vs OwnNum=1";
                c.Expected = "未知材料不报名字；已持有的玄铁不足则报缺少玄铁";
                c.Actual = first + " | " + second;
                c.Same("已持有可见", "方天画戟，缺少玄铁", second);
            },
        };
        yield return new TestCase
        {
            Id = "W08", Group = "16 兵器铸造", Title = "动作完成后材料仍报够、但动作不是LongPressAction：不凭‘没缺料’猜可铸造",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15010, "混铁棍");
                w.Item(2001, "蚕丝");
                s.ResetSelect(15010, 0, "NeedPrefix", true);
                s.AddCost(2001, 3, 9, true);
                s.Candidate(15010);
                s.Selection();
                s.Finalize();
                c.Input = "DetailActionType=NeedPrefix；材料够；未持有目标";
                Said(c, w, "混铁棍");
                c.True("没有可铸造", !w.WeaponSaid.Single().Contains("可铸造"));
            },
        };
        yield return new TestCase
        {
            Id = "W09", Group = "16 兵器铸造", Title = "已拥有武器的动作 Owned：保留原名，不报可铸造也不报缺料",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15011, "已拥有棍");
                w.Item(2001, "蚕丝");
                s.ResetSelect(15011, 555, "Owned", true);
                s.AddCost(2001, 3, 3, true);
                s.Candidate(15011, curUid: 555, isBuilt: true);
                s.Selection();
                s.Finalize();
                c.Input = "IsBuild=true UID555；详情UID555；DetailActionType=Owned";
                Said(c, w, "已拥有棍");
            },
        };
        yield return new TestCase
        {
            Id = "W10", Group = "16 兵器铸造", Title = "解锁字段读不到：保留原名一次，不猜未解锁/可铸造",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15012, "空读棍");
                s.ResetSelect(15012, 0, "LongPressAction", null);
                s.Candidate(15012);
                s.Selection();
                s.Finalize();
                c.Input = "IsUnlock=null；LongPressAction";
                Said(c, w, "空读棍");
            },
        };
        yield return new TestCase
        {
            Id = "W11", Group = "16 兵器铸造", Title = "身上参照件的锁/缺料/动作不参与候选，参照详情刷新不播",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15013, "候选棍");
                w.Item(2001, "蚕丝");
                s.ResetSelect(15013, 0, "LongPressAction", true);
                s.ResetCompare(15999, 888, "CostNotEnough", false);
                s.Compare.CostItemList.ValueList.Add(new DSCostItem
                {
                    ItemId = new GSUIBiProp<int>(2001),
                    CostNum = new GSUIBiProp<int>(9),
                    OwnNum = new GSUIBiProp<int>(0),
                    IsEnough = new GSUIBiProp<bool>(false),
                });
                s.Candidate(15013);
                s.Selection();
                TestHooks.WeaponDetailUpdated(s.Compare);
                c.Same("参照完成通知不完成候选", "0", w.WeaponSaid.Count.ToString());
                s.Finalize();
                c.Input = "Select=候选棍/LongPressAction；Compare=15999/CostNotEnough/locked/蚕丝缺";
                Said(c, w, "候选棍，可铸造");
            },
        };
        yield return new TestCase
        {
            Id = "W12", Group = "16 兵器铸造", Title = "快速 A→B：A 只选中未完成就被 B 取代，最终只播 B 一次",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(15101, "旧棍");
                w.AddEquip(15102, "新棍");
                var s = w.Weapon();
                s.Built();
                s.ResetSelect(15101, 0, "LongPressAction", true);
                s.Candidate(15101);
                s.Selection();
                c.Same("A等待中静默", "0", w.WeaponSaid.Count.ToString());
                s.ResetSelect(15102, 0, "CostNotEnough", true);
                s.Candidate(15102);
                s.Selection();
                c.Same("B已取代A仍静默", "0", w.WeaponSaid.Count.ToString());
                s.Finalize();
                c.Input = "A选中后未收到完成回调；立刻选中B（缺料）再收到一次本轮详情完成";
                Said(c, w, "新棍，缺少材料");
                c.True("迟到的A不播", !w.WeaponSaid.Single().Contains("旧棍"));
            },
        };
        yield return new TestCase
        {
            Id = "W13", Group = "16 兵器铸造", Title = "B 的编号已到但动作/材料仍是 A 的旧值：完成前保持原名不附加，刷新后只报 B 的结果",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15110, "新棍");
                w.Item(2001, "旧材料");
                s.ResetSelect(15110, 0, "CostNotEnough", true);
                s.AddCost(2001, 4, 0, false);
                s.Candidate(15110);
                s.Selection();
                c.Same("详情完成前没有播旧缺料", "0", w.WeaponSaid.Count.ToString());
                s.ResetSelect(15110, 0, "LongPressAction", true);
                s.AddCost(2001, 4, 4, true);
                s.Finalize();
                c.Input = "身份已是B，动作/材料仍旧 CostNotEnough/旧材料；随后刷新为LongPressAction并刚好够";
                Said(c, w, "新棍，可铸造");
                c.True("没有旧材料名", !w.WeaponSaid.Single().Contains("旧材料"));
            },
        };
        yield return new TestCase
        {
            Id = "W14", Group = "16 兵器铸造", Title = "实例 UID 对不上：即便 ID/当前选择相同也不播；实例对齐并完成才播",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15120, "同名棍");
                s.ResetSelect(15120, 556, "LongPressAction", true);
                s.Candidate(15120, curUid: 555, isBuilt: true);
                s.Selection();
                s.Finalize();
                c.Same("实例不一致静默", "0", w.WeaponSaid.Count.ToString());
                s.ResetSelect(15120, 555, "LongPressAction", true);
                s.Finalize();
                c.Input = "已拥有同ID不同实例：候选CurEquipUid/IsBuild=555，详情Uid=556；随后详情改为555";
                Said(c, w, "同名棍，可铸造");
            },
        };
        yield return new TestCase
        {
            Id = "W15", Group = "16 兵器铸造", Title = "当前选择还在上一件：详情/候选已到也不播；当前选择对齐后才完成",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15130, "选中棍");
                s.ResetSelect(15130, 0, "LongPressAction", true);
                s.Candidate(15130, inner: true, active: false);
                s.Panel.InnerActiveItem.Value = new DSBuildEquipItem
                {
                    EquipId = new GSUIBiProp<int>(15139),
                    IsBuild = new GSUIBiProp<bool>(false),
                    CurEquipUid = new GSUIBiProp<ulong>(0),
                };
                s.Selection();
                s.Finalize();
                c.Same("当前选择是上一件时静默", "0", w.WeaponSaid.Count.ToString());
                s.Candidate(15130);
                s.Finalize();
                c.Input = "SelectEquipDetail=14130/15130+LongPressAction，但 ItemPanel.InnerActiveItem=15139；更新为15130后完成";
                Said(c, w, "选中棍，可铸造");
            },
        };
        yield return new TestCase
        {
            Id = "W16", Group = "16 兵器铸造", Title = "列表↔武器树：选中只播一次，视图提示各一次；重复完成/同ID回调不追加",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15140, "树棍");
                s.ResetSelect(15140, 0, "LongPressAction", true);
                s.Candidate(15140);
                s.Selection();
                s.Finalize();
                s.Finalize();
                s.Selection();
                s.PageType(1);
                s.PageType(1);
                s.Finalize();
                s.Selection();
                s.PageType(0);
                s.Finalize();
                c.Input = "列表选中（完成回调重复2次、同ID选中重复）→切武器树→重复树回调→返回列表";
                Said(c, w, "树棍，可铸造 | 锻造树 | 返回列表");
                c.True("完成/同ID不重复播", w.WeaponSaid.Count(x => x.Contains("树棍")) == 1);
            },
        };
        yield return new TestCase
        {
            Id = "W17", Group = "16 兵器铸造", Title = "共用 UIWeaponBuild 的纯武器更换分支：即使详情像可铸造也只播原名",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                w.AddEquip(15150, "换装棍");
                var s = w.Weapon();
                s.Ds.IsInRole = true;
                s.Built();
                w.Item(2001, "蚕丝");
                s.ResetSelect(15150, 0, "LongPressAction", true);
                s.AddCost(2001, 3, 9, true);
                s.Candidate(15150);
                s.Selection();
                s.Finalize();
                s.Finalize();
                c.Input = "DSWeaponBuild.IsInRole=true（披挂武器更换），详情IsInRole=true，动作LongPressAction、IsUnlock=true、材料够";
                Said(c, w, "换装棍");
                c.True("绝不报可铸造", !w.WeaponSaid.Any(x => x.Contains("可铸造") || x.Contains("缺少")));
            },
        };
        yield return new TestCase
        {
            Id = "W18", Group = "16 兵器铸造", Title = "N/Y原有兵器详情完整保留（同一正式GetCurrentDescription）",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15160, "金箍棒");
                w.AddEquip(15160, "金箍棒", "神珍", "攻击+10", null, "效果说明");
                s.ResetSelect(15160, 0, "LongPressAction", true);
                s.Candidate(15160);
                s.Selection();
                s.Finalize();
                var detail = WeaponBuildAnnouncer.GetCurrentDescription();
                string expected = "金箍棒。神珍。攻击+10。效果说明";
                c.Input = "焦点播报带状态后立刻走原Y详情方法（N/Y共用）";
                c.Expected = expected;
                c.Actual = detail ?? "<null>";
                c.Same("原详情不改写", expected, detail);
                c.Same("焦点仍只一次", "1", w.WeaponSaid.Count.ToString());
            },
        };
        yield return new TestCase
        {
            Id = "W19", Group = "16 兵器铸造", Title = "详情钩子未挂上时兵器页降级：立即播原名一次，不等待、不附加状态",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = One(w, 15170, "降级棍");
                s.ResetSelect(15170, 0, "LongPressAction", true);
                s.Candidate(15170);
                CraftFocus.DetailUpdatesObserved = false;
                s.Selection();
                s.Finalize();
                c.Input = "DetailUpdatesObserved=false，候选可铸造";
                Said(c, w, "降级棍");
            },
        };
    }
}
