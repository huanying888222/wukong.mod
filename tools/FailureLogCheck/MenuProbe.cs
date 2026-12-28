using WkAccess.A11y;

// 编译 SettingsMenu 的明细入口、列表进入、条目读取及关闭分支，替换输入设备与读屏。
internal static partial class MenuProbe
{
    sealed record Definition(Func<MenuList?> DetailProvider);
    internal sealed record Item(Func<string> Text);
    internal sealed class MenuList
    {
        public string Title = "测试";
        public string Header = "";
        public List<Item> Items = new();
    }

    static void StopSoundPreview() { }
    static class AudioDescriptionHandler { public static void StopPreview() { } public static void ResumeDescription() { } }
    static bool _open;
    static readonly List<object> _groupTrail = new();
    static readonly List<int> _trailIndex = new();
    static int _listIdx, _entryIdx, _level;
    static string[]? _entries;
    static MenuList? _list;
    static Item? CurrentListItem => _list?.Items[_listIdx];
    static class A11yTolk { internal static bool Suppressed; }
    static class KeyCapture { public static void Cancel() => Cancelled = true; }
    static bool Cancelled;
    static string _spoken = "";
    static void Speak(string text) => _spoken = text;

    internal static void Run()
    {
        FailureLog.ResetForTests();
        A11yLog.Clear();
        _open = A11yTolk.Suppressed = true;
        SelectDetail(new Definition(() => throw new InvalidOperationException()));
        if (!_open || _spoken != "这一项现在打不开") throw new Exception("构建异常未保留菜单和兜底");
        var menu = new MenuList();
        menu.Items.Add(new Item(() => throw new InvalidOperationException()));
        menu.Items.Add(new Item(() => "下一条"));
        SelectDetail(new Definition(() => menu));
        if (!_open || _spoken != "测试" || _level != 2 || _entries != null || _entryIdx != 0)
            throw new Exception("条目异常破坏列表");
        _listIdx++;
        if (CurrentText() != "下一条") throw new Exception("下一条不可读");
        _groupTrail.Add(new object());
        _trailIndex.Add(1);
        Close();
        if (_groupTrail.Count != 0 || _trailIndex.Count != 0) throw new Exception("退出后仍残留子菜单层级");
        if (_open || A11yTolk.Suppressed || !Cancelled) throw new Exception("退出时静音或键位未释放");
        if (A11yLog.Lines.Count(s => s.Contains("[故障]")) != 2
            || A11yLog.Lines.Count(s => s.Contains("[故障恢复]")) != 2)
            throw new Exception("应有两次首条和两次恢复");
    }
}
