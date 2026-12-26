global using HarmonyLib;
global using b1;
global using B1UI.GSUI;
global using GSE.GSUI;
global using UnrealEngine.Runtime;
global using UnrealEngine.UMG;
global using UnrealEngine.InputCore;
global using WkAccess.A11y;
global using WkAccess.A11yMod;
global using NativeUnbindCheck;
using System.Runtime.CompilerServices;

namespace NativeUnbindCheck
{
    /// <summary>替身事件账：仅记录外部游戏对象/读屏/线程投递的可观察动作，不参与生产判定。</summary>
    public static class Probe
    {
        public static readonly List<string> Events = new();
        public static void Add(string value) => Events.Add(value);
        public static void Clear() => Events.Clear();
    }
}

namespace UnrealEngine.Runtime
{
    public readonly record struct FName(string Name)
    {
        public override string ToString() => Name ?? "None";
    }
    public class FText
    {
        public string Text = "";
        public static FText FromString(string text) => new() { Text = text };
        public override string ToString() => Text;
    }
    public class UObject
    {
        static long next;
        public IntPtr Address = new(++next);
        public UObject? Outer;
        public UObject? GetOuter() => Outer;
    }
}

namespace UnrealEngine.SlateCore
{
    public enum EUINavigation { Left, Right, Up, Down }
    public enum ESlateVisibility { Visible, Collapsed, HitTestInvisible }
}

namespace UnrealEngine.UMG
{
    public class UWidget : UObject
    {
        public bool Visible = true;
        public UnrealEngine.SlateCore.ESlateVisibility Visibility;
        public bool IsVisible() => Visible;
        public void SetVisibility(UnrealEngine.SlateCore.ESlateVisibility v)
        {
            Visibility = v;
            Visible = v != UnrealEngine.SlateCore.ESlateVisibility.Collapsed;
        }
        public UnrealEngine.SlateCore.ESlateVisibility GetVisibility() => Visibility;
    }
    public class UUserWidget : UWidget { }
    public class UImage : UWidget { }
    public class UTextBlock : UWidget
    {
        public string Text = "";
        public string GetText() => Text;
        public void SetText(FText t) => Text = t.ToString();
    }
}

namespace UnrealEngine.InputCore
{
    public readonly record struct FKey(string Name)
    {
        public FName GetFName() => new(Name);
        public override string ToString() => Name;
    }
    public static class EKeys
    {
        public static readonly FKey Escape = new("Escape"), BackSpace = new("BackSpace"), Delete = new("Delete");
        public static readonly FKey B = new("B"), V = new("V"), F6 = new("F6"), F7 = new("F7");
        public static readonly FKey Enter = new("Enter"), Right = new("Right"), Left = new("Left");
    }
}

namespace GSE.GSUI { public class GSUIView { } }

namespace b1
{
    public enum EFocusReason { Init, ManualSet }
    public enum EGSInputTab { Comm, Battle, System, Other }
    public enum EConflictType { NoConflict, BattleConflict, SystemConflict, BothConflict }
    public enum ECustomizedKeyUnlockCondition { Always, Locked }
    public struct FCustomizedKeyConfig
    {
        public int UIWordID;
        public int ChangeType;
        public EGSInputTab InputTab;
        public ECustomizedKeyUnlockCondition UnlockCondition;
    }
    public class BUI_Button : UUserWidget
    {
        public int Focuses;
        public VISettingKeyConfigItem? Owner;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void SetFocusOn(EFocusReason reason = EFocusReason.Init)
        {
            Focuses++;
            Probe.Add($"button.focus:{Owner?.ConfigDStore.MappableName}:{reason}");
            NativeKeySettings.OnFocus(this);
        }
    }
    public static class UGSE_UMGFuncLib
    {
        public static FKey GetKeyWithName(FName name) => new(name.Name);
    }
    public class FInputSettingTracker
    {
        public FKeyboardTracker KeyboardSetting = new();
        public class FKeyboardTracker
        {
            Dictionary<FName, FName> CurMappableKeyDic { get; set; } = new();
            Dictionary<FName, FName> UserMappableKeyDic { get; set; } = new();
            Dictionary<FName, FName> DefaultMappableKeyDic = new();
            public Dictionary<FName, FCustomizedKeyConfig> Configs = new();
            public Dictionary<FName, FName> AppliedMapping = new();
            public List<(string Id, string Key)> SavedSettings = new();
            public int Saves;
            public bool RejectKey, ThrowKey, ThrowAfterChange, ThrowUpdate, ThrowApply;

