// StanceGestureCheck 自带的游戏/引擎/Harmony 最小替身。
// 只链接真实生产逻辑；这里只模拟外部时间、输入设备、原生游戏动作与成功事件。
using System.Reflection;
using System.Text;
using UnrealEngine.Plugins.EnhancedInput;

namespace ArchiveB1
{
    public enum Stance { Heavy = 0, Prop = 1, Poke = 2 }
}

namespace b1.EventDelDefine
{
    public delegate void Del_Void();
    public delegate void Del_Param_APawn(APawn pawn);
}

namespace b1.Plugins.GSInput
{
    public enum EGSInputType { None = 0, KeyboardMouse = 1, Gamepad = 2 }
}

namespace UnrealEngine.Plugins.EnhancedInput
{
    public enum ETriggerEvent { None = 0, Triggered = 1, Started = 2, Ongoing = 3, Canceled = 4, Completed = 5 }
}

namespace b1
{
    public sealed class FInputActionValue
    {
        public float X;
        public bool IsCompleted;
        public EInputActionValueType ValueType;
        public float VX, VY, VZ;
        public FInputActionValue(float x = 1f) { X = x; ValueType = EInputActionValueType.Boolean; VX = x; }
        public FInputActionValue(EInputActionValueType type, UnrealEngine.Runtime.FVector vector)
        {
            ValueType = type; VX = vector.X; VY = vector.Y; VZ = vector.Z; X = vector.X;
        }
        public static FInputActionValue CompletedValue => new(0f) { IsCompleted = true };
    }

    /// <summary>原生动作的共同基类：方法签名与反编译 BUIASwitchWeaponPoseBase 对齐，第四个参数用 object 替身。</summary>
    internal class BUIASwitchWeaponPoseBase
    {
        protected virtual int GetStanceType() => -1;
        protected virtual bool OnTriggerInputAction(int inputActionId, UnrealEngine.Plugins.EnhancedInput.ETriggerEvent trigger,
            ref FInputActionValue value, object? predictionKey)
        {
            return NativeGame.Execute(this, inputActionId, trigger, ref value);
        }

        public bool Invoke(int id, UnrealEngine.Plugins.EnhancedInput.ETriggerEvent trigger, ref FInputActionValue value)
            => OnTriggerInputAction(id, trigger, ref value, null);
    }

    internal sealed class BUIASwitchWeaponPoseHeavy : BUIASwitchWeaponPoseBase { protected override int GetStanceType() => 0; }
    internal sealed class BUIASwitchWeaponPoseProp : BUIASwitchWeaponPoseBase { protected override int GetStanceType() => 1; }
    internal sealed class BUIASwitchWeaponPosePoke : BUIASwitchWeaponPoseBase { protected override int GetStanceType() => 2; }

    public sealed class BUIAToggleCloudMove
    {
        public bool OnTriggerInputAction(int id, ETriggerEvent trigger, ref FInputActionValue value, object? predictionKey)
            => Invoke(id, trigger, ref value);
        public bool Invoke(int id, UnrealEngine.Plugins.EnhancedInput.ETriggerEvent trigger, ref FInputActionValue value)
            => NativeGame.Cloud(this, id, trigger, ref value);
    }

    /// <summary>应用激活回调的最小替身：真实 game 也由这个通知报告失焦；工具按下时调用它模拟 postfix 效果。</summary>
    public class UInputActionEventReceiver
    {
        public void SimulateApplicationActivation(bool isActive) => PostApplicationActivationChanged_Implementation(isActive);
        protected virtual void PostApplicationActivationChanged_Implementation(bool IsActive)
            => WkAccess.A11yMod.Patches.StanceGestureGate.AfterApplicationActivationChanged(IsActive);
    }
}

namespace WkAccess.A11yMod.Patches
{
    /// <summary>
    /// 游戏原生动作替身：真实闸门的 Prefix 和重放都走正式生产代码；这里只记录进入原逻辑的“原生请求”，
    /// 并按配置修改真实观察者所读的 GSG.GamePlayer.Actor.Wear.Stance、触发真正订阅的 Success 事件。
    /// 不启动游戏、不调用引擎、不使用实际输入设备。
    /// </summary>
    internal static partial class NativeGame
    {
        internal static readonly b1.BUIASwitchWeaponPoseBase[] Instances =
        {
            new b1.BUIASwitchWeaponPoseHeavy(),
            new b1.BUIASwitchWeaponPoseProp(),
            new b1.BUIASwitchWeaponPosePoke(),
        };
        internal static readonly int[] ActionIds = { 1001, 1002, 1003 };
        internal static bool GameAllows = true;
        internal static bool CommitOnRequest = true;
        internal static bool SuccessEventOnRequest = true;
        internal static bool LastReturn;
        internal static readonly List<string> RawOriginalEntries = new();
        internal static readonly List<string> Requests = new();
        internal static readonly List<string> EngineCalls = new();
        internal static readonly Dictionary<string, string> PendingSuccess = new();
        internal static int TriggeredCalls, StartedCalls;
        internal static int StanceSuccessEvents;

