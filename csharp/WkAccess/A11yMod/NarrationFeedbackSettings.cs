using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

/// <summary>
/// 第 40 项向共用“字幕与口述”组登记的仅有两条：口述影像测试记录（默认关）与导出动作。
/// 记录是否开启、生命周期、额度和导出实现都在独立 BM/UI/NarrationFeedback 内。
/// 本类只提供设置元数据，不改 SettingsRegistry 的读写/落盘/播报通道，也不建立自己的监听。
/// </summary>
internal static class NarrationFeedbackSettings
{
    internal const string FeedbackKey = "audio.description.feedback";
    internal const string ExportKey = "audio.description.export";
    internal const string ExportKeyId = "kb.menu.descriptionExport";
    internal const string DisplayName = "口述影像测试记录";
    internal const string ExportName = "导出口述测试记录";

    private static SettingDef? _feedback;

    /// <summary>按当前有效绑定现取：默认 F8；改键念新键，清空后省略键名而不读旧值。</summary>
    internal static string EnablePrompt() => BindingPrompts.ExportEnablePrompt(ExportName);

    private static bool ReadEnabled()
    {
        var d = _feedback;
        if (d != null) d.OnText = EnablePrompt();
        return NarrationFeedback.Enabled;
    }

    private static string? Veto(bool enable) => enable ? NarrationFeedback.TryEnableByPlayer() : null;

    private static void Apply(bool enable)
    {
        if (enable)
        {
            // 正常由 VetoSetBool 已成功接入；这里幂等兜底，保证直接调用 ApplyBool 的路径也不能绕过授权。
            NarrationFeedback.TryEnableByPlayer();
        }
        else NarrationFeedback.PauseByPlayer();
    }

    /// <summary>
    /// 在 F3 的字幕与口述分组末尾登记本组两项；重复调用同一组不重复添加、不重复复位。
    /// 联合时老师先放入学生1/2自己的说话项，再由本函数追加，保留协作约定顺序。
    /// </summary>
    internal static void Register(SettingGroup group)
    {
        if (group == null) throw new ArgumentNullException(nameof(group));
        for (int i = 0; i < group.Items.Count; i++)
            if (group.Items[i].Key == FeedbackKey) return;

        NarrationFeedback.ResetForConfigLoad();
        var feedback = new SettingDef
        {
            Key = FeedbackKey,
            Name = DisplayName,
            Kind = SettingKind.Bool,
            DefaultBool = false,
            OnText = EnablePrompt(),
            OffText = "关闭",
            ReadBool = ReadEnabled,
            ApplyBool = Apply,
            ApplyBoolFromConfig = NarrationFeedback.ApplyFromConfig,
            VetoSetBool = Veto,
        };
        _feedback = feedback;
        group.Items.Add(feedback);
        group.Items.Add(new SettingDef
        {
            Key = ExportKey,
            Name = ExportName,
            Kind = SettingKind.Action,
            RunAction = NarrationFeedback.ExportFromUserAction,
        });
    }
}
