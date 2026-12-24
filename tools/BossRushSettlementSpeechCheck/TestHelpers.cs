using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using WkAccess.A11y;
using WkAccess.BM.UI;
using WkAccess.A11y.BossRushProbe;
using CommB1;
using ResB1;

namespace WkAccess.A11y;

public static partial class Program
{
    const BindingFlags StaticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Action<string>? _bossObserver;
    static Action<string>? _bossBystander;
    static Action<string>? _chapterItemObserver;

    sealed class DataStoreStub
    {
        public string CurrentDisplayPageState = "Award";
        public string RealBossRushType = "Rechallenge";
        public object? BossRushBattleData;
    }

    sealed class DataStoreCommStub
    {
        public string SettlementType = "Success";
        public bool IsBetterTime;
        public bool IsBetterScore;
        public GSUIBiProp<AwardList> DisplayAwardList = new() { Value = new AwardList() };
        public void SetAwards(params (int Id, int Num)[] awards)
        {
            DisplayAwardList.Value = new AwardList { Awards = awards.Select(a => new ItemOne(a.Id, a.Num)).ToList() };
        }
    }

    sealed class BattleDataStub
    {
        public List<int> DebuffList = new();
        public object? BattleStyleInfo;
    }

    sealed class ProbeSettlementHelper
    {
        public string Level = "120", Atk = "150", MaxHp = "800", MaxStamina = "300", MaxMp = "200";
        public string TotalDamage = "22216", HighestDamage = "4567", CriticalDmg = "8900", CriticalPct = "25.7";
        public string ElemDotDmg = "1234", ElemDotPct = "5.6", TotalBeDamaged = "3456";
        public string ItemCount = "2", WineCount = "3", RollCount = "15", DefuseCount = "4", FourPeCount = "6";
        public int Spell1Id = 2001, Spell1Count = 3;
        public int Spell2Id, Spell2Count;
        public int FaBaoId = 3001, FaBaoCount = 1;
        public int SoulId = 4001, SoulCount = 2;

        public string GetLevel(out string title) { title = "等级"; return Level; }
        public string GetATK(out string title) { title = "攻击"; return Atk; }
        public string GetMaxHp(out string title) { title = "生命"; return MaxHp; }
        public string GetMaxStamina(out string title) { title = "气力"; return MaxStamina; }
        public string GetMaxMp(out string title) { title = "法力"; return MaxMp; }
        public string GetTotalDamage(out string title) { title = "累计造成伤害"; return TotalDamage; }
        public string GetHightestDamage(out string title) { title = "单次最高伤害"; return HighestDamage; }
        public string GetCriticalDmg(out string title, out string pct) { title = "暴击伤害"; pct = CriticalPct; return CriticalDmg; }
        public string GetElemDotDmg(out string title, out string pct) { title = "造成持续伤害"; pct = ElemDotPct; return ElemDotDmg; }
        public string GetTotalBeDamaged(out string title) { title = "累计承受伤害"; return TotalBeDamaged; }
        public string GetItemCount(out string title) { title = "取用丹药"; return ItemCount; }
        public string GetWineCount(out string title) { title = "饮酒"; return WineCount; }
        public string GetRollCount(out string title) { title = "闪身"; return RollCount; }
        public string GetDefuseCount(out string title) { title = "化解攻击"; return DefuseCount; }
        public string GetFourPeCount(out string title) { title = "使出四段棍"; return FourPeCount; }
        public bool GetSpellInfo1(out int id, out int count) { id = Spell1Id; count = Spell1Count; return id > 0; }
        public bool GetSpellInfo2(out int id, out int count) { id = Spell2Id; count = Spell2Count; return id > 0; }
        public bool GetSpellInfo3(out int id, out int count) { id = 0; count = 0; return false; }
        public bool GetSpellInfo4(out int id, out int count) { id = 0; count = 0; return false; }
        public bool GetFaBaoInfo(out int id, out int count) { id = FaBaoId; count = FaBaoCount; return id > 0; }
        public bool GetSoulInfo(out int id, out int count) { id = SoulId; count = SoulCount; return id > 0; }
    }

