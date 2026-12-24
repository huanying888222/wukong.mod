using WkAccess.A11y.UI;
using WkAccess.BM.Features.Page;
using WkAccess.BM.UI;

namespace PageBoundaryCheck;

public static partial class Program
{
    static void Spoken(params string[] texts)
    {
        string trace = $"发布=[{string.Join(",", TestLog.Announcements)}] 复查=[{string.Join(",", TestLog.History)}]";
        Trace(trace);
        Need(TestLog.Announcements.SequenceEqual(texts) && TestLog.History.SequenceEqual(texts), trace);
    }

    static void P21()
    {
        var a = ShowGuide(null, "甲", null);
        ActivateGuide();
        CloseGuide();
        GSG.UIMgr!.Close(a);
        var b = new UIGuidePopbox(null, "乙", null);
        UpdateGuide(b);
        Spoken("甲", "乙");
        ActivateGuide(); // 显示列表暂时为空
        GSG.UIMgr.Show(b);
        UpdateGuide(b);
        Spoken("甲", "乙");
    }

    static void P22() => Late(false);
    static void P23() => Late(true);
    static void Late(bool restart)
    {
        var a = ShowGuide(null, "甲", null);
        ActivateGuide();
        if (restart)
        {
            GuidePopboxSpeaker.Stop();
            GuidePopboxSpeaker.Stop();
            GuidePopboxSpeaker.Start();
        }
        else CloseGuide();
        GSG.UIMgr!.Close(a);
        a.TxtGuide = "旧消息";
        UpdateGuide(a);
        Spoken("甲");
        var b = ShowGuide(null, "乙", null);
        ActivateGuide();
        Spoken("甲", "乙");
        UpdateGuide(a);
        a.TxtGuide = null;
        UpdateGuide(a);
        UpdateGuide(b);
        Spoken("甲", "乙");
    }

    static void P24()
    {
        var a = ShowGuide(null, "甲", null);
        ActivateGuide();
        var b = ShowGuide(null, "乙", null);
        ActivateGuide();
        Spoken("甲", "乙");
        a.TxtGuide = "已过期";
        UpdateGuide(a);
        UpdateGuide(b);
        Spoken("甲", "乙");
    }

    static void P25()
    {
        var a = ShowGuide(null, "甲", null);
        GSG.UIMgr!.Show(new OtherPage());
        ActivateGuide();
        Spoken("甲");
        CloseGuide();
        GuidePopboxSpeaker.NotifyPageContentUpdated(null);
        UpdateGuide(a);
        Spoken("甲");
        ActivateGuide();
        Spoken("甲", "甲");
    }

    static void CheckItem(string? name, string? detail)
    {
        var actual = BagItemTracker.ResolveCurrentName();
        var desc = BagItemTracker.ResolveCurrentDescription();
        Trace($"物品={BagItemTracker.CurrentItemId} 精魄={BagItemTracker.CurrentSoulSkillId} 名称={actual} 详情={desc}");
        Need(actual == name && desc == detail, $"焦点错误，期望 {name}/{detail} 实际 {actual}/{desc}");
    }

    static void P26()
    {
        var page = new FakeBagPage();
        var a = new FakeEntry { DataStore = new DSRoleItem(101) };
        var b = new FakeEntry { DataStore = new DSRoleItem(202) };
        page.TileView.Items.AddRange(new[] { a, b });
        GSG.UIMgr!.Show(page);
        var w = new FakeEntryWidget();
        foreach (var entry in new[] { a, b, a })
        {
            w.CurEntryItemObj = entry;
            bool first = ReferenceEquals(entry, a);
            int id = first ? 101 : 202;
            string name = first ? "甲" : "乙";
            CheckPosition(w, 1, first ? 1 : 2, 4);
            Need(UIScreenTextProvider.Extract(w) == name, "未注册条目名称错误");
            CheckItem(name, $"物品{id}");
            Need(BagItemTracker.CurrentItemId == id, "跟踪器仍是旧物品");
        }
        GSG.UIMgr.Close(page);
        BagItemTracker.Clear();
        CheckItem(null, null);
        Need(BagItemTracker.CurrentItemId == 0, "退页未清空");
    }

    static void P27()
    {
        var entry = new FakeEntry { DataStore = new DSRoleEquip(303) };
        var w = new FakeEntryWidget { CurEntryItemObj = entry };
        Need(UIScreenTextProvider.Extract(w) == "戟", "装备名称错误");
        CheckItem("戟", "装备303");
        entry.DataStore = new DSEquipSlot { SoulSkillSlot = new DSRoleSoulSkill(404) };
        UIScreenTextProvider.Extract(w);
        CheckItem("魂", "精魄404");
        entry.DataStore = null;
        BagItemTracker.UpdateFromSlot(w);
        CheckItem(null, null);
        Need(BagItemTracker.CurrentItemId == 0 && BagItemTracker.CurrentSoulSkillId == 0, "空槽保留了旧 ID");
    }

