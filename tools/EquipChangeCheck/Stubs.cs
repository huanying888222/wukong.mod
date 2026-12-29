using System.Collections;
using System.Collections.Generic;

namespace EquipChangeCheck
{
    /// <summary>只收集正式策略层发布/写日志的文本；不接真实读屏。</summary>
    public static class TestLog
    {
        public static readonly List<string> Speaks = new();
        public static readonly List<string> Logs = new();
        public static void Clear() { Speaks.Clear(); Logs.Clear(); }
    }

    /// <summary>离线游戏线程队列：解耦原生回调前缀与真正读穿戴/发声的时点。</summary>
    public static class TestDispatch
    {
        public static readonly Queue<Action> Pending = new();
        public static void Clear() => Pending.Clear();
        public static void Flush()
        {
            while (Pending.Count > 0) Pending.Dequeue()();
        }
    }
}

public static class FThreading
{
    public static bool Inline;
    public static void RunOnGameThread(Action action)
    {
        if (Inline) action(); else EquipChangeCheck.TestDispatch.Pending.Enqueue(action);
    }
    public static void RunOnGameThreadAsync(Action action) => RunOnGameThread(action);
}

namespace WkAccess.A11y
{
    public static class A11yLog
    {
        public static void Info(string message) => EquipChangeCheck.TestLog.Logs.Add("info: " + message);
        public static void Debug(string message) => EquipChangeCheck.TestLog.Logs.Add("debug: " + message);
        public static void Warning(string message) => EquipChangeCheck.TestLog.Logs.Add("warn: " + message);
        public static void Error(string message) => EquipChangeCheck.TestLog.Logs.Add("error: " + message);
    }
}

namespace WkAccess.BM
{
    public static class GameState
    {
        public static bool IsInGame => true;
        public static bool IsPageOpen(int id) => true;
        public static string CurrentMapName { get; set; } = "";
    }
}

namespace WkAccess.BM.UI
{
    public static class B1WidgetResolvers
    {
        public static string ResolveEquipNameById(int id) => "披挂" + id;
        public static string ResolveEquipName(int slot) => "主槽";
        public static int ParseSlotIndex(string name) => int.Parse(name.Split('_').Last());
        public static string? CleanEquipName(string? raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            return System.Text.RegularExpressions.Regex.Replace(raw!, "<[^<>]*>", "").Trim();
        }
    }
}

namespace BtlB1
{
    public enum EquipPosition
    {
        Head = 0,
        Upwear = 1,
        Arm = 2,
        Foot = 3,
        Hulu = 4,
        Weapon = 5,
        Fabao = 6,
        Accessory = 7,
        EnumMax = 8,
    }

    public sealed class FUStSuitInfo
    {
        public int TriggerNum { get; set; }
        public string SuitEffectDesc { get; set; } = "";
    }

    public sealed class FUStSuitDesc
    {
        public string SuitName { get; set; } = "";
        public List<FUStSuitInfo> SuitInfo { get; set; } = new();
    }
}

namespace b1
{
    public static class RoleAttrHelper
    {
        public static Dictionary<int, int>? CalcEquipSuitList(List<int> equipIdList)
        {
            if (global::Lab.FailSuitCalc) throw new InvalidOperationException("simulated suit calc failure");
            var counts = new Dictionary<int, int>();
            foreach (int id in equipIdList)
            {
                if (global::Lab.Equips.TryGetValue(id, out var spec) && spec.SuitId > 0)
                    counts[spec.SuitId] = counts.TryGetValue(spec.SuitId, out int n) ? n + 1 : 1;
            }
            return counts;
        }
    }

    public static class BGW_GameDB
    {
        public static BtlB1.FUStSuitDesc? GetSuitDesc(int suitId)
            => global::Lab.Suits.TryGetValue(suitId, out var suit) ? suit : null;
    }

    public static class GameDBRuntime
    {
        public static object? GetWeaponBuildDesc(int id) => null;
        public static object? GetSoulSkillDesc(int id) => id==3101 ? new() : null;
        public static EquipDescStub? GetEquipDesc(int itemId)
            => global::Lab.Equips.TryGetValue(itemId, out var spec) ? spec.Desc : null;

        public static BtlB1.EquipPosition GetEquipPosition(int itemId)
            => global::Lab.Equips.TryGetValue(itemId, out var spec) ? spec.Position : BtlB1.EquipPosition.EnumMax;
    }
}

