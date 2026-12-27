global using b1;
global using CSharpModBase;
global using static WkAccess.BuildInfo;
using System.Collections.Generic;
using System.Text;
using UnrealEngine.InputCore;

// BindingActionsCheck 的外部世界、设备、引擎、读屏和旧业务端点替身。
// 这些类型不链接真实实现；真实 BindingInput/KeyboardPoller/KeyBindings/KeyTable/KeyboardHotkeys/
// BindingActions/ModBindingCore 全部来自 ModRoot 的生产源。本文件不读写真实输入、配置、桌面或游戏。
namespace CSharpModBase { public static class Common { public static string ModDir => "CSharpLoader\\Mods"; } }
namespace CSharpModBase.Input { public enum GamePadButton { Y } }
namespace WkAccess { internal static class BuildInfo { public const string ModName = "WkAccess"; } }

public static class ActionRecorder
{
    public static readonly List<string> Calls = new();
    public static void Hit(string id) => Calls.Add(id);
    public static int Count(string id) => Calls.FindAll(x => x == id).Count;
    public static int Total => Calls.Count;
    public static void Clear() => Calls.Clear();
}

public struct FVector { public float X, Y, Z; }

namespace UnrealEngine.InputCore
{
    public readonly struct FKey : IEquatable<FKey>
    {
        public readonly string Name;
        public FKey(string name) { Name = name; }
        public bool Equals(FKey other) => string.Equals(Name, other.Name, StringComparison.Ordinal);
        public override bool Equals(object? obj) => obj is FKey k && Equals(k);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Name ?? "");
        public override string ToString() => Name ?? "";
        public static bool operator ==(FKey a, FKey b) => a.Equals(b);
        public static bool operator !=(FKey a, FKey b) => !a.Equals(b);
    }
    public readonly struct FKeyEvent { public readonly FKey Key; public FKeyEvent(FKey key) { Key = key; } }
    public static class EKeys
    {
        static FKey Fn(string s) => new(s);
        public static readonly FKey A=Fn("A"), B=Fn("B"), C=Fn("C"), D=Fn("D"), E=Fn("E"), F=Fn("F"), G=Fn("G"), H=Fn("H"), I=Fn("I"), J=Fn("J"), K=Fn("K"), L=Fn("L"), M=Fn("M"), N=Fn("N"), O=Fn("O"), P=Fn("P"), Q=Fn("Q"), R=Fn("R"), S=Fn("S"), T=Fn("T"), U=Fn("U"), V=Fn("V"), W=Fn("W"), X=Fn("X"), Y=Fn("Y"), Z=Fn("Z");
        public static readonly FKey Zero=Fn("Zero"), One=Fn("One"), Two=Fn("Two"), Three=Fn("Three"), Four=Fn("Four"), Five=Fn("Five"), Six=Fn("Six"), Seven=Fn("Seven"), Eight=Fn("Eight"), Nine=Fn("Nine");
        public static readonly FKey F1=Fn("F1"), F2=Fn("F2"), F3=Fn("F3"), F4=Fn("F4"), F5=Fn("F5"), F6=Fn("F6"), F7=Fn("F7"), F8=Fn("F8"), F9=Fn("F9"), F10=Fn("F10"), F11=Fn("F11"), F12=Fn("F12");
        public static readonly FKey Enter=Fn("Enter"), Escape=Fn("Escape"), Tab=Fn("Tab"), BackSpace=Fn("BackSpace"), SpaceBar=Fn("SpaceBar");
        public static readonly FKey Up=Fn("Up"), Down=Fn("Down"), Left=Fn("Left"), Right=Fn("Right"), PageUp=Fn("PageUp"), PageDown=Fn("PageDown"), Home=Fn("Home"), End=Fn("End"), Insert=Fn("Insert"), Delete=Fn("Delete");
        public static readonly FKey Backslash=Fn("Backslash"), Comma=Fn("Comma"), Period=Fn("Period"), Slash=Fn("Slash"), Semicolon=Fn("Semicolon"), Colon=Fn("Colon"), Apostrophe=Fn("Apostrophe"), LeftBracket=Fn("LeftBracket"), RightBracket=Fn("RightBracket"); public static new readonly FKey Equals=Fn("Equals");
        public static readonly FKey NumPadZero=Fn("NumPadZero"), NumPadOne=Fn("NumPadOne"), NumPadTwo=Fn("NumPadTwo"), NumPadThree=Fn("NumPadThree"), NumPadFour=Fn("NumPadFour"), NumPadFive=Fn("NumPadFive"), NumPadSix=Fn("NumPadSix"), NumPadSeven=Fn("NumPadSeven"), NumPadEight=Fn("NumPadEight"), NumPadNine=Fn("NumPadNine");
        public static readonly FKey Gamepad_DPad_Up=Fn("Gamepad_DPad_Up"), Gamepad_DPad_Down=Fn("Gamepad_DPad_Down"), Gamepad_DPad_Left=Fn("Gamepad_DPad_Left"), Gamepad_DPad_Right=Fn("Gamepad_DPad_Right");
        public static readonly FKey Gamepad_FaceButton_Bottom=Fn("Gamepad_FaceButton_Bottom"), Gamepad_FaceButton_Right=Fn("Gamepad_FaceButton_Right"), Gamepad_FaceButton_Left=Fn("Gamepad_FaceButton_Left"), Gamepad_FaceButton_Top=Fn("Gamepad_FaceButton_Top");
        public static readonly FKey Gamepad_RightShoulder=Fn("Gamepad_RightShoulder"), Gamepad_LeftThumbstick=Fn("Gamepad_LeftThumbstick"), Gamepad_RightThumbstick=Fn("Gamepad_RightThumbstick"), Gamepad_Special_Right=Fn("Gamepad_Special_Right"), Gamepad_Special_Left=Fn("Gamepad_Special_Left");
    }
}

