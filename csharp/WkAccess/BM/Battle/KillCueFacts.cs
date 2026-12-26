using WkAccess.A11y.UE;

namespace WkAccess.BM.Battle;

/// <summary>
/// 第 50 项专用的一次击杀事实快照。只在原 Evt_BGW_BeKilled 回调里读游戏对象；
/// Victim 只作引用身份/场景归属核验，Azimuth 已快照，音频线程不会回读这些对象。
/// </summary>
internal readonly struct KillCueObservation
{
    internal readonly AActor Victim;
    internal readonly long VictimId;
    internal readonly double? Azimuth;
    internal readonly UWorld? World;
    internal readonly string MapName;
    internal readonly int LevelId;
    internal readonly int Registration;

    internal KillCueObservation(AActor victim, long victimId, double? azimuth,
        UWorld? world, string mapName, int levelId, int registration)
    {
        Victim = victim;
        VictimId = victimId;
        Azimuth = azimuth;
        World = world;
        MapName = mapName;
        LevelId = levelId;
        Registration = registration;
    }
}

/// <summary>
/// BM 层只回答游戏事实：死者是不是本机玩家的敌人、最后一击是否出自本机玩家本人/
/// 控制器/其拥有链、死者当时在听者的哪个方位。不能确认归属时返回 null（静默）；
/// 归属已确认而方位读不到/不可信时仍返回事实，只是 Azimuth=null（普通提示音）。
/// 不查已死标志、不写复查历史、不发语音、不缓存游戏对象给音频线程。
/// </summary>
internal static class KillCueFacts
{
    const int MaxOwnershipNodes = 8;
    const double MinimumHorizontalDistanceSquared = 1.0; // 厘米²；同点或仅高度差时方位无定义

    internal static KillCueObservation? Observe(AActor? victim, AActor? killer, int registration)
    {
        if (registration <= 0 || victim == null || killer == null) return null;
        try
        {
            if (victim.IsDestroyed || ReferenceEquals(victim, killer)) return null;
            APawn? player = WkUtils.GetControlledPawn();
            if (player == null || player.IsDestroyed) return null;
            AController? controller = WkUtils.GetPlayerController();
            UWorld? world = WkUtils.GetWorld();
            if (ReferenceEquals(victim, player) || ReferenceEquals(victim, controller)) return null;
            // 旧世界残留的受害者不是当前场景的击杀；拿不到死者世界时不凭猜测定罪，静默。
            UWorld? victimWorld = victim.World;
            if (world == null || !ReferenceEquals(victimWorld, world) || !ReferenceEquals(player.World, world)) return null;
            if (victim is not BGUCharacterCS) return null;
            if (!BGUFunctionLibraryCS.BGUIsEnemyTeam(player, victim)) return null;
            if (!OwnedByLocalPlayer(killer, player, controller)) return null;

            long id = victim.Address.ToInt64();
            if (id == 0) return null;
            double? azimuth = null;
            try { azimuth = Bearing(victim, player, controller); } catch { azimuth = null; }
            string map = "";
            int level = -1;
            try { map = GameState.CurrentMapName ?? ""; } catch { }
            try { level = GameState.CurrentLevelId; } catch { }
            return new KillCueObservation(victim, id, azimuth, world, map, level, registration);
        }
        catch
        {
            // 关系读取失败/对象恰在销毁中：归不了属就静默，绝不影响 DefeatSpeaker 原有分支。
            return null;
        }
    }

    /// <summary>
    /// 只沿引擎真实关系读：本机受控 Pawn、本机 PlayerController、Instigator/InstigatorController、
    /// Owner，以及当前 Pawn 的 Controller。最多看 8 个节点，按对象地址防环；任一属性抛错只放弃该边。
    /// 不按附近、是否锁定、名字、阵营猜“应该是我杀的”。控制器自身可作为最后一击来源。
    /// </summary>
    internal static bool OwnedByLocalPlayer(AActor? source, APawn? player, AController? controller)
    {
        if (source == null || player == null) return false;
        var queue = new Queue<AActor>();
        var visited = new HashSet<long>();
        queue.Enqueue(source);
        while (queue.Count > 0 && visited.Count < MaxOwnershipNodes)
        {
            var current = queue.Dequeue();
            if (current == null) continue;
            bool destroyed;
            try { destroyed = current.IsDestroyed; } catch { destroyed = true; }
            if (destroyed) continue;
            long id;
            try { id = current.Address.ToInt64(); } catch { continue; }
            if (id == 0 || !visited.Add(id)) continue;
            if (ReferenceEquals(current, player)) return true;
            if (controller != null && ReferenceEquals(current, controller)) return true;

            APawn? instigator = null;
            try { instigator = current.GetInstigator(); } catch { }
            if (instigator != null)
            {
                if (ReferenceEquals(instigator, player)) return true;
                try
                {
                    var instigatorController = instigator.GetController();
                    if (controller != null && ReferenceEquals(instigatorController, controller)) return true;
                }
                catch { }
                if (!ReferenceEquals(instigator, current)) queue.Enqueue(instigator);
            }
            try
            {
                var instigatorController = current.GetInstigatorController();
                if (controller != null && ReferenceEquals(instigatorController, controller)) return true;
            }
            catch { }
            try
            {
                if (current is APawn pawn && controller != null
                    && ReferenceEquals(pawn.GetController(), controller)) return true;
            }
            catch { }
            try
            {
                var owner = current.GetOwner();
                if (owner != null && !ReferenceEquals(owner, current)) queue.Enqueue(owner);
            }
            catch { }
        }
        return false;
    }

    /// <summary>
    /// 听者朝向取当时本机控制器的 ControlRotation.Yaw，位置取受控 Pawn 与死者当时的 ActorLocation。
    /// 0°=正前、顺时针为正；坐标/朝向任一非有限、同点或只有高度差时返回 null，由上层照常响普通音。
    /// </summary>
    internal static double? Bearing(AActor? victim, APawn? listener, AController? controller)
    {
        if (victim == null || listener == null || controller == null) return null;
        try
        {
            if (victim.IsDestroyed || listener.IsDestroyed || controller.IsDestroyed) return null;
            FVector from = listener.GetActorLocation();
            FVector to = victim.GetActorLocation();
            if (!Finite(from.X) || !Finite(from.Y) || !Finite(from.Z)
                || !Finite(to.X) || !Finite(to.Y) || !Finite(to.Z)) return null;
            double x = (double)to.X - from.X;
            double y = (double)to.Y - from.Y;
            if (x * x + y * y < MinimumHorizontalDistanceSquared) return null;
            double yaw = controller.GetControlRotation().Yaw;
            if (!Finite(yaw)) return null;
            double degrees = Math.Atan2(y, x) * 180.0 / Math.PI - yaw;
            if (!Finite(degrees)) return null;
            degrees %= 360.0;
            if (degrees < 0) degrees += 360.0;
            return degrees;
        }
        catch { return null; }
    }

    static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
