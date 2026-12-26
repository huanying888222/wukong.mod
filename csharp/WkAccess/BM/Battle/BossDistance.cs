namespace WkAccess.BM.Battle;

/// <summary>第 54 项的估距结果。只给播报与离线核查使用，不写回扫描目标、排序或锁敌状态。</summary>
internal readonly struct BossDistanceReading
{
    internal readonly double Meters;
    internal readonly double RawDistanceCm;
    internal readonly bool UsedBody;
    internal readonly bool UsedContact;
    internal readonly bool UsedPartRoot;
    internal readonly string Reason;

    BossDistanceReading(double meters, double rawCm, bool usedContact, bool usedPartRoot, string reason)
    {
        Meters = meters;
        RawDistanceCm = rawCm;
        UsedBody = usedContact || usedPartRoot;
        UsedContact = usedContact;
        UsedPartRoot = usedPartRoot;
        Reason = reason;
    }

    internal static BossDistanceReading Fallback(double fallbackMeters, string reason) =>
        new(fallbackMeters, 0, false, false, reason);

    internal static BossDistanceReading Contact(double meters, double rawCm) =>
        new(meters, rawCm, true, false, "contact");

    internal static BossDistanceReading PartRoot(double meters, double rawCm) =>
        new(meters, rawCm, false, true, "part-root");
}

/// <summary>
/// 第 54 项：大型 Boss 的播报距离估算。纯一次性只读计算，不缓存任何单位、坐标、骨骼或上一只的身体。
/// <para>仅三个既有播报出口在真正要念整句时调用；普通敌人、建筑、交互物、坐标兜底、路线/声呐里程不调用，
/// 或直接由 <see cref="ForSpeech"/> 原样返回调用者给的原距离。没有新定时器、线程、事件、轮询或游戏写接口。</para>
/// <para>大型判定：沿用协作参考 AimBody.Giant 的物理包围盒门槛（非碰撞部件也包括，最大半轴 ≥ 400cm），
/// 同时要求该单位的血条/战斗数据明确为 Boss/头目档。只看体型会把巨型小妖/环境生物也改了；只读不到血条时
/// 不能确认是 Boss，退回原距离。这里不按名字猜、不查弱点表、不读增伤/可破坏优先级。</para>
/// <para>有效身体几何：只信目标自己的 <c>Mesh</c> 返回的最近物理资产碰撞点（主路），或目标部件数据列出的
/// 根骨在目标自己骨骼上的碰撞/骨点（备路）。主路失败才走备路；备路取几何最近，不按 Benefit/Match/增伤/
/// 可破坏/锁敌插槽筛选或排序。任何字段缺失、单位销毁、所有权不符、非有限数、负/默认零混淆、边界外点或
/// 异常都返回调用者原值。真实零只接受显式成功返回、所有权/骨名/有效点都通过的接触点；API 的失败默认
/// 零值、空组件、无效骨和越界点都不算零米。</para>
/// <para>距离口径：几何选点用玩家自身位置到候选点的三维欧氏距离（与参考 AimBody/compat 的三维最近点同源），
/// 报出的也是该确认点的三维距离 / 100（米）。本模原有的三个活体出口给的是水平中心距离并另补中心高差；
/// 本项只替换大型 Boss 的播报数字，方位、血量、中心高差提示、四舍五入、单位与顺序均不改。三维是为了不把
/// 上下层/正上方的真实间隔投影成假零米；高差句仍沿用前方调用者算好的原文。</para>
/// </summary>
public static class BossDistance
{
    internal const double LargeMinExtentCm = 400.0;
    internal const double CmPerMeter = 100.0;
    internal const double BoundsPaddingCm = 5.0;
    internal const int MaxPartEntries = 256;
    internal const int MaxRootCandidates = 128;

    /// <summary>给既有出口最终 FormatAliveTarget 用的唯一入口；失败保证原样返回 <paramref name="fallbackMeters"/>。</summary>
    public static double ForSpeech(AActor? player, AActor? target, double fallbackMeters)
        => Evaluate(player, target, fallbackMeters).Meters;

