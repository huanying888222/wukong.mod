// 仅修前对照探针：为基线 BUI_Button.cs 的真实 H_FocusEnter 提供外部引擎/其它功能空桩。
// 不参与修后专项，也不复制任何本组新生产算法。
namespace WkAccess.A11yMod
{
    internal static class KeyFocusFrame { public static void Ensure(BUI_Button button) { } }
    internal static class KeyFocusReclaim { public static void OnFocusEnter(BUI_Button button) { } }
    internal static class NativeKeySettings { public static bool OnFocus(BUI_Button? button) => false; }
    internal static class TalentSpellLayout { public static void NoteFocusEnter(BUI_Button button) { } }
    public static class UIFocusTracker
    {
        public static void NotifyEnter(int gsid, string className, string? text)
        {
            if (!string.IsNullOrEmpty(text)) A11yTolk.Speak(text!, true);
        }
    }
}

namespace WkAccess.A11y.UE
{
    public static class WkUtils
    {
        public static string GetClassName(UObject obj) => obj is BUI_Button b ? b.Tag : "";
    }
}

namespace WkAccess.A11y.UI
{
    public static class UIScreenTextProvider
    {
        public static string? Extract(UUserWidget? rootWidget) => rootWidget is BUI_Button b ? Fixtures.LabelOf(b) : null;
    }
}

namespace WkAccess.BM.UI
{
    public static class SettingsRowSpeaker
    {
        public static void NoteFocus(BUI_Button button, string className) { }
    }
    public static class EquipBuildAnnouncer { public static void NotifyCellFocus(UUserWidget? w) { } }
    public static class FarmAnnouncer { public static void NotifyCellFocus(UUserWidget? w) { } }
    public static class ShopAnnouncer { public static void NotifyCellFocus(UUserWidget? w) { } }
    public static class AlchemyAnnouncer { public static void NotifyCellFocus(UUserWidget? w) { } }
    public static class SoulCollectAnnouncer { public static void NotifyCellFocus(UUserWidget? w) { } }
    public static class SoulSkillStrengthAnnouncer { public static void NotifyCellFocus(UUserWidget? w) { } }
    public static class BagGridLocator { public static string CellPosSuffix(UUserWidget? widget, string page) => ""; }
}

namespace WkAccess.A11yMod.Features.Page
{
    public static class PageBrewingUpgradePolicy
    {
        public static string AppendUpgradeStatus(UUserWidget? widget, string text) => text;
    }
}