/// <summary>物品/套装配置与玩家穿戴的离线替身。</summary>
public static class Lab
{
    public static List<string> Speaks => EquipChangeCheck.TestLog.Speaks;
    public sealed class EquipSpec
    {
        public int Id;
        public int SuitId;
        public BtlB1.EquipPosition Position;
        public EquipDescStub Desc = new();
    }
    public static readonly Dictionary<int, EquipSpec> Equips = new();
    public static readonly Dictionary<int, BtlB1.FUStSuitDesc> Suits = new();
    public static bool FailSuitCalc;

    public static void Reset()
    {
        WkAccess.A11yMod.EquipChangeAnnouncer.Stop();
        EquipChangeCheck.TestDispatch.Clear();
        EquipChangeCheck.TestLog.Clear();
        Equips.Clear();
        Suits.Clear();
        FailSuitCalc = false;
        FThreading.Inline = false;
        WeaponBuildAnnouncer.Stop();
        BagItemTracker.Tracked = 0;
        GSG.GamePlayer = null;
        GSG.UIMgr = new UIManager();
        WkAccess.BM.GameState.CurrentMapName = "m1";
    }

    public static void Suit(int id, string name, params int[] triggers)
    {
        var desc = new BtlB1.FUStSuitDesc { SuitName = name };
        foreach (int n in triggers) desc.SuitInfo.Add(new BtlB1.FUStSuitInfo { TriggerNum = n, SuitEffectDesc = "效果正文不得播出" });
        Suits[id] = desc;
    }

    public static void Equip(int id, int suitId = 0, BtlB1.EquipPosition position = BtlB1.EquipPosition.Weapon)
        => Equips[id] = new EquipSpec { Id = id, SuitId = suitId, Position = position };

    public static WornEquip Piece(int id, ulong uid) => new() { Id = id, Uid = uid };
    public static GamePlayer NewPlayer(ulong roleId)
    {
        var p = new GamePlayer { OnlineRoleId = roleId };
        GSG.GamePlayer = p;
        return p;
    }

    public static void Worn(GamePlayer p, params WornEquip[] entries)
    {
        if (p.Actor?.Wear?.EquipList == null) throw new InvalidOperationException("EquipList unavailable");
        p.Actor.Wear.EquipList.ValueList = new List<WornEquip>(entries);
    }

    public static string Shown() => EquipChangeCheck.TestLog.Speaks.Count == 0
        ? "静默"
        : string.Join(" | ", EquipChangeCheck.TestLog.Speaks);

    public static void Wear(ulong uid)
    {
        WkAccess.A11yMod.EquipChangeAnnouncer.SubmitNativeResult(false, true, WkAccess.BM.UI.EquipChangeOperation.Wear, uid);
        EquipChangeCheck.TestDispatch.Flush();
    }

    public static void UnWear(ulong uid)
    {
        WkAccess.A11yMod.EquipChangeAnnouncer.SubmitNativeResult(false, true, WkAccess.BM.UI.EquipChangeOperation.UnWear, uid);
        EquipChangeCheck.TestDispatch.Flush();
    }

    public static void QueueWear(ulong uid)
        => WkAccess.A11yMod.EquipChangeAnnouncer.SubmitNativeResult(false, true, WkAccess.BM.UI.EquipChangeOperation.Wear, uid);

    public static void QueueUnWear(ulong uid)
        => WkAccess.A11yMod.EquipChangeAnnouncer.SubmitNativeResult(false, true, WkAccess.BM.UI.EquipChangeOperation.UnWear, uid);
}

public sealed class EquipDescStub
{
    public string? EquipEffectDesc => null;
}

public sealed class WornEquip
{
    public int Id { get; set; }
    public ulong Uid { get; set; }
    public BtlB1.EquipPosition Position { get; set; }
}

public sealed class EquipListBox
{
    public List<WornEquip>? ValueList { get; set; } = new();
}

public sealed class WornAccessory
{
    public int Id { get; set; }
    public ulong Uid { get; set; }
    public int Pos { get; set; }
}

public sealed class AccessoryListBox
{
    public List<WornAccessory>? ValueList { get; set; } = new();
}

public sealed class WearAccessoryBox
{
    public AccessoryListBox? Accessorylist { get; set; } = new();
}