        internal static ArchiveB1.Stance Target(int dir) => dir switch
        {
            0 => ArchiveB1.Stance.Heavy,
            1 => ArchiveB1.Stance.Prop,
            _ => ArchiveB1.Stance.Poke,
        };

        internal static void Reset()
        {
            GameAllows = true;
            CommitOnRequest = true;
            SuccessEventOnRequest = true;
            LastReturn = false;
            RawOriginalEntries.Clear();
            Requests.Clear();
            EngineCalls.Clear();
            PendingSuccess.Clear();
            TriggeredCalls = StartedCalls = 0;
            StanceSuccessEvents = 0;
            CloudInstance = new b1.BUIAToggleCloudMove();
            CloudAllows = true; CloudCommitOnRequest = true; CloudOn = false;
            CloudRequests = 0; CloudSuccessEvents = 0; RawCloudEntries.Clear();
            OnTemplateEnter = null;
        }

        /// <summary>模拟引擎从按下/输入到动作回调的入口：先过正式 Prefix，放行才进原游戏动作体。</summary>
        internal static bool Hit(int dir, UnrealEngine.Plugins.EnhancedInput.ETriggerEvent trigger)
        {
            EngineCalls.Add($"{dir}:{trigger}");
            var value = new b1.FInputActionValue(1f);
            var instance = Instances[dir];
            var prefix = typeof(StanceGestureGate).GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic)!;
            object?[] args = { instance, ActionIds[dir], trigger, value, false };
            bool allow = (bool)prefix.Invoke(null, args)!;
            value = (b1.FInputActionValue)args[3]!;
            if (!allow) return false;
            return instance.Invoke(ActionIds[dir], trigger, ref value);
        }

        internal static bool Execute(b1.BUIASwitchWeaponPoseBase instance, int id, UnrealEngine.Plugins.EnhancedInput.ETriggerEvent trigger,
            ref b1.FInputActionValue value)
        {
            int dir = instance.GetType().Name switch
            {
                "BUIASwitchWeaponPoseHeavy" => 0,
                "BUIASwitchWeaponPoseProp" => 1,
                _ => 2,
            };
            string name = new[] { "left→劈棍", "up→立棍", "right→戳棍" }[dir];
            RawOriginalEntries.Add($"{name}@id{id}/{trigger}");
            OnTemplateEnter?.Invoke();
            if (trigger == UnrealEngine.Plugins.EnhancedInput.ETriggerEvent.Triggered) TriggeredCalls++;
            else if (trigger == UnrealEngine.Plugins.EnhancedInput.ETriggerEvent.Started) StartedCalls++;
            if (!GameAllows) { LastReturn = false; return false; }

            Requests.Add(name);
            StanceReplay.Note("native.request:" + name);
            if (CommitOnRequest)
            {
                GSG.GamePlayer.Stance = Target(dir);
                if (SuccessEventOnRequest)
                {
                    StanceSuccessEvents++;
                    BUS_EventCollectionCS.Get(WkUtils.ControlledPawn)?.RaiseStanceSuccess();
                }
                else
                    PendingSuccess[name] = "unraised";
            }
            LastReturn = true;
            return true;
        }

        internal static void RaiseSuccess(ArchiveB1.Stance stance)
        {
            GSG.GamePlayer.Stance = stance;
            StanceSuccessEvents++;
            BUS_EventCollectionCS.Get(WkUtils.ControlledPawn)?.RaiseStanceSuccess();
        }
    }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class HarmonyPatchAttribute : Attribute { }
    public sealed class HarmonyMethod
    {
        public MethodInfo? Method;
        public HarmonyMethod(MethodInfo method) { Method = method; }
    }
    public sealed class Harmony
    {
        public static readonly List<string> Patched = new();
        public Harmony(string id) { }
        public void Patch(MethodBase original, HarmonyMethod? prefix = null, HarmonyMethod? postfix = null, HarmonyMethod? transpiler = null)
        {
            Patched.Add(original.DeclaringType?.FullName + "." + original.Name);
        }
    }
    public static class AccessTools
    {
        public static Type? TypeByName(string name) => Type.GetType("b1." + name.Substring(name.LastIndexOf('.') + 1));
        public static MethodInfo? Method(Type type, string name)
            => type.GetMethod(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
               ?? type.GetMethod(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
    }
}

namespace WkAccess.A11y
{
    /// <summary>统一时间线：显式动作/原生入口/真实读屏/测试推进都在同一条记录里，便于核对顺序与次数。</summary>
    internal static class StanceReplay
    {
        internal static long NowMs;
        internal static readonly List<string> Trace = new();
        internal static readonly List<string> Events = new();

        internal static void Reset()
        {
            NowMs = 0;
            Trace.Clear();
            Events.Clear();
        }

        internal static void At(long ms)
        {
            NowMs = ms;
            Note($"clock={ms}");
        }

        internal static void Advance(long delta) => At(NowMs + delta);

        internal static void Note(string what) => Trace.Add($"{NowMs}|{what}");

        internal static string Dump() => string.Join("\n", Trace);
    }
}
