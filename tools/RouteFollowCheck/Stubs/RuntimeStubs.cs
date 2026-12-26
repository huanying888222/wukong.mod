using System.Runtime.CompilerServices;
using UnrealEngine.Runtime;

namespace UnrealEngine.Runtime
{
    public readonly struct FVector
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Z;

        public FVector(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public override string ToString() => $"({X:0.###},{Y:0.###},{Z:0.###})";
    }

    public delegate void FSimpleDelegate();

    // 仅模拟投递失败。异常类型和消息稳定，不把两个编译目录的绝对路径写入回放。
    sealed class InjectedDispatchException : InvalidOperationException
    {
        public InjectedDispatchException() : base("回放注入起步投递失败") { }
        public override string ToString() => $"{GetType().FullName}: {Message}";
    }

    /// <summary>
    /// 测试边界：普通情况同步执行并记录；专门的交错实验先排队，等测试显式冲刷游戏线程队列。
    /// </summary>
    public static class FThreading
    {
        public static void RunOnGameThread(FSimpleDelegate action)
        {
            var engine = ReplayRuntime.Current;
            if (engine == null)
            {
                action();
                return;
            }
            if (engine.FailNextDispatch)
            {
                engine.FailNextDispatch = false;
                var ex = new InjectedDispatchException();
                engine.RecordException("RunOnGameThread[投递失败]", ex, true);
                throw ex;
            }
            engine.RunOnGameThread(action);
        }
    }
}

namespace b1
{
    public class APawn { }
    public class ACharacter : APawn
    {
        public bool Jumping;
        public Movement CharacterMovement { get; } = new();
    }
    public sealed class Movement
    {
        public bool IsDestroyed, Falling;
        public bool OnGround = true;
        public bool IsFalling() => Falling;
        public bool IsMovingOnGround() => OnGround;
    }
    public enum EBGUUnitState { JumpMoving }
    public static class BGUFunctionLibraryCS
    {
        public static bool BGUHasUnitState(APawn pawn, EBGUUnitState state) =>
            state == EBGUUnitState.JumpMoving && pawn is ACharacter c && c.Jumping;
    }
}

namespace WkAccess.A11y.UE
{
    /// <summary>模拟角色对象；IsDestroyed 与 GetActorLocation 由当前回放输入决定。</summary>
    public sealed class ControlledPawn : ACharacter
    {
        public bool IsDestroyed => ReplayRuntime.Current?.PawnDestroyed ?? true;

        public FVector GetActorLocation()
        {
            var engine = ReplayRuntime.Current;
            return engine != null ? engine.PlayerPosition : default;
        }
    }

    public static class WkUtils
    {
        public static ControlledPawn? GetControlledPawn()
        {
            var engine = ReplayRuntime.Current;
            if (engine == null || engine.PawnNull) return null;
            return engine.PawnObject;
        }
    }
}

namespace b1
{
    public static class AIFuncLibForCS
    {
        public static List<FVector>? FindPathToLocation(
            WkAccess.A11y.UE.ControlledPawn? player,
            FVector origin,
            FVector goal)
        {
            var engine = ReplayRuntime.Current;
            if (engine == null) return null;
            var result = engine.FindPath(player, origin, goal);
            var interleave = engine.BeforePathReturn;
            engine.BeforePathReturn = null;
            interleave?.Invoke();
            return result;
        }
    }
}

namespace WkAccess.BM
{
    public static class GameState
    {
        public static string CurrentMapName => ReplayRuntime.Current?.CurrentMap ?? "";
    }
}

namespace WkAccess.BM.UI
{
    public static class CgSpeaker
    {
        public static volatile bool IsInCg;
    }
}

namespace CSharpModBase
{
    public static class Common
    {
        public static string ModDir = ".";
    }
}

namespace WkAccess
{
    public static class BuildInfo
    {
        public static string ModName = "WkAccess";
    }
}
