using System.Threading;

namespace UnrealEngine.Runtime
{
    public struct FVector
    {
        public float X;
        public float Y;
        public float Z;

        public FVector(double x, double y, double z) : this((float)x, (float)y, (float)z) { }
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

    // AD659-61：新几何生产文件使用到的引擎基础结构，仅补编译形状。
    public struct FName
    {
        public readonly string Text;
        public FName(string text) { Text = text ?? ""; }
    }

    public delegate void FSimpleDelegate();

    public static class FThreading
    {
        static readonly object Gate = new();
        static readonly Queue<FSimpleDelegate> Queue = new();
        /// <summary>测试用：游戏线程调用计数达到此值后改为排队；0=关闭。</summary>
        public static int QueueFromCall;

        public static void ResetForScenario()
        {
            lock (Gate) Queue.Clear();
            QueueFromCall = 0;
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
                queued = NavTestState.FThreadingQueueMode
                         || (QueueFromCall > 0 && NavTestState.GameThreadCallCount >= QueueFromCall);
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
        public static int TickCount => global::WkAccess.TravelBoundaryCheck.TestClock.TickCount;
    }
}
