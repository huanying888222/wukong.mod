using UnrealEngine.InputCore;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.ReviewSessionCheck;

internal static partial class Program
{
    static void PrepareReview(string name, int count, string prefix = "条目", bool open = false)
    {
        A11yTolk.ClearCalls();
        BannerHold.ClearBanners();
        MonotonicClock.Set(100_000);
        string dir = TestEnv.Dir(name);
        SpeechHistory.Init(dir);
        for (int i = 1; i <= count; i++) SpeechHistory.Add($"{prefix}{i:D3}");
        ReviewMode.Stop();
        ReviewMode.Start();
        if (open) ReviewMode.Toggle();
    }

    static string LastSpeech()
    {
        var calls = A11yTolk.Calls;
        Check.True(calls.Length > 0, "期望有一次朗读，实际没有");
        return calls[^1].Text;
    }

    static void RunReviewCases()
    {
        Case("R01-OpenStartsLatest", () =>
        {
            PrepareReview("open-latest", 3);
            ReviewMode.Toggle();
            Check.True(ReviewMode.IsOpen, "打开后 IsOpen");
            Check.Equal("复查，共3条。条目003", LastSpeech(), "开门先从最新条开始");
            Check.Equal(1, A11yTolk.Calls.Length, "开门只读一次（含标题+最新条目同句）");
            Check.True(A11yTolk.Calls[0].Interrupt, "逐条打断式翻阅");
            return "open→'复查，共3条。条目003'; calls=1; open=true";
        });

        Case("R02-UpDownLeftRight-one-step", () =>
        {
            PrepareReview("one-step", 3, open: true);
            Check.Equal(1, A11yTolk.Calls.Length, "前置只应有开门的一句");
            A11yTolk.ClearCalls();
            ReviewMode.Prev(); Check.Equal("条目002", LastSpeech(), "↑ 旧一条");
            ReviewMode.Prev(); Check.Equal("条目001", LastSpeech(), "↑ 到最早");
            ReviewMode.Next(); Check.Equal("条目002", LastSpeech(), "↓ 新一条");
            ReviewMode.Next(); Check.Equal("条目003", LastSpeech(), "↓ 到最新");
            ReviewMode.Prev(); ReviewMode.Prev(); // 当前001
            A11yTolk.ClearCalls();
            Check.True(ReviewMode.TryHandleKey(EKeys.Left, false, false, false), "← 门内应接管");
            Check.Equal("已经是最旧一条。", LastSpeech(), "← 向旧已到最早");
            Check.True(ReviewMode.TryHandleKey(EKeys.Right, false, false, false), "→ 门内应接管");
            Check.Equal("条目002", LastSpeech(), "→ 向新一条");
            return "↑/← old, ↓/→ new; 上下首尾边界原文";
        });

        Case("R03-Boundaries-Single", () =>
        {
            PrepareReview("boundary-single", 1, open: true);
            Check.Equal("复查，共1条。条目001", A11yTolk.Calls[0].Text, "首开唯一一条");
            A11yTolk.ClearCalls();
            ReviewMode.Prev(); Check.Equal("已经是最旧一条。", LastSpeech(), "最早再旧");
            ReviewMode.Next(); Check.Equal("已经是最新一条。", LastSpeech(), "最新再新");
            ReviewMode.ReadCurrent(); Check.Equal("条目001", LastSpeech(), "边界提示不移动游标，回读仍唯一");
            return "single item; old/new edge messages; cursor unchanged";
        });

        Case("R14-EmptyThenNewRecord", () =>
        {
            PrepareReview("empty-open", 0);
            ReviewMode.Toggle();
            Check.True(ReviewMode.IsOpen, "空会话也进入门内以便等新记录");
            Check.Equal("复查，没有记录", LastSpeech(), "空开门沿用原提示");
            A11yTolk.ClearCalls();
            ReviewMode.Prev();
            Check.Equal("暂无朗读历史。", LastSpeech(), "空游标 Prev");
            ReviewMode.ReadCurrent();
            Check.Equal("暂无朗读历史。", LastSpeech(), "空游标重读");
            SpeechHistory.Add("迟到的一条");
            A11yTolk.ClearCalls();
            Check.True(ReviewMode.TryHandleKey(EKeys.Down, false, false, false), "空态门内 ↓ 被接管");
            Check.Equal("已经是最新一条。", LastSpeech(), "空态游标仍无 ID：↓ 报已是新条，不自动偷改游标");
            ReviewMode.ReadCurrent();
            Check.Equal("迟到的一条", LastSpeech(), "空态新到记录可由回车直接读出");
            Check.Equal("复查关闭", CloseByToggle(), "空态仍可关");
            return "empty→'复查，没有记录'; prev/read empty msg; add→↓ boundary, Enter reads arrival; close";
        });

        Case("R04-PageJump20-AndClamp", () =>
        {
            PrepareReview("page45", 45, open: true);
            A11yTolk.ClearCalls();
            var expected = new[]
            {
                "条目025", "条目005", "条目001",
                "条目021", "条目041", "条目045",
                "已经是最新一条。"
            };
            var actual = new List<string>();
            ReviewMode.PageOlder(); actual.Add(LastSpeech());
            ReviewMode.PageOlder(); actual.Add(LastSpeech());
            ReviewMode.PageOlder(); actual.Add(LastSpeech());
            ReviewMode.PageNewer(); actual.Add(LastSpeech());
            ReviewMode.PageNewer(); actual.Add(LastSpeech());
            ReviewMode.PageNewer(); actual.Add(LastSpeech());
            ReviewMode.PageNewer(); actual.Add(LastSpeech());
            Check.Sequence(expected, actual, "45条 PageUp/PageDown 跳20与两端");
            return "45→25→5→1→21→41→45→已最新; all ±20";
        });

        Case("R05-PageRemainingUnder20", () =>
        {
            foreach (int n in new[] { 5, 19, 20 })
            {
                PrepareReview("page-under-" + n, n, open: true);
                A11yTolk.ClearCalls();
                ReviewMode.PageOlder();
                Check.Equal("条目001", LastSpeech(), $"{n} 条从最新 PageUp 落最早");
                A11yTolk.ClearCalls();
                ReviewMode.PageOlder();
                Check.Equal("已经是最旧一条。", LastSpeech(), $"{n} 条已最早再 PageUp");
                A11yTolk.ClearCalls();
                ReviewMode.PageNewer();
                Check.Equal($"条目{n:D3}", LastSpeech(), $"{n} 条从最早 PageDown 落最新");
                A11yTolk.ClearCalls();
                ReviewMode.PageNewer();
                Check.Equal("已经是最新一条。", LastSpeech(), $"{n} 条已最新再 PageDown");
            }
            return "5/19/20条: PageUp→最早; 再按边界; PageDown→最新; 再按边界";
        });

        Case("R06-HomeEnd", () =>
        {
            PrepareReview("home-end", 45, open: true);
            A11yTolk.ClearCalls();
            ReviewMode.Oldest(); Check.Equal("条目001", LastSpeech(), "Home 最早");
            ReviewMode.Oldest(); Check.Equal("条目001", LastSpeech(), "Home 再按仍最早原文");
            ReviewMode.Newest(); Check.Equal("条目045", LastSpeech(), "End 最新");
            ReviewMode.Newest(); Check.Equal("条目045", LastSpeech(), "End 再按仍最新原文");
            ReviewMode.Prev(); Check.Equal("条目044", LastSpeech(), "End 后可向旧一条");
            return "Home→001 (repeat stays); End→045 (repeat stays); then ↑→044";
        });

        Case("R07-EnterRereadsCurrent", () =>
        {
            PrepareReview("reread", 5, open: true);
            ReviewMode.Prev(); ReviewMode.Prev(); // 条目003
            A11yTolk.ClearCalls();
            ReviewMode.ReadCurrent();
            ReviewMode.ReadCurrent();
            Check.Sequence(new[] { "条目003", "条目003" }, A11yTolk.Calls.Select(c => c.Text), "回车重读同一当前条两次");
            Check.Equal(5, SpeechHistory.Count, "重读不新增记录");
            return "cursor=003; Enter×2→003 twice; history count=5 unchanged";
        });

        Case("R08-CloseAndStopSilence", () =>
        {
            PrepareReview("close-silence", 5, open: true);
            ReviewMode.Prev();
            Check.Equal("复查关闭", CloseByToggle(), "Toggle 关门提示");
            Check.True(!ReviewMode.IsOpen, "关门后 IsOpen=false");
            A11yTolk.ClearCalls();
            ReviewMode.Prev(); ReviewMode.Next(); ReviewMode.PageOlder(); ReviewMode.PageNewer();
            ReviewMode.Oldest(); ReviewMode.Newest(); ReviewMode.ReadCurrent();
            Check.True(ReviewMode.TryHandleKey(EKeys.PageUp, false, false, false) == false, "关门后 TryHandleKey 不接管");
            Check.Equal(0, A11yTolk.Calls.Length, "关门后所有翻阅静默");
            ReviewMode.Toggle();
            Check.Equal("复查，共5条。条目005", LastSpeech(), "再开仍从最新");
            ReviewMode.Stop();
            Check.True(!ReviewMode.IsOpen, "Stop 后关门");
            A11yTolk.ClearCalls();
            ReviewMode.Prev(); ReviewMode.Next(); ReviewMode.ReadCurrent(); ReviewMode.Toggle();
            Check.Equal(0, A11yTolk.Calls.Length, "Stop 后旧实例所有入口静默");
            return "close message only; 8 nav calls after close=0 speech; reopen latest; Stop silent";
        });

        Case("R09-FastRepeatedNoThrottle", () =>
        {
            PrepareReview("fast", 45, open: true);
            A11yTolk.ClearCalls();
            for (int i = 1; i <= 30; i++)
            {
                ReviewMode.Prev();
                Check.Equal($"条目{45 - i:D3}", LastSpeech(), $"无等待连按第{i}次");
            }
            Check.Equal(30, A11yTolk.Calls.Length, "30次快速↑=30次朗读");
            A11yTolk.ClearCalls();
            for (int i = 1; i <= 6; i++)
            {
                ReviewMode.PageNewer();
                string expectedPage = i switch
                {
                    1 => "条目035",
                    2 => "条目045",
                    _ => "已经是最新一条。"
                };
                Check.Equal(expectedPage, LastSpeech(), $"无等待快翻 PageDown 第{i}次");
            }
            return "30 immediate Prev: 044..015 each one; 6 immediate PageDown from 015: 035,045 then boundary×4";
        });

        Case("R10-NewRecordsWhileBrowsing", () =>
        {
            PrepareReview("new-while-open", 5, "浏览", open: true);
            A11yTolk.ClearCalls();
            SpeechHistory.Add("浏览006");
            Check.Equal(0, A11yTolk.Calls.Length, "浏览中新增不自动抢读");
            Check.Equal(6, SpeechHistory.Count, "新增已入库");
            ReviewMode.Prev();
            Check.Equal("浏览004", LastSpeech(), "原游标=005，新增006后↑仍到004，不漂移");
            ReviewMode.Newest();
            Check.Equal("浏览006", LastSpeech(), "End 才到新记录");
            SpeechHistory.Add("浏览007");
            ReviewMode.Next();
            Check.Equal("浏览007", LastSpeech(), "006仍在新记录007其后，↓到007");
            ReviewMode.Prev();
            Check.Equal("浏览006", LastSpeech(), "再↑回006");
            ReviewMode.ReadCurrent();
            Check.Equal("浏览006", LastSpeech(), "重读仍稳定ID");
            return "add 006 during browse: silent, ↑ 004 from 005, End→006; add007 then ↓→007, ↑→006";
        });

        Case("R11-CursorEntryEvicted", () =>
        {
            PrepareReview("cursor-evicted", 200, open: true);
            ReviewMode.Oldest();
            Check.Equal("条目001", LastSpeech(), "先站最早 id=001");
            SpeechHistory.Add("条目201");
            Check.Equal(200, SpeechHistory.Count, "加第201条后仍200");
            A11yTolk.ClearCalls();
            ReviewMode.ReadCurrent();
            Check.Equal("原消息已自动移除。条目002", LastSpeech(), "原条被挤出：明确提示+剩余最旧");
            ReviewMode.Next();
            Check.Equal("条目003", LastSpeech(), "失效后已落到002，下一条→003");
            ReviewMode.Prev();
            Check.Equal("条目002", LastSpeech(), "再上→002");
            ReviewMode.Newest();
            Check.Equal("条目201", LastSpeech(), "End 到最新201");
            SpeechHistory.Add("条目202");
            // 淘汰的是最早的002；当前在最新201，不应报移除。
            ReviewMode.ReadCurrent();
            Check.Equal("条目201", LastSpeech(), "仅当前条被挤出才报，其他条被淘汰不误报");
            return "cursor id001 evicted by 201: Read→'原消息已自动移除。条目002'; Next→003; Prev→002; End→201; add202 evicts002 only: Read→201";
        });

        Case("R12-SelfSpeechNeverRecorded", () =>
        {
            PrepareReview("self-record", 200, open: true);
            var baseline = SpeechHistory.Snapshot().Select(x => (x.Id, x.Text)).ToArray();
            int callsBefore = A11yTolk.Calls.Length;
            for (int i = 0; i < 30; i++)
            {
                ReviewMode.Prev(); ReviewMode.Next(); ReviewMode.PageOlder(); ReviewMode.PageNewer();
                ReviewMode.Oldest(); ReviewMode.Newest(); ReviewMode.ReadCurrent();
            }
            ReviewMode.Toggle();
            var after = SpeechHistory.Snapshot().Select(x => (x.Id, x.Text)).ToArray();
            Check.Sequence(baseline, after, "60轮翻阅+关闭不得改变历史快照");
            Check.Equal(200, SpeechHistory.Count, "复盘后仍200");
            Check.True(A11yTolk.Calls.Length - callsBefore > 100, "确实发生了大量复查朗读");
            Check.Equal(200, SpeechHistory.Snapshot()[0].Id, "快照最新 ID 没被复查自录顶掉");
            return $"{A11yTolk.Calls.Length - callsBefore} spoken review outputs; snapshot IDs {after[^1].Id}..{after[0].Id} unchanged; count=200";
        });

        Case("R13-StartResetsDoorKeepsHistory", () =>
        {
            PrepareReview("start-reset", 4, open: true);
            ReviewMode.Prev();
            SpeechHistory.Add("启动复位时仍在");
            A11yTolk.ClearCalls();
            ReviewMode.Start();
            Check.True(!ReviewMode.IsOpen, "Start 后门关，避免热重载残留开门");
            ReviewMode.Prev();
            Check.Equal(0, A11yTolk.Calls.Length, "未开门的 Start 后翻阅静默");
            Check.Equal(5, SpeechHistory.Count, "Start 不清历史");
            ReviewMode.Toggle();
            Check.Equal("复查，共5条。启动复位时仍在", LastSpeech(), "重开后仍从最新");
            return "Start closes old door, history 5 retained, reopen latest";
        });
    }

    static string CloseByToggle()
    {
        ReviewMode.Toggle();
        return LastSpeech();
    }
}
