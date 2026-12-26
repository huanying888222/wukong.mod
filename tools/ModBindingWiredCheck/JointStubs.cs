using WkAccess.BM.UI;
namespace WkAccess.A11yMod
{
    static class QuickSlotAction
    {
        public static readonly (string Id, string Direction, int Position)[] Slots =
            { ("kb.item.left","左",3), ("kb.item.up","上",0), ("kb.item.right","右",1), ("kb.item.down","下",2) };
        public static Func<string,FKey?>? Probe;
        public static int Used;
        public static bool TryUse(string id) { if (Probe?.Invoke(id) != null) Used++; return true; }
        public static void SetPressedBindingProbe(Func<string,FKey?>? f) => Probe = f;
    }
    static class PadTableRuntime
    {
        public static bool IsReading, IsEditorActive;
        public static int Steps;
        public static bool OnGameKeyDown(FKey k) { if (IsReading) Steps++; return IsReading; }
        public static bool OnGameKeyUp(FKey k) => IsReading;
    }
    static class PageHelpFacts { public static void Stop() { } }
    static class FailureLog { public static void ReportCode(params object[] args) { } public static void Report(params object[] args) { } }
}
