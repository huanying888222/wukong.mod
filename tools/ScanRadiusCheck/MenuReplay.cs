namespace WkAccess.A11yMod;

public static partial class SettingsMenuTextReplay
{
    // CurrentText() 本身从正式 SettingsMenu.cs 精确抽取；这里只暴露给检查程序。
    public static string Render() => CurrentText();
}
