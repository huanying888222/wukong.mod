using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;

namespace CraftFocusCheck
{
    public static class TestLog
    {
        public static readonly List<string> Logs = new();
        public static void Reset() => Logs.Clear();
    }
}

namespace CommB1
{
    internal static class Placeholder
    {
    }
}

namespace WkAccess.A11y
{
    public static class A11yLog
    {
        public static void Info(string message) => CraftFocusCheck.TestLog.Logs.Add("info: " + message);
        public static void Debug(string message) => CraftFocusCheck.TestLog.Logs.Add("debug: " + message);
        public static void Warning(string message) => CraftFocusCheck.TestLog.Logs.Add("warn: " + message);
        public static void Error(string message) => CraftFocusCheck.TestLog.Logs.Add("error: " + message);
    }
}

namespace WkAccess.A11y.UE
{
    internal static class Placeholder
    {
    }
}

public sealed class GSUIBiProp<T>
{
    public GSUIBiProp(T value) => Value = value;
    public T Value { get; set; }
}

public sealed class GSUIBiList<T>
{
    public List<T> ValueList { get; } = new();
    public int Count => ValueList.Count;
}

public sealed class ItemDescConfig
{
    public int Id { get; set; }
    public string? Name { get; set; }
    public string? BriefDesc { get; set; }
    public string? Desc { get; set; }
    public string? EffectDesc { get; set; }
    public int Quality { get; set; } = 1;
}

public sealed class EquipDescConfig
{
    public BtlB1.EquipPosition EquipPosition;
    public int Id { get; set; }
    public string? EquipName { get; set; }
    public string? EquipEffectDesc { get; set; }
    public string? Tier { get; set; }
    public string? AttrText { get; set; }
    public string? SuitText { get; set; }
}

public enum FakeSpellType
{
    QiShu = 1,
    ShenFa = 2,
    HaoMao = 3,
    BianShen = 4,
}

public sealed class SpellDescConfig
{
    public string? Name { get; set; }
    public FakeSpellType Type { get; set; } = FakeSpellType.QiShu;
    public int IsPassive { get; set; }
    public List<float>? FloatParam { get; set; }
    public string? InputDesc { get; set; }
}

public sealed class WeaponBuildDescConfig
{
    public object? costItem_;
    public object? keyItemList_;
    public int requireWeapon_;
}

public static class GameDBRuntime
{
    public static Recipe? Recipe;
    public static Recipe? GetShopItemDesc(int id) => id == 77 ? Recipe : null;
    public static int GetItemIdByType(ResB1.ItemType t) => 1002;
    public static readonly Dictionary<int, ItemDescConfig> Items = new();
    public static readonly Dictionary<int, SpellDescConfig> Spells = new();
    public static readonly Dictionary<int, EquipDescConfig> Equips = new();
    public static readonly Dictionary<int, WeaponBuildDescConfig> WeaponBuilds = new();

    public static void ClearAll()
    {
        Items.Clear();
        Spells.Clear();
        Equips.Clear();
        WeaponBuilds.Clear();
    }

    public static ItemDescConfig? GetItemDesc(int id) => Items.TryGetValue(id, out var value) ? value : null;
    public static SpellDescConfig? GetSpellDesc(int id) => Spells.TryGetValue(id, out var value) ? value : null;
    public static EquipDescConfig? GetEquipDesc(int id) => Equips.TryGetValue(id, out var value) ? value : null;
    public static WeaponBuildDescConfig? GetWeaponBuildDesc(int id) => WeaponBuilds.TryGetValue(id, out var value) ? value : null;
}

public sealed class IntValue
{
    public int Value { get; set; }
}

public sealed class SelectedSpellRef
{
    public IntValue? SpellId { get; set; } = new();
}

public sealed class SelectedTalentRef
{
    public int TalentId { get; set; }
}

public sealed class DSSpellDetail
{
    public GSUIBiProp<SelectedSpellRef?> CurSelectedSpell { get; set; } = new(null);
    public GSUIBiProp<SelectedTalentRef?> CurSelectedTalent { get; set; } = new(null);
}

public sealed class ShareDStoreRef<T> where T : class, new()
{
    static readonly ShareDStoreRef<T> Instance = new(new T());
    readonly T _value;
    ShareDStoreRef(T value) => _value = value;
    public static ShareDStoreRef<T> GetRefInstance() => Instance;
    public T GetInstance() => _value;
}

