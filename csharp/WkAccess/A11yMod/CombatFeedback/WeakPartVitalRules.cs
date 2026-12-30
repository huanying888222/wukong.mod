namespace WkAccess.A11yMod;

/// <summary>Names of verified camera anchors and the remaining durability of one native part.</summary>
public static class WeakPartVitalRules
{
    /// <summary>Use the skeleton's actual attachment for sockets whose names depend on the enemy.</summary>
    public static string Name(int resId, string socket) => socket switch
    {
        "CAMERA_LOCK" when resId == 3023 => "part.head",
        "CAMERA_LOCK" when resId == 3019 => "part.rightHand",
        "CAMERA_LOCK" when resId is 4015 or 4121 or 3901 or 4707 or 5001 => "part.body",
        "CAMERA_LOCK" => "part.main",
        "CAMERA_LOCK_HANDL" when resId == 6001 => "part.leftPincer",
        "CAMERA_LOCK_HANDR" when resId == 6001 => "part.rightPincer",
        "CAMERA_LOCK_HAND_L" or "CAMERA_LOCK_HANDL" => "part.leftHand",
        "CAMERA_LOCK_HAND_R" or "CAMERA_LOCK_HANDR" => "part.rightHand",
        "CAMERA_LOCK_HAND" => "part.hand",
        "CAMERA_LOCK_FOOT_L" => "part.leftFoot",
        "CAMERA_LOCK_FOOT_R" => "part.rightFoot",
        "CAMERA_LOCK_HEAD" => "part.head",
        "CAMERA_LOCK_SPINE" when resId == 3023 => "part.neck",
        "CAMERA_LOCK_TAIL" => "part.tail",
        "CAMERA_LOCK_BONE" => "part.bone",
        "CAMERA_LOCK_BLADE" => "part.blade",
        "CAMERA_LOCK_SAN" when resId == 1991 => "part.umbrella",
        _ => "part.other"
    };

    /// <summary>Selection needs a live damageable part but does not require capacity data.</summary>
    public static bool Active(bool active, bool broken, bool locked, float current) =>
        active && !broken && !locked && current > 0 && current < float.PositiveInfinity;

    /// <summary>Combine the live stage and all later stages. Reserve zero for a confirmed final break.</summary>
    public static int? Percent(float basis, IReadOnlyList<float> ratios, int stage, float current, bool broken)
    {
        if (!(basis > 0 && basis < float.PositiveInfinity) || stage < 1 || stage > ratios.Count ||
            !(current > float.NegativeInfinity && current < float.PositiveInfinity)) return null;
        if (broken) return stage == ratios.Count && current <= 0 ? 0 : null;
        if (current <= 0) return null;
        double total = 0, remaining = current;
        for (int i = 0; i < ratios.Count; i++)
        {
            // Same float operations as PartInfoData and BUS_PartMgrComp.SetPartIsBreak.
            float capacity = ratios[i] * 0.0001f * basis;
            if (!(capacity > 0 && capacity < float.PositiveInfinity)) return null;
            if (i == stage - 1 && current > capacity) return null;
            total += capacity;
            if (i >= stage) remaining += capacity;
        }
        float percent = (float)(100 * remaining / total);
        return Math.Max(1, Math.Min(100, (int)Math.Round(percent, MidpointRounding.AwayFromZero)));
    }
}
