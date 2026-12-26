using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

/// <summary>
/// 第 37 项的唯一 F3 条目。只控制剧情/日常对白的读屏；字幕观察、Destroyed 与口述避让
/// 不跟这个开关一起关闭。调用方提供“字幕与口述”组，本类不另建声音菜单。
/// </summary>
internal static class CaptionSettings
{
    internal const string Key = "speech.subtitles";
    internal const string DisplayName = "朗读剧情字幕";

    internal static void Register(SettingGroup group)
    {
        if (group == null) throw new ArgumentNullException(nameof(group));
        for (int i = 0; i < group.Items.Count; i++)
            if (group.Items[i].Key == Key) return;
        SubtitleSpeaker.SetEnabled(true);
        group.Items.Add(new SettingDef
        {
            Key = Key,
            Name = DisplayName,
            Kind = SettingKind.Bool,
            DefaultBool = true,
            OnText = "开启",
            OffText = "关闭",
            ReadBool = () => SubtitleSpeaker.Enabled,
            ApplyBool = SubtitleSpeaker.SetEnabled,
        });
    }
}