public sealed class WornSpell
{
    public string Type { get; set; } = "";
    public int SpellId { get; set; }
}

public sealed class SpellWear
{
    public GSUIBiList<WornSpell> SpellList { get; } = new();
}

public sealed class PlayerActorStub
{
    public SpellWear Wear { get; } = new();
}

public sealed class GamePlayerStub
{
    public MaterialBag BagHelper = new();
    public PriceHelper ShopHelper = new();
    public PlayerActorStub Actor { get; } = new();
}

namespace UnrealEngine.Runtime
{
    public class UObject
    {
    }
}

namespace UnrealEngine.UMG
{
    public class UWidget : UnrealEngine.Runtime.UObject
    {
        public virtual bool IsValidLowLevel() => true;
        public virtual string? GetText() => null;
    }

    public class UTextBlock : UWidget
    {
        public string? Text;
        public override string? GetText() => Text;
    }

    public class UUserWidget : UWidget
    {
    }
}

namespace B1UI.GSUI
{
    using UnrealEngine.UMG;
    using UnrealEngine.Runtime;

    public class GSUIPage
    {
        public UWidget? Root;
        public virtual UWidget? GetRootBUIWidget() => Root;
    }

    public sealed class DSCostItem
    {
        public static CostParam DefaultParam = new();
        public GSUIBiProp<int> ItemId { get; set; } = new(0);
        public GSUIBiProp<int> CostNum { get; set; } = new(0);
        public GSUIBiProp<int> OwnNum { get; set; } = new(0);
        public GSUIBiProp<bool> IsEnough { get; set; } = new(false);
        public GSUIBiProp<bool> CanVisable { get; set; } = new(true);
        public GSUIBiProp<bool> Visable { get; set; } = new(true);
        public GSUIBiProp<bool> IsShowUnkownItem { get; set; } = new(true);
    }

    public class DSEquipDetail
    {
        public GSUIBiProp<int> GoodsId = new(0);
        public GSUIBiProp<int> ItemId = new(0);
        public GSUIBiProp<ulong> Uid = new(0UL);
        public GSUIBiProp<bool> IsUnlock = new(true);
        public GSUIBiProp<string> DetailActionType = new("Hide");
        public bool IsInRole;
        public GSUIBiList<DSCostItem> CostItemList = new();
        public GSUIBiList<DSCostItem> KeyCostItemList = new();
        public void UpdateDetailActionType() { }
    }

    public sealed class DSEquipDetailCompare
    {
        public DSEquipDetail CompareEquipDetail = new();
        public DSEquipDetail SelectEquipDetail = new();
    }

    public sealed class DSEquipBuild
    {
        public DSEquipDetailCompare EquipDetailCompare = new();
        public object? ItemPanelDS;
        public static bool CanEquipBuildResult { get; set; }
        public static bool ThrowOnCanEquipBuild { get; set; }
        public static int CanEquipBuildCalls { get; set; }
        public static bool IsCanEquipBuild(int equipId, out bool isMaxLevel)
        {
            CanEquipBuildCalls++;
            if (ThrowOnCanEquipBuild) throw new InvalidOperationException("simulated IsCanEquipBuild failure");
            isMaxLevel = false;
            return CanEquipBuildResult;
        }
    }

    public sealed class DSWeaponBuild
    {
        public bool IsInRole;
        public GSUIBiProp<int> WeaponBuildPageType = new(0);
        public DSEquipDetailCompare EquipDetailCompare = new();
        public object? ItemPanel;
    }

    public sealed class UIEquipBuild : GSUIPage
    {
        public DSEquipBuild DataStore = new();
        public object? TileView;
    }

    public sealed class UIWeaponBuild : GSUIPage
    {
        public DSWeaponBuild DataStore = new();
        public StackStub? ActiveDetailData;
        public void OnUIPageConstructImpl() { }
        public void OnChangeSelectDetailEquipUid() { }
        public void OnChangeSelectDetailEquipItemId() { }
        public void OnChangeWeaponBuildPageType() { }
    }
}

namespace WkAccess.BM.UI
{
    using System.Text.RegularExpressions;

    public static class B1WidgetResolvers
    {
        // 测试替身只模拟已文档化的清洗：去富文本标签；真实本地化/输入图标清洗不在此处验证。
        public static string? CleanEquipName(string? raw)
        {
            if (string.IsNullOrEmpty(raw) || raw!.Contains("名字名字")) return null;
            var cleaned = Regex.Replace(raw, "<[^>]+>", "");
            return cleaned.Length == 0 ? null : cleaned;
        }

