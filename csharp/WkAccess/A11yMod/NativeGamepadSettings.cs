using System.Collections;
using UnrealEngine.Runtime;
using UnrealEngine.UMG;
using WkAccess.A11y;
using WkAccess.BM;

namespace WkAccess.A11yMod;

/// <summary>
/// 原生“设置 → 控制器”的只读朗读适配。选项、对换和保存仍只由游戏执行；
/// 本类只观察当前页、当前行及游戏的真实绑定。非手柄设备、非焦点、旧控件或卸载后一律不发言、不改配置。
/// </summary>
internal static class NativeGamepadSettings
{
    static VISettingInput? _view;
    static GSUIPage? _owner;
    internal static bool IsShown(VISettingInput view) => _pageActive && ReferenceEquals(_view, view);
    static DSSettingInput? _data;
    static FInputSettingTracker? _tracker;
    static DSConfigFixedItemData? _focused;
    static readonly Dictionary<IntPtr, DSConfigFixedItemData> Rows = new();
    static readonly List<DSConfigFixedItemData> Items = new();
    static string _last = "";
    static long _lastAt;
    static int _lastId = -1;
    static bool _pageActive;

    static object? Member(object? obj, string name)
    {
        if (obj == null) return null;
        try
        {
            var property = AccessTools.Property(obj.GetType(), name);
            if (property != null) return property.GetValue(obj);
        }
        catch { }
        try { return AccessTools.Field(obj.GetType(), name)?.GetValue(obj); }
        catch { return null; }
    }

    static T? FieldValue<T>(object? obj, string name) where T : class => Member(obj, name) as T;

    static bool Visible => _pageActive && GameWindow.IsForeground() && GameState.IsPageOpen((int)EnPageID.Setting)
        && _data?.SettingInputStat.Value == ESettingInputStat.Gamepad;

    /// <summary>当前在 ItemPool 中实际展示、且仍属于当前数据表的原生行；池里被回收隐藏的旧行不算。</summary>
    internal static List<VISettingFixedItem> CurrentRows(VISettingInput view)
    {
        var result = new List<VISettingFixedItem>();
        var data = FieldValue<DSSettingInput>(view, "DataStore");
        var pool = Member(view, "ItemPool");
        var shown = Member(pool, "ShowSettingItemList") as IEnumerable;
        var current = data?.KeyConfigDataList.Value;
        if (shown == null || current == null) return result;
        foreach (var item in shown)
        {
            if (item is not VISettingFixedItem row) continue;
            if (row.GetDataStore() is not DSConfigFixedItemData dataStore) continue;
            if (current.Contains(dataStore)) result.Add(row);
        }
        return result;
    }

    internal static int CurrentRowCount(VISettingInput view)
    {
        var pool = Member(view, "ItemPool");
        var shown = Member(pool, "ShowSettingItemList") as IEnumerable;
        return shown == null ? 0 : shown.Cast<object>().Count();
    }

    public static void Refresh(VISettingInput view)
    {
        var previous = _focused;
        bool samePage = ReferenceEquals(_view, view);
        _owner = view.GetOwnerPage();
        _view = view;
        _pageActive = true;
        _data = FieldValue<DSSettingInput>(view, "DataStore");
        _tracker = FieldValue<FInputSettingTracker>(view, "InputSettingTracker");
        Rows.Clear();
        Items.Clear();
        _focused = null;
        if (!samePage) { _last = ""; _lastId = -1; _lastAt = 0; }
        var list = _data?.KeyConfigDataList.Value;
        if (list != null) Items.AddRange(list.OfType<DSConfigFixedItemData>());
        foreach (var row in CurrentRows(view))
        {
            if (row.GetDataStore() is not DSConfigFixedItemData item || !Items.Contains(item)) continue;
            Add(row.GetRootUserWidget(), item);
            Add(row.GetBUIButton(), item);
            Add(Member(row, "ChildMainButton") as UUserWidget, item);
        }
        if (samePage && previous != null) _focused = Items.FirstOrDefault(i => i.ID == previous.ID);
        if (_data?.SettingInputStat.Value != ESettingInputStat.Gamepad) _focused = null;
    }

    static void Add(UUserWidget? widget, DSConfigFixedItemData item)
    {
        if (widget != null) Rows[widget.Address] = item;
    }

    /// <summary>焦点落在原生控制器行时由既有按钮焦点钩子转发；返回真则旧通用提取链不再重复朗读。</summary>
    public static bool OnFocus(UUserWidget? widget)
    {
        _focused = null;
        if (!Visible || widget == null || !Rows.TryGetValue(widget.Address, out var row)) return false;
        _focused = row;
        Say(row, Describe(row));
        return true;
    }

    // 通用设置播报不再重复朗读这里拥有的选项；只比较原生对象身份，不按文字猜测。
    public static bool OwnsValue(ConfigFixedItem? value) => Visible && value != null
        && Items.Any(i => ReferenceEquals(i.CurSelectedItem.Value, value));

    public static void Changed(DSConfigFixedItemData item, ChangeReason reason)
    {
        if (reason == ChangeReason.UiInit || !Visible || _focused == null) return;
        if (!Items.Contains(item) || item.ID != _focused.ID) return;
        Say(item, Describe(item));
    }

    /// <summary>原生 Apply 的后置观察：只更新当前行的真实绑定朗读，不调用 Apply、不保存、不写玩家配置。</summary>
    public static void Applied(object tracker)
    {
        if (!Visible || _focused == null || _tracker == null || !ReferenceEquals(Member(_tracker, "GamepadSetting"), tracker)) return;
        Say(_focused, Describe(_focused));
    }