    static UUserWidget BuildRoot(
        string target = "梅山故人", string difficulty = "行者", string time = "5'38\"42",
        string itemName = "虹霓云绦", string quality = "神珍", string detail = "防御+30",
        bool statsWidgets = false)
    {
        var root = new UUserWidget { Name = "RootUserWidget" };
        root.Add("RichTxtName_Info", target);
        root.Add("TxtWinTime_Info", time);
        root.Add("TxtItemName", itemName);
        root.Add("TxtItemQuality", quality);
        root.Add("TxtItemDetail", detail);
        var diff = new UUserWidget { Name = "BI_DifficultyCore_Info" };
        diff.Add("TxtDifficultyTitle", difficulty);
        root.AddWidget(diff);
        if (statsWidgets)
        {
            var list = new UUserWidget { Name = "BI_BossRushBattleInfo_List" };
            var cells = new[]
            {
                ("BI_BRInfo_A_0", "等级", "120", ""),
                ("BI_BRInfo_B_0", "累计造成伤害", "22216", ""),
                ("BI_BRInfo_B_2", "暴击伤害", "8900", "25.7"),
            };
            foreach (var (cn, t, v, p) in cells)
            {
                var cell = new UUserWidget { Name = cn };
                cell.Add("TxtTitle", t);
                cell.Add("TxtValue", v);
                if (!string.IsNullOrEmpty(p)) cell.Add("TxtValuePercent", p);
                list.AddWidget(cell);
            }
            root.AddWidget(list);
        }
        return root;
    }

    static (UIBossRushSettlement Page, DataStoreStub Ds, DataStoreCommStub Dsc, ProbeSettlementHelper? Helper) NewBossPage(
        string mode = "Rechallenge", string settlement = "Success", string state = "Award",
        bool betterTime = false, bool betterScore = false, List<int>? debuffs = null,
        bool useHelper = true, bool statsWidgets = false,
        string target = "梅山故人", string difficulty = "行者", string time = "5'38\"42",
        string itemName = "虹霓云绦", string quality = "神珍", string detail = "防御+30")
    {
        var ds = new DataStoreStub
        {
            CurrentDisplayPageState = state,
            RealBossRushType = mode,
            BossRushBattleData = new BattleDataStub { DebuffList = debuffs ?? new List<int>() },
        };
        var dsc = new DataStoreCommStub
        {
            SettlementType = settlement,
            IsBetterTime = betterTime,
            IsBetterScore = betterScore,
        };
        dsc.SetAwards((5001, 2), (3001, 1));
        var helper = useHelper ? new ProbeSettlementHelper() : null;
        var root = BuildRoot(target, difficulty, time, itemName, quality, detail, statsWidgets);
        var page = new UIBossRushSettlement
        {
            DataStore = ds,
            DataStoreComm = dsc,
            SettlementInfoHelper = helper,
            RootUserWidget = root,
        };
        return (page, ds, dsc, helper);
    }

    static void OpenBossPage(UIBossRushSettlement page, bool activate = true)
    {
        GSG.UIMgr!.Show(page);
        if (GSG.GSPageOP?.TopPage != null) GSG.GSPageOP.TopPage.Value = page;
        BossRushSettlementAnnouncer.NotifyPageBuilt();
        if (activate) BossRushSettlementAnnouncer.NotifyPageActivated(EnPageID.BossRushSettlement);
    }

    static void CloseBossPage(UIBossRushSettlement page)
    {
        GSG.UIMgr!.Close(page);
        if (GSG.GSPageOP?.TopPage != null) GSG.GSPageOP.TopPage.Value = null;
        BossRushSettlementAnnouncer.NotifyPageTornDown();
    }

    static void Input(string detail) => Sim.Record("input", channel: "Game", detail: detail);
    static void Snapshot(string detail) => Sim.Record("snapshot", channel: "Probe", detail: detail);

    static void AttachBossObservers(bool withBystander = false)
    {
        _bossObserver = t => Sim.Record("boss-event", text: t, channel: "BossRush");
        BossRushSettlementAnnouncer.OnAnnounce += _bossObserver;
        if (withBystander)
        {
            _bossBystander = t => Sim.Record("boss-bystander", text: t, channel: "BossRush");
            BossRushSettlementAnnouncer.OnAnnounce += _bossBystander;
        }
        _chapterItemObserver = t => Sim.Record("chapter-item-event", text: t, channel: "ChapterAward");
        ChapterAwardAnnouncer.OnItemChanged += _chapterItemObserver;
    }

    static void RemoveTestObservers()
    {
        try { if (_bossObserver != null) BossRushSettlementAnnouncer.OnAnnounce -= _bossObserver; } catch { }
        try { if (_bossBystander != null) BossRushSettlementAnnouncer.OnAnnounce -= _bossBystander; } catch { }
        try { if (_chapterItemObserver != null) ChapterAwardAnnouncer.OnItemChanged -= _chapterItemObserver; } catch { }
        _bossObserver = null; _bossBystander = null; _chapterItemObserver = null;
    }

    static void WireBossRush() => ModMainBossRushSnippet.InitBossRush();
    static void UnwireBossRush() => ModMainBossRushSnippet.DeInitBossRush();
    static void WirePassiveIdle() => ModMainBossRushSnippet.InitPassiveIdle();
    static void UnwirePassiveIdle() => ModMainBossRushSnippet.DeInitPassiveIdle();

    static T BossField<T>(string name)
    {
        var f = typeof(BossRushSettlementAnnouncer).GetField(name, StaticAny);
        return f == null ? default! : (T)f.GetValue(null)!;
    }

