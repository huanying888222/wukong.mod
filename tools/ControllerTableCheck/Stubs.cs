global using HarmonyLib;
global using b1;
global using b1.UI.Comm;
global using B1UI.GSUI;
global using GSE.GSUI;
global using UnrealEngine.Runtime;
global using UnrealEngine.UMG;
global using UnrealEngine.InputCore;
global using WkAccess.A11y;
global using WkAccess.A11yMod;
global using WkAccess.A11yMod.Patches;
global using ControllerTableCheck;
using System.Collections;
using System.Runtime.CompilerServices;
using UnrealEngine.SlateCore;

namespace ControllerTableCheck
{
    /// <summary>替身外部动作账；只记录控件树、页面、输入/焦点/读屏/原生保存等外部可观察结果。</summary>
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
        public override string ToString() => string.IsNullOrEmpty(Name) ? "None" : Name;
    }
    public readonly record struct FVector2D(double X, double Y);
    public sealed class FText
    {
        public string Text = "";
        public static FText FromString(string s) => new() { Text = s };
        public override string ToString() => Text;
    }
    public class UClass { }
    public readonly record struct TSubclassOf<T>(UClass Class);
    public class UObject
    {
        static long next;
        public IntPtr Address = new(++next);
        public UObject? Outer;
        public UObject? GetOuter() => Outer;
        public UClass GetClass() => new();
    }
}

namespace UnrealEngine.SlateCore
{
    public enum EVerticalAlignment { VAlign_Fill, VAlign_Center }
    public enum EUINavigation { Left, Right, Up, Down }
    public enum ESlateVisibility { Visible, Collapsed, HitTestInvisible, SelfHitTestInvisible }
}

namespace UnrealEngine.InputCore
{
    public readonly record struct FKey(string Name)
    {
        public override string ToString() => Name ?? "None";
        public FName GetFName() => new(Name);
    }
    public static class EKeys
    {
        public static readonly FKey A = new("A"), B = new("B"), C = new("C"), V = new("V"), X = new("X"), Y = new("Y");
        public static readonly FKey Enter = new("Enter"), Escape = new("Escape"), BackSpace = new("BackSpace"), Delete = new("Delete");
        public static readonly FKey Up = new("Up"), Down = new("Down"), Left = new("Left"), Right = new("Right");
        public static readonly FKey F1 = new("F1"), F2 = new("F2"), F3 = new("F3"), Tab = new("Tab"), SpaceBar = new("SpaceBar");
        public static readonly FKey Gamepad_DPad_Up = new("Gamepad_DPad_Up"), Gamepad_DPad_Down = new("Gamepad_DPad_Down");
        public static readonly FKey Gamepad_DPad_Left = new("Gamepad_DPad_Left"), Gamepad_DPad_Right = new("Gamepad_DPad_Right");
        public static readonly FKey Gamepad_FaceButton_Bottom = new("Gamepad_FaceButton_Bottom"), Gamepad_FaceButton_Right = new("Gamepad_FaceButton_Right");
        public static readonly FKey Gamepad_FaceButton_Left = new("Gamepad_FaceButton_Left"), Gamepad_FaceButton_Top = new("Gamepad_FaceButton_Top");
        public static readonly FKey Gamepad_LeftThumbstick = new("Gamepad_LeftThumbstick"), Gamepad_RightThumbstick = new("Gamepad_RightThumbstick");
        public static readonly FKey Gamepad_Special_Left = new("Gamepad_Special_Left"), Gamepad_Special_Right = new("Gamepad_Special_Right");
        public static readonly FKey Gamepad_LeftShoulder = new("Gamepad_LeftShoulder"), Gamepad_RightShoulder = new("Gamepad_RightShoulder");
    }
}