        public static string? CleanRichText(string? raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            var s = Regex.Replace(raw!, "<[^<>]*>|</>", "");
            s = Regex.Replace(s, "\\{[^{}]*\\}", "");
            s = Regex.Replace(s, "\\[[^\\[\\]]*\\]", "");
            s = Regex.Replace(s, "B1[A-Za-z][A-Za-z0-9]*", "");
            s = Regex.Replace(s, "[A-Z][a-z][A-Za-z]*", "");
            s = Regex.Replace(s, "\\s+", " ").Trim();
            return s.Length == 0 ? null : s;
        }
    }

    public static class BagItemTracker
    {
        public static string? ResolveItemName(int itemId)
            => GameDBRuntime.GetItemDesc(itemId)?.Name;
        public static string? ResolveEquipName(int equipId)
            => GameDBRuntime.GetEquipDesc(equipId)?.EquipName ?? GameDBRuntime.GetItemDesc(equipId)?.Name;
        public static string? ResolveEquipAttributeText(int id) => GameDBRuntime.GetEquipDesc(id)?.AttrText;
        public static string? ResolveEquipSuitText(int id) => GameDBRuntime.GetEquipDesc(id)?.SuitText;
        public static string? BuildEquipCostTextFromDetail(object? detail) => null;
        public static string? BuildKeyCostTextFromDetail(object? detail) => null;
    }

    public static class NpcInteractAnnouncer
    {
        public static string? ResolveItemTier(int id) => GameDBRuntime.GetEquipDesc(id)?.Tier;
    }

    public static class TalentOverviewSpeaker
    {
        public static int? PeekSpent(string typeName) => null;
    }

    public static class WidgetTreeDumper
    {
        public static UnrealEngine.UMG.UWidget? FindChildByName(UnrealEngine.UMG.UWidget root, string name) => null;
    }
}

namespace HarmonyLib
{
    using System.Reflection;

    public sealed class HarmonyMethod
    {
        public MethodInfo Method { get; }
        public HarmonyMethod(MethodInfo method) => Method = method;
    }

    public sealed class RegisteredPatch
    {
        public required MethodInfo Original { get; init; }
        public MethodInfo? Postfix { get; init; }
    }

    public static class AccessTools
    {
        public static MethodInfo? Method(Type type, string name, Type[]? parameters = null)
        {
            var all = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                                      | BindingFlags.Instance | BindingFlags.Static);
            foreach (var method in all)
            {
                if (method.Name != name) continue;
                if (parameters == null) return method;
                var ps = method.GetParameters();
                if (ps.Length != parameters.Length) continue;
                bool ok = true;
                for (int i = 0; i < ps.Length; i++)
                    if (ps[i].ParameterType != parameters[i]) { ok = false; break; }
                if (ok) return method;
            }
            return null;
        }
    }

    public sealed class Harmony
    {
        public Harmony(string id) => Id = id;
        public string Id { get; }
        public readonly List<RegisteredPatch> Patches = new();
        public MethodInfo? Patch(MethodInfo original, HarmonyMethod? prefix = null,
            HarmonyMethod? postfix = null, HarmonyMethod? transpiler = null, HarmonyMethod? finalizer = null)
        {
            Patches.Add(new RegisteredPatch { Original = original, Postfix = postfix?.Method });
            return original;
        }
    }
}

public enum EnPageID
{
    WeaponBuild = 46,
    RoleWeaponBuild = 47,
    EquipBuild = 48,
}

public sealed class UIManagerStub
{
    public B1UI.GSUI.GSUIPage? Top;
    public B1UI.GSUI.GSUIPage? GetStackTopUIPage() => Top;
}

public static class GSG
{
    public static UIManagerStub? UIMgr { get; set; }
    public static GamePlayerStub? GamePlayer { get; set; }
}

// 同款 UID 和真实穿戴状态在 EquipChangeCheck 直接链接两组代码联验。
namespace WkAccess.BM.UI
{
    internal static class EquipChangeReader
    {
        internal static bool IsRoleWeaponPage(object page) => page is UIWeaponBuild w && w.DataStore.IsInRole;
        internal static ulong ReadRoleWeaponUid(object page, int id) => 0;
    }
}
namespace WkAccess.A11yMod.Features.Page
{
    internal static class EquipChangePolicy
    {
        public static string AppendWeaponSwitchStatus(object page, int id, string name) => name;
    }
}
