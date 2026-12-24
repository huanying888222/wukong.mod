using System.Collections.Generic;

namespace PageBoundaryCheck
{
    /// <summary>离线记录：正式源码只通过 A11y/A11yMod 的公开事件与 A11yLog/SpeechHistory 写出，本类原样收集。</summary>
    public static class TestLog
    {
        public static readonly List<string> Announcements = new();
        public static readonly List<string> History = new();
        public static readonly List<string> Logs = new();
        public static readonly List<string> Speaks = new();
        public static B1UI.GSUI.GSUIPage? CurrentPage;

        public static void Reset()
        {
            Announcements.Clear();
            History.Clear();
            Logs.Clear();
            Speaks.Clear();
            CurrentPage = null;
        }

        public static void Log(string kind, string message) => Logs.Add(kind + ": " + message);
        public static void RecordHistory(string? text) => History.Add(text ?? "<null>");
    }
}

namespace WkAccess.A11y
{
    public static class A11yLog
    {
        public static void Info(string message) => PageBoundaryCheck.TestLog.Log("info", message);
        public static void Debug(string message) => PageBoundaryCheck.TestLog.Log("debug", message);
        public static void Warning(string message) => PageBoundaryCheck.TestLog.Log("warning", message);
        public static void Error(string message) => PageBoundaryCheck.TestLog.Log("error", message);
    }

    public static class SpeechHistory
    {
        public static void Add(string? text) => PageBoundaryCheck.TestLog.RecordHistory(text);
    }

    /// <summary>给 LoginNoticeAnnouncer 的反射读取提供最小替身：读字段与 prop 的 Value。</summary>
    public static class ReflectCache
    {
        public static object? FieldValue(object? obj, string name, bool flatten = false)
        {
            if (obj == null) return null;
            var type = obj.GetType();
            while (type != null)
            {
                var field = type.GetField(name,
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                    | System.Reflection.BindingFlags.Instance);
                if (field != null) return field.GetValue(obj);
                if (!flatten) break;
                type = type.BaseType;
            }
            return null;
        }

        public static object? BiPropValue(object? prop)
        {
            if (prop == null) return null;
            var p = prop.GetType().GetProperty("Value",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Instance);
            if (p != null) return p.GetValue(prop);
            return prop.GetType().GetField("Value",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Instance)?.GetValue(prop);
        }
    }
}

namespace WkAccess.A11y.UE
{
    internal static class PlatformPlaceholder
    {
    }
}

namespace WkAccess.BM.Locale
{
    internal static class KeyNameLocale
    {
        public static string ScrubInputIconNames(string text) => text;
    }
}

namespace WkAccess.BM.UI
{
    /// <summary>按键图标解析不是本工具范围：原样返回。</summary>
    internal static class InputKeyDisplay
    {
        public static string Resolve(string? text) => text ?? "";
    }

    public sealed class UIGuidePopbox : B1UI.GSUI.GSUIPage
    {
        public string? TxtTitle;
        public string? TxtGuide;
        public string? TxtInputGuide;

        public UIGuidePopbox(string? title = null, string? guide = null, string? input = null)
        {
            TxtTitle = title;
            TxtGuide = guide;
            TxtInputGuide = input;
        }
    }
}

namespace B1UI.GSUI
{
    public class GSUIPage
    {
        public int PageID;
        public GSUIBiProp<bool> IsShowing = new(false);
        public UWidget? Root;
        public UWidget? GetRootBUIWidget() => Root;
    }
}

public enum EnPageID
{
    GuidePopbox = 67,
    Defeated = 24,
    BagMain = 15,
    Shop = 3,
    EquipShop = 4,
    LoginNotice = 61,
    LearnTalent = 30,
}

public static class GSG
{
    public static UIManager? UIMgr { get; set; }
}

public sealed class UIManager
{
    readonly List<B1UI.GSUI.GSUIPage> _pages = new();

    public void Show(B1UI.GSUI.GSUIPage page) => _pages.Add(page);
    public void Close(B1UI.GSUI.GSUIPage page) => _pages.Remove(page);
    public void Clear() => _pages.Clear();

    public IReadOnlyList<B1UI.GSUI.GSUIPage>? GetAllShowingPage() => _pages;
    public B1UI.GSUI.GSUIPage? GetStackTopUIPage()
        => _pages.Count == 0 ? null : _pages[_pages.Count - 1];
}

// ── 行囊列表定位替身：类型名按正式代码的反射约定取（DSBagMain / 含 TileView 的字段）──
public sealed class DSBagMain
{
}

public sealed class FakeEntry
{
    public object? DataStore;
}

public sealed class FakeTileView
{
    public readonly List<object> Items = new();
    public int Columns = 4;

    public int GetIndexForItem(object entry) => Items.IndexOf(entry);
    public int GetColumnNum() => Columns;
}

public sealed class FakeBagPage : B1UI.GSUI.GSUIPage
{
    public DSBagMain DataStore = new();
    public FakeTileView TileView = new();
}

public sealed class FakeEntryWidget : UnrealEngine.UMG.UUserWidget
{
    public object? CurEntryItemObj;
}

// 修行页入口去重要按页面类型名判断（UITalentMain）。
public sealed class UITalentMain : B1UI.GSUI.GSUIPage
{
}

public sealed class OtherPage : B1UI.GSUI.GSUIPage
{
}

// 亮度滑块检测要读顶层页的 BrightnessCanvas 字段。
public sealed class FakeBrightnessWidget : UnrealEngine.UMG.UWidget
{
}

public sealed class FakeSettingPage : B1UI.GSUI.GSUIPage
{
    public UnrealEngine.UMG.UWidget? BrightnessCanvas;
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
        public virtual bool IsVisible() => true;
        public virtual string? GetText() => null;
    }

    public class UTextBlock : UWidget
    {
        public override string GetText() => "";
    }

    public class UUserWidget : UWidget
    {
    }
}

// ── 登录公告读取替身：页面/DataStore/NoticeList prop（Value 读取计数用于"只读一次"）──
public sealed class FakeBiProp
{
    int _reads;
    object? _value;

    public int Reads => _reads;

    public object? Value
    {
        get
        {
            _reads++;
            return _value;
        }
    }

    public void Set(object? value) => _value = value;
}

public sealed class FakeNoticeDataStore
{
    public FakeBiProp NoticeList = new();
}

public sealed class FakeLoginPage : B1UI.GSUI.GSUIPage
{
    public FakeNoticeDataStore DataStore = new();
}

namespace WkAccess.A11yMod.Patches
{
    internal static class GSUIPagePropWatch
    {
        public static B1UI.GSUI.GSUIPage? FindPage(int pageId) => PageBoundaryCheck.TestLog.CurrentPage;
    }
}

/// <summary>登录公告读取 A11yTolk 备用通道；本工具只记录文本，不接真实读屏。</summary>
public static class A11yTolk
{
    public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false)
        => PageBoundaryCheck.TestLog.Speaks.Add(text);
}

/// <summary>登录公告的游戏线程投递替身；可模拟投递被拒，验证任务清理后可重试。</summary>
public static class FThreading
{
    public static bool ThrowOnRunOnGameThread;

    public static void RunOnGameThread(Action action)
    {
        if (ThrowOnRunOnGameThread) throw new InvalidOperationException("simulated game-thread rejection");
        action();
    }
}