namespace UnrealEngine.SlateCore { }

namespace WkAccess.A11y
{
    public sealed record SpeechCall(string Text, bool Interrupt, bool BypassSuppress, bool BypassBannerHold);
    public static class A11yTolk
    {
        public static readonly List<SpeechCall> Calls = new();
        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
            => Calls.Add(new SpeechCall(text, interrupt, bypassSuppress, bypassBannerHold));
        public static void Clear() => Calls.Clear();
    }
    public static class A11yLog
    {
        public static readonly List<string> Lines = new();
        public static void Info(string s) => Lines.Add("INFO " + s);
        public static void Warning(string s) => Lines.Add("WARN " + s);
        public static void Error(string s) => Lines.Add("ERROR " + s);
        public static void Debug(string s) => Lines.Add("DEBUG " + s);
        public static void Clear() => Lines.Clear();
    }
    public static class FThreading { public static void RunOnGameThread(Action a) => a(); }
}

namespace WkAccess.A11y.UE
{
    public sealed class PawnStub { public FVector? GetActorLocation() => new FVector { X = 1, Y = 2, Z = 3 }; }
    public static class WkUtils
    {
        public static UObject? World = new();
        public static PawnStub? Pawn = new();
        public static UObject? GetWorld() => World;
        public static PawnStub? GetControlledPawn() => Pawn;
    }
}

public class UObject { }
public sealed class BGW_EventCollection
{
    public static BGW_EventCollection Instance { get; } = new();
    public static BGW_EventCollection? Get(UObject? world) => world == null ? null : Instance;
    public event b1.EventDelDefine.Del_Void_FKeyEvent? Evt_OnKeyDownEvent;
    public event b1.EventDelDefine.Del_Void_FKeyEvent? Evt_OnKeyUpEvent;
    public int DownCount => Evt_OnKeyDownEvent?.GetInvocationList().Length ?? 0;
    public int UpCount => Evt_OnKeyUpEvent?.GetInvocationList().Length ?? 0;
    public void Down(FKey key) => Evt_OnKeyDownEvent?.Invoke(new FKeyEvent(key));
    public void Up(FKey key) => Evt_OnKeyUpEvent?.Invoke(new FKeyEvent(key));
    public void Reset() { Evt_OnKeyDownEvent = null; Evt_OnKeyUpEvent = null; }
}

