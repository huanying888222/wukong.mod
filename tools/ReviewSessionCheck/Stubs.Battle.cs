namespace BtlB1
{
    public enum EDefeatUITriggerType { Normal, BossRush }
    public enum EDefeatUIShowType { None, Show }
}

namespace BtlShare
{
    public enum EBGUBloodBarType { EnemyBar, EliteBar, BossBar }
}

public enum EUIWordID
{
    END_LEVEL_PASS_BOSS_1 = 1236,
    BOSS_DEFEATED_COMPLETEDTXT = 2431
}

public enum EnPageID { Defeated = 24 }
public enum B1ActorTag { PlayerController }

namespace b1.EventDelDefine
{
    public delegate void Del_DefeatedStateChange(int defeatedId, BtlB1.EDefeatUITriggerType trigger);
    public delegate void Del_Void_ActorActor(AActor victim, AActor killer);
}

public sealed class AActor
{
    public bool IsDestroyed;
    public string Name = "";
    public BUC_UnitBarInfoData? Bar;
}

public sealed class BUC_UnitBarInfoData
{
    public BtlShare.EBGUBloodBarType BarType = BtlShare.EBGUBloodBarType.EnemyBar;
}

public static class BGU_DataUtil
{
    public static T? GetReadOnlyData<T>(AActor victim) where T : class => victim.Bar as T;
}

public sealed class BPS_GSEventCollection
{
    public static readonly BPS_GSEventCollection Instance = new();
    public event global::b1.EventDelDefine.Del_DefeatedStateChange? Evt_DefeatedStateChange;
    public int SubscriberCount => Evt_DefeatedStateChange?.GetInvocationList().Length ?? 0;
    public void RaiseDefeatedStateChange(int id, BtlB1.EDefeatUITriggerType trigger)
        => Evt_DefeatedStateChange?.Invoke(id, trigger);
}

public static class BPS_EventCollectionCS
{
    public static BPS_GSEventCollection? GetLocal(UObject world) => BPS_GSEventCollection.Instance;
}

public static class B1Global
{
    public static bool GIsBossRushMode;
}

public sealed class TestSlowTimeDesc
{
    public int ID = 1;
    public BtlB1.EDefeatUIShowType DefeatUIShowType = BtlB1.EDefeatUIShowType.Show;
    public int TriggerType;
    public string UnitDefeatedType = "妖王 · ";
    public int UIWordId;
}

public sealed class TestBossRushDesc
{
    public string UnitDefeatType = "连战 · ";
    public int UIwordID;
    public int ExtendID;
}

public sealed class TestUnitInfoDesc
{
    public string UnitName = "";
}

public static class BGW_GameDB
{
    public static readonly Dictionary<int, TestSlowTimeDesc> SlowTime = new();
    public static readonly Dictionary<int, TestBossRushDesc> BossRush = new();
    public static readonly Dictionary<int, TestUnitInfoDesc> Units = new();
    public static TestSlowTimeDesc? GetSlowTimeConfigDescByExtendID(int id)
        => SlowTime.TryGetValue(id, out var d) ? d : null;
    public static TestBossRushDesc? GetBossRushConfigDesc(int id)
        => BossRush.TryGetValue(id, out var d) ? d : null;
    public static TestUnitInfoDesc? GetUnitBattleInfoExtendDesc(int id)
        => Units.TryGetValue(id, out var u) ? u : null;
}

public sealed class TextValue
{
    readonly string _value;
    public TextValue(string value) { _value = value; }
    public override string ToString() => _value;
}

namespace b1.Localization
{
    public static class LocalizationExtensions
    {
        public static TextValue ToFText(this string value) => new(value);
        public static TextValue ToFTextRemoveRich(this string value) => new(value);
    }
}

public sealed class TestWordTable
{
    public readonly Dictionary<int, string> Words = new()
    {
        [(int)EUIWordID.END_LEVEL_PASS_BOSS_1] = "已击败",
        [(int)EUIWordID.BOSS_DEFEATED_COMPLETEDTXT] = "已击破"
    };
}

public static class GSB1UIUtil
{
    public static readonly TestWordTable WordTable = new();
    public static TextValue GetUIWordDescFText(EUIWordID id)
        => WordTable.Words.TryGetValue((int)id, out var s) ? new TextValue(s) : new TextValue("");
}

public static class BGW_GameDB_TestHooks
{
    public static void Reset()
    {
        BGW_GameDB.SlowTime.Clear();
        BGW_GameDB.BossRush.Clear();
        BGW_GameDB.Units.Clear();
        GSB1UIUtil.WordTable.Words.Clear();
        GSB1UIUtil.WordTable.Words[(int)EUIWordID.END_LEVEL_PASS_BOSS_1] = "已击败";
        GSB1UIUtil.WordTable.Words[(int)EUIWordID.BOSS_DEFEATED_COMPLETEDTXT] = "已击破";
        B1Global.GIsBossRushMode = false;
    }
}

public sealed class DS_IBPC_BattleMainInfoData
{
    public int ExtendID;
    public BtlB1.EDefeatUITriggerType TriggerType;
    public int GetExtendIDForDefeatedUI() => ExtendID;
    public BtlB1.EDefeatUITriggerType GetDefeatUITriggerType() => TriggerType;
}

public sealed class TestActorMgr
{
    public DS_IBPC_BattleMainInfoData? Battle;
    public T? GetBattleData<T>(B1ActorTag tag) where T : class => Battle as T;
}

public static class B1GSUIActorMgr
{
    public static readonly TestActorMgr ActorMgr = new();
    public static TestActorMgr? Get(UObject world) => ActorMgr;
}

public sealed class TestPageOp
{
    public object? FindUIPage(int pageId) => null;
}

public static class GSG
{
    public static TestPageOp? GSPageOP = new();
}

public static class GameState
{
    public static bool IsPageOpen(int page) => false;
}

namespace WkAccess.BM.Navigation
{
    public static class EnvironmentScanner
    {
        public static string ResolveUnitName(AActor victim, out object? unused)
        {
            unused = null;
            return victim.Name;
        }
    }
}

namespace WkAccess.BM.UI
{
    public static class SoundHintSpeaker
    {
        static readonly object Lock = new();
        static readonly List<string> _kills = new();
        public static void NoteKill(string name) { lock (Lock) _kills.Add(name); }
        public static string[] Kills { get { lock (Lock) return _kills.ToArray(); } }
        public static void ClearKills() { lock (Lock) _kills.Clear(); }
    }
}

namespace WkAccess.BM.Battle
{
    public static class CombatGate
    {
        public static int Notified;
        public static void NotifyUnitKilled(AActor victim) => Interlocked.Increment(ref Notified);
    }

    public static class CombatTracker
    {
        public static int Notified;
        public static void NotifyUnitKilled(AActor victim) => Interlocked.Increment(ref Notified);
    }
}
