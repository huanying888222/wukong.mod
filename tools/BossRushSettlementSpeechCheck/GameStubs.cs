using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using WkAccess.A11y;

public class ChangeReason
{
    public int Value { get; set; }
    public static ChangeReason UiInit => new();
}

public enum EnPageID
{
    ChapterAward = 53,
    BossRushSettlement = 92,
    Defeated = 24,
}

namespace B1UI.GSUI
{
    public class GSUIPage
    {
        public int PageID { get; set; }
        public GSUIBiProp<bool> IsShowing { get; } = new();
        public virtual B1UI.BUI_Widget? GetRootBUIWidget() => null;
    }

    public class GSUIBiProp<T>
    {
        public delegate void ValueChangedHandler(ChangeReason reason, T oldValue, T newValue);
        public event ValueChangedHandler? OnValueChanged;
        public T? Value { get; set; }
        public int SubscriberCount => OnValueChanged?.GetInvocationList().Length ?? 0;
        public void Fire(T oldValue, T newValue)
        {
            Value = newValue;
            OnValueChanged?.Invoke(new ChangeReason { Value = 1 }, oldValue, newValue);
        }
    }
}

namespace B1UI
{
    public class BUI_Widget : UnrealEngine.UMG.UWidget { }
}

namespace UnrealEngine.Runtime
{
    public class UObject
    {
        public virtual bool IsValidLowLevel() => true;
    }
}

namespace UnrealEngine.UMG
{
    public class UWidget : UnrealEngine.Runtime.UObject
    {
        public string Name = "";
        public string Text = "";
        public readonly List<UWidget> Children = new();
        public readonly Dictionary<string, UWidget> Named = new();

        public virtual string? GetText() => Text;
        public string GetFName() => Name;
        public virtual int GetChildrenCount() => 0;
        public virtual UWidget? GetChildAt(int index) => null;

        public UWidget Add(string name, string? text = null)
        {
            var w = new UWidget { Name = name, Text = text ?? "" };
            Named[name] = w;
            Children.Add(w);
            return w;
        }

        public UWidget AddWidget(UWidget w)
        {
            Named[w.Name] = w;
            Children.Add(w);
            return w;
        }
    }

    public class UTextBlock : UWidget
    {
        public override string? GetText() => Text;
    }

    public class UUserWidget : UWidget { }

    public class UPanelWidget : UWidget
    {
        public override int GetChildrenCount() => Children.Count;
        public override UWidget? GetChildAt(int index)
            => index >= 0 && index < Children.Count ? Children[index] : null;
        public override string? GetText() => null;
    }
}

public enum EChangeReason
{
    None = 0,
}

public class GSBindProp<T>
{
    public delegate void ValueChangedHandler(EChangeReason reason, T? oldValue, T? newValue);
    public event ValueChangedHandler? OnValueChanged;
    public T? Value { get; set; }
    public int SubscriberCount => OnValueChanged?.GetInvocationList().Length ?? 0;
    public void Fire(T? oldValue, T? newValue)
    {
        Value = newValue;
        OnValueChanged?.Invoke(EChangeReason.None, oldValue, newValue);
    }
}

public class GSPageOP
{
    public GSBindProp<B1UI.GSUI.GSUIPage> TopPage { get; set; } = new();
}

public static class GSG
{
    public static UIManager? UIMgr { get; set; }
    public static GSPageOP? GSPageOP { get; set; }
}

public sealed class UIManager
{
    readonly List<B1UI.GSUI.GSUIPage> _pages = new();
    B1UI.GSUI.GSUIPage? _top;
    public void Show(B1UI.GSUI.GSUIPage page)
    {
        if (!_pages.Contains(page)) _pages.Add(page);
        _top = page;
    }
    public void Close(B1UI.GSUI.GSUIPage page)
    {
        _pages.Remove(page);
        if (ReferenceEquals(_top, page)) _top = _pages.Count > 0 ? _pages[_pages.Count - 1] : null;
    }
    public void SetStackTop(B1UI.GSUI.GSUIPage? page) => _top = page;
    public void Clear() { _pages.Clear(); _top = null; }
    public List<B1UI.GSUI.GSUIPage> GetAllShowingPage() => _pages;
    public B1UI.GSUI.GSUIPage? GetStackTopUIPage() => _top;
}

