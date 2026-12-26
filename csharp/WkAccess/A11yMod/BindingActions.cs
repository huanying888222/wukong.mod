using WkAccess.A11y;
using WkAccess.BM;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

/// <summary>
/// AD659 第六批学生 2：普通动作的统一可用性与执行端点。
///
/// <para>键盘实际事件仍由 <see cref="KeyboardPoller"/> 收，从 <see cref="BindingInput"/> 进入
/// <see cref="ModBindingCore.DispatchKeyboard"/>；手柄的动作候选也交到这里。两设备共用一个 ID
/// 和同一套旧业务，只有确属设备差别的部分分开（例如手柄默认右十字短按锁着时是复读、
/// 下十字短按时是报锁定目标；键盘传 Shift+回车免询问，手柄询问框不直达）。</para>
///
/// <para><see cref="CanRun"/> 只判断当前是否能做；<see cref="TryRun"/> 不重复做入口检查、不重写
/// 游戏业务，只调用一次原有实现。四槽、帮助、复查保留第五批在 <see cref="BindingInput.Start"/>
/// 的独立注册，不在此注册。无新轮询、线程、定时器、语音或队列。</para>
/// </summary>
internal static class BindingActions
{
    static readonly HashSet<string> OwnedIds = new(StringComparer.Ordinal)
    {
        "kb.scan.interact", "kb.scan.interactBack", "kb.scan.building", "kb.scan.buildingBack",
        "kb.scan.enemy", "kb.scan.enemyBack",
        "kb.speak.heading", "kb.speak.nextnode", "kb.speak.coords", "kb.speak.status",
        "kb.speak.staminaEnergy", "kb.speak.vigorFabao", "kb.speak.vitals", "kb.speak.itemDesc",
        "kb.speak.fps", "kb.fps.realtime", "kb.beacon.toggle",
        "kb.ui.playerAttr", "kb.route.repath", "kb.menu.story", "kb.menu.settings",
        "kb.menu.descriptionExport", "kb.item.wheelUp", "kb.item.wheelDown", "kb.camera.recenter",
        "kb.world.lock", "kb.lock.teleport", "kb.lock.unlockAll",
        "kb.lock.landmark", "kb.teleport.landmark", "kb.lock.interact", "kb.teleport.interact",
        "kb.lock.enemy", "kb.teleport.enemy", "kb.sonar.waypoint", "kb.sound.preview",
    };

    internal static IReadOnlyCollection<string> ActionIds => OwnedIds;
    internal static bool Owns(string id) => OwnedIds.Contains(id);
    static bool _active;
    /// <summary>本进程已安装后，旧收键口的对应旧行永久退休（Stop/重载间隙也不得复辟）；重装只恢复 Active。</summary>
    internal static bool LegacyOwned(string id) => OwnedIds.Contains(id) && KeyboardPoller.IsLegacyRetired(id);
    internal static bool Active => _active;

    static ModAction? ActionOf(string id)
    {
        foreach (var action in ModBindingCore.Actions)
            if (string.Equals(action.Id, id, StringComparison.Ordinal)) return action;
        return null;
    }

    /// <summary>
    /// 组合根/接线在 ModBindingCore.Start 和第五批六个专用 Handler 已登记之后调用。
    /// 每个 ID 仅一个接收端，按支持设备 ClaimForDispatch；重复调用只覆盖同一份 Handler。
    /// </summary>
    internal static void Install()
    {
        _active = true;
        foreach (var action in ModBindingCore.Actions)
        {
            if (!OwnedIds.Contains(action.Id)) continue;
            string id = action.Id;
            KeyboardPoller.RetireLegacyAction(id);
            ModBindingCore.SetHandler(id, pad => OnCandidate(id, pad));
            if (action.SupportsKeyboard) ModBindingCore.ClaimForDispatch(id, BindingDevice.Keyboard);
            if (action.SupportsGamepad) ModBindingCore.ClaimForDispatch(id, BindingDevice.Gamepad);
        }
        A11yLog.Info($"[普通动作] 已登记 {OwnedIds.Count} 个动作；按支持设备认领键盘/手柄普通分发");
    }

