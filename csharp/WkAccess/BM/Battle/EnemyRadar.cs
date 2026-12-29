using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.BM.Battle;

// 两种锁只共享一个声源。目标由锁的变更通知决定，位置由原生动画数据写入后推送。
// 不注册帧任务，不遍历怪物，不在动画回调中重新查询世界、锁定、坐标或血量。
internal static class EnemyRadar
{
    // 加载器偶尔会跳过旧程序集的 DeInit。新实例接管时先让旧循环停声、退订。
    const string OwnerKey = "WkAccess.EnemyRadar.Stop";
    static readonly Action StopOwner = Stop;
    static AActor? player, native, forced, current;
    static bool preferForced, running;
    static LockedEnemyHealthSubscription? forcedHealth;
    static FVector origin, position;
    static double yaw, life = 100, nativeLife = 100;

    internal static void Start(string directory, Harmony harmony)
    {
        Stop();
        try
        {
            var domain = AppDomain.CurrentDomain;
            if (domain.GetData(OwnerKey) is Action stopPrevious) stopPrevious();
            domain.SetData(OwnerKey, StopOwner);
            EnemyRadarAudio.Init(directory);
            var update = AccessTools.Method(typeof(BUC_ABPCharacterData), "Update_GameThread");
            harmony.Patch(update, postfix: new HarmonyMethod(AccessTools.Method(typeof(EnemyRadar), nameof(AfterPose))));
            NativeLockObserver.LockChanged += OnNative;
            NativeLockObserver.HealthChanged += OnHealth;
            NavMenu.EnemyLockChanged += OnForced;
            EnemyRadarAudio.SettingsChanged += Refresh;
            running = true;
            A11yLog.Info("[敌人雷达] 已接入锁定通知与角色位置更新");
        }
        catch (Exception ex)
        {
            Stop();
            A11yLog.Warning("[敌人雷达] 接入失败 " + ex.GetType().Name);
        }
    }

    internal static void Stop()
    {
        running = false;
        var domain = AppDomain.CurrentDomain;
        if (ReferenceEquals(domain.GetData(OwnerKey), StopOwner)) domain.SetData(OwnerKey, null);
        NativeLockObserver.LockChanged -= OnNative;
        NativeLockObserver.HealthChanged -= OnHealth;
        NavMenu.EnemyLockChanged -= OnForced;
        EnemyRadarAudio.SettingsChanged -= Refresh;
        Detach();
        player = native = forced = null;
        preferForced = false;
        nativeLife = 100;
        EnemyRadarAudio.Stop();
    }

    static void OnNative(AActor? pawn, AActor? target)
    {
        if (!ReferenceEquals(player, pawn))
        {
            Detach();
            player = pawn;
            if (pawn == null) forced = null;
        }
        if (!ReferenceEquals(native, target)) nativeLife = 100;
        native = target;
        preferForced = target == null;
        Refresh();
    }

    static void OnForced(AActor? target)
    {
        forced = target;
        preferForced = target != null;
        Refresh();
    }

    static void Detach()
    {
        current = null;
        var old = forcedHealth;
        forcedHealth = null;
        old?.Unbind();
        EnemyRadarAudio.Silence();
    }

    static bool Valid(AActor? actor) => actor is BGUCharacterCS enemy && !enemy.IsDestroyed &&
        player != null && !ReferenceEquals(player, actor) && WorldEntityScanner.IsHostileAlive(player, enemy);

    static void Refresh()
    {
        try
        {
            if (!running || !GameState.IsInGame || !EnemyRadarAudio.Enabled || EnemyRadarAudio.Volume == 0 ||
                player == null || player.IsDestroyed) { Detach(); return; }
            var target = preferForced ? forced : native;
            if (!Valid(target))
            {
                target = preferForced ? native : forced;
                if (!Valid(target)) { Detach(); return; }
            }
            if (target == null) { Detach(); return; }
            bool fromNative = ReferenceEquals(target, native);
            if (!ReferenceEquals(current, target))
            {
                Detach();
                var controller = WkUtils.GetPlayerController();
                if (controller == null || controller.IsDestroyed) return;
                origin = player.GetActorLocation();
                yaw = controller.GetControlRotation().Yaw;
                position = target.GetActorLocation();
                current = target;
                life = 100;
            }
            // 原生锁复用已有的血量通知。只有纯强锁时才单独挂这一只，原生锁接手即退。
            if (fromNative)
            {
                forcedHealth?.Unbind();
                forcedHealth = null;
                life = nativeLife;
            }
            else if (forcedHealth == null)
            {
                forcedHealth = LockedEnemyHealthSubscription.TryBind(target, OnForcedHealth);
                if (forcedHealth != null && forcedHealth.TryRead(out float hp, out float max))
                {
                    OnHealth(target, hp, max);
                    return;
                }
            }
            Render();
        }
        catch (Exception ex) { Fail(ex); }
    }

    static void OnForcedHealth(LockedEnemyHealthSubscription sender, AActor target, float hp, float max)
    {
        if (ReferenceEquals(sender, forcedHealth)) OnHealth(target, hp, max);
    }

    static void OnHealth(AActor actor, float hp, float max)
    {
        if (!running || !(max > 0) || float.IsInfinity(max) || !(hp >= 0 && hp <= max)) return;
        if (hp == 0)
        {
            if (ReferenceEquals(actor, forced)) forced = null;
            if (ReferenceEquals(actor, native)) native = null;
            if (ReferenceEquals(actor, current)) { Detach(); Refresh(); }
            return;
        }
        double percent = hp * 100.0 / max;
        if (ReferenceEquals(actor, native)) nativeLife = percent;
        if (!ReferenceEquals(actor, current)) return;
        life = percent;
        Render();
    }

    // 游戏在游戏线程上已经为动画填好了 ActorLocation / ControlRotation。
    // 无关角色只比较引用。锁定时一次性读初值，后续不再主动向引擎要位置。
    internal static void AfterPose(BUC_ABPCharacterData __instance, AActor __0)
    {
        if (current is null || !GameState.IsInGame || (!ReferenceEquals(__0, player) && !ReferenceEquals(__0, current))) return;
        try
        {
            if (current.IsDestroyed || player == null || player.IsDestroyed) { Detach(); return; }
            if (ReferenceEquals(__0, player))
            {
                origin = __instance.ActorLocation;
                yaw = __instance.ControlRotation.Yaw;
            }
            else position = __instance.ActorLocation;
            Render();
        }
        catch (Exception ex) { Fail(ex); }
    }

    static void Render()
    {
        try
        {
            if (current == null || !GameState.IsInGame || CgSpeaker.IsInCg || SettingsMenu.IsOpen ||
                ReviewMode.IsOpen || PlayerAttrMenu.IsOpen || NavMenu.CurrentMode != NavMenu.Mode.Idle)
            {
                EnemyRadarAudio.Silence();
                return;
            }
            double x = position.X - origin.X, y = position.Y - origin.Y, z = position.Z - origin.Z;
            double meters = Math.Sqrt(x*x + y*y + z*z) / 100;
            double angle = Math.Atan2(y, x) * 180 / Math.PI - yaw;
            EnemyRadarAudio.Update(angle, meters, life);
        }
        catch (Exception ex) { Fail(ex); }
    }

    static void Fail(Exception ex)
    {
        Detach();
        A11yLog.Warning("[敌人雷达] 已停声 " + ex.GetType().Name);
    }
}
