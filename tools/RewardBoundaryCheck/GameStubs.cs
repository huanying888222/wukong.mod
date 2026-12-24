using System.Collections;
using System.Collections.Generic;
using WkAccess.A11y;

namespace WkAccess.BM
{
    /// <summary>只模拟弹窗朗读用到的页面可见性与场景闸，不承载真实游戏状态。</summary>
    public static class GameState
    {
        public static bool IsInGame { get; set; }

        public static bool IsPageOpen(int pageId)
        {
            var mgr = GSG.UIMgr;
            if (mgr == null) return false;
            foreach (var page in mgr.GetAllShowingPage() ?? new List<B1UI.GSUI.GSUIPage>())
            {
                if (page != null && page.PageID == pageId) return true;
            }
            return false;
        }
    }
}

namespace B1UI.GSUI
{
    public class GSUIPage
    {
        public int PageID { get; set; }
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

        public void FireWithReason(int reason, T before, T after)
        {
            Value = after;
            OnValueChanged?.Invoke(new ChangeReason { Value = reason }, before, after);
        }
    }
}

namespace B1UI
{
    public class BUI_Widget : UnrealEngine.UMG.UWidget
    {
    }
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
    public enum ESlateVisibility
    {
        Visible,
        Collapsed,
        Hidden,
        HitTestInvisible,
        SelfHitTestInvisible,
    }

    public class UWidget : UnrealEngine.Runtime.UObject
    {
        public virtual UPanelWidget? GetParent() => null;
        public virtual ESlateVisibility GetVisibility() => ESlateVisibility.Visible;
        public virtual string? GetText() => null;
    }

    public class UTextBlock : UWidget
    {
        public string Text { get; set; } = "";
        public override string? GetText() => Text;
    }

    public class UUserWidget : UWidget
    {
    }

    public class UPanelWidget : UWidget
    {
        public virtual int GetChildrenCount() => 0;
        public virtual UWidget? GetChildAt(int index) => null;
    }
}

public class ChangeReason
{
    public int Value { get; set; }
}

public enum EDropSpecialTipsType
{
    None,
}

public static class DSDropMain
{
    public sealed class ASetDropItem
    {
    }
}

public sealed class DSTipsData
{
}

public static class DSGuide
{
    public sealed class AUpdateGroupGuideState
    {
    }

    public sealed class AUpdateNodeGuideState
    {
    }
}

public enum EnPageID
{
    MDropMain = 16,
    DropSpecial = 17,
    Award = 42,
    GuideNormal = 65,
    CommTips = 39,
    CommTipsBlock = 40,
    AnimShowBlock = 49,
    SimpleTips = 50,
    GuidePopbox = 67,
    NewGamePlusGuide = 84,
    GMCommTips = 98,
    Defeated = 24,
}
public static class GSG
{
    public static UIManager? UIMgr { get; set; }
    public static GamePlayerStub? GamePlayer { get; set; }
}

/// <summary>
/// 页面显示列表与栈顶可控的模拟 UIManager。真实 FindPopupPage 同时读两者，
/// 因此这里允许单独设置显示列表顺序与栈顶，不能把栈顶偷懒等同于最后一项。
/// </summary>
public sealed class UIManager
{
    readonly List<B1UI.GSUI.GSUIPage> _pages = new();
    B1UI.GSUI.GSUIPage? _stackTop;

    public void Show(B1UI.GSUI.GSUIPage page)
    {
        if (!_pages.Contains(page)) _pages.Add(page);
        _stackTop = page;
    }

    public void Close(B1UI.GSUI.GSUIPage page)
    {
        _pages.Remove(page);
        if (ReferenceEquals(_stackTop, page))
            _stackTop = _pages.Count > 0 ? _pages[_pages.Count - 1] : null;
    }

    public void Clear()
    {
        _pages.Clear();
        _stackTop = null;
    }

    /// <summary>同时设置显示列表（按传入顺序）和栈顶（最后一项）。</summary>
    public void SetShowing(params B1UI.GSUI.GSUIPage[] pages)
    {
        _pages.Clear();
        _pages.AddRange(pages);
        _stackTop = pages.Length > 0 ? pages[pages.Length - 1] : null;
    }

    public void SetStackTop(B1UI.GSUI.GSUIPage? page) => _stackTop = page;

    public int PageReads { get; private set; }
    public IReadOnlyList<B1UI.GSUI.GSUIPage>? GetAllShowingPage()
    {
        if (Environment.CurrentManagedThreadId == _gameThread) PageReads++;
        return _pages;
    }

    // 只统计游戏线程读页，不把计时线程对 GameState 的查询算进来。
    readonly int _gameThread = Environment.CurrentManagedThreadId;

    public B1UI.GSUI.GSUIPage? GetStackTopUIPage() => _stackTop;
}

public sealed class GamePlayerStub
{
    public RoleBaseStub? Base { get; set; }
    public ActorRootStub? Actor { get; set; }
}

public sealed class RoleBaseStub
{
    public B1UI.GSUI.GSUIBiProp<int>? LevelBind { get; set; }
}

public sealed class ActorRootStub
{
    public ActorProgressStub? Progress { get; set; }
}

