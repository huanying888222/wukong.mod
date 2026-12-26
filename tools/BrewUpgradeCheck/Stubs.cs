using System.Collections;
using System.Collections.Generic;

namespace BrewUpgradeCheck
{
    /// <summary>离线记录：正式源码只通过既有 A11y 出口写出，这里原样收集。</summary>
    public static class TestLog
    {
        public static readonly List<string> Speaks = new();
        public static readonly List<string> Logs = new();

        public static void Reset()
        {
            Speaks.Clear();
            Logs.Clear();
        }
    }
}

namespace WkAccess.A11y
{
    public static class A11yLog
    {
        public static void Info(string message) => BrewUpgradeCheck.TestLog.Logs.Add("info: " + message);
        public static void Debug(string message) => BrewUpgradeCheck.TestLog.Logs.Add("debug: " + message);
        public static void Warning(string message) => BrewUpgradeCheck.TestLog.Logs.Add("warn: " + message);
        public static void Error(string message) => BrewUpgradeCheck.TestLog.Logs.Add("error: " + message);
    }

    /// <summary>读屏出口替身：只记录，不接真实读屏。</summary>
    public static class A11yTolk
    {
        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false)
            => BrewUpgradeCheck.TestLog.Speaks.Add(text);
    }
}

namespace WkAccess.A11y.UE
{
    internal static class Placeholder
    {
    }
}

namespace WkAccess.A11y.UI
{
    /// <summary>升阶格子有物品时不会走到整树文本兜底；空格兜底统一返回 null。</summary>
    public static class UIScreenTextProvider
    {
        public static string? FindAnyText(UnrealEngine.UMG.UUserWidget root) => null;
    }
}

namespace WkAccess.BM.Features.Page
{
    public enum PageItemFocusKind
    {
        None,
        BagItem,
        Equip,
        Talent,
        SoulSkill,
    }

    public sealed class PageRules
    {
        public static PageRules Current { get; } = new();
        public ItemFocusRules Items { get; } = new();
    }

    public sealed class ItemFocusRules
    {
        public PageItemFocusKind Classify(string? typeName, Func<bool> hasEquip, Func<bool> hasSoul, Func<bool> hasItem)
        {
            if (typeName is "DSRoleSoulSkill" || (!hasEquip() && hasSoul())) return PageItemFocusKind.SoulSkill;
            if (typeName is "DSRoleEquip" or "DSEquipSlot" or "DSAccessoryProp" || hasEquip()) return PageItemFocusKind.Equip;
            if (typeName is "DSRoleItem" or "DSShortcutItem" || hasItem()) return PageItemFocusKind.BagItem;
            return PageItemFocusKind.None;
        }
    }
}

namespace WkAccess.BM
{
    public static class GameState
    {
        static readonly HashSet<int> OpenIds = new();
        public static void Reset() => OpenIds.Clear();
        public static void SetOpen(int id, bool open = true)
        {
            if (open) OpenIds.Add(id); else OpenIds.Remove(id);
        }
        public static bool IsPageOpen(int pageId) => OpenIds.Contains(pageId);
    }
}

namespace WkAccess.BM.UI
{
    public static class B1WidgetResolvers
    {
        public static string? ResolveEquipNameById(int equipId) => BrewWorld.Current?.EquipName(equipId);
    }

    /// <summary>BagItemTracker.Details.cs 的离线替身（名字/描述查询走测试世界）；轨迹更新本体仍用正式源码。</summary>
    public static partial class BagItemTracker
    {
        static int CurrentTalentIdOrReload() => _currentTalentId;
        public static string? ResolveItemName(int itemId) => BrewWorld.Current?.ItemName(itemId);
        public static string? ResolveEquipName(int equipId) => BrewWorld.Current?.EquipName(equipId);
        public static string? ResolveSoulSkillName(int id) => null;
        public static string? ResolveTalentName(int id) => null;
        public static string? ResolveItemDescription(int id) => BrewWorld.Current?.ItemEffect(id);
        public static string? ResolveEquipDescription(int id) => null;
        public static string? ResolveSoulSkillDescription(int id) => null;
        public static string? ResolveTalentDescription(int id) => null;
        public static string? ResolveItemEffectDesc(int id) => BrewWorld.Current?.ItemEffect(id);
        static string? AppendGourdExtras(string? text, int id) => text;
    }

    /// <summary>正式 NpcInteractAnnouncer 的文本树替身：按字段名取值。</summary>
    public static class WidgetTreeDumper
    {
        public static UWidget? Dereference(UWidget? widget) => widget;
        public static UWidget? GetWidgetTreeRoot(UUserWidget uw) => uw;
        public static UWidget? FindChildByName(UWidget? root, string name)
        {
            if (root == null) return null;
            if (root is TestRoot r && r.Fields.TryGetValue(name, out var w)) return w;
            if (root is UPanelWidget p)
            {
                for (int i = 0; i < p.GetChildrenCount(); i++)
                {
                    var found = FindChildByName(p.GetChildAt(i), name);
                    if (found != null) return found;
                }
            }
            return null;
        }
    }

