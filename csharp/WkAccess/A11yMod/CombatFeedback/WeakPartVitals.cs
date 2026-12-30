using System.Collections;
using System.Reflection;

namespace WkAccess.A11yMod;

/// <summary>Read one live part on the game thread. No unit HP or synthetic body pool is used.</summary>
internal static class WeakPartVitals
{
    // Target-specific descriptors use the game's embedded GSE.ProtobufDB types.
    private static readonly MethodInfo? Rule = typeof(BGW_GameDB).GetMethod("GetPartRuleInfoDesc",
        new[] { typeof(int), typeof(AActor) });
    private static readonly PropertyInfo? Id = Rule?.ReturnType.GetProperty("ID");
    private static readonly PropertyInfo? Group = Rule?.ReturnType.GetProperty("PartRuleID");
    private static readonly PropertyInfo? Part = Rule?.ReturnType.GetProperty("PartID");
    private static readonly PropertyInfo? Montage = Rule?.ReturnType.GetProperty("DamagedAMDataAssetPath");
    private static readonly PropertyInfo? Stages = Rule?.ReturnType.GetProperty("PartDamagedInfoList");
    private static readonly PropertyInfo? Ratio = Stages?.PropertyType.GetGenericArguments() is { Length: 1 } args
        ? args[0].GetProperty("DamagedValueRatio") : null;
    private static readonly MethodInfo? BonePart = typeof(BGUFuncLibBeAttackedAndUnitDeathDispCS).GetMethod(
        "GetPartIDByBoneName", BindingFlags.NonPublic | BindingFlags.Static, null,
        new[] { typeof(BGUCharacterCS), typeof(IBUC_PartMgrData).MakeByRefType(), typeof(FName) }, null);

    /// <summary>Return a localization key for a native camera point.</summary>
    public static string Name(int resId, string socket) => WeakPartVitalRules.Name(resId, socket);

    /// <summary>Resolve the socket once for both its durability and its independent targeting eligibility.</summary>
    public static (int? Percent, int Priority) Socket(BGUCharacterCS enemy, string socket, APawn player,
        PartStrike? strike = null)
    {
        if (Manager(enemy) is not { } manager || !SocketBone(enemy, socket, out var bone)) return default;
        int id = ByBone(enemy, manager, bone);
        if (Resolve(enemy, manager, id, requireBreak: false) is not { } value) return default;
        // Both 6001 forearms share one part. Do not label a modified or partial mapping as a shared pool.
        if (enemy.GetResID() == 6001 && socket is "CAMERA_LOCK_HANDL" or "CAMERA_LOCK_HANDR" &&
            (id != 0 || value.Part.RootBoneName is not { } roots ||
             !roots.Contains("lowerarm_l") || !roots.Contains("lowerarm_r"))) return default;
        // GetHitPartID tests directional regions before consulting the bone. Keep the
        // selected limb's own durability even when a different part would take the hit.
        bool canHit = strike != null && Vulnerable(enemy, value.Part) && !player.IsDestroyed && !player.IsActorBeingDestroyed() &&
            BGUFuncLibBeAttackedAndUnitDeathDispCS.GetHitPartID(enemy, in manager, player, bone) == id;
        bool breakable = Breakable(value.Descriptor);
        int priority = canHit ? strike!.Rank(manager.PartRuleID, id, value.Part, value.Descriptor, breakable, false) : 0;
        return (breakable ? Remaining(value) : null, priority);
    }

    internal static int MarkerPriority(BGUCharacterCS enemy, int id, PartStrike? strike)
    {
        if (strike == null || Manager(enemy) is not { } manager ||
            Resolve(enemy, manager, id) is not { } value) return 0;
        return strike.Rank(manager.PartRuleID, id, value.Part, value.Descriptor, true, true);
    }

    /// <summary>Read total remaining durability across all stages of the current part rule.</summary>
    public static int? PartPercent(BGUCharacterCS enemy, int partId) => Remaining(Resolve(enemy, Manager(enemy), partId));

