using System.Threading;

namespace UnrealEngine.Runtime
{
    public struct FVector
    {
        public float X;
        public float Y;
        public float Z;

        public FVector(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public override string ToString() => $"({X:0.###},{Y:0.###},{Z:0.###})";
    }

    public readonly struct FRotator
    {
        public readonly float Pitch;
        public readonly float Yaw;
        public readonly float Roll;

        public FRotator(float pitch, float yaw, float roll)
        {
            Pitch = pitch;
            Yaw = yaw;
            Roll = roll;
        }
    }

    public readonly struct FName
    {
        public readonly string? Text;
        public static readonly FName None = default;
        public FName(string? text) { Text = text; }
        public bool Equals(FName other) => string.Equals(Text ?? "", other.Text ?? "", StringComparison.OrdinalIgnoreCase);
        public override bool Equals(object? obj) => obj is FName other && Equals(other);
        public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Text ?? "");
    }

    public delegate void FSimpleDelegate();

    public static class FThreading
    {
        static readonly object Gate = new();
        static readonly Queue<FSimpleDelegate> Queue = new();

        public static void ResetForScenario()
        {
            lock (Gate) Queue.Clear();
        }

        public static int QueueCount
        {
            get { lock (Gate) return Queue.Count; }
        }

        public static void RunOnGameThread(FSimpleDelegate action)
        {
            bool queued;
            lock (Gate)
            {
                queued = NavTestState.FThreadingQueueMode;
                if (queued) Queue.Enqueue(action);
            }
            NavTestState.RecordGameThreadCall(queued);
            if (!queued) action();
        }

        public static void FlushQueued()
        {
            while (true)
            {
                FSimpleDelegate[] batch;
                lock (Gate)
                {
                    if (Queue.Count == 0) return;
                    batch = Queue.ToArray();
                    Queue.Clear();
                }
                foreach (var action in batch) action();
            }
        }
    }
}

namespace WkAccess.BM.Navigation
{
    /// <summary>
    /// 测试时钟：同命名空间的 Environment 会遮蔽 System.Environment。
    /// 只影响 NavMenu 的 Environment.TickCount 读取；不改变判断表达式。
    /// </summary>
    public static class Environment
    {
        public static int TickCount => global::WkAccess.NavMenuCheck.TestClock.TickCount;
    }
}
