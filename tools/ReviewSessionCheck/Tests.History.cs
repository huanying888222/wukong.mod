using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using WkAccess.A11y;

namespace WkAccess.ReviewSessionCheck;

internal static partial class Program
{
    static readonly int[] BoundaryCounts = { 0, 1, 19, 20, 21, 199, 200, 201, 401, 450 };

    static void RunHistoryCases()
    {
        Case("H01-LegacyFileUntouched", () =>
        {
            string dir = TestEnv.Dir("legacy-file");
            string path = Path.Combine(dir, SpeechHistory.FILE_NAME);
            byte[] bytes = Encoding.UTF8.GetPreamble()
                .Concat(Encoding.UTF8.GetBytes("旧文件哨兵甲\r\n旧文件哨兵乙\r\n非 UTF 字节：")).ToArray()
                .Concat(new byte[] { 0xFF, 0xFE, 0x00 }).ToArray();
            File.WriteAllBytes(path, bytes);
            string before = Convert.ToHexString(SHA256.HashData(bytes));
            DateTime writeBefore = File.GetLastWriteTimeUtc(path);
            string[] filesBefore = Directory.GetFiles(dir).Select(Path.GetFileName).OrderBy(x => x).ToArray()!;

            MonotonicClock.Set(1000);
            SpeechHistory.Init(dir);
            Check.Equal(0, SpeechHistory.Count, "首次只建空内存会话，不载入旧文件");
            Check.Equal<object?>(null, SpeechHistory.GetAt(0), "旧文件正文不得变成历史条目");
            SpeechHistory.Add("本次新记录甲");
            SpeechHistory.Add("本次新记录乙");
            SpeechHistory.Stop();
            SpeechHistory.Init(dir);
            SpeechHistory.Add("本次新记录丙");

            byte[] afterBytes = File.ReadAllBytes(path);
            string after = Convert.ToHexString(SHA256.HashData(afterBytes));
            string[] filesAfter = Directory.GetFiles(dir).Select(Path.GetFileName).OrderBy(x => x).ToArray()!;
            Check.Equal(before, after, "旧文件前后 SHA-256");
            Check.Equal(bytes.Length, afterBytes.Length, "旧文件长度");
            Check.Equal(writeBefore, File.GetLastWriteTimeUtc(path), "旧文件最后写入时刻（未被改写）");
            Check.Sequence(filesBefore, filesAfter, "目录中无新建临时/归档/迁移文件");
            Check.Sequence(new[] { "本次新记录丙", "本次新记录乙", "本次新记录甲" }, SnapshotTexts(), "只看到本次内存记录（快照新到旧）");
            return $"sentinel sha256={before[..16]}… unchanged; files={filesAfter.Length}; loaded_old=0; in-memory=3";
        });

        Case("H02-Boundaries-0-1-19-20-21-199-200-201-over400", () =>
        {
            string dir = TestEnv.Dir("boundaries");
            MonotonicClock.Set(10_000);
            SpeechHistory.Init(dir);
            var observed = new List<string>();
            int added = 0;
            foreach (int target in BoundaryCounts)
            {
                while (added < target)
                {
                    added++;
                    SpeechHistory.Add($"边界消息-{added:D3}");
                }
                int expectedCount = Math.Min(target, SpeechHistory.MaxEntries);
                Check.Equal(expectedCount, SpeechHistory.Count, $"条数 at {target}");
                Check.Equal(expectedCount, SpeechHistory.Snapshot().Length, $"快照长度 at {target}");
                if (target == 0)
                {
                    Check.Equal<object?>(null, SpeechHistory.GetAt(0), "空 GetAt(0)");
                }
                else
                {
                    int expectedOldest = Math.Max(1, target - 199);
                    Check.Equal($"边界消息-{expectedOldest:D3}", SpeechHistory.GetAt(0), $"最早 at {target}");
                    Check.Equal($"边界消息-{target:D3}", SpeechHistory.GetAt(expectedCount - 1), $"最新 at {target}");
                    Check.Equal($"边界消息-{target:D3}", SpeechHistory.Snapshot()[0].Text, $"新到旧快照[0] at {target}");
                    Check.Equal($"边界消息-{expectedOldest:D3}", SpeechHistory.Snapshot()[expectedCount - 1].Text, $"新到旧快照尾 at {target}");
                }
                observed.Add($"{target}->{expectedCount}");
            }
            return string.Join(", ", observed);
        });

        Case("H03-EvictionStableIds-GetAt", () =>
        {
            string dir = TestEnv.Dir("eviction-ids");
            MonotonicClock.Set(20_000);
            SpeechHistory.Init(dir);
            for (int i = 1; i <= 450; i++) SpeechHistory.Add($"编号-{i:D3}");
            var snap = SpeechHistory.Snapshot();
            Check.Equal(450L, snap[0].Id, "最新 ID");
            Check.Equal(251L, snap[^1].Id, "最早剩余 ID");
            Check.Equal(200, snap.Length, "450 条后只留 200");
            Check.Equal(199L, snap[0].Id - snap[^1].Id, "ID 跨度=199");
            Check.Equal<object?>(null, SpeechHistory.GetAt(-1), "GetAt(-1)");
            Check.Equal<object?>(null, SpeechHistory.GetAt(200), "GetAt(count)");
            Check.Equal("编号-251", SpeechHistory.GetAt(0), "GetAt(0)=最早剩余");
            Check.Equal("编号-450", SpeechHistory.GetAt(199), "GetAt(199)=最新");
            return "newest id=450 oldest id=251 count=200; out-of-range null";
        });

        Case("H04-DedupNormalize", () =>
        {
            string dir = TestEnv.Dir("dedup-normalize");
            MonotonicClock.Set(1000);
            SpeechHistory.Init(dir);
            SpeechHistory.Add(null);
            SpeechHistory.Add("");
            SpeechHistory.Add(" \r\n\t ");
            Check.Equal(0, SpeechHistory.Count, "空/空白不入库");
            SpeechHistory.Add("  甲\r\n乙  ");
            Check.Equal(1, SpeechHistory.Count, "首条");
            Check.Equal("甲  乙", SpeechHistory.GetAt(0), "回车与换行各压一个空格并 Trim（沿用原口径，不合并中间空格）");
            MonotonicClock.Set(5999);
            SpeechHistory.Add("甲  乙");
            Check.Equal(1, SpeechHistory.Count, "4.999 秒内紧邻同文去重");
            MonotonicClock.Set(6000);
            SpeechHistory.Add("甲  乙");
            Check.Equal(2, SpeechHistory.Count, "满 5 秒边界允许再记");
            SpeechHistory.Add("丙");
            SpeechHistory.Add("丙");
            Check.Equal(3, SpeechHistory.Count, "非紧邻/不同文不误去重：丙紧邻自身只留一");
            SpeechHistory.Add("乙");
            SpeechHistory.Add("丙");
            Check.Equal(5, SpeechHistory.Count, "与上一条不同就保留");
            return "empty=0; CRLF→two spaces '甲  乙'; 4999ms dup suppressed; 5000ms added; distinct consecutive preserved";
        });

        Case("H05-Stop-Reinit-SameInstance", () =>
        {
            string dir = TestEnv.Dir("stop-reinit");
            MonotonicClock.Set(30_000);
            SpeechHistory.Init(dir);
            SpeechHistory.Add("停前甲");
            SpeechHistory.Add("停前乙");
            SpeechHistory.Stop();
            Check.Equal(0, SpeechHistory.Count, "Stop 后本实例 Count=0");
            Check.Equal<object?>(null, SpeechHistory.GetAt(0), "Stop 后旧查询为空");
            SpeechHistory.Add("停后旧回调写");
            Check.Equal(0, SpeechHistory.Count, "Stop 后旧回调 Add 无效");
            SpeechHistory.Init(dir);
            Check.Sequence(new[] { "停前乙", "停前甲" }, SnapshotTexts(), "同进程再次 Init 仍可查看旧会话");
            SpeechHistory.Add("重启后新记录");
            Check.Equal(3, SpeechHistory.Count, "重启后续记");
            string other = TestEnv.Dir("stop-reinit-other");
            SpeechHistory.Init(other);
            Check.Equal(0, SpeechHistory.Count, "另一会话槽为空");
            SpeechHistory.Init(dir);
            Check.Equal(3, SpeechHistory.Count, "切回原目录仍为3");
            return "Stop 后2→0且旧Add无效；同目录重开2→3；异目录0；原槽保留3";
        });

        Case("H08-NewProcessEmpty", () =>
        {
            string dir = TestEnv.Dir("new-process");
            MonotonicClock.Set(40_000);
            SpeechHistory.Init(dir);
            SpeechHistory.Add("父进程甲");
            SpeechHistory.Add("父进程乙");
            int before = SpeechHistory.Count;
            var psi = new ProcessStartInfo(Environment.ProcessPath!)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add(ExePath);
            psi.ArgumentList.Add("--child-probe");
            psi.ArgumentList.Add(dir);
            using var p = Process.Start(psi) ?? throw new CheckFailed("无法启动新进程探针");
            string stdout = p.StandardOutput.ReadToEnd();
            string stderr = p.StandardError.ReadToEnd();
            if (!p.WaitForExit(15_000)) { try { p.Kill(true); } catch { } throw new CheckFailed("新进程探针超时"); }
            Check.Equal(0, p.ExitCode, "子进程退出码 " + stderr);
            Check.True(stdout.Contains("child_count=0", StringComparison.Ordinal), "同目录新进程应为空，实际输出: " + stdout.Trim());
            Check.Equal(before, SpeechHistory.Count, "父进程内存未因子进程改变");
            return $"child pid={p.Id} exit=0 child_count=0; parent_count={before}";
        });

        Case("H09-Concurrent-Writers-Readers", () =>
        {
            string dir = TestEnv.Dir("concurrent");
            MonotonicClock.Set(50_000);
            SpeechHistory.Init(dir);
            int done = 0;
            var errors = new System.Collections.Concurrent.ConcurrentQueue<string>();
            Task[] writers = Enumerable.Range(0, 8).Select(t => Task.Run(() =>
            {
                try
                {
                    for (int i = 0; i < 600; i++) SpeechHistory.Add($"并发-{t}-{i}");
                }
                catch (Exception ex) { errors.Enqueue("writer " + ex); }
                finally { Interlocked.Increment(ref done); }
            })).ToArray();
            Task[] readers = Enumerable.Range(0, 4).Select(t => Task.Run(() =>
            {
                try
                {
                    while (Volatile.Read(ref done) < writers.Length)
                    {
                        var s = SpeechHistory.Snapshot();
                        if (s.Length > 200) errors.Enqueue("snapshot >200: " + s.Length);
                        for (int i = 1; i < s.Length; i++)
                            if (s[i - 1].Id <= s[i].Id) errors.Enqueue("ids not descending writer/readers");
                        int c = SpeechHistory.Count;
                        if (c < 0 || c > 200) errors.Enqueue("count out of range: " + c);
                        _ = SpeechHistory.GetAt(-1);
                        _ = SpeechHistory.GetAt(200);
                        if (Volatile.Read(ref done) >= writers.Length) break;
                        Thread.Yield();
                    }
                }
                catch (Exception ex) { errors.Enqueue("reader " + ex); }
            })).ToArray();
            Check.True(Task.WaitAll(writers.Concat(readers).ToArray(), 30_000), "并发用例超时");
            Check.True(errors.IsEmpty, "并发异常/越界: " + string.Join("; ", errors.Take(3)));
            Check.Equal(200, SpeechHistory.Count, "4800 写入后容量");
            var final = SpeechHistory.Snapshot();
            Check.Equal(200, final.Length, "最终快照长度");
            Check.Equal(200, final.Select(x => x.Text).Distinct().Count(), "最终200条互异且无丢字/串写");
            for (int i = 1; i < final.Length; i++) Check.True(final[i - 1].Id > final[i].Id, "最终 ID 严格递减");
            Check.Equal(4800L, final[0].Id, "最终最新 ID 应为4800");
            Check.Equal(4601L, final[^1].Id, "最终最早 ID 应为4601");
            return "8 writers×600 + 4 concurrent snapshot readers: exceptions=0, count=200, ids=4800..4601 unique";
        });
    }

    static string[] SnapshotTexts() => SpeechHistory.Snapshot().Select(x => x.Text).ToArray();
}