namespace UnrealEngine.UMG
{
    public class UWidget : UObject
    {
        public UPanelWidget? Parent;
        public object? Slot;
        public bool Visible = true;
        public bool IsVisible() => Visible && !Removed;
        public ESlateVisibility Visibility = ESlateVisibility.Visible;
        public bool Removed;
        public UPanelWidget? GetParent() => Parent;
        public void SetVisibility(ESlateVisibility v) { Visibility = v; Visible = v != ESlateVisibility.Collapsed; }
        public FVector2D Scale = new(1, 1), Pivot = new(0.5, 0.5);
        public void SetRenderScale(FVector2D v) => Scale = v;
        public void SetRenderTransformPivot(FVector2D v) => Pivot = v;
        public FVector2D Translation;
        public void SetRenderTranslation(FVector2D v) => Translation = v;
        public bool IsValidLowLevel() => !Removed;
        public void RemoveFromParent()
        {
            if (Parent != null) Parent.RemoveChild(this); else { Removed = true; }
        }
    }
    public class UPanelWidget : UWidget
    {
        public readonly List<UWidget> Children = new();
        public int AddCalls;
        public void AddChild(UWidget w)
        {
            if (w.Parent != null) w.Parent.RemoveChild(w);
            AddCalls++;
            w.Parent = this;
            w.Slot ??= new UGridSlot();
            Children.Add(w);
            Removed = false;
            Probe.Add($"panel.add:{w.Address}");
        }
        public void RemoveChild(UWidget w)
        {
            if (Children.Remove(w)) { w.Parent = null; w.Slot = null; w.Removed = true; }
        }
    }
    public class UUserWidget : UWidget { public Dictionary<string, UWidget> Children = new(); }
    public class UTextBlock : UWidget
    {
        public string Text = "";
        public string GetText() => Text;
        public void SetText(FText text) => Text = text.Text;
    }
    public class UCanvasPanelSlot
    {
        public FVector2D GetPosition() => new(0, 0);
        public FVector2D GetSize() => new(240, 64);
        public void SetPosition(FVector2D p) { }
    }
    public class UGridSlot
    {
        public int Row = -1, Column = -1, RowSpan = 1;
        public EVerticalAlignment Alignment;
        public void SetVerticalAlignment(EVerticalAlignment value) => Alignment = value;
        public void SetRowSpan(int value) => RowSpan = value;
        public void SetRow(int row) { Row = row; Probe.Add("slot.row:" + row); }
        public void SetColumn(int col) { Column = col; }
    }
}

namespace GSE.GSUI
{
    public class GSUIView
    {
        public GSUIPage OwnerPage = null!;
        public UUserWidget? Root;
        public List<GSUIView> ChildViewList = new();
        public void Init(FName name, GSUIView parent, UUserWidget widget)
        {
            OwnerPage = parent.GetOwnerPage();
            Root = widget;
            parent.ChildViewList.Add(this);
        }
        public GSUIPage GetOwnerPage() => OwnerPage;
        public UUserWidget GetRootUserWidget() => Root!;
    }
    public class GSUIPage : GSUIView
    {
        bool blocked;
        public void SetBlockInput(EBlockInputReason reason, bool value)
        {
            blocked = value;
            Probe.Add($"page.block:{value}:{reason}");
        }
        public bool GetIsBlockInput() => blocked;
    }
}

namespace b1
{
    public enum EFocusReason { Init, ManualSet }
    public enum EBlockInputReason { Manual, PageBlock }
    public enum EnPageID { Setting = 33, EquipBuild, Farm, MedicineRecipe, Alchemy, SoulSkillCollect, SoulSkillStrength }
    public sealed class FCustomizedKeyConfig { public int UIWordID; }
    public sealed class FGamepadCustomizedInputDetailConfig
    {
        public List<FName> FirstMappableNames = new();
        public List<FName> SecondMappableNames = new();
    }
    public sealed class FGamepadCustomizedInputConfig
    {
        public List<FGamepadCustomizedInputDetailConfig> DetailConfigs = new();
    }
    public sealed class FInputSettingTracker
    {
        public Dictionary<FName, FCustomizedKeyConfig> MappableCustomizedKeyConfigs { get; } = new();
        public FGamepadTracker GamepadSetting { get; set; } = new();
        public sealed class FGamepadTracker
        {
            public Dictionary<BtlB1.ECustomizedInputType, FGamepadCustomizedInputConfig> GamepadCustomizedInputConfigs { get; } = new();
            public Dictionary<BtlB1.ECustomizedInputType, Dictionary<FName, FName>> CurMappableKeyDic { get; } = new();
            public int Saves;
            public bool ThrowApply;
            [MethodImpl(MethodImplOptions.NoInlining)]
            private void Apply()
            {
                Probe.Add("native.apply");
                if (ThrowApply) throw new IOException("native save failure");
                Saves++;
            }
            public void ApplyNative() => Apply();
        }
    }
}

namespace BtlB1 { public enum ECustomizedInputType { None, TypeA, TypeB } }

