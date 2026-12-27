using WkAccess.A11y;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;

namespace UnrealEngine.Engine
{
    public record struct FVector(double X, double Y, double Z);
    public record struct FRotator(double Yaw);
}

namespace b1
{
    public class BUC_ABPCharacterData
    {
        public FVector ActorLocation;
        public FRotator ControlRotation;
        public void Update_GameThread() {}
    }
}

namespace WkAccess.BM.Navigation
{
    static class NavMenu
    {
        public enum Mode { Idle, Selecting }
        internal static Mode CurrentMode;
        internal static event Action<AActor?>? EnemyLockChanged;
        internal static void Force(AActor? actor) => EnemyLockChanged?.Invoke(actor);
    }
}
namespace WkAccess.A11yMod
{
    static class SettingsMenu { internal static bool IsOpen => false; }
    static class ReviewMode { internal static bool IsOpen => false; }
    static class PlayerAttrMenu { internal static bool IsOpen => false; }
}
namespace WkAccess.A11y
{
    static class EnemyRadarAudio
    {
        public static int Volume = 50, Updates;
        public static bool Enabled = true, Active;
        public static double Angle, Meters, Life;
        public static event Action? SettingsChanged;
        public static void Init(string directory) { Enabled = true; Volume = 50; Updates = 0; }
        public static void Refresh() => SettingsChanged?.Invoke();
        public static void Silence() => Active = false;
        public static void Stop() => Silence();
        public static void Update(double angle, double meters, double life)
        { Updates++; Active = true; Angle = angle; Meters = meters; Life = life; }
    }
}
namespace LockHealthCheck
{
    internal static partial class Program
    {
        static (Sim sim, Enemy a, Enemy b) RadarScene()
        {
            var s = new Sim(false);
            var a = s.AddEnemy("甲", 80);
            var b = s.AddEnemy("乙", 65);
            a.Actor.Pos = new FVector(0, 300, 0);
            b.Actor.Pos = new FVector(0, -400, 0);
            NavMenu.CurrentMode = NavMenu.Mode.Idle;
            var harmony = new Harmony("test");
            EnemyRadar.Start("", harmony);
            True(harmony.Patched.SequenceEqual(new[] { "BUC_ABPCharacterData.Update_GameThread" }), "位置接线");
            s.StartSession();
            return (s, a, b);
        }
        static void AddRadarCases()
        {
            Case("R01", "无锁、软目标、友军不能发声", () => {
                var (s,a,b) = RadarScene();
                s.SetTarget(a.Actor, ELockTargetWayType.Auto);
                b.Actor.IsEnemy = false;
                NavMenu.Force(b.Actor);
                True(!EnemyRadarAudio.Active && !s.ListenerOwners().Any(), "静音且没有错误监听");
            });
            Case("R02", "原生锁移动、转身只用推送位置", () => {
                var (s,a,b) = RadarScene();
                s.SetTarget(a.Actor);
                True(EnemyRadarAudio.Active && EnemyRadarAudio.Angle == 90 && EnemyRadarAudio.Life == 80 && a.Attr.EffectiveHandlers == 1, "只复用一次原生监听");
                int reads = s.Player.Reads + a.Actor.Reads, updates = EnemyRadarAudio.Updates;
                EnemyRadar.AfterPose(new(), b.Actor);
                Eq(updates, EnemyRadarAudio.Updates, "无关角色不处理");
                EnemyRadar.AfterPose(new() { ActorLocation = new(300,0,400) }, a.Actor);
                EnemyRadar.AfterPose(new() { ControlRotation = new(90) }, s.Player);
                True(EnemyRadarAudio.Angle == -90 && EnemyRadarAudio.Meters == 5 && reads == s.Player.Reads + a.Actor.Reads, "跟向、无位置再查询");
                s.ClearLock(); True(!EnemyRadarAudio.Active, "原生解除");
            });
            Case("R03", "强锁立即响，换敌先退旧再订新", () => {
                var (s,a,b) = RadarScene();
                NavMenu.Force(a.Actor);
                True(EnemyRadarAudio.Active && EnemyRadarAudio.Angle == 90, "强锁起声");
                var old = a.Attr.SnapshotHandlers().Single();
                NavMenu.Force(b.Actor);
                old((int)EBGUAttrFloat.Hp, 80, 0);
                EnemyRadar.AfterPose(new(), a.Actor);
                True(EnemyRadarAudio.Angle == -90 && EnemyRadarAudio.Life == 65 && a.Attr.EffectiveHandlers == 0 && b.Attr.EffectiveHandlers == 1, "旧通知不能干扰");
                NavMenu.Force(null); True(!EnemyRadarAudio.Active && b.Attr.EffectiveHandlers == 0, "解除");
            });
            Case("R04", "同敌双锁一条血量监听，解一把继续响", () => {
                var (s,a,b) = RadarScene();
                NavMenu.Force(a.Actor); s.SetTarget(a.Actor);
                Eq(1, a.Attr.EffectiveHandlers, "共用");
                s.ClearLock();
                True(EnemyRadarAudio.Active && a.Attr.EffectiveHandlers == 1, "强锁仍在");
                SetHp(s,a,45,"降血"); Eq(45d, EnemyRadarAudio.Life, "变调");
                SetHp(s,a,0,"击杀"); True(!EnemyRadarAudio.Active && a.Attr.EffectiveHandlers == 0, "强锁击杀退订");
            });
            Case("R05", "不同敌人只响最新的锁，解掉后回到仍有效的锁", () => {
                var (s,a,b) = RadarScene();
                s.SetTarget(a.Actor); NavMenu.Force(b.Actor);
                SetHp(s,a,50,"另一敌人掉血");
                True(EnemyRadarAudio.Angle == -90 && EnemyRadarAudio.Life == 65, "最新强锁");
                NavMenu.Force(null);
                True(EnemyRadarAudio.Angle == 90 && EnemyRadarAudio.Life == 50, "退回原生");
                SetHp(s,a,0,"击杀"); True(!EnemyRadarAudio.Active, "原生击杀");
            });
            Case("R06", "关闭、音量零不挂强锁订阅，恢复不必重锁", () => {
                var (s,a,b) = RadarScene();
                NavMenu.Force(a.Actor); EnemyRadarAudio.Enabled = false; EnemyRadarAudio.Refresh();
                True(!EnemyRadarAudio.Active && a.Attr.EffectiveHandlers == 0, "关闭");
                EnemyRadarAudio.Volume = 0; EnemyRadarAudio.Enabled = true; EnemyRadarAudio.Refresh();
                True(!EnemyRadarAudio.Active, "静音");
                EnemyRadarAudio.Volume = 50; EnemyRadarAudio.Refresh();
                True(EnemyRadarAudio.Active && a.Attr.EffectiveHandlers == 1, "恢复");
            });
            Case("R07", "离场后迟到事件不能复响", () => {
                var (s,a,b) = RadarScene();
                NavMenu.Force(a.Actor); NativeLockObserver.OnLeaving();
                EnemyRadar.AfterPose(new(), s.Player); SetHp(s,a,10,"迟到");
                True(!EnemyRadarAudio.Active && a.Attr.EffectiveHandlers == 0, "离场");
                NativeLockObserver.OnSceneReady();
                True(!EnemyRadarAudio.Active, "不捡回旧图锁");
            });
            Case("R08", "菜单暂停，退出恢复，卸载断开", () => {
                var (s,a,b) = RadarScene();
                NavMenu.Force(a.Actor); NavMenu.CurrentMode = NavMenu.Mode.Selecting;
                EnemyRadar.AfterPose(new(), s.Player); True(!EnemyRadarAudio.Active, "暂停");
                NavMenu.CurrentMode = NavMenu.Mode.Idle;
                EnemyRadar.AfterPose(new(), s.Player); True(EnemyRadarAudio.Active, "恢复");
                EnemyRadar.Stop(); NavMenu.Force(b.Actor); EnemyRadarAudio.Refresh(); EnemyRadar.AfterPose(new(), s.Player);
                True(!EnemyRadarAudio.Active && !s.ListenerOwners().Any(), "无残留");
            });
        }
    }
}
