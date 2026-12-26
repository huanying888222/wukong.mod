namespace WkAccess.A11yMod;

/// <summary>原生改键的朗读与录入状态；不保存第二份绑定，绑定读取始终回到原生跟踪器。</summary>
internal sealed class NativeKeyModel
{
    readonly HashSet<string> _held = new(StringComparer.Ordinal);
    public string? Editing { get; private set; }
    public bool Capturing => Editing != null;

    public string Begin(string id, string name, string key)
    {
        Editing = id;
        return $"修改{name}，当前{key}。输入新按键。";
    }

    public void Finish() => Editing = null;

    public bool Cancel()
    {
        bool had = Capturing;
        Editing = null;
        return had;
    }

    public bool Suppress(string key)
    {
        if (Capturing) _held.Add(key);
        return Capturing || _held.Contains(key);
    }

    public void Hold(string key) => _held.Add(key);
    public void Release(string key) => _held.Remove(key);
    public void ReleaseHeld() => _held.Clear();

    public void Reset()
    {
        Editing = null;
        _held.Clear();
    }

    /// <summary>游戏原有的冲突域：通用与战斗同域，系统独立。</summary>
    public static bool SameContext(int left, int right)
        => (left == 0 || left == 1) ? (right == 0 || right == 1) : left == 2 && right == 2;

    public static string Row(string name, string key, bool unlocked, bool disabled, IEnumerable<string>? conflicts = null)
    {
        if (!unlocked) return name + "，尚未解锁。";
        if (disabled) return name + "，" + key + "，不可修改。";
        var names = conflicts?.Where(x => x.Length > 0 && x != name).Distinct().ToArray() ?? Array.Empty<string>();
        return name + "，" + key + (names.Length == 0 ? "。" : "，与" + string.Join("、", names) + "冲突。");
    }

    public static string Conflict(IEnumerable<string> names)
    {
        string list = string.Join("、", names.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());
        return "无法保存，仍有按键冲突。" + (list.Length == 0 ? "" : "冲突按键：" + list + "。");
    }

    public static string ModConflict(string key, string feature, bool editable) =>
        key + "同时用于无障碍模组的" + feature + "，可能同时触发。" +
        (editable ? "可在键盘与鼠标的 wk access 中调整。" : "这是模组固定辅助按键。");
}
