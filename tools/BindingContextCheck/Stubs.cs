using System;
using System.Collections.Generic;
using System.Linq;
using UnrealEngine.InputCore;
using WkAccess.A11yMod;
using WkAccess.BM;
using WkAccess.BM.UI;

namespace UnrealEngine.InputCore
{
    public record struct FKey(string Name);
}

namespace WkAccess.A11y
{
    internal static class A11yTolk
    {
        internal static readonly List<string> Calls = new();
        internal static void Reset() => Calls.Clear();
        internal static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
            => Calls.Add(text);
    }

    internal static class A11yLog
    {
        internal static void Info(string text) { }
        internal static void Warning(string text) { }
        internal static void Error(string text) { }
    }

    internal static class FailureLog
    {
        internal static readonly List<string> Reported = new();
        internal static void Reset() => Reported.Clear();
        internal static void Report(string module, string action, string stage, Exception ex, string fallback)
            => Reported.Add(stage + ":" + ex.GetType().Name);
        internal static void ReportCode(string module, string action, string stage, string code, string fallback)
            => Reported.Add(stage + ":" + code);
    }

    internal static class MonotonicClock
    {
        internal static long Now = 10000;
    }
}

namespace b1.Plugins.GSInput
{
    public enum EGSInputType { KeyboardMouse, Gamepad }
}

namespace b1
{
    using b1.Plugins.GSInput;

    public enum EnPageID
    {
        Story = 3, ShrineMain = 7, Death = 9, RoleMain = 12, EquipMain = 14, BagMain = 15,
        Shop = 25, EquipShop = 26, Confirm = 27, ConfirmThree = 28, TalentMain = 29, LearnTalent = 30,
        LearnLegacyTalent = 31, Setting = 33, SoakingMain = 41, MedicineRecipe = 43, Alchemy = 44,
        WeaponBuild = 46, RoleWeaponBuild = 47, EquipBuild = 48, NpcInteract = 51, CollectionMain = 52,
        ChapterAward = 53, TravelNotesMain = 55, Farm = 63, SoulSkillCollect = 72, SoulSkillStrength = 73,
        HuluStrength = 75, WineStrength = 76, EditionAward = 78, ShaderCompilingConfirm = 86, Map = 87,
        BossReChallengeMain = 90, BossIterationsMain = 91, BossRushSettlement = 92,
        BossIterationsAward = 94, GMConfirm = 97, InitSetting = 34, SettingInputKeyBoard = 35,
        SettingScreenDetail = 36, BrightnessSetting = 37, HDRSetting = 38,
    }

    public static class GSG
    {
        public static UIMgrStub? UIMgr = new UIMgrStub();
    }

    public sealed class UIMgrStub
    {
        public GSUIPage? Top { get; set; }
        public GSUIPage? GetStackTopUIPage() => Top;
    }

    public static class BGW_EnhancedInputMgrV2
    {
        public static EGSInputType CurrentType = EGSInputType.KeyboardMouse;
        public static EGSInputType GetCurrentInputType() => CurrentType;
    }
}

// The real GSUIPage lives in a global-using game namespace; the test surface only models the read APIs.
public sealed class BoolValue { public bool Value; }
public sealed class FakeButton { }
public class GSUIPage
{
    public int PageID { get; set; }
    public BoolValue IsShowing { get; set; } = new BoolValue();
    public FakeButton? Focus { get; set; } = new FakeButton();
    public bool Editable { get; set; }
    public bool ThrowFocus { get; set; }
    public FakeButton? GetFocusWidgetBtn() => ThrowFocus ? throw new InvalidOperationException("focus") : Focus;
    public bool HasEditableText() => Editable;
}
public sealed class UIBattleMainCon : GSUIPage { }
public sealed class UIModernUnknown : GSUIPage { }

namespace WkAccess.BM
{
    public static class GameState
    {
        static readonly HashSet<int> OpenPages = new();
        public static bool IsInGame = true;
        public static bool IsBattleMainShowing = true;
        public static void Reset() { IsInGame = true; IsBattleMainShowing = true; OpenPages.Clear(); }
        public static void SetPageOpen(int id, bool open) { if (open) OpenPages.Add(id); else OpenPages.Remove(id); }
        public static bool IsPageOpen(int id) => OpenPages.Contains(id);
    }
}

namespace WkAccess.BM.UI
{
    public static class ConfirmSpeaker { public static bool IsHandling; }
    public static class ReviewMode { public static bool IsOpen; }
    public static class PlayerAttrMenu { public static bool IsOpen; }
}

namespace WkAccess.BM.Navigation
{
    public static class RouteFollower { public static bool IsFollowing; }
}

namespace WkAccess.A11yMod
{
    using WkAccess.BM.UI;

