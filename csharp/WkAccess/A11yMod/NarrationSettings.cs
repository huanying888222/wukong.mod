using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

/// <summary>
/// 第38/39项在共用“字幕朗读/口述”组里的三条最小设置。
/// 只追加自己的稳定键；不建第二个声音菜单，不改全局音量/抢断，也不处理反馈或导出。
/// </summary>
internal static class NarrationSettings
{
    internal const string EnabledKey = "audio.description";
    internal const string NarrationKey = "audio.description.narration";
    internal const string PreviewKey = "audio.description.preview";

    private static readonly System.Resources.ResourceManager Strings =
        new("WkAccess.BM.Locale.SubtitleStrings", typeof(NarrationSettings).Assembly);

    internal static void ResetForConfigLoad()
    {
        AudioDescriptionHandler.ResetForConfigLoad();
    }

    internal static void Register(SettingGroup group)
    {
        if (group == null) throw new ArgumentNullException(nameof(group));
        // 每次 SettingsRegistry 重建都先回到默认开启；随后配置里存在的键再静默贴回。
        ResetForConfigLoad();

        var description = new SettingDef
        {
            Key = EnabledKey,
            Name = Strings.GetString("Description")!,
            Kind = SettingKind.Bool,
            DefaultBool = true,
            OnText = "开",
            OffText = "关",
            ReadBool = () => AudioDescriptionHandler.Enabled,
            ApplyBool = AudioDescriptionHandler.SetEnabled,
        };
        string? Unavailable() => AudioDescriptionHandler.Available || AudioDescriptionHandler.CanPreview
            ? null
            : Strings.GetString(AudioDescriptionHandler.Failed ? "Failed" : "Missing");
        description.ValueProvider = () =>
        {
            string? unavailable = Unavailable();
            if (unavailable != null) return unavailable;
            string value = AudioDescriptionHandler.Enabled ? description.OnText : description.OffText;
            return value + (AudioDescriptionHandler.MissingText
                ? "，" + Strings.GetString("NoText")
                : AudioDescriptionHandler.OpeningTrial && AudioDescriptionHandler.Enabled
                    ? Strings.GetString(AudioDescriptionHandler.PrologueTrial ? "PrologueTrial" :
                        AudioDescriptionHandler.TwoShotTrial ? "TwoShotTrial" : "OpeningTrial")!
                    : AudioDescriptionHandler.Available ? "" : "，" + Strings.GetString("PreviewOnly"));
        };
        // 素材没装好时不能假装已开启；试听样本仍在时仍允许试听。
        description.VetoSetBool = _ => Unavailable();
        group.Items.Add(description);

        var narration = new SettingDef
        {
            Key = NarrationKey,
            Name = Strings.GetString("Narration")!,
            Kind = SettingKind.Bool,
            DefaultBool = true,
            OnText = Strings.GetString("NarrationOn")!,
            OffText = Strings.GetString("NarrationOff")!,
            ReadBool = () => AudioDescriptionHandler.NarrationEnabled,
            ApplyBool = AudioDescriptionHandler.SetNarrationEnabled,
        };
        narration.ValueProvider = () =>
        {
            string value = AudioDescriptionHandler.NarrationEnabled ? narration.OnText : narration.OffText;
            return AudioDescriptionHandler.NarrationEnabled
                ? value + "，" + AudioDescriptionHandler.VoiceSource
                : value;
        };
        group.Items.Add(narration);

        group.Items.Add(new SettingDef
        {
            Key = PreviewKey,
            Name = Strings.GetString("Preview")!,
            Kind = SettingKind.Action,
            RunAction = AudioDescriptionHandler.Preview,
        });
    }
}