namespace b1.EventDelDefine { public delegate void Del_Void_FKeyEvent(UnrealEngine.InputCore.FKeyEvent e); }
namespace b1 { public static class UGSE_EngineFuncLib { public static UnrealEngine.InputCore.FKey GetInputKey(UnrealEngine.InputCore.FKeyEvent e) => e.Key; } }
public static class Utils
{
    public static void TryRunOnGameThread(Action action) => action();
    public static int GamePadBindCount;
    public static readonly List<Action> GamePadCallbacks = new();
    public static void RegisterGamePadBind(CSharpModBase.Input.GamePadButton button, Action callback)
    {
        GamePadBindCount++;
        GamePadCallbacks.Add(callback);
    }
}

namespace WkAccess.BM
{
    public enum EnPageID
    {
        Death, ShrineMain, EquipMain, BagMain, Shop, EquipShop, TalentMain, LearnTalent, LearnLegacyTalent,
        Setting, NpcInteract, WeaponBuild, RoleWeaponBuild, EquipBuild, SoakingMain, Alchemy, MedicineRecipe,
        SoulSkillStrength, SoulSkillCollect, ChapterAward, CollectionMain, Map, Farm, TravelNotesMain, RoleMain,
        EditionAward, HuluStrength, WineStrength, BossReChallengeMain, BossIterationsMain, BossRushSettlement, BossIterationsAward
    }
    public static class GameState
    {
        public static bool IsInGame = true;
        public static bool IsTutorialMap;
        public static bool IsBattleMainShowing = true;
        public static int[] VisiblePages = Array.Empty<int>();
        public static bool IsPageOpen(int page) => false;
    }
}

namespace WkAccess.BM.UI
{
    public static class CgSpeaker { public static bool IsInCg; }
    public static class FpsSpeaker
    {
        static bool _realtime;
        public static bool Realtime { get => _realtime; set { _realtime = value; ActionRecorder.Hit("kb.fps.realtime"); } }
        public static void SpeakCurrent() => ActionRecorder.Hit("kb.speak.fps");
    }
    public static class NarrationFeedback { public static void ExportFromUserAction() => ActionRecorder.Hit("kb.menu.descriptionExport"); }
    public static class PlayerAttrMenu
    {
        public static bool IsOpen;
        public static void Toggle() { ActionRecorder.Hit("kb.ui.playerAttr"); IsOpen = !IsOpen; }
        public static void OnUp() { }
        public static void OnDown() { }
    }
    public static class ReviewMode
    {
        public static bool IsOpen;
        public static void Toggle() { IsOpen = !IsOpen; ActionRecorder.Hit("kb.menu.settings"); }
        public static void ReadCurrent() { }
        public static void Prev() { }
        public static void Next() { }
        public static void Close() { IsOpen = false; }
        public static bool TryHandleKey(FKey key, bool shift, bool ctrl, bool alt)
        {
            if (IsOpen && key.Equals(EKeys.PageUp))
            {
                ActionRecorder.Hit("fixed.review.pageup");
                return true;
            }
            return false;
        }
    }
    public static class SettingDescriptionReader
    {
        public static bool Active;
        public static bool IsCurrentPage() => Active;
        public static string? Read() => Active ? "夹具详情" : null;
    }
    public static class CollectionAnnouncer { public static bool IsCurrentPage() => false; public static string? GetCurrentDescription() => null; }
    public static class ShopAnnouncer { public static string? GetCurrentDescription() => null; }
    public static class BagItemTracker
    {
        public static string? ResolveCurrentName() => null;
        public static string? ResolveCurrentDescription() => null;
        public static int CurrentTalentId = 0;
    }
    public static class WeaponBuildAnnouncer { public static string? GetCurrentDescription() => null; }
    public static class EquipBuildAnnouncer { public static string? GetCurrentDescription() => null; }
    public static class FarmAnnouncer { public static string? GetCurrentDescription() => null; }
    public static class SpellBuildAnnouncer { public static bool IsSpellConfigView() => false; public static string? GetCurrentDescription() => null; }
    public static class TalentLearnGate { public static string? Suffix(int id) => ""; }
    public static class NpcInteractAnnouncer { public static string? GetCurrentDetailText(out int wineSlots) { wineSlots = 0; return null; } }
    public static class AlchemyAnnouncer { public static string? GetCurrentDescription() => null; }
    public static class SoulSkillStrengthAnnouncer { public static string? GetCurrentDescription() => null; }
    public static class ChapterAwardAnnouncer { public static bool IsCurrentPage() => false; public static string? GetCurrentDescription() => null; }
    public static class BossRushSettlementAnnouncer { public static bool IsCurrentPage() => false; public static string? GetCurrentDetail() => null; }
    public static class LearnLegacyTalentAnnouncer { public static string? GetCurrentDescription() => null; }
    public static class SoulCollectAnnouncer { public static string? GetCurrentRecordText() => null; }
    public static class PageHelpFacts { public static void Stop() { } }
}

