namespace WkAccess.A11yMod;

internal static class WeakPointTargets
{
    private static readonly string[] Arms =
        { "hand_02_l", "hand_02_r", "hand_16_l", "hand_16_r", "hand_30_l", "hand_30_r" };

    public static void Collect(APawn player, BGUCharacterCS enemy, List<WeakPoint> output, PartStrike? strike = null)
    {
        if (enemy.GetResID() is 4121 or 4127)
        {
            CrystalTargets.Collect(enemy, output);
            return;
        }
        if (!TryPart(player, enemy, null, out var key, out var label, out var pt, out var part, out var reposition))
            return;
        int priority = reposition ? 0 : WeakPartVitals.MarkerPriority(enemy, part, strike);
        output.Add(new WeakPoint(key, label, pt, WeakPartVitals.PartPercent(enemy, part), priority, enemy,
            requiresRepositioning: reposition));
    }

    // Re-read just the selected point. Never follow a different pot, replacement crystal, or new phase by accident.
    public static bool TryRefresh(APawn player, BGUCharacterCS enemy, WeakPoint point, bool manual, out FVector location)
    {
        location = default;
        if (enemy.GetResID() is 4121 or 4127)
            return CrystalTargets.TryRefresh(enemy, point, out location);
        // A player may keep a manual marker while moving behind the enemy.
        // Automatic aim must release it if the game's directional hit region changes.
        return ReferenceEquals(enemy, point.Owner) &&
            TryPart(player, enemy, point.Key, out _, out _, out location, out _, out var reposition, !manual) &&
            (manual || !reposition);
    }

    private static bool TryPart(APawn player, BGUCharacterCS enemy, string? expected,
        out string key, out string label, out FVector location, out int id, out bool reposition, bool checkDirection = true)
    {
        key = label = string.Empty;
        location = default;
        id = 0;
        reposition = false;
        int res = enemy.GetResID();
        if (res is not (3901 or 4707 or 5001) ||
            enemy.Mesh is not { IsDestroyed: false } mesh || !ReferenceEquals(mesh.GetOwner(), enemy) ||
            BGU_DataUtil.GetReadOnlyData<BUC_PartMgrData>(enemy) is not IBUC_PartMgrData data) return false;
        int rule = data.PartRuleID;
        string bone;
        if (res == 3901 && WeakPointRules.ActivePot(rule) is > 0 and var pot)
        {
            // The three Pod sockets are on distinct bones, independent of the generic camera socket.
            key = "Pod" + pot;
            label = "part.pot|" + pot;
            var socket = new FName(key);
            if (expected != null && expected != key || !mesh.DoesSocketExist(socket)) return false;
            bone = pot == 1 ? "youhu_09" : pot == 2 ? "youhu_10" : "youhu_14";
            if (mesh.GetSocketBoneName(socket) != new FName(bone) || mesh.IsBoneHiddenByName(new FName(bone)))
                return false;
            location = mesh.GetSocketLocation(socket);
        }
        else if (res == 4707 && rule == 470701)
        {
            id = 1;
            key = "AutoLock_jiao_01";
            label = "part.horn";
            if (expected != null && expected != key) return false;
            location = BGU_SelectTargetUtil.GetAutoLockCompPositionBySingleTag(enemy, key,
                new FName("AutoLockPoint"), out bool found);
            if (!found) return false;
            bone = "head";
        }
        else if (res == 5001 && rule is 500101 or 500102)
        {
            key = "backArms";
            label = "part.arms";
            if (expected != null && expected != key) return false;
            // One shared, directional hit region. Aim between the visible rear arm roots.
            int count = 0;
            foreach (string arm in Arms)
            {
                var root = new FName(arm);
                if (mesh.GetBoneIndex(root) < 0 || mesh.IsBoneHiddenByName(root)) continue;
                location += mesh.GetSocketLocation(root);
                count++;
            }
            if (count == 0) return false;
            location /= count;
            bone = "spine_03";
        }
        else return false;

        if (location.ContainsNaN() || !data.GetPartInfo(id, out var part) || part == null ||
            !part.IsActive || part.IsBreak || part.IsPartHPLocked) return false;
        if (expected != null ? !WeakPartVitals.Vulnerable(enemy, part) : !WeakPartVitals.Active(enemy, id))
            return false;
        reposition = checkDirection && res != 4707 && BGUFuncLibBeAttackedAndUnitDeathDispCS.GetHitPartID(enemy, in data,
            player, new FName(bone)) != id;
        return true;
    }
}
