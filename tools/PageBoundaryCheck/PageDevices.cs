// 游戏侧替身。条目反射、屏幕兜底、格子定位、当前对象写入、查询分派均来自正式项目。
namespace CommB1 { internal class Placeholder { } }
namespace WkAccess.A11y.UE
{
    internal static class WkUtils
    {
        public static string GetClassName(object w) => w.GetType().Name;
    }
}
public static class GSUIUtil
{
    public static UWidget? FindChildWidget(UUserWidget w, string name) => null;
}
public sealed class DSRoleItem(int id) { public int ItemId => id; }
public sealed class DSRoleEquip(int id) { public int EquipId => id; }
public sealed class DSRoleSoulSkill(int id) { public int SoulSkillId => id; }
public sealed class DSEquipSlot { public object? SoulSkillSlot; }
public sealed record Desc(string Name) { public string EquipName => Name; }
public static class GameDBRuntime
{
    public static Desc? GetEquipDesc(int n) => n == 303 ? new("戟") : null;
    public static Desc? GetSoulSkillDesc(int n) => n == 404 ? new("魂") : null;
    public static Desc? GetItemDesc(int n) => n switch { 101 => new("甲"), 202 => new("乙"), _ => null };
}
namespace WkAccess.BM.UI
{
    internal static class B1WidgetResolvers
    {
        public static string? CleanRichText(string? s) => s;
        public static string CleanEquipName(string s) => s;
    }
    public static partial class BagItemTracker
    {
        static int CurrentTalentIdOrReload() => _currentTalentId;
        public static string? ResolveItemName(int id) => GameDBRuntime.GetItemDesc(id)?.Name;
        public static string? ResolveEquipName(int id) => GameDBRuntime.GetEquipDesc(id)?.Name;
        public static string? ResolveSoulSkillName(int id) => GameDBRuntime.GetSoulSkillDesc(id)?.Name;
        public static string? ResolveTalentName(int id) => null;
        public static string? ResolveItemDescription(int id) => id > 0 ? $"物品{id}" : null;
        public static string? ResolveEquipDescription(int id) => $"装备{id}";
        public static string? ResolveSoulSkillDescription(int id) => $"精魄{id}";
        public static string? ResolveTalentDescription(int id) => null;
        static string? AppendGourdExtras(string? text, int id) => text;
    }
}
public sealed class ChangeReason
{
    public static readonly ChangeReason Test = new(), UiInit = new();
}
public enum EBagTab { None, First, Second }
public sealed class GSUIBiProp<T>(T initial)
{
    public delegate void ValueChangedHandler(ChangeReason reason, T oldValue, T newValue);
    public event ValueChangedHandler? OnValueChanged;
    public T Value { get; private set; } = initial;
    public void Set(T v)
    {
        var old = Value;
        Value = v;
        OnValueChanged?.Invoke(ChangeReason.Test, old, v);
    }
}
public static class GameState
{
    public static int Reads;
    public static bool IsPageOpen(int id) { Reads++; return id == (int)EnPageID.BagMain; }
}
internal sealed class TabStore
{
    public GSUIBiProp<EBagTab> WorkingTab = new(EBagTab.First);
}
internal sealed class TabPage { public TabStore DataStore = new(); }
internal sealed class CostRow
{
    public FakeBiProp ItemId = new(), CostNum = new(), OwnNum = new(), IsEnough = new(), CanVisable = new();
}
internal sealed class CostRows { public List<CostRow> ValueList { get; } = new(); }
internal sealed class Detail { public CostRows CostItemList = new(); }

public sealed class DSTalent { }
public sealed class DSSpell { public GSUIBiProp<int> SpellId = new(1); }
public sealed class DSLearnTalent { public GSUIBiProp<int> CurSelectedSpellId = new(0); }
public sealed class DSSpellDetail
{
    public GSUIBiProp<DSTalent> CurSelectedTalent = new(new());
    public GSUIBiProp<DSSpell> CurSelectedSpell = new(new());
}
public sealed class ShareDStoreRef<T> where T : new()
{
    static readonly ShareDStoreRef<T> Current = new();
    readonly T value = new();
    public static ShareDStoreRef<T> GetRefInstance() => Current;
    public T GetInstance() => value;
}
public sealed class TalentRoot(string text) : UWidget
{
    public override string GetText() => text;
}
public static class WidgetTreeDumper
{
    public static UWidget? FindChildByName(UWidget root, string name) => name == "TxtName" ? root : null;
    public static UWidget Dereference(UWidget w) => w;
}
namespace UnrealEngine.UMG
{
    public class UPanelWidget : UWidget
    {
        public int GetChildrenCount() => 0;
        public UWidget GetChildAt(int index) => throw new IndexOutOfRangeException();
    }
}
