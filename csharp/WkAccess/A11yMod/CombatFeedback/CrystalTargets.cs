namespace WkAccess.A11yMod;

internal static class CrystalTargets
{
    private const int Boss = 4121, Crystal = 4127;
    private const string Prefix = "crystal:";

    // PREFAB_szlc_sgd_01 in BYS_Monster_SGD also registers three 4701 helpers.
    // Only these four direct Tamer children are damageable crystals.
    public static void Collect(BGUCharacterCS enemy, List<WeakPoint> output)
    {
        if (Family(enemy) is not { } group || group.Root.ChildMembers == null) return;
        // The prefab lists 0, 1, 3, 2. Keep selection and speech in stable socket order.
        for (int index = 0; index < 4; ++index)
        {
            var socket = new FName("Tamer_Attach_Socket_ruodian_l_" + index);
            CircusMember? match = null;
            foreach (var node in group.Root.ChildMembers)
            {
                if (node == null || node.Socket != socket || !ReferenceEquals(node.Parent, group.Root) ||
                    node.ResId != Crystal || node.MemberType != CircusMemberType.Tamer) continue;
                if (match != null) { match = null; break; }
                match = node;
            }
            if (match == null || Read(group, match.ActorGuid, null, out var location, out int percent) is not { } child)
                continue;
            output.Add(new WeakPoint(Prefix + match.ActorGuid, "part.crystal.left|" + (index + 1), location, percent,
                WeakPointRules.CrystalPriority, child));
        }
    }

    // The family maps each live member GUID to its root. Follow only the original
    // instance, even if the Tamer has since spawned another unit with the same GUID.
    public static bool TryRefresh(BGUCharacterCS enemy, WeakPoint point, out FVector location)
    {
        location = default;
        if (!FThreading.IsInGameThread() || !point.Key.StartsWith(Prefix, StringComparison.Ordinal) ||
            point.Owner.IsDestroyed || point.Owner.IsActorBeingDestroyed() ||
            Family(enemy) is not { } group) return false;
        string guid = BGU_DataUtil.GetActorGuid(point.Owner);
        return !string.IsNullOrEmpty(guid) && point.Key.Length == Prefix.Length + guid.Length &&
            point.Key.EndsWith(guid, StringComparison.Ordinal) &&
            Read(group, guid, point.Owner, out location, out _) != null;
    }

    private readonly struct Group
    {
        public readonly BGC_CircusControlData Tree;
        public readonly BGC_TamerData Tamers;
        public readonly CircusMember Root;
        public readonly APawn Player;

        public Group(BGC_CircusControlData tree, BGC_TamerData tamers, CircusMember root, APawn player) =>
            (Tree, Tamers, Root, Player) = (tree, tamers, root, player);
    }

    private static Group? Family(BGUCharacterCS enemy)
    {
        if (!FThreading.IsInGameThread() || enemy.IsDestroyed || enemy.IsActorBeingDestroyed() ||
            enemy.GetResID() is not (Boss or Crystal) ||
            BGU_DataUtil.GetGameStateReadonlyData<BGC_CircusControlData>(enemy) is not { } tree ||
            tree.GetCircusRootMember(enemy) is not { ResId: Boss, Parent: null } root ||
            BGU_DataUtil.GetGameStateReadonlyData<BGC_TamerData>(enemy) is not { } tamers ||
            UGSE_EngineFuncLib.GetFirstLocalPlayerController(enemy) is not { IsDestroyed: false } controller ||
            controller.GetControlledPawn() is not { IsDestroyed: false } player ||
            !ReferenceEquals(player.World, enemy.World)) return null;
        var group = new Group(tree, tamers, root, player);
        var boss = Live(group, root.ActorGuid, Boss);
        if (boss == null || (!ReferenceEquals(boss, enemy) &&
            !ReferenceEquals(Live(group, BGU_DataUtil.GetActorGuid(enemy), Crystal), enemy))) return null;
        return group;
    }

    private static BGUCharacterCS? Live(Group group, string guid, int resource)
    {
        if (string.IsNullOrEmpty(guid) || !ReferenceEquals(group.Tree.GetCircusRootMember(guid), group.Root) ||
            !group.Tamers.TryGetTamerEntityRef(guid, out var spawn) || spawn.Phase != ETamerPhase.Spawned ||
            !spawn.MonsterInstancePtr.IsValid() || spawn.MonsterInstancePtr.Get() is not BGUCharacterCS actor ||
            actor.IsDestroyed || actor.IsActorBeingDestroyed() || actor.Hidden || !actor.IsBeginPlayFinished() ||
            !ReferenceEquals(group.Player.World, actor.World) || actor.GetResID() != resource ||
            BGU_DataUtil.GetActorGuid(actor) != guid || BGUFunctionLibraryCS.BGUIsUnitDead(actor) ||
            !BGUFunctionLibraryCS.BGUIsEnemyTeam(group.Player, actor)) return null;
        return actor;
    }

    private static BGUCharacterCS? Read(Group group, string guid, BGUCharacterCS? expected,
        out FVector location, out int percent)
    {
        location = default;
        percent = 0;
        if (Live(group, guid, Crystal) is not { } actor || (expected is not null && !ReferenceEquals(expected, actor)) ||
            BGUFunctionLibraryCS.BGUHasUnitState(actor, EBGUUnitState.LifeSavingHair_FakeDead) ||
            BGU_DataUtil.GetReadOnlyData<BUC_FallDyingData>(actor)?.GetFallDyingState() is not (null or EFallDyingState.Alive) ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(actor) is not { } state ||
            state.HasSimpleState(EBGUSimpleState.CantBeSweepChecked) || state.HasSimpleState(EBGUSimpleState.ImmueDamage) ||
            state.HasSimpleState(EBGUSimpleState.CommonDamageImmue) || state.HasSimpleState(EBGUSimpleState.StrongDamageImmue) ||
            state.HasSimpleState(EBGUSimpleState.ImmueDmgExceptElementDmg) ||
            state.HasSimpleState(EBGUSimpleState.PendingDeathInAnimationSyncing) ||
            !actor.GetActorEnableCollision() || actor.Mesh is not { IsDestroyed: false, HiddenInGame: false } mesh ||
            !ReferenceEquals(mesh.GetOwner(), actor) || !mesh.IsVisible() || !mesh.IsQueryCollisionEnabled() ||
            mesh.GetCollisionResponseToChannel(BGUGameCollisionChanelConst.GCC_SweepCheck) is not
                (ECollisionResponseType.ECR_Overlap or ECollisionResponseType.ECR_Block) ||
            BGU_DataUtil.GetReadOnlyData<BUC_AttrContainer>(actor)?.FloatAttrs is not { Count: > 151 } attrs)
            return null;
        var health = new PlayerMeter(attrs[151], attrs[1]);
        if (!health.Valid || health.Value <= 0) return null;

        // Unit_sl_sgd_ruodian_01/02 use a scaled, offset CharacterMesh0.
        // The capsule, hidden Sphere and ORE1 are not the melee impact mesh.
        USystemLibrary.GetComponentBounds(mesh, out var center, out _, out float radius);
        if (!(radius > 0 && radius < float.PositiveInfinity) || center.ContainsNaN()) return null;
        location = center;
        percent = Math.Max(1, (int)Math.Round(100d * health.Value / health.Limit, MidpointRounding.AwayFromZero));
        return actor;
    }
}