    // ── UIFocusBuffer / UIFocusSpeaker 的既有协作者替身（只保留签名，不改变焦点规则本身）──
    public static class BagTabAnnouncer
    {
        public static bool NotifyFocusEnter(string className) => false;
    }
    public static class BagSubTabAnnouncer
    {
        public static bool NotifyFocusEnter(string className) => false;
    }
    public static class PlayerAttrMenu
    {
        public static bool IsOpen => false;
    }
    public static class TalentEntryDedup
    {
        public static bool ShouldEat(string className, string? text) => false;
        public static void Reset() { }
    }
    public static class SliderPageDetector
    {
        public static void NotifyFocusSuppressed() { }
        public static void NotifyFocusNormal() { }
    }
    public static class ConfirmSpeaker
    {
        public static bool OnFocusButton(string text) => true;
    }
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
        public virtual object GetFName() => GetType().Name;
    }

    public class UTextBlock : UWidget
    {
        public string? Text;
        public override string? GetText() => Text;
    }

    public class UUserWidget : UWidget
    {
    }

    public class UPanelWidget : UWidget
    {
        public readonly List<UWidget> Children = new();
        public int GetChildrenCount() => Children.Count;
        public UWidget GetChildAt(int index) => Children[index];
    }
}

namespace B1UI.GSUI
{
    public class GSUIPage
    {
        public UnrealEngine.UMG.UWidget? Root;
        public virtual UnrealEngine.UMG.UWidget? GetRootBUIWidget() => Root;
    }
}

/// <summary>离线游戏页面/配置/背包替身使用的固定测试数据入口。</summary>
public static class GSG
{
    public static UIManager? UIMgr { get; set; }
    public static GamePlayer? GamePlayer { get; set; }
}

public sealed class UIManager
{
    readonly List<B1UI.GSUI.GSUIPage> _pages = new();
    public void Show(B1UI.GSUI.GSUIPage page) => _pages.Add(page);
    public void Close(B1UI.GSUI.GSUIPage page) => _pages.Remove(page);
    public void Clear() => _pages.Clear();
    public IReadOnlyList<B1UI.GSUI.GSUIPage>? GetAllShowingPage() => _pages;
    public B1UI.GSUI.GSUIPage? GetStackTopUIPage() => _pages.Count == 0 ? null : _pages[_pages.Count - 1];
}

public sealed class GamePlayer
{
    public PlayerBag? BagHelper { get; set; }
}

/// <summary>CommB1.PlayerBag 的替身。lambda 为 null 时按“对象存在但该查询抛异常”处理，返回 nullable 由正式读取器捕获。</summary>
public sealed class PlayerBag
{
    public readonly Dictionary<ulong,int> EquipIds = new();
    public int GetEquipIdByUid(ulong uid) => EquipIds.TryGetValue(uid, out var id) ? id : -1;
    public Func<ulong, bool>? HuluByUid;
    public Func<int, bool>? HuluById;
    public Func<int, bool>? WineById;
    public Func<int, bool>? ItemExists;

    public bool CheckHuluCanUpgrade(ulong uid)
    {
        if (HuluByUid == null) throw new InvalidOperationException("bag hulu(uid) unavailable");
        return HuluByUid(uid);
    }

    public bool CheckHuluCanUpgrade(int huluId)
    {
        if (HuluById == null) throw new InvalidOperationException("bag hulu(id) unavailable");
        return HuluById(huluId);
    }

    public bool CheckWineCanUpgrade(int wineId)
    {
        if (WineById == null) throw new InvalidOperationException("bag wine unavailable");
        return WineById(wineId);
    }

    public object? FindBagItem(int itemId)
    {
        if (ItemExists == null) return null;
        return ItemExists(itemId) ? new object() : null;
    }
}

public enum EnPageID
{
    HuluStrength = 75,
    WineStrength = 76,
    SoakingMain = 41,
}

public sealed class ItemDesc
{
    public string? Name;
    public int Quality;
    public string? EffectDesc;
}

public sealed class EquipDesc
{
    public string? EquipName;
}

public static class GameDBRuntime
{
    public static WineConfig? GetWineDesc(int id) => BrewWorld.Current?.GetWine(id);
    public static HuluConfig? GetHuluDesc(int id) => BrewWorld.Current?.GetHulu(id);
    public static ItemDesc? GetItemDesc(int id) => BrewWorld.Current?.GetItem(id);
    public static EquipDesc? GetEquipDesc(int id) => BrewWorld.Current?.GetEquip(id);
    public static object? GetSoulSkillDesc(int id) => null;
}
