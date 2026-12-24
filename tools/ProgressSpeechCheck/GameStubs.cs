using System.Collections.Generic;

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

    /// <summary>
    /// 数据属性替身。真实值变化、引用比较和“先摘再订”继续沿用正式 PopupSpeaker 的代码；
    /// 只有游戏数据对象与事件触发由测试提供。
    /// </summary>
    public class GSUIBiProp<T>
    {
        public delegate void ValueChangedHandler(ChangeReason reason, T oldValue, T newValue);

        public event ValueChangedHandler? OnValueChanged;
        public T? Value { get; set; }

        /// <summary>测试替身内部记录当前订阅数，供订阅寿命检查；不对外覆盖游戏回调。</summary>
        public int SubscriberCount => OnValueChanged?.GetInvocationList().Length ?? 0;

        /// <summary>保留掉落工具原来的调用兼容，原因固定为 1。</summary>
        public void Fire(T oldValue, T newValue)
        {
            Value = newValue;
            OnValueChanged?.Invoke(new ChangeReason { Value = 1 }, oldValue, newValue);
        }

        /// <summary>本专项用：显式传入原因、旧值和新值，在定义事件的类内部触发。</summary>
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

    public static class BagItemTracker
    {
        public static readonly Dictionary<int, string> ItemNames = new()
        {
            [1001] = "灵蕴",
            [2001] = "精魄",
        };

        public static string? ResolveItemName(int id)
            => ItemNames.TryGetValue(id, out var name) ? name : null;

        public static string? ResolveSoulSkillName(int id)
            => ItemNames.TryGetValue(id, out var name) ? name : null;
    }

    internal static class WidgetTreeDumper
    {
        public static UnrealEngine.UMG.UWidget? GetWidgetTreeRoot(UnrealEngine.UMG.UUserWidget widget) => null;
    }

    public static class CommTipsSpeaker
    {
        public static bool WasJustAnnounced(string? text, int windowMs = 2500) => false;
    }
}

namespace WkAccess.A11y.UE
{
    internal static class PlatformPlaceholder
    {
    }

    public static class WkUtils
    {
        public static APawn? GetControlledPawn() => null;
        public static object? GetWorld() => null;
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
    public static T? GetReadOnlyData<T>(APawn pawn) where T : class => null;
}

public static class BGUFunctionLibraryCS
{
    public static float GetAttrValue(APawn pawn, EBGUAttrFloat attr) => 0f;
}

public sealed class BUC_AttrContainer
{
    public void BindOneValueChanged(Action<int, float, float> handler)
    {
    }

    public void UnBindOneValueChanged(Action<int, float, float> handler)
    {
    }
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