            public void Add(string id, string key, EGSInputTab tab = EGSInputTab.Battle, bool locked = false,
                bool disabled = false, int changeType = 0)
            {
                var n = new FName(id);
                CurMappableKeyDic[n] = UserMappableKeyDic[n] = DefaultMappableKeyDic[n] = new(key);
                Configs[n] = new FCustomizedKeyConfig
                {
                    InputTab = tab,
                    ChangeType = changeType,
                    UnlockCondition = locked ? ECustomizedKeyUnlockCondition.Locked : ECustomizedKeyUnlockCondition.Always,
                };
            }
            public FKey GetKeySnapshot(FName id) => new(CurMappableKeyDic.TryGetValue(id, out var key) ? key.Name : "None");
            public bool IsUnlock(ECustomizedKeyUnlockCondition c) => c != ECustomizedKeyUnlockCondition.Locked;
            public FKey GetCurKey(FName id) => GetKeySnapshot(id);
            public Dictionary<FName, FCustomizedKeyConfig> MappableCustomizedKeyConfigs => Configs;
            public string SnapshotForLog()
                => string.Join(",", CurMappableKeyDic.OrderBy(x => x.Key.Name).Select(x => x.Key + "=" + x.Value));

            [MethodImpl(MethodImplOptions.NoInlining)]
            public bool IsInWhiteList(FName key)
                => key.Name is not ("Forbidden" or "None" or "Invalid");
            public bool IsInWhiteList(FKey key) => IsInWhiteList(key.GetFName());

            [MethodImpl(MethodImplOptions.NoInlining)]
            public bool ReplaceKey(FName id, FName key, out EUIWordID message)
            {
                message = 0;
                Probe.Add($"ReplaceKey.enter:{id}={key}");
                if (ThrowKey) { Probe.Add("ReplaceKey.throw"); throw new InvalidOperationException("native clear failure"); }
                if (!IsInWhiteList(key) || RejectKey || !Configs.TryGetValue(id, out var cfg) || cfg.ChangeType == 1)
                {
                    Probe.Add("ReplaceKey.reject");
                    return false;
                }
                bool had = CurMappableKeyDic.ContainsKey(id);
                CurMappableKeyDic[id] = key;
                if (ThrowAfterChange) { Probe.Add("ReplaceKey.throw-after-change"); throw new InvalidOperationException("native partial failure"); }
                Probe.Add($"ReplaceKey.accept:{id}={key}");
                return had;
            }

            // 原生会把这些值都当普通物理键计数；空键适配必须在以下四条和全会话判断处补规则。
            [MethodImpl(MethodImplOptions.NoInlining)]
            public EConflictType GetConflictType(FName key) => GetConflictType(key, EGSInputTab.Battle);

            [MethodImpl(MethodImplOptions.NoInlining)]
            public int GetMappableKeyNum(FName key) => CurMappableKeyDic.Count(x => x.Value == key);

            [MethodImpl(MethodImplOptions.NoInlining)]
            public EConflictType GetConflictType(FName key, EGSInputTab tab)
                => CurMappableKeyDic.Count(x => x.Value == key
                    && NativeKeyModel.SameContext((int)Configs[x.Key].InputTab, (int)tab)) > 1
                    ? (tab == EGSInputTab.System ? EConflictType.SystemConflict : EConflictType.BattleConflict)
                    : EConflictType.NoConflict;