public sealed class ActorProgressStub
{
    public B1UI.GSUI.GSUIBiProp<int>? TalenPointBind { get; set; }
    public B1UI.GSUI.GSUIBiProp<int>? XpBind { get; set; }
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

    /// <summary>可实际返回根节点与子节点的控件树替身（65 号检查点专用）。</summary>
    internal static class WidgetTreeDumper
    {
        static readonly Dictionary<UnrealEngine.UMG.UUserWidget, UnrealEngine.UMG.UPanelWidget> Roots = new();

        public static void RegisterRoot(UnrealEngine.UMG.UUserWidget widget, UnrealEngine.UMG.UPanelWidget root)
            => Roots[widget] = root;

        public static void ResetForTest() => Roots.Clear();

        public static UnrealEngine.UMG.UWidget? GetWidgetTreeRoot(UnrealEngine.UMG.UUserWidget widget)
            => Roots.TryGetValue(widget, out var root) ? root : null;
    }

    // 直接链接正式焦点状态。物品表和不参与联验的详情读取由内存替代。
    public static partial class BagItemTracker
    {
        static int CurrentTalentIdOrReload() => _currentTalentId;
        static string? ResolveEquipName(int id) => null;
        static string? ResolveTalentName(int id) => null;
        static string? ResolveItemDescription(int id) => id > 0 ? $"详情{id}" : null;
        static string? ResolveEquipDescription(int id) => null;
        static string? ResolveSoulSkillDescription(int id) => null;
        static string? ResolveTalentDescription(int id) => null;
        static string? AppendGourdExtras(string? text, int id) => text;
        public static readonly Dictionary<int, string> ItemNames = new()
        {
            [1001] = "灵蕴",
            [2001] = "精魄",
            [3001] = "龙胆",
        };

        public static string? ResolveItemName(int id)
            => ItemNames.TryGetValue(id, out var name) ? name : null;

        public static string? ResolveSoulSkillName(int id)
            => ItemNames.TryGetValue(id, out var name) ? name : null;
    }
    /// <summary>
    /// 可控的界面提示去重替身：记录每次查询的原文和窗口参数，按剧本命中同文/放过不同文。
    /// 真实实现默认窗口 2500ms；模拟不能代替实机时序。
    /// </summary>
    public static class CommTipsSpeaker
    {
        public static string? LastText;
        public static int LastAt;
        public static bool HasLast;
        public static bool ForceFalse;

        public static void ResetForTest()
        {
            LastText = null;
            LastAt = 0;
            HasLast = false;
            ForceFalse = false;
        }

        public static void SimulateJustAnnounced(string text)
        {
            LastText = text;
            LastAt = Environment.TickCount;
            HasLast = true;
            ForceFalse = false;
        }

        public static void SimulateExpired() => ForceFalse = true;

        public static bool WasJustAnnounced(string? text, int windowMs = 2500)
        {
            bool hit = !ForceFalse && HasLast && !string.IsNullOrEmpty(text)
                       && text == LastText
                       && Environment.TickCount - LastAt <= windowMs;
            Sim.Record("commtips-query", text: text ?? "", channel: "CommTips",
                       result: hit ? "hit" : "miss", detail: windowMs.ToString());
            return hit;
        }
    }
}

namespace WkAccess.A11y.UE
{
    public static class WkUtils
    {
        public static APawn? ControlledPawn;
        public static object? World;
        public static APawn? GetControlledPawn() => ControlledPawn;
        public static object? GetWorld() => World;
    }
}

public class AActor
{
    public bool IsDestroyed { get; set; }
}

public class APawn : AActor
{
}

public enum EBGUAttrFloat
{
    Hp,
    Mp,
    BloodBottomNum = 186,
}

public static class BGU_DataUtil
{
    public static BUC_AttrContainer? Container;
    public static T? GetReadOnlyData<T>(APawn pawn) where T : class => Container as T;
}

public static class BGUFunctionLibraryCS
{
    public static float Hp;
    public static float Mp;
    public static float GetAttrValue(APawn pawn, EBGUAttrFloat attr)
        => attr == EBGUAttrFloat.Hp ? Hp : attr == EBGUAttrFloat.Mp ? Mp : 0f;
}

public sealed class BUC_AttrContainer
{
    readonly List<Action<int, float, float>> _handlers = new();
    public void BindOneValueChanged(Action<int, float, float> handler)
    {
        if (!_handlers.Contains(handler)) _handlers.Add(handler);
    }

    public void UnBindOneValueChanged(Action<int, float, float> handler)
    {
        _handlers.Remove(handler);
    }

    public void Fire(int attrId, float oldValue, float newValue)
    {
        foreach (var h in _handlers.ToArray()) h(attrId, oldValue, newValue);
    }

    public int HandlerCount => _handlers.Count;
}

public sealed class BPS_GSEventCollection
{
    public event b1.EventDelDefine.Del_Param_APawn? Evt_BPS_OnControlledPawnChange;
    public event b1.EventDelDefine.Del_Param_Actor_Actor? Evt_OnControlledPawnChange_Local;
}

public static class BPS_EventCollectionCS
{
    public static BPS_GSEventCollection? GetLocal(object? world) => null;
}

namespace b1.EventDelDefine
{
    public delegate void Del_Param_APawn(APawn pawn);
    public delegate void Del_Param_Actor_Actor(AActor oldPawn, AActor newPawn);
}