    internal static BossDistanceReading Evaluate(AActor? player, AActor? target, double fallbackMeters)
    {
        // 原值本身不是可读距离（未知 -1、NaN/∞）就没有可改进的读数；原样退回，不额外编数。
        if (!(fallbackMeters >= 0.0) || double.IsInfinity(fallbackMeters))
            return BossDistanceReading.Fallback(fallbackMeters, "fallback-bad-original");
        if (player == null || target == null)
            return BossDistanceReading.Fallback(fallbackMeters, "fallback-missing-actor");
        try
        {
            if (ReferenceEquals(player, target))
                return BossDistanceReading.Fallback(fallbackMeters, "fallback-same-actor");
            if (player.IsDestroyed || target.IsDestroyed)
                return BossDistanceReading.Fallback(fallbackMeters, "fallback-destroyed");
            if (target is not BGUCharacterCS unit)
                return BossDistanceReading.Fallback(fallbackMeters, "fallback-not-character");

            // 身份先于几何：必须能从游戏单位自己的血条数据确认是 Boss/头目/带 Boss 战标志的未点亮单位。
            var bar = BGU_DataUtil.GetReadOnlyData<BUC_UnitBarInfoData>(unit);
            if (bar == null)
                return BossDistanceReading.Fallback(fallbackMeters, "fallback-missing-bar");
            if (bar.IsDead)
                return BossDistanceReading.Fallback(fallbackMeters, "fallback-dead");
            if (!IsBossTier(bar))
                return BossDistanceReading.Fallback(fallbackMeters, "fallback-not-boss");

            // 玩家位置只读自受控 Pawn；调用者传入的同一 Pawn，不取镜头/瞄准点，也不写任何旋转或锁定。
            var world = player.World;
            if (world == null || !ReferenceEquals(world, unit.World))
                return BossDistanceReading.Fallback(fallbackMeters, "fallback-world");
            var origin = player.GetActorLocation();
            var centre = unit.GetActorLocation();
            if (!FiniteVector(origin) || !FiniteVector(centre))
                return BossDistanceReading.Fallback(fallbackMeters, "fallback-invalid-origin-or-centre");

            unit.GetActorBounds(false, out var boundsOrigin, out var extent, false);
            if (!FiniteVector(boundsOrigin) || !FiniteVector(extent) || extent.X < 0f || extent.Y < 0f || extent.Z < 0f)
                return BossDistanceReading.Fallback(fallbackMeters, "fallback-invalid-bounds");
            double maxExtent = Math.Max(extent.Z, Math.Max(extent.X, extent.Y));
            if (!(maxExtent >= LargeMinExtentCm))
                return BossDistanceReading.Fallback(fallbackMeters, "fallback-not-large");

            // 从目标本人的 Mesh 属性取一次；必须仍归这一只、未销毁。不会拿玩家或别的角色的网格。
            var mesh = unit.Mesh;
            if (mesh == null || mesh.IsDestroyed || !ReferenceEquals(mesh.GetOwner(), unit))
                return BossDistanceReading.Fallback(fallbackMeters, "fallback-mesh-unavailable");

            // 主路：物理资产上的最近碰撞点。bool 成功位是区分真实零与 out 默认零的关键。
            FVector point = default;
            float apiDistance = 0f;
            FName bone = FName.None;
            bool hasContact = mesh.GetClosestPointOnPhysicsAsset(origin, out point, out _, out bone, out apiDistance);
            bool StillCurrent() => !player.IsDestroyed && !unit.IsDestroyed && !mesh.IsDestroyed
                && ReferenceEquals(world, player.World) && ReferenceEquals(world, unit.World)
                && ReferenceEquals(unit.Mesh, mesh) && ReferenceEquals(mesh.GetOwner(), unit);
            if (!StillCurrent()) return BossDistanceReading.Fallback(fallbackMeters, "fallback-changed-during-query");
            if (hasContact
                && FiniteFloat(apiDistance) && apiDistance >= 0f && !bone.Equals(FName.None)
                && mesh.GetBoneIndex(bone) >= 0
                && ValidBodyPoint(point, centre, boundsOrigin, extent))
            {
                double rawCm = DistanceCm(origin, point);
                if (FiniteDouble(rawCm))
                    return BossDistanceReading.Contact(rawCm / CmPerMeter, rawCm);
            }

            // 备路：只有主路没给出可确认的点才查本单位部件数据里列出的根骨，数量有硬上限。
            // 只以几何距离取最小；不读 IsActive/IsBreak/Benefit/Match/CanReduceUnitHP 等增减益或可破坏条件。
            double rootCm;
            if (TryClosestPartRoot(unit, mesh, origin, centre, boundsOrigin, extent, out rootCm))
            {
                // 查询过程中目标失效/换主就不能再信该结果。
                if (!StillCurrent())
                    return BossDistanceReading.Fallback(fallbackMeters, "fallback-changed-during-query");
                if (FiniteDouble(rootCm))
                    return BossDistanceReading.PartRoot(rootCm / CmPerMeter, rootCm);
            }
            return BossDistanceReading.Fallback(fallbackMeters, "fallback-geometry-unconfirmed");
        }
        catch
        {
            // 游戏桥接的任何字段/调用异常都不能影响原本的播报；异常消息不进玩家输出，也不在这里记录对象内容。
            return BossDistanceReading.Fallback(fallbackMeters, "fallback-exception");
        }
    }