    static void SetBossField(string name, object? value)
    {
        var f = typeof(BossRushSettlementAnnouncer).GetField(name, StaticAny);
        if (f == null) throw new CaseFailure("找不到 BossRushSettlementAnnouncer 字段 " + name);
        f.SetValue(null, value);
    }

    static void SetChapterField(string name, object? value)
    {
        var f = typeof(ChapterAwardAnnouncer).GetField(name, StaticAny);
        if (f == null) throw new CaseFailure("找不到 ChapterAwardAnnouncer 字段 " + name);
        f.SetValue(null, value);
    }

    static bool BossActive => BossField<bool>("_active");
    static bool SummarySpoken => BossField<bool>("_summarySpoken");
    static bool BattleSpoken => BossField<bool>("_battleSpoken");
    static bool BattlePending => BossField<bool>("_battlePending");
    static string LastAwardKey => BossField<string>("_lastAwardKey") ?? "";
    static Timer? BossTimer => BossField<Timer?>("_timer");

    static void WaitFor(Func<bool> cond, int timeoutMs, string what)
    {
        if (Sim.WaitFor(cond, timeoutMs)) return;
        throw new CaseFailure($"等待超时（{timeoutMs}ms）：{what}");
    }

    static List<string> PassiveQueue()
    {
        var field = typeof(PassiveSpeech).GetField("_queue", StaticAny)!;
        var sync = typeof(PassiveSpeech).GetField("_lock", StaticAny)!.GetValue(null)!;
        lock (sync)
        {
            var raw = (IEnumerable)field.GetValue(null)!;
            var result = new List<string>();
            foreach (var item in raw)
            {
                if (item == null) throw new CaseFailure("被动队列出现空项");
                if (item is string plain) { result.Add(plain); continue; }
                var textField = item.GetType().GetField("Text", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (textField == null || textField.FieldType != typeof(string))
                    throw new CaseFailure("未知的被动队列元素结构：" + item.GetType().FullName);
                result.Add((string)(textField.GetValue(item) ?? ""));
            }
            return result;
        }
    }

    static void UseTolk()
    {
        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
        A11yTolk.TolkSpeaking = false;
        A11yTolk.IsLikelySpeaking = false;
        A11yTolk.Suppressed = false;
    }

    static void UseDirect()
    {
        Sim.NvdaAvailable = true;
        Sim.DirectOn = false;
        PassiveSpeech.EnsureDirectProbe();
        WaitFor(() => Sim.DirectOn, 3000, "NVDA 直连探测通过");
    }

    static void SetDirectHandler(Func<string, DirectReply> handler) => Sim.DirectHandler = handler;

    static void WaitPassiveIdle(int timeoutMs = 3500)
    {
        WaitFor(() => !PassiveSpeech.IsSpeaking && PassiveQueue().Count == 0, timeoutMs, "被动队列念空");
        FThreading.PumpAll();
    }

    static string[] DeliveryDetails()
        => Sim.Snapshot().Where(e => (e.Kind == "direct-result" && e.Result == "Marked") || e.Kind == "tolk-receive")
            .OrderBy(e => e.Seq).Select(e => e.Kind == "tolk-receive" ? $"Tolk:{e.Text}[interrupt={e.Interrupt}]"
                : $"Direct:{e.Text}[Marked]").ToArray();

    static string[] RouteDetails()
        => Of("boss-route").OrderBy(e => e.Seq).Select(e => $"source={e.Result} text={e.Text}").ToArray();

    static string[] Timeline()
        => Sim.Snapshot()
            .Where(e => e.Kind is "input" or "snapshot" or "boss-event" or "boss-bystander" or "boss-route"
                        or "chapter-item-event" or "direct-enter" or "direct-result" or "tolk-receive"
                        or "tolk-held" or "tolk-suppressed" or "game-queued" or "game-executed")
            .OrderBy(e => e.Seq).Select(e =>
            {
                var t = e.Text.Length > 0 ? $" text={e.Text}" : "";
                var d = e.Detail.Length > 0 ? $" detail={e.Detail}" : "";
                var r = e.Result.Length > 0 ? $" result={e.Result}" : "";
                return $"{e.Seq}@{e.AtMs}ms {e.Kind}{t}{r}{d}";
            }).ToArray();

    static void CleanupCase()
    {
        try { Sim.ReleaseAllGates(); } catch { }
        try { UnwirePassiveIdle(); } catch { }
        try { UnwireBossRush(); } catch { }
        try { RemoveTestObservers(); } catch { }
        try { BossRushSettlementAnnouncer.Stop(); } catch { }
        try { ChapterAwardAnnouncer.Stop(); } catch { }
        try { PassiveSpeech.Stop(); } catch { }
        try { FThreading.PumpAll(); } catch { }
    }
}
