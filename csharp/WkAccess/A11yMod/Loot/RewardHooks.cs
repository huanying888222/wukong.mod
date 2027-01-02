using System.Reflection;
using CommB1;
using CsB1;
using ResB1;

namespace WkAccess.A11yMod.Loot;

internal static class RewardHooks
{
    private const Bonus Multipliers = Bonus.Exp | Bonus.Spirit;
    private static Harmony? _harmony;
    private static MethodInfo? _kill, _bonuses;

    internal static void Start(Harmony harmony) => _harmony = harmony;

    internal static void Stop()
    {
        // ModMain unpatches this owner after disabling all modules.
        _harmony = null;
        _kill = _bonuses = null;
    }

    private static MethodInfo Target(Type type, string name, params Type[] args) =>
        AccessTools.DeclaredMethod(type, name, args) ?? throw new MissingMethodException(type.FullName, name);

    private static bool Occupied(MethodBase method)
    {
        var info = Harmony.GetPatchInfo(method);
        return info != null && (info.Owners.Any(owner => owner != _harmony?.Id) ||
            info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers)
                .Any(p => p.PatchMethod.DeclaringType != typeof(RewardHooks)));
    }

    internal static string? Prepare()
    {
        if (_harmony == null) return "Error";
        var assembly = typeof(CSRpc).Assembly;
        if (assembly.ManifestModule.ModuleVersionId != new Guid("64ac5451-3e83-486d-b18a-128163a8971c") ||
            typeof(AwardList).Module.ModuleVersionId != new Guid("3ced0fe6-3455-4adb-9501-636b0db4fc87"))
            return "Version";

        var unit = Target(typeof(CSRpc), nameof(CSRpc.HandleBagDropUnitAwardReq),
            typeof(GamePlayer), typeof(CSMsgBagDropUnitAwardReq), typeof(CSMsgBagDropUnitAwardRes));
        var bonuses = Target(typeof(CSRpc), nameof(CSRpc.AppendBuffAdditionDrop), typeof(GamePlayer), typeof(List<ItemOne>));
        if (Occupied(unit) || Occupied(bonuses)) return "Conflict";
        if (_kill == null)
        {
            _bonuses = bonuses;
            _harmony.Patch(unit, postfix: new HarmonyMethod(typeof(RewardHooks), nameof(AfterKill)));
            _kill = unit;
        }
        return null;
    }

    private static bool Local(CSRpc rpc, GamePlayer player) =>
        FThreading.IsInGameThread() && player != null && ReferenceEquals(player, GSG.GamePlayer) &&
        ReferenceEquals(rpc, player.Rpc) && GSG.Context != null && GSG.IsPlayerReady() &&
        player.IsLocalPlayer() && player.RoleData?.RoleCs?.Bag != null;

    // Work on the successful unit response only. Never call GainItem or patch the shared buff routine.
    private static void AfterKill(CSRpc __instance, GamePlayer __0, CSMsgBagDropUnitAwardRes __2, MsgErrCode __result)
    {
        if (!RewardOptions.Active(Multipliers) || __result != MsgErrCode.ErrSuccess || __2?.AwardList == null) return;
        try
        {
            if (!Local(__instance, __0)) return;
            if (Occupied(_kill!) || Occupied(_bonuses!))
            {
                RewardOptions.Disable(Multipliers);
                return;
            }
            __2.AwardList = RewardRules.ForKill(__2.AwardList, GameDBRuntime.GetItemIdByType(ItemType.Exp),
                GameDBRuntime.GetSpiritItemId(MoneyType.Spirit), RewardOptions.Active(Bonus.Exp), RewardOptions.Active(Bonus.Spirit));
        }
        catch (Exception ex) { RewardOptions.Disable(Multipliers, ex); }
    }
}