    internal static class GamepadScheme { internal static bool IsTypeA = true; }
    internal static class GameWindow { internal static bool Foreground = true; internal static bool IsForeground() => Foreground; }
    internal static class SettingsMenu { internal static bool IsOpen; internal static bool CanPreviewSound; }
    internal static class NavMenu
    {
        public static long MenuRevision => 0;
        internal enum Mode { Idle, Selecting, TeleportConfirm }
        internal static Mode CurrentMode;
    }
    internal static class KeyCapture { internal static bool IsActive; }
    internal static class NativeKeySettings { internal static bool Capturing; }
    internal static class PadTableRuntime
    {
        internal static bool IsReading, IsEditorActive;
        internal static int DownCount, UpCount;
        internal static bool OnGameKeyDown(FKey key) { if (!IsReading && !IsEditorActive) return false; DownCount++; return true; }
        internal static bool OnGameKeyUp(FKey key) { if (!IsReading && !IsEditorActive) return false; UpCount++; return true; }
    }
    internal static class PageHelpFacts { internal static void Stop() { } }
    internal static class ReviewShortcutGamepad
    {
        internal static Action? ResetWorldInput;
        internal static bool HandleKey(FKey key, bool down) => false;
        internal static void Reset() { }
    }
    internal static class ReviewShortcutAction { internal static bool TryOpen(bool pad) => false; }
    internal static class QuickSlotAction
    {
        internal static readonly (string Id, string Direction, int Position)[] Slots =
            { ("kb.item.left", "左", 3), ("kb.item.up", "上", 0), ("kb.item.right", "右", 1), ("kb.item.down", "下", 2) };
        internal static Func<string, FKey?>? Probe;
        internal static bool TryUse(string id) => true;
        internal static void SetPressedBindingProbe(Func<string, FKey?>? probe) => Probe = probe;
    }
    internal static class XInputPoller
    {
        internal static Action ResetBindingInput = () => { };
    }

    // BindingInput only reads KeyName/Match and old labels. Deliberate stale values for migrated actions
    // make the “do not fall back to the old table” assertions meaningful.
    internal static class KeyTable
    {
        internal sealed class Entry { internal string Id = ""; internal string Label = ""; }
        static readonly Dictionary<string, Entry> Entries = new(StringComparer.Ordinal)
        {
            ["kb.scan.enemy"] = new Entry { Id = "kb.scan.enemy", Label = "I键" },
            ["kb.scan.building"] = new Entry { Id = "kb.scan.building", Label = "U键" },
            ["kb.scan.interact"] = new Entry { Id = "kb.scan.interact", Label = "O键" },
            ["kb.menu.settings"] = new Entry { Id = "kb.menu.settings", Label = "F3键" },
            ["kb.menu.descriptionExport"] = new Entry { Id = "kb.menu.descriptionExport", Label = "F8键" },
            ["kb.world.lock"] = new Entry { Id = "kb.world.lock", Label = "回车键" },
            ["kb.lock.teleport"] = new Entry { Id = "kb.lock.teleport", Label = "Shift+回车键" },
            ["kb.lock.unlockAll"] = new Entry { Id = "kb.lock.unlockAll", Label = "Alt+回车键" },
            ["kb.sound.preview"] = new Entry { Id = "kb.sound.preview", Label = "V键" },
        };
        internal static Entry? Get(string id) => Entries.TryGetValue(id, out var e) ? e : null;
        internal static string Describe(Entry e) => e.Label;
        internal static string KeyName(FKey key) => key.Name;
        internal static Entry? Match(FKey key, bool shift, bool ctrl, bool alt) => null;
    }

    internal interface IBindingStore
    {
        bool Has(string key);
        bool TryGetString(string key, out string value);
        bool TryGetBool(string key, out bool value);
        bool Commit(IReadOnlyDictionary<string, object?> changes);
    }

    // Default field initializer type required by ModBindingCore; tests replace it via ConfigureStore.
    internal sealed class WkConfigBindingStore : IBindingStore
    {
        public bool Has(string key) => false;
        public bool TryGetString(string key, out string value) { value = ""; return false; }
        public bool TryGetBool(string key, out bool value) { value = false; return false; }
        public bool Commit(IReadOnlyDictionary<string, object?> changes) => false;
    }

    internal sealed class MemoryBindingStore : IBindingStore
    {
        readonly Dictionary<string, object> _values = new(StringComparer.Ordinal);
        internal bool FailNext;
        internal int Commits;
        public bool Has(string key) => _values.ContainsKey(key);
        public bool TryGetString(string key, out string value)
        {
            if (_values.TryGetValue(key, out var v) && v is string s) { value = s; return true; }
            value = ""; return false;
        }
        public bool TryGetBool(string key, out bool value)
        {
            if (_values.TryGetValue(key, out var v) && v is bool b) { value = b; return true; }
            value = false; return false;
        }
        public bool Commit(IReadOnlyDictionary<string, object?> changes)
        {
            if (FailNext) { FailNext = false; return false; }
            foreach (var pair in changes)
            {
                if (pair.Value == null) _values.Remove(pair.Key);
                else _values[pair.Key] = pair.Value;
            }
            Commits++;
            return true;
        }
    }
}