    /// <summary>下一次 Start 会重新 Install；这里不保存业务状态，只清本轮预留（当前无持久状态）。</summary>
    internal static void Stop()
    {
        // 接收端与认领由 ModBindingCore.Stop 统一清除。旧表退役标记保留到本程序集卸载，
        // 避免 Stop 与 KeyboardPoller.Stop 之间的空档/迟到松开把旧键再次派发。
        _active = false;
    }

    /// <summary>与真实 BindingInput.Context 同一判据；接线镜像会让 BindingInput.Context 委托到这里。</summary>
    internal static BindingContext CurrentContext() => BindingScene.Current();

    static bool DoorOpen => SettingsMenu.IsOpen || ReviewMode.IsOpen || NavMenu.CurrentMode != NavMenu.Mode.Idle;
    static bool Foreground => GameWindow.IsForeground();

    static bool WorldOk()
        => Foreground && GameState.IsInGame && !GameState.IsTutorialMap
           && !EnvironmentScanSpeaker.IsInputPageBlocked() && !DoorOpen;

    static bool WorldLockOk()
        => WorldOk() && !CgSpeaker.IsInCg;

    /// <summary>交接约定：先查场景与可执行前提，特别是实际锁种/有效性、导航与页面。</summary>
    internal static bool CanRun(string id, bool pad, BindingContext context)
    {
        if (string.IsNullOrEmpty(id) || !OwnedIds.Contains(id) || context == BindingContext.None) return false;
        var action = ActionOf(id);
        if (action == null) return false;
        if (!action.Supports(pad ? BindingDevice.Gamepad : BindingDevice.Keyboard)) return false;
        if (!BindingScene.Allows(id, pad, context)) return false;
        if (!Foreground) return false;

        switch (id)
        {
            case "kb.scan.interact":
            case "kb.scan.interactBack":
            case "kb.scan.building":
            case "kb.scan.buildingBack":
            case "kb.scan.enemy":
            case "kb.scan.enemyBack":
            case "kb.speak.heading":
            case "kb.speak.nextnode":
            case "kb.speak.status":
            case "kb.speak.staminaEnergy":
            case "kb.speak.vigorFabao":
            case "kb.speak.vitals":
                return WorldOk();

            case "kb.world.lock":
            case "kb.lock.teleport":
                return WorldLockOk();

            case "kb.speak.coords":
                return GameState.IsInGame && !DoorOpen;

            case "kb.speak.itemDesc":
            case "kb.menu.descriptionExport":
            case "kb.speak.fps":
            case "kb.fps.realtime":
                return true;

            case "kb.beacon.toggle":
                return GameState.IsInGame && MenuGate.CanOpenInBattle(out _);

            case "kb.ui.playerAttr":
                return pad ? GameState.IsInGame : GameState.IsInGame && !DoorOpen;

            case "kb.route.repath":
                if (!GameState.IsInGame || !RouteFollower.IsFollowing) return false;
                return pad || (!EnvironmentScanSpeaker.IsInputPageBlocked() && !DoorOpen);

            case "kb.menu.story":
                if ((context & BindingContext.StoryMenu) != 0) return true;
                return WorldOk();

            case "kb.menu.settings":
                return ReviewMode.IsOpen || SettingsMenu.IsOpen || WorldOk();

            case "kb.item.wheelUp":
            case "kb.item.wheelDown":
                return WorldOk() && GameState.IsBattleMainShowing;

            case "kb.camera.recenter":
                return GameState.IsInGame;

            case "kb.lock.unlockAll":
                if (!pad) return true;
                return GameState.IsInGame && !EnvironmentScanSpeaker.IsInputPageBlocked()
                       && !PlayerAttrMenu.IsOpen && !SettingsMenu.IsOpen && !ReviewMode.IsOpen;

            case "kb.lock.landmark":
                return pad && GameState.IsInGame && !GameState.IsTutorialMap && !EnvironmentScanSpeaker.IsInputPageBlocked()
                       && NavMenu.CurrentMode == NavMenu.Mode.Idle && !PlayerAttrMenu.IsOpen && !DoorOpen;

            case "kb.teleport.landmark":
                return pad && GameState.IsInGame && !GameState.IsTutorialMap && !EnvironmentScanSpeaker.IsInputPageBlocked()
                       && NavMenu.CurrentMode == NavMenu.Mode.Idle && !PlayerAttrMenu.IsOpen
                       && NavMenu.IsLandmarkLocked;

            case "kb.lock.interact":
                return pad && GameState.IsInGame && !GameState.IsTutorialMap && !EnvironmentScanSpeaker.IsInputPageBlocked()
                       && NavMenu.CurrentMode == NavMenu.Mode.Idle && !PlayerAttrMenu.IsOpen && !DoorOpen;

            case "kb.teleport.interact":
                return pad && GameState.IsInGame && !GameState.IsTutorialMap && !EnvironmentScanSpeaker.IsInputPageBlocked()
                       && NavMenu.CurrentMode == NavMenu.Mode.Idle && !PlayerAttrMenu.IsOpen
                       && NavMenu.IsInteractLocked;

            case "kb.lock.enemy":
                return pad && GameState.IsInGame && !GameState.IsTutorialMap && !EnvironmentScanSpeaker.IsInputPageBlocked()
                       && NavMenu.CurrentMode == NavMenu.Mode.Idle && !PlayerAttrMenu.IsOpen && !DoorOpen;

            case "kb.teleport.enemy":
                return pad && GameState.IsInGame && !GameState.IsTutorialMap && !EnvironmentScanSpeaker.IsInputPageBlocked()
                       && NavMenu.CurrentMode == NavMenu.Mode.Idle && !PlayerAttrMenu.IsOpen
                       && NavMenu.EnemyLockUsable;

            case "kb.sonar.waypoint":
                return WaypointSonar.Enabled && GameState.IsInGame && MenuGate.CanOpenInBattle(out _);

            case "kb.sound.preview":
                return SettingsMenu.CanPreviewSound;
        }
        return false;
    }