    static bool IsBossTier(BUC_UnitBarInfoData bar)
    {
        switch (bar.BarType)
        {
            case BtlShare.EBGUBloodBarType.BossBar:
            case BtlShare.EBGUBloodBarType.EliteBar:
                return true;
            case BtlShare.EBGUBloodBarType.None:
                // 与 CombatTracker.Best 同一口径：血条未点亮、但游戏明确说玩家正在 Boss 战时，才收进头目档。
                return bar.PlayerInBossBattle;
            default:
                return false;
        }
    }

    static bool TryClosestPartRoot(BGUCharacterCS unit, USkeletalMeshComponent mesh, FVector origin, FVector centre,
        FVector boundsOrigin, FVector extent, out double bestCm)
    {
        bestCm = 0.0;
        var data = BGU_DataUtil.GetReadOnlyData<IBUC_PartMgrData, BUC_PartMgrData>(unit);
        if (data == null || !data.GetAllPartInfo(out var parts) || parts == null || parts.Count == 0)
            return false;
        if (parts.Count > MaxPartEntries)
            return false;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        double best = double.PositiveInfinity;
        bool found = false;
        foreach (var pair in parts)
        {
            var part = pair.Value;
            if (part == null || part.RootBoneName == null) continue;
            foreach (var root in part.RootBoneName)
            {
                if (string.IsNullOrEmpty(root)) continue;
                if (!seen.Add(root)) continue;
                // 候选名总数超限就是无法确认已覆盖最近处，宁可不完整地报也不偷报一个较远点；整体回原距离。
                if (seen.Count > MaxRootCandidates)
                    return false;

                FName bone = new FName(root);
                if (bone.Equals(FName.None) || mesh.GetBoneIndex(bone) < 0)
                    continue;

                // 该根骨自己的碰撞点。浮点返回只作“此处有几何且非零距离”的门票，绝不当成最终米数。
                FVector point;
                float gap = mesh.GetClosestPointOnCollision(origin, out point, bone);
                bool located = gap > 0f && FiniteFloat(gap) && ValidBodyPoint(point, centre, boundsOrigin, extent);
                if (!located)
                {
                    // 该骨查询拿不到正碰撞距离（或正好贴面返回 0，和“无结果默认 0”分不开）时只用骨自身的世界位置。
                    // 骨点仍必须通过有限、非默认零、边界内以及 GetBoneIndex 已确认属于这只的验证。
                    point = mesh.GetSocketLocation(bone);
                    located = ValidBodyPoint(point, centre, boundsOrigin, extent);
                }
                if (!located) continue;
                double cm = DistanceCm(origin, point);
                if (!FiniteDouble(cm)) continue;
                if (cm < best)
                {
                    best = cm;
                    found = true;
                }
            }
        }
        if (!found) return false;
        bestCm = best;
        return true;
    }

    static bool ValidBodyPoint(FVector point, FVector centre, FVector boundsOrigin, FVector extent)
    {
        if (!FiniteVector(point)) return false;
        // FVector 默认值 (0,0,0) 可能是合法世界原点，也可能是 out 没写入。仅当单位中心确实在原点 1cm 内时承认前者。
        bool allZero = point.X == 0f && point.Y == 0f && point.Z == 0f;
        if (allZero && (!FiniteVector(centre) || DistanceCm(point, centre) >= 1.0)) return false;
        // bounds 是游戏自己的该单位包围盒（世界轴、半长宽高）。只在数值边界留 5cm 浮点余量，远小于 4m 大型门槛。
        return point.X >= boundsOrigin.X - extent.X - BoundsPaddingCm
            && point.X <= boundsOrigin.X + extent.X + BoundsPaddingCm
            && point.Y >= boundsOrigin.Y - extent.Y - BoundsPaddingCm
            && point.Y <= boundsOrigin.Y + extent.Y + BoundsPaddingCm
            && point.Z >= boundsOrigin.Z - extent.Z - BoundsPaddingCm
            && point.Z <= boundsOrigin.Z + extent.Z + BoundsPaddingCm;
    }

    static double DistanceCm(FVector a, FVector b)
    {
        double dx = (double)b.X - a.X;
        double dy = (double)b.Y - a.Y;
        double dz = (double)b.Z - a.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    static bool FiniteFloat(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
    static bool FiniteDouble(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
    static bool FiniteVector(FVector v) => FiniteFloat(v.X) && FiniteFloat(v.Y) && FiniteFloat(v.Z);
}