            [MethodImpl(MethodImplOptions.NoInlining)]
            public bool CheckAllKeysHasConflict()
            {
                var rows = CurMappableKeyDic.ToArray();
                for (int i = 0; i < rows.Length; i++)
                    for (int j = i + 1; j < rows.Length; j++)
                        if (rows[i].Value == rows[j].Value && NativeKeyModel.SameContext(
                            (int)Configs[rows[i].Key].InputTab, (int)Configs[rows[j].Key].InputTab))
                            return true;
                return false;
            }

            public void Replace(FName id, FKey key)
            {
                if (ThrowKey) throw new InvalidOperationException("native key failure");
                if (RejectKey) return;
                CurMappableKeyDic[id] = key.GetFName();
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public bool ConfirmReplace()
            {
                Probe.Add("ConfirmReplace");
                if (CheckAllKeysHasConflict()) { Probe.Add("ConfirmReplace.conflict"); return false; }
                Apply();
                return true;
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public void Apply()
            {
                Probe.Add("Apply");
                if (ThrowApply) throw new InvalidOperationException("save failure");
                Saves++;
                AppliedMapping = new Dictionary<FName, FName>(CurMappableKeyDic);
                SavedSettings = CurMappableKeyDic.Select(x => (x.Key.Name, x.Value.Name)).ToList();
                UserMappableKeyDic = new Dictionary<FName, FName>(CurMappableKeyDic);
            }

            [MethodImpl(MethodImplOptions.NoInlining)]
            public void ResumeToDefault()
            {
                Probe.Add("ResumeToDefault");
                CurMappableKeyDic = new Dictionary<FName, FName>(DefaultMappableKeyDic);
                Apply();
            }

            public void ResumeToUser()
            {
                Probe.Add("ResumeToUser");
                CurMappableKeyDic = new Dictionary<FName, FName>(UserMappableKeyDic);
            }
        }
    }
}

namespace B1UI.GSUI
{
    public enum EUIWordID { Interact = 788 }
    public static class GSB1UIUtil
    {
        public static Dictionary<int, string> Words = new() { { 788, "互动" } };
        public static string? GetUIWordDescFText(EUIWordID id) => Words.TryGetValue((int)id, out var name) ? name : null;
    }
    public class Prop<T>
    {
        public T Value;
        public Prop(T value) => Value = value;
    }
    public class DSConfigReplaceKeyData
    {
        public FName MappableName;
        public FCustomizedKeyConfig KeyConfig;
        public Prop<string> ConfigName = new("");
        public Prop<bool> ConfigDisableState = new(false);
    }
    public class DSSettingKeyConfigItem
    {
        public Prop<bool> StartChange = new(false);
        public Action<bool, bool>? Changed;
        public void SetStartChange(bool value)
        {
            bool old = StartChange.Value;
            StartChange.Value = value;
            if (old != value) Changed?.Invoke(old, value);
        }
    }
    public class DSKey
    {
        public FKey Key;
        public DSKey(FKey key) => Key = key;
    }
    public class DSSetting
    {
        public Dictionary<FKey, DSKey> KeyMap = new();
        public void UpdateKeyStat() => Probe.Add("UpdateKeyStat");
    }
    public class DSTabBase
    {
        public Prop<int> Id;
        public Prop<FText> Name;
        public Prop<bool> Visable = new(true);
        public bool Locked;
        public DSTabBase(int id, string name) { Id = new(id); Name = new(FText.FromString(name)); }
    }
    public class DSTabList
    {
        public List<DSTabBase> Tabs = new() { new(0, "通用"), new(1, "战斗"), new(2, "系统") };
        public List<DSTabBase> GetTabListByGroup() => Tabs;
        public DSTabBase? GetTabDataById(int id) => Tabs.FirstOrDefault(x => x.Id.Value == id);
        public bool CheckTabCanClickById(int id) => GetTabDataById(id)?.Locked == false;
    }
    public class DSSettingInputKeyBoard
    {
        public Prop<int> WorkingTab = new(1);
        public Prop<bool> IsShowBlock = new(false);
        public DSTabList SecTabList = new();
    }
    public static class GenASettingInputKeyBoard
    {
        public static UISettingInputKeyBoard? Page;
        public static void SwitchTab(int id, string source, object? reason) => Page?.SwitchTab(id);
    }
    public class VISettingKeyConfigItem
    {
        public static List<VISettingKeyConfigItem> All = new();
        public DSSetting SettingDStore = new();
        public UImage ImgKeyIcon = new();
        public UTextBlock TxtKeyName = new();
        public FKey DisplayedKey;
        internal DSConfigReplaceKeyData ConfigDStore;
        internal DSSettingKeyConfigItem DataStore = new();
        internal FInputSettingTracker InputSettingTracker;
        readonly UUserWidget root;
        readonly BUI_Button button;
        public static FInputSettingTracker FactoryTracker = new();
        public string Id => ConfigDStore.MappableName.ToString();
        public FKey Key => InputSettingTracker.KeyboardSetting.GetCurKey(ConfigDStore.MappableName);
        public EGSInputTab Tab => ConfigDStore.KeyConfig.InputTab;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public VISettingKeyConfigItem(UUserWidget widget, GSUIView parent, DSConfigReplaceKeyData config)
        {
            All.Add(this);
            ConfigDStore = config;
            InputSettingTracker = FactoryTracker;
            root = widget;
            button = new() { Outer = widget, Owner = this };
            DataStore.Changed = (old, current) => OnChangeStartChange(0, old, current);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void UpdateKey()
        {
            if (InputSettingTracker.KeyboardSetting.ThrowUpdate) throw new InvalidOperationException("native redraw failure");
            var key = InputSettingTracker.KeyboardSetting.GetCurKey(ConfigDStore.MappableName);
            DisplayedKey = key;
            Probe.Add($"UpdateKey:{ConfigDStore.MappableName}:{key}");
        }
        public UUserWidget GetRootUserWidget() => root;
        public BUI_Button GetBUIButton() => button;
        public void Focus()
        {
            MainButton_OnGSButtonFocused(0);
        }
        public void Activate() => MainButton_OnGSButtonActived(0);
        public void Send(FKey key) => TryChangeKey(key);
        public void Release(FKey key) => OnInputSettingRelease(key.GetFName());

        [MethodImpl(MethodImplOptions.NoInlining)]
        void MainButton_OnGSButtonFocused(int value) { }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void MainButton_OnGSButtonActived(int value) => DataStore.SetStartChange(true);

        [MethodImpl(MethodImplOptions.NoInlining)]
        void OnChangeStartChange(int reason, bool old, bool current)
        {
            Probe.Add($"capture.{(current ? "on" : "off")}:{ConfigDStore.MappableName}");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void OnInputSettingRelease(FName key) { }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void TryChangeKey(FKey key)
        {
            Probe.Add($"TryChangeKey:{ConfigDStore.MappableName}:{key}");
            if (!DataStore.StartChange.Value) return;
            InputSettingTracker.KeyboardSetting.Replace(ConfigDStore.MappableName, key);
            DataStore.SetStartChange(false);
        }
    }
    public class UISettingInputKeyBoard
    {
        public DSSettingInputKeyBoard DataStore = new();
        public bool ThrowTab;
        public int Backs, DefaultFocus;
        public void SwitchTab(int id)
        {
            int old = DataStore.WorkingTab.Value;
            DataStore.WorkingTab.Value = id;
            OnChangeWorkingTab(null, old, id);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void OnChangeWorkingTab(object? reason, int old, int current)
        {
            Probe.Add($"tab:{old}->{current}");
            if (ThrowTab) throw new InvalidOperationException("switch failure");
            foreach (var row in VISettingKeyConfigItem.All) row.GetRootUserWidget().Visible = (int)row.Tab == current;
            ResetFocus();
        }
        public void Show() => DoUIAsTopingImpl();
        public void Hide() => OnUITempHide();
        public void Destroy() => OnUIPageDestructImpl();
        public void Back() => DoUIActionBack();
        public void Restore() => ResetFocus();
        public void Conflict() => DontHideEvent();
        public void ResetPrompt() => OnUIActionReset();

        [MethodImpl(MethodImplOptions.NoInlining)]
        void DoUIAsTopingImpl() => GenASettingInputKeyBoard.Page = this;

        [MethodImpl(MethodImplOptions.NoInlining)]
        void OnUITempHide() { }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void OnUIPageDestructImpl() { }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void ResetFocus()
        {
            DefaultFocus++;
            VISettingKeyConfigItem.All.FirstOrDefault(x => (int)x.Tab == DataStore.WorkingTab.Value)?.GetBUIButton().SetFocusOn();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void DoUIActionBack() => Backs++;

        [MethodImpl(MethodImplOptions.NoInlining)]
        void DontHideEvent() { }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void OnUIActionReset() { }
    }
}

namespace WkAccess.BM.UI
{
    public static class B1WidgetResolvers
    {
        public static Dictionary<string, string> Names = new();
        public static string? ResolveLocKey(string? s) => s != null && Names.TryGetValue(s, out var n) ? n : s;
        public static bool LooksLikeLocKey(string? s) => s?.Contains('.') == true;
    }
}

namespace WkAccess.BM.Locale
{
    internal static class KeyNameLocale
    {
        internal static Dictionary<string, string> KeyNameMap = new()
        {
            { "Icon_Keyboard_SpaceBar", "空格键" },
            { "Icon_Keyboard_LeftMouseButton", "鼠标左键" },
            { "Icon_Keyboard_RightMouseButton", "鼠标右键" },
        };
    }
}

namespace WkAccess.A11y
{
    public static class GameWindow
    {
        public static bool Foreground = true;
        public static bool IsForeground() => Foreground;
    }
    public static class MonotonicClock
    {
        public static long Now = 1000;
    }
    public static class FThreading
    {
        public static bool Defer;
        public static List<Action> Pending = new();
        public static void RunOnGameThread(Action action)
        {
            Probe.Add("post-ui");
            if (Defer) Pending.Add(action);
            else action();
        }
        public static void Drain()
        {
            var all = Pending.ToArray();
            Pending.Clear();
            foreach (var a in all) a();
        }
    }
    public static class A11yTolk
    {
        public static List<string> Said = new();
        public static List<bool> Interrupts = new();
        public static void Speak(string text, bool interrupt = false)
        {
            Said.Add(text);
            Interrupts.Add(interrupt);
            Probe.Add($"speak:{text}:interrupt={interrupt}");
        }
    }
    public static class A11yLog
    {
        public static List<string> Errors = new();
        public static List<string> Warnings = new();
        public static List<string> Infos = new();
        public static void Info(string text) { Infos.Add(text); Probe.Add("log.info"); }
        public static void Warning(string text) { Warnings.Add(text); Probe.Add("log.warning"); }
        public static void Error(string text) { Errors.Add(text); Probe.Add("log.error"); }
    }
}

namespace WkAccess.A11yMod
{
    internal static class KeyTable
    {
        internal sealed class Entry { public string Id = "", Name = ""; public bool PlayerEditable = true; }
        public static Dictionary<string, Entry> Bindings = new();
        public static string KeyName(FKey key) => key.Name;
        public static string KeyText(FKey key)
        {
            var name = KeyName(key);
            if (name.Length == 1 && char.IsLetter(name[0])) return name + "键";
            return name switch
            {
                "SpaceBar" => "空格键",
                "LeftMouseButton" => "鼠标左键",
                "RightMouseButton" => "鼠标右键",
                "BackSpace" => "退格键",
                "Enter" => "回车键",
                "Escape" => "Esc键",
                "Delete" => "Delete键",
                _ => name + "键",
            };
        }
    }
}