    /// <summary>
    /// 统一核心接到一次已匹配的设备候选后调用。键盘已认领即消费（即使无资格/内部拒绝也不得兜回旧表）；
    /// 手柄返回 false 只表示本次没资格接收，让第五批既有的双击无锁回退仍可扫描/继续原询问逻辑。
    /// </summary>
    internal static bool OnCandidate(string id, bool pad)
    {
        try
        {
            if (!OwnedIds.Contains(id)) return false;
            if (!CanRun(id, pad, CurrentContext()))
            {
                A11yLog.Info($"[普通动作] {id} 本次无资格（{(pad ? "手柄" : "键盘")}）；{(pad ? "不声称已接手" : "已归属的按键仍消费，不兜回旧表")}");
                return !pad;
            }
            TryRun(id, pad);
            return true;
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[普通动作] {id} 分发异常: {ex.GetType().Name}；按已消费处理，不再兜底");
            return true;
        }
    }

    static bool PadInteractKeyForStatus(string actionId)
    {
        string? control = ModBindingCore.EffectiveGamepadControl(actionId);
        if (control == null) return false;
        try { return string.Equals(control, GamepadScheme.IsTypeA ? "RT" : "X", StringComparison.Ordinal); }
        catch { return false; }
    }

    /// <summary>只调一次旧业务。调用前由 <see cref="CanRun"/> 验证；本方法不轮询、不重试、不再次分发。</summary>
    internal static bool TryRun(string id, bool pad)
    {
        switch (id)
        {
            case "kb.scan.interact":
                if (pad && NavMenu.IsInteractLocked) NavMenu.SpeakInteractLocked();
                else if (pad) EnvironmentScanSpeaker.OnInteractScanKey();
                else KeyboardHotkeys.InteractScan();
                return true;
            case "kb.scan.interactBack":
                if (pad) EnvironmentScanSpeaker.OnInteractScanKeyBack();
                else KeyboardHotkeys.InteractScanBack();
                return true;
            case "kb.scan.building":
                if (pad) NavMenu.OnShortPress();
                else KeyboardHotkeys.BuildingScan();
                return true;
            case "kb.scan.buildingBack":
                if (pad) EnvironmentScanSpeaker.OnBuildingScanKeyBack();
                else KeyboardHotkeys.BuildingScanBack();
                return true;
            case "kb.scan.enemy":
                if (pad)
                {
                    if (NavMenu.HasEnemyLockOrNative) NavMenu.SpeakEnemyLocked();
                    else EnvironmentScanSpeaker.OnEnemyScanKey();
                }
                else KeyboardHotkeys.EnemyScan();
                return true;
            case "kb.scan.enemyBack":
                if (pad) EnvironmentScanSpeaker.OnEnemyScanKeyBack();
                else KeyboardHotkeys.EnemyScanBack();
                return true;
            case "kb.speak.heading":
                if (pad) NavMenu.OnUpShortPress();
                else KeyboardHotkeys.SpeakBeaconHeading();
                return true;
            case "kb.speak.nextnode":
                if (pad) NavMenu.OnNextNodeKey();
                else KeyboardHotkeys.SpeakNextNode();
                return true;
            case "kb.speak.coords":
                KeyboardHotkeys.SpeakCoords();
                return true;
            case "kb.speak.status":
                if (pad) BattleSpeaker.OnStatusKeyShortPress(PadInteractKeyForStatus(id));
                else KeyboardHotkeys.SpeakSelfStatus();
                return true;
            case "kb.speak.staminaEnergy":
                if (pad) BattleSpeaker.OnStaminaEnergyKeyShortPress(PadInteractKeyForStatus(id));
                else KeyboardHotkeys.SpeakStaminaEnergy();
                return true;
            case "kb.speak.vigorFabao":
                if (pad) BattleSpeaker.OnVigorFabaoKeyShortPress(PadInteractKeyForStatus(id));
                else KeyboardHotkeys.SpeakVigorFabao();
                return true;
            case "kb.speak.vitals":
                if (pad) NavMenu.SpeakLockVitals();
                else KeyboardHotkeys.SpeakLockVitals();
                return true;
            case "kb.speak.itemDesc":
                KeyBindings.BindingSpeakCurrentItemDescription();
                return true;
            case "kb.speak.fps":
                KeyboardHotkeys.SpeakFps();
                return true;
            case "kb.fps.realtime":
                KeyboardHotkeys.ToggleRealtimeFps();
                return true;
            case "kb.beacon.toggle":
                KeyboardHotkeys.ToggleBeacon();
                return true;
            case "kb.ui.playerAttr":
                if (pad) PlayerAttrMenu.Toggle();
                else KeyboardHotkeys.TogglePlayerAttrMenu();
                return true;
            case "kb.route.repath":
                if (pad) RouteFollower.RequestRepath();
                else KeyboardHotkeys.RepathRoute();
                return true;
            case "kb.menu.story":
                if (pad) NavMenu.OnUpLongPress();
                else KeyBindings.BindingStoryMenu();
                return true;
            case "kb.menu.settings":
                KeyBindings.BindingMenuSettings();
                return true;
            case "kb.menu.descriptionExport":
                NarrationFeedback.ExportFromUserAction();
                return true;
            case "kb.item.wheelUp":
                MouseHoldKeys.WheelUp();
                return true;
            case "kb.item.wheelDown":
                MouseHoldKeys.WheelDown();
                return true;
            case "kb.camera.recenter":
                CameraTurnKeys.RequestRecenter();
                return true;
            case "kb.world.lock":
                KeyboardHotkeys.LockScannedTarget();
                return true;
            case "kb.lock.teleport":
                KeyboardHotkeys.TeleportToLockedTarget();
                return true;
            case "kb.lock.unlockAll":
                if (pad) NavMenu.UnlockAll();
                else KeyboardHotkeys.UnlockAllLocks();
                return true;
            case "kb.lock.landmark":
                NavMenu.OnLeftLongPress();
                return true;
            case "kb.teleport.landmark":
                EnvironmentScanSpeaker.CancelCurrentScan();
                NavMenu.OnLandmarkTeleportRequest();
                return true;
            case "kb.lock.interact":
                NavMenu.OnInteractLongPress();
                return true;
            case "kb.teleport.interact":
                EnvironmentScanSpeaker.CancelCurrentScan();
                NavMenu.OnInteractTeleportRequest();
                return true;
            case "kb.lock.enemy":
                NavMenu.OnDownLongPress();
                return true;
            case "kb.teleport.enemy":
                EnvironmentScanSpeaker.CancelCurrentScan();
                NavMenu.OnEnemyTeleportRequest();
                return true;
            case "kb.sonar.waypoint":
                if (pad) WaypointSonar.HandleGamepadTap();
                else WaypointSonar.HandleBackspace();
                return true;
            case "kb.sound.preview":
                SettingsMenu.PreviewCurrentSound();
                return true;
            default:
                return false;
        }
    }
}