namespace b1.UI.Comm
{
    public class BUI_Button : UUserWidget
    {
        public string Tag = "";
        public int Focuses, Activations, NativeNavCalls;
        public int GetGSID() => 1;
        public bool NavigationInitialized;
        public readonly HashSet<EUINavigation> CustomDirections = new();
        public event Action<int>? OnGSButtonActived;
        public static Func<BUI_Button, bool>? FocusHook;
        public static BUI_Button? Focused;
        public void InitBindSetBtnState(BUI_Button? child) { }
        public void InitCustomWidgetNavigationDelegate() => NavigationInitialized = true;
        public void SetCustomWidgetNavigation(EUINavigation direction)
        {
            if (!NavigationInitialized) throw new InvalidOperationException("导航回调未注册");
            CustomDirections.Add(direction);
        }
        public void Activate()
        {
            Activations++;
            Probe.Add($"button.activate:{Tag}");
            OnGSButtonActived?.Invoke(1);
        }
        public void RaiseActivatedDirectly() => OnGSButtonActived?.Invoke(1);
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void SetFocusOn(EFocusReason reason = EFocusReason.Init)
        {
            Focuses++;
            Focused = this;
            Probe.Add($"button.focus:{Tag}:{reason}");
            if (FocusHook != null) FocusHook(this);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private UWidget OnCustomWidgetNavigation(EUINavigation navigation)
        {
            NativeNavCalls++;
            Probe.Add($"button.nativeNav:{Tag}:{navigation}");
            return this;
        }
        public UWidget? Navigate(EUINavigation navigation) => OnCustomWidgetNavigation(navigation);
    }
}

namespace B1UI.GSUI
{
    public enum ESettingInputStat { None, Keyboard, Gamepad }
    public enum ChangeReason { UiInit, UiClick, DataChange }
    public enum EUIWordID { None, Jump = 1, Dodge = 2 }
    public sealed class GSUIBiProp<T>
    {
        public T Value;
        public GSUIBiProp(T value) { Value = value; }
    }
    public class ConfigFixedItem
    {
        public int ConfigId;
        public string ConfigName;
        public ConfigFixedItem(int id, string name) { ConfigId = id; ConfigName = name; }
        public override string ToString() => ConfigName;
    }
    public class DSConfigData
    {
        public int ID;
        public GSUIBiProp<string> ConfigName = new("");
        public GSUIBiProp<bool> ConfigDisableState = new(false);
    }
    public class DSConfigFixedItemData : DSConfigData
    {
        public GSUIBiProp<ConfigFixedItem> CurSelectedItem = new(null!);
        public GSUIBiProp<bool> CanInput = new(true);
        public string[] Options = Array.Empty<string>();
        public Action? OnSwitched;
        public DSConfigFixedItemData(int id, string name, params string[] options)
        {
            ID = id; ConfigName.Value = name; Options = options;
            CurSelectedItem.Value = new ConfigFixedItem(0, options.Length == 0 ? "默认" : options[0]);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ChangeCurSelectedItemWithIdx(int index)
        {
            if (index < 0 || index >= Options.Length) return;
            CurSelectedItem.Value = new ConfigFixedItem(index, Options[index]);
            Probe.Add($"native.switch:{ID}:{index}");
            OnSwitched?.Invoke();
        }
    }
    public class DSSettingInput
    {
        public GSUIBiProp<ESettingInputStat> SettingInputStat = new(ESettingInputStat.Gamepad);
        public GSUIBiProp<BtlB1.ECustomizedInputType> CustomizedInputType = new(BtlB1.ECustomizedInputType.TypeA);
        public GSUIBiProp<List<DSConfigData>> KeyConfigDataList = new(new());
        public int SettingConfigCount = 100;
    }
    public class DSSetting { }
    public sealed class SettingItemPool
    {
        private List<VISettingFixedItem> ShowSettingItemList = new();
        private readonly VISettingInput _owner;
        public List<VISettingFixedItem> Rows => ShowSettingItemList;
        public SettingItemPool(VISettingInput owner) { _owner = owner; }
        public void Show(List<DSConfigData> list)
        {
            ShowSettingItemList.Clear();
            int idx = 0;
            foreach (var raw in list)
            {
                if (raw is not DSConfigFixedItemData data) continue;
                VISettingFixedItem row;
                if (idx < _owner.NativePool.Count) row = _owner.NativePool[idx];
                else
                {
                    var root = Fixtures.Template("native:" + data.ID);
                    _owner.Panel.AddChild(root);
                    row = new VISettingFixedItem(root, _owner, data);
                    _owner.NativePool.Add(row);
                }
                row.Bind(data);
                ShowSettingItemList.Add(row);
                idx++;
            }
            for (int i = idx; i < _owner.NativePool.Count; i++) _owner.NativePool[i].SetVisible(false);
            for (int i = 0; i < ShowSettingItemList.Count; i++)
            {
                var root = ShowSettingItemList[i].GetRootUserWidget();
                if (root.Slot is UGridSlot grid) { grid.SetRow(i); grid.SetColumn(0); }
            }
        }
    }
    public class VISettingFixedItem : GSUIView
    {
        private DSConfigFixedItemData DataStore = null!;
        private BUI_Button MainButton = null!;
        private BUI_Button? ChildMainButton;
        public VISettingFixedItem(UUserWidget root, GSUIView parent, DSConfigFixedItemData data)
        {
            OwnerPage = parent.GetOwnerPage();
            MainButton = (BUI_Button)root;
            ChildMainButton = root.Children.TryGetValue("BI_Btn", out var child) ? child as BUI_Button : null;
            Root = MainButton;
            Bind(data);
        }
        public void Bind(DSConfigFixedItemData data) { DataStore = data; }
        public DSConfigData GetDataStore() => DataStore;
        public BUI_Button GetBUIButton() => MainButton;
        public void SetVisible(bool visible) => MainButton.SetVisibility(visible ? ESlateVisibility.SelfHitTestInvisible : ESlateVisibility.Collapsed);
    }
    public class VISettingKeyboard : GSUIView
    {
        public UUserWidget BIKeyboradEnter;
        public VISettingKeyboard(UUserWidget root, GSUIView parent)
        {
            OwnerPage = parent.GetOwnerPage();
            BIKeyboradEnter = root;
        }
    }
    public class VISettingInput : GSUIView
    {
        private DSSettingInput DataStore = null!;
        private FInputSettingTracker InputSettingTracker = null!;
        private UUserWidget BISettingFixedItem = null!;
        public VISettingKeyboard Keyboard;
        public UPanelWidget KeyboardPanel = new();
        private SettingItemPool ItemPool = null!;
        public UPanelWidget Panel = new();
        public readonly List<VISettingFixedItem> NativePool = new();
        public static DSSettingInput? NextData;
        public static FInputSettingTracker? NextTracker;
        public DSSettingInput Store => DataStore;
        public FInputSettingTracker Tracker => InputSettingTracker;
        public List<VISettingFixedItem> NativeRows => ItemPool.Rows;
        public UUserWidget Template => BISettingFixedItem;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public VISettingInput(UUserWidget refWidget, GSUIView parent)
        {
            OwnerPage = parent.GetOwnerPage();
            DataStore = NextData ?? new DSSettingInput();
            InputSettingTracker = NextTracker ?? new FInputSettingTracker();
            BISettingFixedItem = Fixtures.Template("template");
            Panel.AddChild(BISettingFixedItem);
            var original = Fixtures.Template("自定义按键");
            KeyboardPanel.AddChild(original);
            Keyboard = new VISettingKeyboard(original, this);
            ItemPool = new SettingItemPool(this);
            ItemPool.Show(DataStore.KeyConfigDataList.Value);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void OnChangeKeyConfigDataList(ChangeReason reason, List<DSConfigData>? oldValue, List<DSConfigData> newValue)
            => ItemPool.Show(newValue);
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void UpdatePageSwitch(bool force)
        {
            Probe.Add($"native.switchpage:{force}");
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnReset(DSSetting setting)
        {
            Probe.Add("native.reset");
            ItemPool.Show(DataStore.KeyConfigDataList.Value);
        }
        public void Rebuild() => OnChangeKeyConfigDataList(ChangeReason.DataChange, null, DataStore.KeyConfigDataList.Value);
        public void SetRows(List<DSConfigData> next)
        {
            DataStore.KeyConfigDataList.Value = next;
            OnChangeKeyConfigDataList(ChangeReason.UiClick, null, next);
        }
        public void SwitchDevice(ESettingInputStat stat)
        {
            DataStore.SettingInputStat.Value = stat;
            UpdatePageSwitch(true);
        }
    }
    public static class GSB1UIUtil
    {
        public static readonly Dictionary<int, string> Words = new() { [1] = "跳跃", [2] = "闪避" };
        public static string? GetUIWordDescFText(EUIWordID id) => Words.TryGetValue((int)id, out var name) ? name : null;
    }
    public class UISetting : GSUIPage
    {
        private VISettingInput? SettingInput;
        private int Backs, Hides, Destroys, Shows;
        public int BackCalls => Backs;
        public int HideCalls => Hides;
        public int DestroyCalls => Destroys;
        public int ShowCalls => Shows;
        public static bool AutoCreateInput = true;
        public VISettingInput? Input => SettingInput;
        public UISetting()
        {
            OwnerPage = this;
            if (AutoCreateInput) SettingInput = new VISettingInput(new UUserWidget(), this);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void DoUIAsTopingImpl() { Shows++; Probe.Add("native.top"); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void OnUITempHide() { Hides++; Probe.Add("native.hide"); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void OnUIPageDestructImpl() { Destroys++; Probe.Add("native.destroy"); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void DoUIActionBack() { Backs++; Probe.Add("native.back"); }
        public void ShowTop() => DoUIAsTopingImpl();
        public void Hide() => OnUITempHide();
        public void Destroy() => OnUIPageDestructImpl();
        public void Back() => DoUIActionBack();
    }
}

namespace GSE.GSUI
{
    public static class GSUIUtil
    {
        public static UWidget? FindChildWidget(UUserWidget root, string name)
            => root.Children.TryGetValue(name, out var item) ? item : null;
    }
    public static class GSUIPanelSlotHelper
    {
        public static void WidgetSlotCopy(UWidget from, UWidget to)
        {
            if (to.Slot is UGridSlot target && from.Slot is UGridSlot source)
            {
                target.Row = source.Row;
                target.Column = source.Column;
            }
        }
    }
}

namespace b1
{
    public static class UGSE_UMGFuncLib
    {
        public static Func<UUserWidget>? Factory;
        public static int CreateCalls;
        public static UUserWidget? CreateUserWidgetWithClass(UObject context, TSubclassOf<UObject> cls)
        {
            CreateCalls++;
            Probe.Add("ugm.create");
            return Factory?.Invoke();
        }
    }
}

namespace WkAccess.BM
{
    public static class GameState
    {
        public static bool PageOpen = true;
        public static bool IsPageOpen(int id) => PageOpen && id == (int)EnPageID.Setting;
    }
}

namespace WkAccess.BM.UI
{
    public static class B1WidgetResolvers
    {
        public static string? ResolveLocKey(string? raw) => raw;
        public static bool LooksLikeLocKey(string? raw) => raw?.StartsWith("FUSt", StringComparison.Ordinal) == true;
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
        public static void Advance(long ms) => Now += ms;
    }
    public static class A11yTolk
    {
        public static readonly List<string> Said = new();
        public static readonly List<bool> Interrupts = new();
        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false)
        {
            Said.Add(text);
            Interrupts.Add(interrupt);
            Probe.Add($"speak:{text}:interrupt={interrupt}");
        }
    }
    public static class A11yLog
    {
        public static readonly List<string> Infos = new(), Warnings = new(), Errors = new();
        public static void Info(string text) { Infos.Add(text); Probe.Add("log.info"); }
        public static void Warning(string text) { Warnings.Add(text); Probe.Add("log.warning"); }
        public static void Error(string text) { Errors.Add(text); Probe.Add("log.error"); }
    }
}

namespace WkAccess.BM.Navigation { }

namespace ControllerTableCheck
{
    public static class Fixtures
    {
        public static BUI_Button Template(string label)
        {
            var root = new BUI_Button { Tag = label };
            var inner = new BUI_Button { Tag = label + ":inner" };
            var text = new UTextBlock { Text = label };
            inner.Children["TxtName"] = text;
            root.Children["BI_Btn"] = inner;
            return root;
        }
        public static BUI_Button AttachNative(string label, UPanelWidget panel)
        {
            var root = Template(label);
            panel.AddChild(root);
            return root;
        }
        public static string LabelOf(BUI_Button button)
            => button.Children.TryGetValue("BI_Btn", out var inner)
               && ((UUserWidget)inner).Children.TryGetValue("TxtName", out var text)
                ? ((UTextBlock)text).Text : "";
        public static void ResetStatics()
        {
            UGSE_UMGFuncLib.Factory = () => Template("");
            UGSE_UMGFuncLib.CreateCalls = 0;
            BUI_Button.Focused = null;
#if !BEFORE
            BUI_Button.FocusHook = b => NativeGamepadSettings.OnFocus(b) || PadTableRuntime.OnFocus(b);
#endif
            VISettingInput.NextData = null;
            VISettingInput.NextTracker = null;
            UISetting.AutoCreateInput = true;
            WkAccess.BM.GameState.PageOpen = true;
            WkAccess.A11y.GameWindow.Foreground = true;
            MonotonicClock.Now = 1000;
        }
    }
}