    /// <summary>Only recommend a currently active, vulnerable, unbroken part.</summary>
    public static bool Active(BGUCharacterCS enemy, int partId) =>
        Resolve(enemy, Manager(enemy), partId) is { } value && Vulnerable(enemy, value.Part);

    internal static bool SocketBone(BGUCharacterCS enemy, string socket, out FName bone)
    {
        bone = FName.None;
        if (string.IsNullOrWhiteSpace(socket) || enemy.Mesh is not { IsDestroyed: false } mesh ||
            !ReferenceEquals(mesh.GetOwner(), enemy)) return false;
        var name = new FName(socket);
        if (!mesh.DoesSocketExist(name)) return false;
        bone = mesh.GetBoneIndex(name) >= 0 ? name : mesh.GetSocketBoneName(name);
        return bone != FName.None && mesh.GetBoneIndex(bone) >= 0 && !mesh.IsBoneHiddenByName(bone);
    }

    // A camera anchor alone is evidence only for the native bone lookup.
    internal static int ByBone(BGUCharacterCS enemy, IBUC_PartMgrData manager, FName bone) =>
        BonePart?.Invoke(null, new object[] { enemy, manager, bone }) is int id ? id : -1;

    public static bool Vulnerable(BGUCharacterCS enemy, PartInfoData part)
    {
        if (!WeakPartVitalRules.Active(part.IsActive, part.IsBreak, part.IsPartHPLocked,
            part.CurrentPartDamagedValue)) return false;
        // Unit death prevention does not prevent damage to a separate part.
        var state = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(enemy);
        return state != null && !state.HasSimpleState(EBGUSimpleState.ImmueStiff) &&
            !state.HasSimpleState(EBGUSimpleState.ImmueDamage);
    }

    private static IBUC_PartMgrData? Manager(BGUCharacterCS enemy)
    {
        if (!FThreading.IsInGameThread() || enemy == null || enemy.IsDestroyed || enemy.IsActorBeingDestroyed() ||
            BGUFunctionLibraryCS.BGUIsUnitDead(enemy) ||
            BGU_DataUtil.GetReadOnlyData<BUC_PartMgrData>(enemy) is not { PartRuleID: > 0 } manager) return null;
        return manager;
    }

    private static (PartInfoData Part, object Descriptor)? Resolve(BGUCharacterCS enemy, IBUC_PartMgrData? manager,
        int partId, bool requireBreak = true)
    {
        if (manager == null || partId < 0 || !manager.GetPartInfo(partId, out var part) || part == null ||
            !part.IsActive) return null;
        if (Rule?.Invoke(null, new object[] { part.DescID, enemy }) is not { } row) return null;
        if (!Equals(Id?.GetValue(row), part.DescID) || !Equals(Group?.GetValue(row), manager.PartRuleID) ||
            !Equals(Part?.GetValue(row), partId) || requireBreak && !Breakable(row))
            return null;
        return (part, row);
    }

    private static bool Breakable(object row) => !string.IsNullOrWhiteSpace(Montage?.GetValue(row) as string);

    private static int? Remaining((PartInfoData Part, object Descriptor)? resolved)
    {
        if (!resolved.HasValue) return null;
        var (part, row) = resolved.Value;
        if (Stages?.GetValue(row) is not IList stages || stages.Count == 0 ||
            stages.Count != part.TotalDamagedStage) return null;

        // MaxPartDamagedValue can still refer to stage one after a native stage transition.
        var ratios = new float[stages.Count];
        for (int i = 0; i < ratios.Length; i++)
        {
            if (stages[i] is not { } info || Ratio?.GetValue(info) is not float ratio) return null;
            ratios[i] = ratio;
        }
        return WeakPartVitalRules.Percent(part.PartDamagedBaseValue, ratios, part.CurrentDamagedStage,
            part.CurrentPartDamagedValue, part.IsBreak);
    }
}
