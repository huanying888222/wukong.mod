using UnrealEngine.SlateCore;
using UnrealEngine.InputCore;

/// <summary>UMG / 加载卡替身。只模拟正式 LoadingTipsSpeaker 读取的可见性、文本与父子关系。</summary>
public class UObject
{
    public string ClassName = "UObject";
    public UObject? OwnerParent;
    public virtual string GetName() => GetType().Name;
    public virtual bool IsValidLowLevel() => true;
    public bool IsIn(UObject outer)
    {
        for (UObject? p = this; p != null; p = p.OwnerParent)
            if (ReferenceEquals(p, outer)) return true;
        return false;
    }
}

public class UWidget : UObject
{
    public string WidgetName = "";
    public ESlateVisibility Visibility = ESlateVisibility.Visible;
    public override string GetName() => WidgetName;
    public virtual ESlateVisibility GetVisibility() => Visibility;
    public UWidget? GetParent() => OwnerParent as UWidget;
}

public class UUserWidget : UWidget
{
    public UUserWidget() { ClassName = "UUserWidget"; }
}

public class UTextBlock : UWidget
{
    public string Raw = "";
    public string GetText() => Raw;
}

public class URichTextBlock : UWidget
{
    public string Raw = "";
    public string? GetText() => Raw;
}

public static class UObjectHash
{
    static readonly object Lock = new();
    static readonly List<UObject> _objects = new();
    public static void Reset() { lock (Lock) _objects.Clear(); }
    public static void Register(params UObject[] objects) { lock (Lock) _objects.AddRange(objects); }
    public static T[] GetObjectsOfClass<T>() where T : UObject
    {
        lock (Lock) return _objects.Where(o => o is T).Cast<T>().ToArray();
    }
}

public static class GSUIUtil
{
    public static UWidget? FindChildWidget(UUserWidget card, string name)
        => UObjectHash.GetObjectsOfClass<UWidget>().FirstOrDefault(w => w.GetName() == name && w.IsIn(card));
}

namespace WkAccess.A11y.UE
{
    public static class WkUtils
    {
        public static UObject? World;
        public static string GetClassName(UObject obj) => obj.ClassName;
        public static UObject? GetWorld() => World;
    }
}

namespace b1.Plugins.AsyncLoadingScreen
{
    public enum EGSLoadingScreenType { Normal, BossRush }
}

public sealed class BGWGameInstanceCS
{
    public static readonly BGWGameInstanceCS Current = new();
    public global::b1.Plugins.AsyncLoadingScreen.EGSLoadingScreenType Type { get; set; }
    public static BGWGameInstanceCS? Get(UObject world) => Current;
    public global::b1.Plugins.AsyncLoadingScreen.EGSLoadingScreenType GetCurLoadingScreenType() => Type;
}

namespace b1.EventDelDefine
{
    using UnrealEngine.InputCore;
    public delegate void Del_Void();
    public delegate void Del_Void_FKeyEvent(FKeyEvent e);
}

/// <summary>游戏事件集替身：键盘与加载页共用一份对象，便于实际测试退订数。</summary>
public sealed class BGW_EventCollection
{
    public static BGW_EventCollection Instance { get; } = new();
    public static BGW_EventCollection? Get(UObject? world) => world == null ? null : Instance;

    public event global::b1.EventDelDefine.Del_Void_FKeyEvent? Evt_OnKeyDownEvent;
    public event global::b1.EventDelDefine.Del_Void_FKeyEvent? Evt_OnKeyUpEvent;
    public event global::b1.EventDelDefine.Del_Void_ActorActor? Evt_BGW_BeKilled;
    public event global::b1.EventDelDefine.Del_Void? Evt_PostLoadingScreenOpen;
    public event global::b1.EventDelDefine.Del_Void? Evt_PostLoadingScreenClose;
    public event global::b1.EventDelDefine.Del_Void? Evt_PostLoadingScreenWaitUserInputBegin;

    public int KeyDownCount => Evt_OnKeyDownEvent?.GetInvocationList().Length ?? 0;
    public int KeyUpCount => Evt_OnKeyUpEvent?.GetInvocationList().Length ?? 0;
    public int LoadingOpenCount => Evt_PostLoadingScreenOpen?.GetInvocationList().Length ?? 0;
    public int LoadingCloseCount => Evt_PostLoadingScreenClose?.GetInvocationList().Length ?? 0;
    public int LoadingWaitCount => Evt_PostLoadingScreenWaitUserInputBegin?.GetInvocationList().Length ?? 0;
    public int KilledCount => Evt_BGW_BeKilled?.GetInvocationList().Length ?? 0;

    public void RaiseKeyDown(FKey key) => Evt_OnKeyDownEvent?.Invoke(new FKeyEvent(key));
    public void RaiseKeyUp(FKey key) => Evt_OnKeyUpEvent?.Invoke(new FKeyEvent(key));
    public void RaiseLoadingOpen() => Evt_PostLoadingScreenOpen?.Invoke();
    public void RaiseLoadingClose() => Evt_PostLoadingScreenClose?.Invoke();
    public void RaiseLoadingWait() => Evt_PostLoadingScreenWaitUserInputBegin?.Invoke();
    public void RaiseKilled(AActor victim, AActor killer) => Evt_BGW_BeKilled?.Invoke(victim, killer);
}

namespace WkAccess.A11yMod
{
    /// <summary>游戏每帧泵替身：保存正式 LoadingTipsSpeaker.Start 登记的回调，测试可逐拍调用或模拟 Reset。</summary>
    public static class GameFrameTick
    {
        public sealed class Entry
        {
            public string Name = "";
            public Action Callback = delegate { };
        }
        static readonly object Lock = new();
        static readonly List<Entry> _entries = new();
        public static Entry? Register(string name, int intervalMs, Action callback)
        {
            var e = new Entry { Name = name, Callback = callback };
            lock (Lock) _entries.Add(e);
            return e;
        }
        public static void Unregister(Entry? entry) { if (entry == null) return; lock (Lock) _entries.Remove(entry); }
        public static void Reset() { lock (Lock) _entries.Clear(); }
        public static int Count { get { lock (Lock) return _entries.Count; } }
        public static void RunAll()
        {
            Entry[] copy;
            lock (Lock) copy = _entries.ToArray();
            foreach (var e in copy) e.Callback();
        }
    }
}
