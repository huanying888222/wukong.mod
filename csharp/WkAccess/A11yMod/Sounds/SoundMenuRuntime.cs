using WkAccess.A11y;

namespace WkAccess.A11yMod;

/// <summary>
/// AD659 第 41 项：设置菜单与提示音管理页之间的窄接口。只保存本轮菜单对象的引用和用途文案，
/// 不读游戏、不扫描、不占设备，也不自行注册/落盘。菜单重建时必须由 SoundMenuSettings 重新登记。
/// </summary>
internal static class SoundMenuRuntime
{
    /// <summary>首次进入声音树时现查当前试听绑定；措辞在 BindingPrompts 同一份被测逻辑里。</summary>
    internal static string EnterHint => BindingPrompts.SoundPreviewEnterHint();
    static readonly HashSet<SettingGroup> SoundGroups = new HashSet<SettingGroup>();
    static readonly HashSet<SettingGroup> SoundRoots = new HashSet<SettingGroup>();
    static readonly Dictionary<SettingDef, Func<string>> Descriptions = new Dictionary<SettingDef, Func<string>>();
    static Action? _stopPreview;

    internal static void BeginRegistration(SettingGroup root, Action stopPreview)
    {
        SoundGroups.Clear();
        SoundRoots.Clear();
        Descriptions.Clear();
        SoundRoots.Add(root);
        SoundGroups.Add(root);
        _stopPreview = stopPreview;
    }

    internal static void RegisterGroup(SettingGroup group) => SoundGroups.Add(group);
    internal static void Describe(SettingDef definition, string description)
    {
        string fixedText = description ?? "";
        Descriptions[definition] = () => fixedText;
    }
    /// <summary>动态用途说明：读取时现算，改绑后不必重建整个设置树也能念新键。</summary>
    internal static void Describe(SettingDef definition, Func<string> description)
        => Descriptions[definition] = description ?? throw new ArgumentNullException(nameof(description));
    internal static bool IsSoundRoot(SettingGroup? group) => group != null && SoundRoots.Contains(group);
    internal static bool IsSoundGroup(SettingGroup? group) => group != null && SoundGroups.Contains(group);
    internal static string DescriptionFor(SettingDef? definition)
    {
        if (definition == null || !Descriptions.TryGetValue(definition, out var text)) return "";
        try { return text() ?? ""; }
        catch (Exception ex)
        {
            A11yLog.Warning($"[SoundMenu] 动态用途说明读取异常: {ex.GetType().Name}");
            return "";
        }
    }

    internal static void StopPreview()
    {
        var stop = _stopPreview;
        if (stop == null) return;
        try { stop(); }
        catch (Exception ex) { A11yLog.Warning($"[SoundMenu] 停止试听异常: {ex.GetType().Name}"); }
    }
}
