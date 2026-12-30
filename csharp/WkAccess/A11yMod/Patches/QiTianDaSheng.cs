using System.Reflection;
using WkAccess.BM.Battle;

namespace WkAccess.A11yMod.Patches;

// Keep the original return value on HGS (98, 61), with invalid data and for
// other characters. This is the only map override, private to this component.
static class DaShengModeGate
{
    private static FieldInfo? _data;
    internal static bool Installed => _data != null;
    internal static void Reset() => _data = null;
    internal static object? Data(BUS_QiTianDaShengComp component) => _data?.GetValue(component);

    public static void Apply(Harmony harmony)
    {
        Reset();
        try
        {
            var type = typeof(BUS_QiTianDaShengComp);
            var target = AccessTools.DeclaredMethod(type, "IsInHGSLevel", Type.EmptyTypes);
            var data = AccessTools.Field(type, "QiTianDaShengData");
            if (target == null || target.IsStatic || target.ReturnType != typeof(bool) ||
                data?.FieldType != typeof(BUC_QiTianDaShengData))
                throw new MissingMemberException(type.FullName, "IsInHGSLevel / QiTianDaShengData");
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(DaShengModeGate), nameof(AfterRegion)));
            _data = data;
        }
        catch (Exception error) { CombatAssists.Fault("dasheng.install", error); }
    }

    static void AfterRegion(BUS_QiTianDaShengComp __instance, ref bool __result)
    {
        if (__result || !DaShengMode.Enabled || !DaShengMode.CanEnable(__instance)) return;
        __result = true;
        DaShengMode.NotePatchHit();
    }
}