public sealed class WearSoulSkillBox
{
    public int SoulSkillId { get; set; }
    public ulong Uid { get; set; }
}

public sealed class WearState
{
    public EquipListBox? EquipList { get; set; } = new();
    public WearAccessoryBox? WearAccessory { get; set; } = new();
    public WearSoulSkillBox? WearSoulSkill { get; set; } = new();
}

public sealed class ActorState
{
    public WearState? Wear { get; set; } = new();
}

public sealed class GamePlayer
{
    public ActorState? Actor { get; set; } = new();
    public BagIndex BagHelper { get; } = new();
    public ulong OnlineRoleId { get; set; }
}

public static class GSG
{
    public static GamePlayer? GamePlayer { get; set; }
    public static UIManager? UIMgr { get; set; }
}

public sealed class UIManager
{
    readonly List<object> _pages = new();
    public void Show(object page) => _pages.Add(page);
    public void Close(object page) => _pages.Remove(page);
    public object? GetStackTopUIPage() => _pages.Count == 0 ? null : _pages[_pages.Count - 1];
}

// ── 正式提实物反射读取时使用的离线数据对象；类名与游戏对象一致 ──
public sealed class GSUIBiProp<T>
{
    public T Value { get; set; }
    public GSUIBiProp() { Value = default!; }
    public GSUIBiProp(T value) { Value = value; }
}

public sealed class DSEquipMain
{
    public readonly GSUIBiProp<int> EquipPageType;
    public DSEquipMain(int pageType) { EquipPageType = new(pageType); }
}

public sealed class UIEquipMain
{
    readonly object DataStore;
    public UIEquipMain(int pageType) { DataStore = new DSEquipMain(pageType); }
}

public sealed class DSRoleEquip
{
    public int EquipId { get; set; }
    public ulong Uid { get; set; }
}

public sealed class DSRoleSoulSkill
{
    public int SoulSkillId { get; set; }
    public ulong Uid { get; set; }
}

public sealed class DSAccessoryProp
{
    public int Id { get; set; }
    public ulong Uid { get; set; }
    public int Pos { get; set; }
}

public sealed class DSEquipSlot
{
    public readonly DSRoleEquip? EquipSlot;
    public readonly DSRoleSoulSkill? SoulSkillSlot;
    public DSEquipSlot(DSRoleEquip equip) { EquipSlot = equip; }
    public DSEquipSlot(DSRoleSoulSkill soul) { SoulSkillSlot = soul; }
}

public static class DSEquipBuild
{
    public static bool IsCanEquipBuild(int id, out bool max) { max=false; return false; }
}
public static class EquipBuildAnnouncer { public static void NotifyDetailUpdated(object? detail) {} }
public sealed class DSEquipDetail
{
    public void UpdateDetailActionType() {}
    public GSUIBiProp<bool> IsUnlock = new(true);
    public GSUIBiProp<string> DetailActionType = new("Owned");
    public bool IsInRole;
    public GSUIBiProp<int> GoodsId = new();
    public GSUIBiProp<int> ItemId = new();
    public GSUIBiProp<ulong> Uid = new();
}

public sealed class DSEquipDetailCompareStub
{
    public readonly DSEquipDetail SelectEquipDetail = new();
}

public sealed class DSWeaponBuild
{
    public object? ItemPanel;
    public readonly bool IsInRole;
    public readonly GSUIBiProp<int> WeaponBuildPageType;
    public readonly DSEquipDetailCompareStub EquipDetailCompare = new();
    public DSWeaponBuild(bool inRole, int pageType = 0)
    {
        EquipDetailCompare.SelectEquipDetail.IsInRole = inRole;
        IsInRole = inRole;
        WeaponBuildPageType = new(pageType);
    }
}

public sealed class UIWeaponBuild : GSUIPage
{
    void OnUIPageConstructImpl() {}
    void OnChangeSelectDetailEquipUid() {}
    void OnChangeSelectDetailEquipItemId() {}
    void OnChangeWeaponBuildPageType() {}
    readonly DSWeaponBuild DataStore;
    public UIWeaponBuild(bool inRole, int pageType = 0) { DataStore = new DSWeaponBuild(inRole, pageType); }
    public DSWeaponBuild Store => DataStore;
}

public sealed class OtherPage
{
}