    static void Say(DSConfigFixedItemData item, string text)
    {
        long now = MonotonicClock.Now;
        if (_lastId == item.ID && _last == text && now - _lastAt < 200) return;
        _lastId = item.ID;
        _last = text;
        _lastAt = now;
        A11yTolk.Speak(text, interrupt: true);
    }

    internal static string Describe(DSConfigFixedItemData item)
    {
        string name = NativeKeyText.Resolve(item.ConfigName.Value);
        ConfigFixedItem? selected = item.CurSelectedItem.Value;
        string value = selected == null ? "当前选项暂不可读取" : NativeKeyText.Resolve(selected.ConfigName);
        string text = name + "，" + value;
        if (item.ConfigDisableState.Value || !item.CanInput.Value) text += "，不可修改";
        string detail;
        try { detail = DetailBindings(item); }
        catch (Exception ex)
        {
            A11yLog.Warning($"[ControlPad] 当前绑定读取失败：{ex.GetType().Name}");
            detail = "当前按键暂不可读取。";
        }
        return text + (detail.Length == 0 ? "。" : "。" + detail);
    }

    static string DetailBindings(DSConfigFixedItemData item)
    {
        if (_data == null || _tracker == null) return "";
        if (Member(_data, "SettingConfigCount") is not int count) return "";
        // 原生 UpdateKeyConfigDataList 用 SettingConfigCount + detailIndex + 1 生成手柄对换行 ID。
        int index = item.ID - count - 1;
        if (index < 0) return "";
        var type = _data.CustomizedInputType.Value;
        var configs = Member(_tracker.GamepadSetting, "GamepadCustomizedInputConfigs") as IDictionary;
        if (configs == null || !configs.Contains(type)) return "";
        var config = configs[type];
        var details = Member(config, "DetailConfigs") as IList;
        if (details == null || index >= details.Count) return "";
        var current = Member(_tracker.GamepadSetting, "CurMappableKeyDic") as IDictionary;
        if (current == null || !current.Contains(type)) return "当前按键暂不可读取。";
        var keys = current[type] as IDictionary;
        if (keys == null) return "当前按键暂不可读取。";
        var detail = details[index];
        var names = new List<FName>();
        AddNames(Member(detail, "FirstMappableNames"), names);
        AddNames(Member(detail, "SecondMappableNames"), names);
        var parts = new List<string>();
        var configMap = Member(_tracker, "MappableCustomizedKeyConfigs") as IDictionary;
        foreach (var id in names)
        {
            if (!keys.Contains(id)) return "当前按键暂不可读取。";
            string keyName = ButtonName(keys[id]?.ToString() ?? "");
            string action = "名称暂不可用";
            if (configMap != null && configMap.Contains(id))
            {
                var actionConfig = configMap[id];
                if (Member(actionConfig, "UIWordID") is int wordId && wordId > 0)
                    action = NativeKeyText.Resolve(null, wordId);
            }
            string part = action == "名称暂不可用" ? keyName : action + "，" + keyName;
            if (!parts.Contains(part)) parts.Add(part);
        }
        return parts.Count == 0 ? "" : "当前按键：" + string.Join("；", parts) + "。";
    }

    static void AddNames(object? raw, List<FName> names)
    {
        if (raw is not IEnumerable values) return;
        foreach (var value in values)
        {
            if (value is FName id) names.Add(id);
            else if (value != null) names.Add(new FName(value.ToString() ?? ""));
        }
    }

    internal static string ButtonName(string name) => name switch
    {
        "Gamepad_FaceButton_Bottom" => "A", "Gamepad_FaceButton_Right" => "B",
        "Gamepad_FaceButton_Left" => "X", "Gamepad_FaceButton_Top" => "Y",
        "Gamepad_LeftShoulder" => "LB", "Gamepad_RightShoulder" => "RB",
        "Gamepad_LeftTrigger" or "Gamepad_LeftTriggerAxis" => "LT",
        "Gamepad_RightTrigger" or "Gamepad_RightTriggerAxis" => "RT",
        "Gamepad_LeftThumbstick" => "L3", "Gamepad_RightThumbstick" => "R3",
        "Gamepad_DPad_Up" => "十字键上", "Gamepad_DPad_Down" => "十字键下",
        "Gamepad_DPad_Left" => "十字键左", "Gamepad_DPad_Right" => "十字键右",
        "Gamepad_LeftX" or "Gamepad_LeftY" or "Gamepad_Left2D" => "左摇杆",
        "Gamepad_RightX" or "Gamepad_RightY" or "Gamepad_Right2D" => "右摇杆",
        "Gamepad_LeftStick_Up" => "左摇杆上", "Gamepad_LeftStick_Down" => "左摇杆下",
        "Gamepad_LeftStick_Left" => "左摇杆左", "Gamepad_LeftStick_Right" => "左摇杆右",
        "Gamepad_Special_Left" => "View", "Gamepad_Special_Right" => "Menu",
        "None" or "Invalid" or "" => "未绑定", _ => "按键名称暂不可读取"
    };

    public static void Boundary(bool destroy, object? page = null)
    {
        if (page != null && !ReferenceEquals(_owner, page)) return;
        _pageActive = false;
        _focused = null;
        _last = "";
        _lastId = -1;
        _lastAt = 0;
        if (!destroy) return;
        Rows.Clear();
        Items.Clear();
        _view = null;
        _owner = null;
        _data = null;
        _tracker = null;
    }
}
