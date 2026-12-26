using System.Diagnostics;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;

namespace WkAccess.ScanLandingCheck;

public static partial class Program
{
    static bool IsNarration(string s) => s.StartsWith("传送至", StringComparison.Ordinal)
        || s.StartsWith("是否传送至", StringComparison.Ordinal) || s.StartsWith("正在前往", StringComparison.Ordinal);

    static async Task<List<string>> AwaitTerminal(int startIndex, int timeoutMs = 10000)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            var newer = TestState.Speeches().Skip(startIndex).Select(s => s.Text).ToList();
            var terminal = newer.Where(t => !IsNarration(t)).ToList();
            if (terminal.Count > 0)
            {
                await Task.Delay(160);
                return TestState.Speeches().Skip(startIndex).Select(s => s.Text).ToList();
            }
            await Task.Delay(20);
        }
        return TestState.Speeches().Skip(startIndex).Select(s => s.Text).ToList();
    }

    static string JoinedSpeeches(int start = 0) => string.Join(" | ", TestState.Speeches().Skip(start).Select(s => s.Text));
    static string JoinedLogs(int start = 0) => string.Join("\n", TestState.Logs().Skip(start).Select(l => l.Level + ":" + l.Text));
    static bool HasLog(string part) => TestState.Logs().Any(l => l.Text.Contains(part, StringComparison.Ordinal));
    static bool HasLogStart(string part) => TestState.Logs().Any(l => l.Text.Contains(part, StringComparison.Ordinal));
    static List<string> MoveTriples() => TestState.Moves().Select(m => $"({m.Target.X:F1},{m.Target.Y:F1},{m.Target.Z:F1})").ToList();

    static AActor NewTarget(bool character, FVector loc)
    {
        if (character)
        {
            var c = new ACharacter { BaseLocation = loc };
            c.CapsuleComponent.CapsuleRadius = 40f;
            c.CapsuleComponent.CapsuleHalfHeight = 90f;
            return c;
        }
        return new AActor { BaseLocation = loc };
    }

    static BUC_InteractData WithInteract(AActor actor, int uid, double range = 200, double angle = 120, double activable = 500)
    {
        var d = new BUC_InteractData
        {
            InteractiveUnitID = uid, InteractiveUnitCommDesc = new InteractiveComm { InteractDistance = range, InteractAngle = angle },
            TrueActivableDistance = activable,
        };
        actor.PutData(d);
        return d;
    }

    sealed class ScriptedActor : AActor
    {
        readonly Queue<FVector> _positions = new();
        FVector _last;
        public ScriptedActor(FVector first, params FVector[] more)
        {
            _last = first; foreach (var p in more) _positions.Enqueue(p);
        }
        public int Reads;
        public void Push(params FVector[] more) { foreach (var p in more) _positions.Enqueue(p); }
        public override FVector GetActorLocation() { Reads++; return _positions.Count > 0 ? (_last = _positions.Dequeue()) : _last; }
    }
}