    static void P28()
    {
        var d = new Detail();
        string? Read()
        {
            var text = BagItemTracker.BuildEquipCostTextFromDetail(d);
            Trace($"现场材料={text}");
            return text;
        }
        Need(Read() == null, "空列表不应有材料");
        var row = new CostRow();
        d.CostItemList.ValueList.Add(row);
        row.ItemId.Set(101);
        Need(Read() == null, "数量未填");
        row.CostNum.Set(3);
        row.OwnNum.Set(2);
        Need(Read() == "需要：甲3个（已有2），不足", "材料晚填未读");
        row.CanVisable.Set(false);
        Need(Read() == null, "旧隐藏材料仍在");
    }

    static void P29()
    {
        foreach (var (code, expected) in new[] { (PageBuyState.SoldOut,"已售罄"), (PageBuyState.Limit,"已达购买上限"),
                (PageBuyState.Materials,"材料不足"), (PageBuyState.Other,null) })
        {
            var text = PageRules.Current.Shop.BuyHint(code);
            Trace($"{code} => {text}");
            Need(text == expected, "购买状态错误");
        }
    }

    static void P30()
    {
        GameState.Reads = 0;
        var tab = new TabPage();
        var seen = new List<string>();
        BagSubTabAnnouncer.OnAnnounce += seen.Add;
        try
        {
            BagSubTabAnnouncer.NotifyPageBuilt(tab);
            BagSubTabAnnouncer.NotifyPageBuilt(tab);
            const string item = "BI_InventoryItem_C";
            Need(!BagSubTabAnnouncer.NotifyFocusEnter(item) && GameState.Reads == 0, "未布防仍查询页面");
            tab.DataStore.WorkingTab.Set(EBagTab.Second);
            Need(seen.SequenceEqual(new[] { "分类2" }), "切分类响应次数不对");
            Need(BagSubTabAnnouncer.NotifyFocusEnter(item), "首格没被吞掉");
            Need(!BagSubTabAnnouncer.NotifyFocusEnter(item) && GameState.Reads == 1, "吞格后仍查询");
            BagSubTabAnnouncer.NotifyPageBuilt(new TabPage());
            tab.DataStore.WorkingTab.Set(EBagTab.First);
            tab.DataStore.WorkingTab.Set(EBagTab.Second);
            Need(seen.Count == 1, "旧页面回调仍生效");
            Trace($"分类={string.Join(",", seen)} 页面查询={GameState.Reads}");
        }
        finally
        {
            BagSubTabAnnouncer.Unbind();
            BagSubTabAnnouncer.OnAnnounce -= seen.Add;
        }
    }

    static void P31()
    {
        var policy = PageRules.Current.Focus;
        var start = new DateTime(2026, 1, 1);
        int queries = 0;
        bool Eat(int elapsed) => policy.ShouldEat("BI_InventoryItem_C",
            () => { queries++; return true; }, () => { queries++; return start.AddMilliseconds(elapsed); });
        Need(!Eat(0) && queries == 0, "未布防提前读了输入");
        policy.Arm(start);
        Need(Eat(600) && !Eat(600) && queries == 2, "600ms 边界或重复查询错误");
        policy.Arm(start);
        Need(!Eat(601) && queries == 4, "601ms 仍吞焦点");
        Trace($"累计页面与时钟查询={queries}");
    }

    static void P32()
    {
        var a = ShowGuide(null, "同文", null);
        ActivateGuide();
        var b = ShowGuide(null, "同文", null);
        ActivateGuide();
        a.TxtGuide = "过期";
        UpdateGuide(a);
        UpdateGuide(b);
        Spoken("同文", "同文");
    }

    static void P33()
    {
        var seen = new List<string>();
        GSUIPage Page(string name) => new() { PageID = (int)EnPageID.LearnTalent, Root = new TalentRoot(name) };
        LearnTalentAnnouncer.Stop();
        LearnTalentAnnouncer.OnDetailReady += seen.Add;
        try
        {
            var a = Page("甲");
            LearnTalentAnnouncer.NotifyPageBuilt(a);
            a.IsShowing.Set(true);
            int firstVersion = LearnTalentAnnouncer.PageVersion;
            var b = Page("乙");
            LearnTalentAnnouncer.NotifyPageBuilt(b);
            int secondVersion = LearnTalentAnnouncer.PageVersion;
            Need(secondVersion != firstVersion, "换页未作废旧详情");
            LearnTalentAnnouncer.NotifyPageTornDown(a);
            Need(LearnTalentAnnouncer.PageVersion == secondVersion, "旧销毁影响新页面");
            a.IsShowing.Set(false);
            b.IsShowing.Set(true);
            LearnTalentAnnouncer.NotifyPageBuilt(b);
            Trace("换页 " + string.Join(",", seen));
            Need(seen.SequenceEqual(new[] { "甲", "乙" }), "新天赋页丢失 " + string.Join(",", seen));
            LearnTalentAnnouncer.Stop();
            LearnTalentAnnouncer.Stop();
            var c = Page("丙");
            LearnTalentAnnouncer.NotifyPageBuilt(c);
            c.IsShowing.Set(true);
            Trace("重启 " + string.Join(",", seen));
            Need(seen.SequenceEqual(new[] { "甲", "乙", "丙" }), "重启后天赋未恢复");
        }
        finally
        {
            LearnTalentAnnouncer.OnDetailReady -= seen.Add;
            LearnTalentAnnouncer.Stop();
        }
    }
}
