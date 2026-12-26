using WkAccess.A11y;

namespace WkAccess.ReviewSessionCheck.Legacy
{
    public sealed class DomainBridge : MarshalByRefObject
    {
        public int Init(string dir)
        {
            SpeechHistory.Init(dir);
            return SpeechHistory.Count;
        }

        public int Add(string text)
        {
            SpeechHistory.Add(text);
            return SpeechHistory.Count;
        }

        public int Count => SpeechHistory.Count;
        public string GetAt(int index) => SpeechHistory.GetAt(index) ?? "<null>";
        public void Stop() => SpeechHistory.Stop();
    }

    internal static class Program
    {
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static DomainBridge NewDomain(string name, out AppDomain domain)
        {
            domain = AppDomain.CreateDomain(name, null, new AppDomainSetup
            {
                ApplicationBase = AppDomain.CurrentDomain.BaseDirectory
            });
            return (DomainBridge)domain.CreateInstanceAndUnwrap(
                typeof(DomainBridge).Assembly.FullName, typeof(DomainBridge).FullName);
        }

        static int Main(string[] args)
        {
            try
            {
                Require(args.Length >= 1, "必须传入本工具目录内的临时会话目录");
                string dir = Path.GetFullPath(args[0]);
                Directory.CreateDirectory(dir);

                // A = 当前（默认）AppDomain；B = CreateDomain 出来的真正第二 AppDomain。
                SpeechHistory.Init(dir);
                SpeechHistory.Add("域A甲");
                SpeechHistory.Add("域A乙");
                Require(SpeechHistory.Count == 2, "A 初始化后应有2条");

                DomainBridge b = NewDomain("ReviewProbeB", out AppDomain domainB);
                int bInitial = b.Init(dir);
                Require(bInitial == 0, "同目录的独立 AppDomain 初始应为空，实际=" + bInitial);
                int bAfterAdd = b.Add("域B甲");
                Require(bAfterAdd == 1, "B 自己 Add 后应为1，实际=" + bAfterAdd);
                Require(b.GetAt(0) == "域B甲", "B 内容串了");
                Require(SpeechHistory.Count == 2, "B 写入后 A 仍应为2，实际=" + SpeechHistory.Count);
                Require(SpeechHistory.GetAt(0) == "域A甲" && SpeechHistory.GetAt(1) == "域A乙", "A 内容被跨域串改");

                SpeechHistory.Add("域A丙");
                Require(SpeechHistory.Count == 3, "A 再 Add 后应为3");
                Require(b.Count == 1, "A 再 Add 后 B 仍应为1，实际=" + b.Count);
                b.Stop();
                Require(SpeechHistory.Count == 3, "B Stop 不得清 A 会话");
                AppDomain.Unload(domainB);

                DomainBridge fresh = NewDomain("ReviewProbeFresh", out AppDomain domainFresh);
                int freshInitial = fresh.Init(dir);
                Require(freshInitial == 0, "卸载后新 AppDomain 初始仍应为空，实际=" + freshInitial);
                AppDomain.Unload(domainFresh);

                Require(SpeechHistory.Count == 3, "跨域探针结束后 A 仍为3");
                Console.WriteLine($"PASS H07-RealCrossAppDomain-Empty | domainA=3; domainB initial={bInitial}, afterAdd={bAfterAdd}, crossCountAfterHostAdd=1; afterBStop host=3; fresh domain initial={freshInitial}");
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL H07-RealCrossAppDomain-Empty | " + ex.GetType().Name + ": " + ex.Message);
                return 1;
            }
        }
    }
}
