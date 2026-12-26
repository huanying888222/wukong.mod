namespace WkAccess.A11yMod;

// 仅模拟共用菜单的元数据容器，用于直接链接真实 NarrationSettings.Register 验证登记结果。
public enum SettingKind { Bool, Int, Action, Key, Cycle }

public sealed class SettingDef
{
    public string Key = "";
    public string Name = "";
    public SettingKind Kind;
    public bool DefaultBool;
    public string OnText = "开";
    public string OffText = "关";
    public Func<bool>? ReadBool;
    public Action<bool>? ApplyBool;
    public Action<bool>? ApplyBoolFromConfig;
    public Action? RunAction;
    public Func<string>? ValueProvider;
    public Func<bool, string?>? VetoSetBool;
}

public sealed class SettingGroup
{
    public string Name = "";
    public readonly List<SettingDef> Items = new();
    public readonly List<SettingGroup> Children = new();
}
