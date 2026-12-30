using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.BM.UI;
using WkAccess.Core.Input;
using WkAccess.Integration;

namespace WkAccess.BM.Navigation;

// The existing modal owner handles keyboard and both gamepad layouts.
public static partial class NavMenu
{
    static long _lastBackAt;
    static StationMenu? _story;
    internal static StationMenu? StoryForHelp => CurrentMode == Mode.Selecting ? _story : null;
    internal static AActor? CurrentActor => CurrentLock()?.Actor;

    public static void OnUpLongPress()
    {
        if (TutorialBlocked() || SettingsMenu.IsOpen || ReviewMode.IsOpen) return;
        if (CurrentMode == Mode.TeleportConfirm) { ExitTeleportConfirm(); Speak("已取消传送"); return; }
        if (CurrentMode == Mode.Selecting) { Exit("已关闭剧情与收集"); return; }
        if (!MenuGate.CanOpenInBattle(out _) || !FThreading.IsInGameThread()) return;
        try
        {
            _story = Journey.OpenMenu();
            if (_story == null)
            {
                Speak(Journey.Initialized ? "角色尚未就绪，请稍后重新打开剧情与收集" : "探索模块未启动，无法打开剧情与收集");
                return;
            }
            CurrentMode = Mode.Selecting;
            Speak("剧情与收集，" + _story.Current);
        }
        catch (Exception error)
        {
            Exit("无法读取剧情与收集");
            A11yLog.Error("打开剧情与收集 " + error);
        }
    }

    public static bool OnBackspace()
    {
        if (CurrentMode == Mode.Idle) return false;
        long now = MonotonicClock.SharedNow;
        if (_lastBackAt > 0 && now - _lastBackAt < 150) return true;
        _lastBackAt = now;
        if (CurrentMode == Mode.TeleportConfirm) { ExitTeleportConfirm(); Speak("已取消传送"); }
        else MoveStory(RouteAction.Back);
        return true;
    }

    static void MoveStory(RouteAction key)
    {
        if (CurrentMode != Mode.Selecting || _story == null) return;
        if (!FThreading.IsInGameThread()) return;
        System.Threading.Interlocked.Increment(ref _menuRevision);
        string? message = _story.Handle(key, out bool close);
        if (close) ExitMenuState();
        if (!string.IsNullOrEmpty(message)) Speak(message!);
    }

    static void SpeakCurrent() { if (_story != null) Speak(_story.Current); }
    public static void OnUp() => MoveStory(RouteAction.Previous);
    public static void OnDown() => MoveStory(RouteAction.Next);
    public static void OnConfirm() => MoveStory(RouteAction.Confirm);
    internal static void StoryRight() => MoveStory(RouteAction.Right);
    internal static void StoryLeft() => MoveStory(RouteAction.Left);
    internal static void StoryDetails() => MoveStory(RouteAction.Details);

    static void ExitMenuState()
    {
        _story = null;
        CurrentMode = Mode.Idle;
    }
}