namespace WkAccess.A11yMod.Features.Page
{
    public static class PageBrewingUpgradePolicy { public static string AppendWineSlot(string text, int slots) => text; }
}

namespace WkAccess.A11yMod.Features.Control
{
    public sealed class ControlLockAttemptToken
    {
        public static readonly ControlLockAttemptToken Shared = new();
        public int Snapshot => 0;
    }
    public static class ControlCameraInput
    {
        public static bool Shift, Ctrl, Alt;
        public static bool IsKeyDown(int vk) => vk == 0x10 ? Shift : vk == 0x11 ? Ctrl : vk == 0x12 && Alt;
        public static void Reset() => Shift = Ctrl = Alt = false;
    }
}

namespace WkAccess.BM.Features.Control
{
    public static class ControlGestureRules
    {
        public static bool IsStale(long now, long lastEventAt, int staleMs) => lastEventAt != 0 && now - lastEventAt > staleMs;
    }
}

namespace WkAccess.A11yMod
{
    using WkAccess.BM;
    using WkAccess.BM.Navigation;
    using WkAccess.BM.UI;

    internal static class GameWindow
    {
        public static bool Foreground = true;
        public static bool IsForeground() => Foreground;
    }
    internal static class KeyCapture
    {
        public static bool IsActive;
        public static bool TryKeyDown(FKey k) => IsActive;
        public static void ClearPress() { }
        public static void Cancel() { IsActive = false; }
    }
    internal static class NativeKeySettings
    {
        public static bool SuppressModKey(FKey key) => false;
        public static void ReleaseKey(FKey key) { }
    }
    internal static class KeyConfig
    {
        public static void Save(KeyTable.Entry entry) { }
        public static void ClearAll() { }
    }
    internal static class ConfirmSpeaker
    {
        public static bool IsHandling;
        public static void NotifyPlayerNav() { }
    }
    internal static class MenuGate
    {
        public static bool Allowed = true;
        public static bool UiInputMode() => false;
        public static bool CanOpenInBattle(out string why) { why = Allowed ? "" : "test-blocked"; return Allowed; }
    }
    internal static class SettingsMenu
    {
        public static bool IsOpen;
        public static bool CanPreviewSound;
        public static void Toggle() { ActionRecorder.Hit("kb.menu.settings"); IsOpen = !IsOpen; }
        public static void Open() => Toggle();
        public static void Close() { if (IsOpen) ActionRecorder.Hit("fixed.settings.escape"); IsOpen = false; }
        public static void OnUp() => ActionRecorder.Hit("fixed.settings.nav");
        public static void OnDown() => ActionRecorder.Hit("fixed.settings.nav");
        public static void OnLeft() => ActionRecorder.Hit("fixed.settings.nav");
        public static void OnRight() => ActionRecorder.Hit("fixed.settings.nav");
        public static void OnEnter() => ActionRecorder.Hit("fixed.settings.nav");
        public static void OnBack() => ActionRecorder.Hit("fixed.settings.back");
        public static void PreviewCurrentSound() { ActionRecorder.Hit("kb.sound.preview"); }
    }
    internal static class PadTableRuntime
    {
        public static bool IsReading => false;
        public static bool IsEditorActive => false;
        public static bool OnGameKeyDown(FKey key) => false;
        public static bool OnGameKeyUp(FKey key) => false;
    }
    internal static class PageHelpAction
    {
        public static bool IsOpen => false;
        public static Func<string, bool, string?>? ModKeyLabel { get; set; }
        public static bool TryOpen(bool pad) => false;
        public static void Stop() { }
    }
    internal static class PageHelpInput
    {
        public static void Start() { }
        public static void Stop() { }
        public static bool TryHandleKeyDown(FKey k, bool s, bool c, bool a) => false;
        public static bool TryHandleKeyUp(FKey k) => false;
        public static bool TryHandlePadDown(FKey k) => false;
        public static bool TryHandlePadUp(FKey k) => false;
    }
    internal static class ReviewShortcutAction { public static bool TryOpen(bool pad) => false; }
    internal static class ReviewShortcutGamepad
    {
        public static Action? ResetWorldInput { get; set; }
        public static void Reset() { }
        public static bool HandleKey(FKey k, bool down) => false;
    }
    internal static class QuickSlotAction
    {
        public static readonly (string Id, string Direction, int Position)[] Slots =
        {
            ("kb.item.left", "左", 3), ("kb.item.up", "上", 0), ("kb.item.right", "右", 1), ("kb.item.down", "下", 2),
        };
        public static bool TryUse(string id) { ActionRecorder.Hit(id); return true; }
        public static void SetPressedBindingProbe(Func<string, FKey?>? probe) { }
    }
    internal static class XInputPoller { public static void ResetBindingInput() { } }

