using System.Globalization;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Patches;

namespace WkAccess.Tests
{
    internal sealed class CheckFailedException : Exception
    {
        internal CheckFailedException(string message) : base(message) { }
    }

    internal static class AssertEx
    {
        internal static void True(bool condition, string message)
        {
            if (!condition) throw new CheckFailedException(message);
        }

        internal static void Equal<T>(T expected, T actual, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new CheckFailedException($"{what}: 期望={expected}，实际={actual}");
        }

        internal static void Texts(params string[] expected)
        {
            string[] actual = Recorder.Speeches().Select(x => x.Text).ToArray();
            if (!actual.SequenceEqual(expected))
                throw new CheckFailedException(
                    "实际整句不符：期望=[" + Show(expected) + "]，实际=[" + Show(actual) + "]");
        }

        internal static void Silent(string when)
        {
            var actual = Recorder.Speeches();
            if (actual.Length != 0)
                throw new CheckFailedException(
                    $"{when}应静默，实际 {actual.Length} 条：[" + Show(actual.Select(x => x.Text).ToArray()) + "]");
        }

        internal static string Show(string[] texts)
        {
            return string.Join(" | ", texts.Select(t => "“" + t + "”"));
        }
    }

    /// <summary>
    /// 用真实 Lib.Harmony 把正式 StartupAccessPatch 挂到替身原生方法上，每个用例重新 Apply。
    /// 不启动游戏、不加载原生库、不调用系统输入。
    /// </summary>
    internal static class Harness
    {
        internal const string HarmonyId = "StartupAccessCheck";
        internal static readonly Harmony RuntimeHarmony = new(HarmonyId);

        internal static void Start(bool requireAllHooks = true)
        {
            StartupAccessAnnouncer.Stop();
            WkAccess.BM.UI.LoginNoticeAnnouncer.Stop();
            RuntimeHarmony.UnpatchAll(HarmonyId);
            FakeWorld.Reset();
            FakeClock.Now = 0;
            Recorder.Clear();
            StartupAccessPatch.Apply(RuntimeHarmony);
            if (requireAllHooks)
            {
                AssertEx.True(StartupAccessPatch.TargetCount == 11,
                    $"应有 11 个原生挂点，实际目标数={StartupAccessPatch.TargetCount}");
                AssertEx.Equal(11, StartupAccessPatch.MountedCount, "Harmony 实际挂点数");
            }
        }

        internal static void Stop()
        {
            StartupAccessAnnouncer.Stop();
            WkAccess.BM.UI.LoginNoticeAnnouncer.Stop();
            RuntimeHarmony.UnpatchAll(HarmonyId);
            FakeWorld.Reset();
        }

        internal static void Restart()
        {
            Stop();
            Start();
        }

        internal static void SetTime(long ms) => FakeClock.Now = ms;
    }

    internal static class ReportText
    {
        internal static string Time(long ms) => ms.ToString(CultureInfo.InvariantCulture) + "ms";
    }
}