namespace WkAccess.BM.UI
{
    internal static class B1WidgetResolvers
    {
        public static string? CleanRichText(string? raw)
            => string.IsNullOrWhiteSpace(raw) ? null : raw!.Trim();
        public static string? ResolveLocKey(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            return raw switch
            {
                "debuff_a" => "禁制甲",
                "debuff_b" => "禁制乙",
                _ => raw,
            };
        }
    }

    internal static class WidgetTreeDumper
    {
        public static B1UI.BUI_Widget? Dereference(B1UI.BUI_Widget? w) => w;
        public static UnrealEngine.UMG.UWidget? Dereference(UnrealEngine.UMG.UWidget? w) => w;

        public static UnrealEngine.UMG.UWidget? FindChildByName(UnrealEngine.UMG.UWidget? root, string name)
        {
            if (root == null) return null;
            if (root.Name == name) return root;
            if (root.Named.TryGetValue(name, out var hit)) return hit;
            foreach (var c in root.Children)
            {
                var deep = FindChildByName(c, name);
                if (deep != null) return deep;
            }
            return null;
        }

        public static void ResetForTest() { }
    }

    internal static class GSUIUtil
    {
        public static UnrealEngine.UMG.UWidget? FindChildWidget(UnrealEngine.UMG.UUserWidget widget, string name)
        {
            if (widget.Named.TryGetValue(name, out var hit)) return hit;
            return WidgetTreeDumper.FindChildByName(widget, name);
        }
    }
}

namespace CommB1
{
    public sealed class AwardList
    {
        public List<ResB1.ItemOne> Awards { get; set; } = new();
    }
}

namespace ResB1
{
    public sealed class ItemOne
    {
        public int Id;
        public int Num;
        public ItemOne(int id, int num) { Id = id; Num = num; }
    }
}

public static class BagItemTracker
{
    public static readonly Dictionary<int, string> Items = new()
    {
        [1001] = "灵蕴",
        [2001] = "定身法",
        [3001] = "辟火罩",
        [4001] = "幽魂",
        [5001] = "虹霓云绦",
    };

    public static string? ResolveItemName(int id) => Items.TryGetValue(id, out var n) ? n : null;
    public static string? ResolveEquipName(int id) => Items.TryGetValue(id, out var n) ? n : null;
    public static string? ResolveSoulSkillName(int id) => Items.TryGetValue(id, out var n) ? n : null;
}

public sealed class BossRushDebuffDesc
{
    public string DebuffName = "";
    public BossRushDebuffDesc(string name) { DebuffName = name; }
}

public sealed class SpellDescStub
{
    public string Type = "";
}

public static class GameDBRuntime
{
    public static readonly Dictionary<int, BossRushDebuffDesc> Debuffs = new()
    {
        [1] = new BossRushDebuffDesc("debuff_a"),
        [2] = new BossRushDebuffDesc("debuff_b"),
    };
    public static readonly Dictionary<int, SpellDescStub> Spells = new()
    {
        [2001] = new SpellDescStub { Type = "QiShu" },
    };

    public static BossRushDebuffDesc? GetBossRushDebuffDesc(int id)
        => Debuffs.TryGetValue(id, out var d) ? d : null;
    public static SpellDescStub? GetSpellDesc(int id)
        => Spells.TryGetValue(id, out var s) ? s : null;

    public static void ResetForTest()
    {
        Debuffs.Clear();
        Debuffs[1] = new BossRushDebuffDesc("debuff_a");
        Debuffs[2] = new BossRushDebuffDesc("debuff_b");
    }
}

namespace WkAccess.BM.UI
{
    public sealed class UIBossRushSettlement : B1UI.GSUI.GSUIPage
    {
        public object? DataStore;
        public object? DataStoreComm;
        public object? SettlementInfoHelper;
        public UnrealEngine.UMG.UWidget? RootUserWidget;
        public UIBossRushSettlement() { PageID = (int)EnPageID.BossRushSettlement; }
        public void OnUIPageConstructImpl() { }
        public void OnUIPageDestructImpl() { }
        public void OnSettlementInitInfoChange() { }
    }
}

namespace WkAccess.A11y.UE
{
    internal static class BossRushProbePlaceholder { }
}
namespace WkAccess.BM { internal static class BossRushBmProbePlaceholder { } }
namespace WkAccess.A11yMod { internal static class BossRushModProbePlaceholder { } }
