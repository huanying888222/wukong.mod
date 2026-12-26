using WkAccess.A11y;

namespace WkAccess.A11yMod;

/// <summary>
/// 第 50 项的唯一开关/稳定键。默认开；关只静掉击杀提示音本身。
/// Register 是给 F3 最小入口和后续第 41 项管理页共用的独立注册函数：
/// 调用方只需提供一个“战斗”组，条目本身继续走 SettingsRegistry 的 Bool 读写/落盘/播报。
/// </summary>
public static class KillCueSettings
{
    public const string Key = "audio.combat.kill";
    public const string DisplayName = "击杀提示音效";

    static volatile bool _enabled = true;
    public static bool Enabled => _enabled;

    /// <summary>
    /// 每次从配置文件重新贴值之前恢复缺项默认。已保存的 false 紧接着会由
    /// SettingsRegistry 的 ApplyLoaded 应用回来，因此“关后重进仍关、无键/恢复默认时开”。
    /// </summary>
    internal static void ResetForConfigLoad() => _enabled = true;

    public static void SetEnabled(bool enabled)
    {
        if (_enabled == enabled) return;
        _enabled = enabled;
        if (!enabled) KillCueAudio.ClearVoices();
        A11yLog.Info($"[KillCue] {Key} = {enabled}");
    }

    /// <summary>独立注册函数，可在“战斗”组上重复调用而不会添第二条；返回同一份注册元数据。</summary>
    public static SettingDef Register(SettingGroup combat)
    {
        if (combat == null) throw new ArgumentNullException(nameof(combat));
        for (int i = 0; i < combat.Items.Count; i++)
            if (combat.Items[i].Key == Key) return combat.Items[i];
        var definition = new SettingDef
        {
            Key = Key,
            Name = DisplayName,
            Kind = SettingKind.Bool,
            DefaultBool = true,
            OnText = "开启",
            OffText = "关闭",
            ReadBool = () => Enabled,
            ApplyBool = SetEnabled,
        };
        combat.Items.Add(definition);
        return definition;
    }
}