    internal static class EnvironmentScanSpeaker
    {
        public static bool InputBlocked;
        public static bool IsInputPageBlocked() => InputBlocked;
        public static void OnInteractScanKey(bool fromKeyboard = false) => ActionRecorder.Hit("kb.scan.interact");
        public static void OnInteractScanKeyBack(bool fromKeyboard = false) => ActionRecorder.Hit("kb.scan.interactBack");
        public static void OnBuildingScanKey(bool fromKeyboard = false) => ActionRecorder.Hit("kb.scan.building");
        public static void OnBuildingScanKeyBack(bool fromKeyboard = false) => ActionRecorder.Hit("kb.scan.buildingBack");
        public static void OnEnemyScanKey(bool fromKeyboard = false) => ActionRecorder.Hit("kb.scan.enemy");
        public static void OnEnemyScanKeyBack(bool fromKeyboard = false) => ActionRecorder.Hit("kb.scan.enemyBack");
        public static void CancelCurrentScan() => ActionRecorder.Hit("$cancelScan");
    }
    internal static class BattleSpeaker
    {
        public static bool LastInteract;
        public static void OnStatusKeyShortPress(bool isInteractKey) { LastInteract = isInteractKey; ActionRecorder.Hit("kb.speak.status"); }
        public static void OnStaminaEnergyKeyShortPress(bool isInteractKey) { LastInteract = isInteractKey; ActionRecorder.Hit("kb.speak.staminaEnergy"); }
        public static void OnVigorFabaoKeyShortPress(bool isInteractKey) { LastInteract = isInteractKey; ActionRecorder.Hit("kb.speak.vigorFabao"); }
    }
    internal static class GameTargetLock
    {
        public static void LockScannedEnemy(bool alwaysForceSlot = false) => ActionRecorder.Hit("kb.world.lock");
    }
    internal static class MouseHoldKeys
    {
        public static void WheelUp() => ActionRecorder.Hit("kb.item.wheelUp");
        public static void WheelDown() => ActionRecorder.Hit("kb.item.wheelDown");
        public static void RecheckGates() { }
    }
    internal static class CameraTurnKeys
    {
        public static void RequestRecenter() => ActionRecorder.Hit("kb.camera.recenter");
    }
}

