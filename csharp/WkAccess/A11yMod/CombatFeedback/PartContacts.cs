namespace WkAccess.A11yMod;

/// <summary>Measure the native locked contact, without making a second selection or recommending a part.</summary>
internal static class PartContacts
{
    public static (double Distance, double Height) Measure(APawn player, BGUCharacterCS enemy, string socket)
    {
        var unknown = (double.NaN, double.NaN);
        if (enemy.Mesh is not { IsDestroyed: false } mesh || !ReferenceEquals(mesh.GetOwner(), enemy)) return unknown;
        var origin = player.BGUGetActorLocation();
        IBUC_PartMgrData? manager = BGU_DataUtil.GetReadOnlyData<BUC_PartMgrData>(enemy);
        string key = WeakPartVitals.Name(enemy.GetResID(), socket);
        // CAMERA_LOCK is attached to the head on 3023 and the right hand on 3019.
        // Only a general actor lock can use an arbitrary nearby collider.
        bool general = socket == "CAMERA_LOCK" && key is "part.main" or "part.body";
        int region = -1;

        FVector point;
        FName contact;
        if (general)
        {
            if (!mesh.GetClosestPointOnPhysicsAsset(origin, out point, out _, out contact, out var distance) ||
                !(distance >= 0 && distance < float.PositiveInfinity)) return unknown;
        }
        else
        {
            if (!WeakPartVitals.SocketBone(enemy, socket, out contact)) return unknown;
            if (manager != null) region = WeakPartVitals.ByBone(enemy, manager, contact);
            float distance = mesh.GetClosestPointOnCollision(origin, out point, contact);
            if (!(distance > 0 && distance < float.PositiveInfinity))
            {
                var anchor = contact;
                if (!mesh.GetClosestPointOnPhysicsAsset(origin, out point, out _, out contact, out distance) ||
                    !(distance >= 0 && distance < float.PositiveInfinity) || contact == FName.None ||
                    mesh.GetBoneIndex(contact) < 0) return unknown;
                // A direction or a shared durability ID alone cannot identify a limb.
                if (contact != anchor && (region < 0 || manager == null ||
                    WeakPartVitals.ByBone(enemy, manager, contact) != region ||
                    !manager.GetPartInfo(region, out var attached) || attached?.RootBoneName == null ||
                    !attached.RootBoneName.Exists(SameBranch))) return unknown;
                bool SameBranch(string rootName)
                {
                    var root = new FName(rootName);
                    return (anchor == root || mesh.BoneIsChildOf(anchor, root)) &&
                        (contact == root || mesh.BoneIsChildOf(contact, root));
                }
            }
        }
        if (contact == FName.None || mesh.GetBoneIndex(contact) < 0 || mesh.IsBoneHiddenByName(contact) ||
            point.ContainsNaN()) return unknown;
        if (manager != null)
        {
            int hit = BGUFuncLibBeAttackedAndUnitDeathDispCS.GetHitPartID(enemy, in manager, player, contact);
            if (region >= 0 && hit != region) return unknown;
            if (hit >= 0 && (!manager.GetPartInfo(hit, out var part) || part == null ||
                !part.IsActive || part.IsBreak)) return unknown;
        }
        return (FVector.Dist(origin, point), point.Z - origin.Z);
    }
}
