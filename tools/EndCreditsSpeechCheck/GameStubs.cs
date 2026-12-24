using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.A11y;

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
    public class UWidget : UnrealEngine.Runtime.UObject { }
}

public class ChangeReason
{
    public int Value { get; set; }
    public static ChangeReason UiInit => new();
}

public enum EnPageID
{
    ChapterAward = 53,
    EndCredits = 71,
    BossRushSettlement = 92,
    Defeated = 24,
}

public static class GSG
{
    public static UIManager? UIMgr { get; set; }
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
    public B1UI.GSUI.GSUIPage? GetStackTopUIPage() => _top;
    public B1UI.GSUI.GSUIPage? FindUIPage(object? world, int pageId)
        => _pages.FirstOrDefault(p => p.PageID == pageId);
}

public enum EEndCreditsType
{
    EndA,
    EndB,
}

public enum EEndingCreditsStat
{
    None,
    Playing,
    Finished,
}

public abstract class EndCreditsData { }

public sealed class EndCreditsWidgetData : EndCreditsData
{
    public string? WidgetName;
    public string? Content;
}

public sealed class EndCreditsItemData : EndCreditsData
{
    public List<EndCreditsData?>? Childs = new();
}

public sealed class PageData
{
    public List<EndCreditsData?> PageList = new();
}

public sealed class EndCreditsDataHelper
{
    readonly Dictionary<EEndCreditsType, PageData> CacheDataMap = new();
    public void Preload() { }
    public void SetEndCreditsType(EEndCreditsType type) { }
    public PageData? GetCacheData() => null;
}

public sealed class BUI_EndCreditsScroll : B1UI.BUI_Widget
{
    private PageData? AllData;
    public BUI_EndCreditsScroll(PageData? data = null) { AllData = data; }
    public void SetAllData(PageData? data) => AllData = data;
}

public class UIEndCredits : B1UI.GSUI.GSUIPage
{
    public static EndCreditsDataHelper DataHelper { get; } = new();
    public UIEndCredits() { PageID = (int)EnPageID.EndCredits; }
}

public static class GSB1UIUtil
{
    public static EEndingCreditsStat EndingStat { get; set; } = EEndingCreditsStat.Playing;
    public static EEndingCreditsStat GetEndingCreditsStat() => EndingStat;
}

namespace WkAccess.A11yMod
{
    public static class GameFrameTick
    {
        public sealed class Entry
        {
            public string Name = "";
            public int IntervalMs;
            public Action Callback = null!;
            public bool Active = true;
        }

        public static readonly List<Entry> Entries = new();
        public static int RegisterCount { get; private set; }
        public static int UnregisterCount { get; private set; }
        public static int ActiveCount => Entries.Count(e => e.Active);

        public static Entry Register(string name, int intervalMs, Action callback)
        {
            var e = new Entry { Name = name, IntervalMs = intervalMs, Callback = callback, Active = true };
            Entries.Add(e);
            RegisterCount++;
            Sim.Record("frame-register", channel: "GameFrameTick", detail: $"{intervalMs}ms {name}");
            return e;
        }

        public static void Unregister(Entry? e)
        {
            if (e == null || !e.Active) return;
            e.Active = false;
            UnregisterCount++;
            Sim.Record("frame-unregister", channel: "GameFrameTick", detail: e.Name);
        }

        public static void FireAll()
        {
            foreach (var e in Entries.ToArray())
            {
                if (e.Active) e.Callback();
            }
        }

        public static void ResetForTest()
        {
            Entries.Clear();
            RegisterCount = 0;
            UnregisterCount = 0;
        }
    }
}