namespace WkAccess.BM.Navigation
{
    using WkAccess.A11yMod;
    public static class GamepadScheme { public static bool IsTypeA; }
    public enum ScanKind { Enemy, Building, Interact }
    public static class EnvironmentScanner { public static ScanKind LastSpokenKind = ScanKind.Enemy; }
    public static class RouteFollower
    {
        public static bool IsFollowing;
        public static void RequestRepath() => ActionRecorder.Hit("kb.route.repath");
    }
    public static class NavigationBeacon
    {
        public static bool IsEnabled;
        public static void SetEnabled(bool on) { IsEnabled = on; ActionRecorder.Hit("kb.beacon.toggle"); }
    }
    public static class WaypointSonar
    {
        public static bool Enabled = true;
        public static void HandleGamepadTap() { if (Enabled) ActionRecorder.Hit("kb.sonar.waypoint"); }
        public static bool HandleBackspace()
        {
            if (!Enabled) return false;
            ActionRecorder.Hit("kb.sonar.waypoint");
            return true;
        }
    }
    public static class MenuTreeBack { public static bool TryBack(out string detail) { detail = ""; return false; } }
    public static class NavMenu
    {
        public static long MenuRevision => 0;
        public enum Mode { Idle, Selecting, TeleportConfirm }
        public static Mode CurrentMode;
        public static bool IsLandmarkLocked, IsInteractLocked, EnemyLockUsable, HasEnemyLockOrNative;
        public static void OnUpShortPress() => ActionRecorder.Hit("kb.speak.heading");
        public static void OnNextNodeKey() => ActionRecorder.Hit("kb.speak.nextnode");
        public static void SpeakLockVitals() => ActionRecorder.Hit("kb.speak.vitals");
        public static void OnCurrentLockTeleportRequest() => ActionRecorder.Hit("kb.lock.teleport");
        public static void UnlockAll() => ActionRecorder.Hit("kb.lock.unlockAll");
        public static void OnLeftLongPress() => ActionRecorder.Hit("kb.lock.landmark");
        public static void OnLandmarkTeleportRequest() => ActionRecorder.Hit("kb.teleport.landmark");
        public static void OnInteractLongPress() => ActionRecorder.Hit("kb.lock.interact");
        public static void OnInteractTeleportRequest() => ActionRecorder.Hit("kb.teleport.interact");
        public static void OnDownLongPress() => ActionRecorder.Hit("kb.lock.enemy");
        public static void OnEnemyTeleportRequest() => ActionRecorder.Hit("kb.teleport.enemy");
        public static void SpeakEnemyLocked() => ActionRecorder.Hit("kb.scan.enemy");
        public static void SpeakInteractLocked() => ActionRecorder.Hit("kb.scan.interact");
        public static void OnShortPress() => ActionRecorder.Hit("kb.scan.building");
        public static void ToggleScannedBuilding() => ActionRecorder.Hit("kb.world.lock");
        public static void ToggleScannedInteract() => ActionRecorder.Hit("kb.world.lock");
        public static void OnUpLongPress()
        {
            ActionRecorder.Hit("kb.menu.story");
            if (CurrentMode == Mode.Idle) CurrentMode = Mode.Selecting; else CurrentMode = Mode.Idle;
        }
        public static bool OnBackspace()
        {
            if (CurrentMode == Mode.Idle) return false;
            ActionRecorder.Hit("fixed.story.back");
            CurrentMode = Mode.Idle;
            return true;
        }
        public static void OnUp() { }
        public static void OnDown() { }
        public static void OnConfirm() { }
        public static void OnTeleportConfirm() { }
        public static void OnTeleportChoiceSet(bool on) { }
        public static void OnTeleportRequest() { }
    }
}
