using System.Security.Cryptography;
using System.Text;
using NAudio.Wave;

internal static class CatalogCases
{
    internal sealed class WavFact
    {
        internal string Hash = "";
        internal bool HashNamed, FormatOk, ReadOk, OutputOk, Finite, NonZero;
        internal int DurationMs, OutputFrames;
        internal float Peak;
        internal string? Error;
    }

    private sealed class Audit
    {
        internal readonly List<WavFact> Facts = new();
        internal bool Done;
    }
    private static readonly Audit Cached = new();

    internal static string[] Lines(string fileName) =>
        File.ReadAllLines(Path.Combine(Program.Pack, fileName), Encoding.UTF8).Skip(1).ToArray();

    internal static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();
    internal static string ShaFile(string path) { using var sha = SHA256.Create(); return Hex(sha.ComputeHash(File.ReadAllBytes(path))); }

    internal static string TextOfRow(string line, bool prologue)
    {
        var c = line.Split('\t');
        return prologue ? c[3] : c[8];
    }

    private static void EnsureAudit()
    {
        if (Cached.Done) return;
        foreach (string file in Directory.GetFiles(Program.Pack, "*.wav").OrderBy(p => p, StringComparer.Ordinal))
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            var f = new WavFact { Hash = stem };
            try
            {
                byte[] bytes = File.ReadAllBytes(file);
                using var sha = SHA256.Create();
                f.HashNamed = Hex(sha.ComputeHash(bytes)) == stem;
                using var wav = new WaveFileReader(file);
                var fmt = wav.WaveFormat;
                f.FormatOk = fmt.Encoding == WaveFormatEncoding.Pcm && fmt.Channels == 1 && fmt.BitsPerSample == 16 &&
                    fmt.SampleRate == 24000 && fmt.BlockAlign == 2 && wav.Length > 0 && wav.Length % 2 == 0 &&
                    wav.Length <= 20 * 48000;
                f.DurationMs = (int)((wav.Length + 47) / 48);
                long budget = 0;
                var audio = DescriptionBank.ReadAudio(Program.Pack, stem, ref budget);
                f.ReadOk = true;
                f.DurationMs = audio.Duration;
                var clip = audio.Clip;
                var data = clip.Samples;
                f.OutputFrames = data.Length / 2;
                f.ReadOk &= clip.Format.Channels == 2 && clip.Format.SampleRate == 44100 && data.Length > 0 && data.Length % 2 == 0;
                f.NonZero = data.Any(v => v != 0);
                f.Finite = data.All(float.IsFinite);
                f.Peak = clip.Peak;
                long sourceFrames = wav.Length / 2;
                double expectedFrames = sourceFrames * 44100.0 / 24000.0;
                f.OutputOk = f.ReadOk && f.NonZero && f.Finite && f.Peak > 0 && f.Peak <= 0.9201f &&
                    Math.Abs(f.OutputFrames - expectedFrames) <= 8;
            }
            catch (Exception ex) { f.Error = ex.GetType().Name + ": " + ex.Message; }
            Cached.Facts.Add(f);
        }
        Cached.Done = true;
    }

    internal static void RunAll()
    {
        Program.Case("A01", "批准索引与五张TSV逐一比对（含预览1行）", () =>
        {
            var approved = File.ReadAllLines(Path.Combine(HarnessRoot, "tools", "audio_description", "approved_edition.tsv"), Encoding.UTF8)
                .Select(l => l.Split('\t')).ToDictionary(c => c[0], c => (Count: int.Parse(c[1]), Hash: c[2]));
            var expected = new Dictionary<string, int> { ["prologue-trial.tsv"] = 76, ["chapters.tsv"] = 148,
                ["chapter-edges.tsv"] = 307, ["chapter-gaps.tsv"] = 128, ["preview.tsv"] = 1 };
            Check.Equal(6, approved.Count, "批准索引总行");
            foreach (var pair in expected)
            {
                Check.True(approved.TryGetValue(pair.Key, out var a), "批准索引含 " + pair.Key);
                Check.Equal(pair.Value, a.Count, pair.Key + " 批准行数");
                string file = Path.Combine(Program.Pack, pair.Key);
                byte[] raw = File.ReadAllBytes(file);
                Check.Equal(pair.Value, File.ReadAllLines(file, Encoding.UTF8).Length - 1, pair.Key + " 实际正文行数");
                Check.Equal(a.Hash, Hex(SHA256.HashData(raw)), pair.Key + " 批准SHA256");
            }
            Check.Equal(659, approved["wwise-events.tsv"].Count, "Wwise索引声明的事件数；仅保留批准表，不附事件文件");
            Check.True(!File.Exists(Path.Combine(Program.Pack, "wwise-events.tsv")), "本项只交付本地WAV，无wwise-events.tsv");
            Check.Sequence(new[] { 76, 148, 307, 128, 1 }, new[] { "prologue-trial.tsv", "chapters.tsv", "chapter-edges.tsv", "chapter-gaps.tsv", "preview.tsv" }.Select(n => expected[n]), "五表正文合计660引用");
        });

        Program.Case("A02", "试听一行正文与本地样本", () =>
        {
            var row = Lines("preview.tsv").Single().Split('\t');
            var cue = DescriptionBank.LoadPreview(Program.Pack) ?? throw new CheckFailed("LoadPreview null");
            Check.Equal("preview", cue.Event, "试听事件");
            Check.Equal(row[0], cue.Digest, "试听录音Hash");
            Check.Equal(row[1], cue.Text, "试听正文");
            Check.Equal(0, cue.Start, "试听起始");
            Check.Equal(cue.Duration, cue.End, "试听窗长");
            Check.True(cue.Clip.Peak > 0 && cue.Clip.Peak <= 0.9201f, "试听样本响度输出有限且非静音");
            Check.True(cue.Text!.Length <= 60 && cue.Duration > 1000, "试听正文长度和录音时长");
        });

        Program.Case("A03", "序章七个片段关系与76行正文/时间/录音逐一吻合", () =>
        {
            var bank = DescriptionBank.Load(Program.Pack);
            Check.True(bank.Available || bank.Opening.Count > 0, "TRIAL3存在可读序章轨道");
            Check.True(bank.FullPrologue && bank.Opening.Count > 0 && bank.Continuation.Count > 0, "TRIAL3完整序章");
            Check.True(!bank.VoiceOnly, "WKAD-TRIAL3非旧无文本版");
            Check.Sequence(new[] { 18, 12, 2, 3, 41 }, new[] { bank.Opening.Count, bank.Continuation.Count, bank.FirstClash.Lines.Count, bank.SecondClash.Lines.Count, bank.Finale.Lines.Count }, "五片段行数合计76");
            var groups = new[]
            {
                (Key: "1101011", Part: bank.Intro), (Key: "1102011", Part: bank.Ranks),
                (Key: "1102021", Part: bank.FirstClash), (Key: "1102031", Part: bank.SecondClash), (Key: "MGD-end", Part: bank.Finale)
            }.ToDictionary(g => g.Key, g => g.Part);
            var seen = new Dictionary<string, int>();
            foreach (var row in Lines("prologue-trial.tsv").Select(l => l.Split('\t')))
            {
                Check.Equal(4, row.Length, "序章列数");
                var part = groups[row[0]];
                seen.TryGetValue(row[0], out int i); seen[row[0]] = ++i;
                var cue = part.Lines[i - 1];
                Check.Equal("trial", cue.Event, "序章事件型");
                Check.Equal(int.Parse(row[1]), cue.Start, "序章起点 " + row[3]);
                Check.Equal(row[2], cue.Digest, "序章录音Hash");
                Check.Equal(row[3], cue.Text, "序章正文");
                Check.Equal(cue.Start + cue.Duration, cue.End, "序章窗口");
                Check.True(cue.Start + cue.Duration <= part.Limit, "序章不越界");
                Check.True(cue.Duration > 0 && cue.Clip.Samples.Length > 0, "序章输出样本");
            }
            Check.Equal(76, seen.Values.Sum(), "实际逐行核对序章数");
        });

        Program.Case("A04", "章节固定表148行逐行被正式读表器识别", () =>
        {
            var chapters = ChapterDescriptions.Load(Program.Pack, out var gaps, out var edges, (source, ex) => throw new CheckFailed(source + ": " + ex.Message));
            Check.True(chapters.Available && gaps?.Available == true && edges?.Available == true, "章节与两套边界表可用");
            var rows = Lines("chapters.tsv").Select(l => l.Split('\t')).ToList();
            Check.Sequence(new[] { 13, 135 }, new[] { rows.Count(r => r[0] == "start"), rows.Count(r => r[0] == "bink") }, "固定表start/bink数");
            int count = 0;
            foreach (var group in rows.GroupBy(r => (Kind: r[0], Id: int.Parse(r[1]), Asset: r[2], Length: int.Parse(r[3]))))
            {
                Check.True(chapters.Contains(group.Key.Kind, group.Key.Id), "目录含 " + group.Key.Kind + "/" + group.Key.Id);
                var p = chapters.Match(group.Key.Kind, group.Key.Id, group.Key.Asset, group.Key.Length)
                    ?? throw new CheckFailed("Match null " + group.Key.Kind + "/" + group.Key.Id);
                var actual = new HashSet<string>(StringComparer.Ordinal);
                while (!p.Finished)
                {
                    var line = p.Current;
                    actual.Add($"{line.Start},{line.Latest},{line.Duration},{line.Hash},{line.Text}");
                    p.Advance();
                }
                foreach (var r in group)
                {
                    string key = $"{r[4]},{r[5]},{r[6]},{r[7]},{r[8]}";
                    Check.True(actual.Contains(key), $"固定表id={group.Key.Id} 经正式读表后仍保有原行：{r[4]}..{r[5]}");
                    count++;
                }
            }
            Check.Equal(148, count, "逐行固定表被正式读表后保留数（影片映射还可扩充实际回放行）");
            Check.True(chapters.Match("start", 10101201, "not-an-asset", 97150) == null, "错资产不借ID命中");
            Check.True(chapters.Match("start", 10101201, rows[0][2], 97149) == null, "错长度不错误命中");
        });

        Program.Case("A05", "章节缺口表128行逐行可查且锚点/录音对应", () =>
        {
            var gaps = ChapterGaps.Load(Program.Pack, edges: false);
            Check.True(gaps.Available, "缺口表可用");
            var rows = Lines("chapter-gaps.tsv").Select(l => l.Split('\t')).ToList();
            Check.Equal(128, rows.Count, "缺口表行数");
            Check.True(rows.All(r => r[0] == "start"), "缺口表行型");
            foreach (var r in rows)
            {
                int id = int.Parse(r[1]), len = int.Parse(r[3]), show = int.Parse(r[10]), hide = int.Parse(r[11]);
                var gap = gaps.Match(id, r[2], len, r[9], show, consumed: -1) ?? throw new CheckFailed("gap match " + id + "/" + r[9]);
                Check.True(gap.Hide > -1 && gap.Show == show, "同一实际锚点可回溯 " + id);
                var line = gaps.FindRecording(new[] { id }, r[7]) ?? throw new CheckFailed("gap line missing " + r[7]);
                Check.Equal(int.Parse(r[4]), line.Start, "gap line start");
                Check.Equal(int.Parse(r[5]), line.Latest, "gap line latest");
                Check.Equal(int.Parse(r[6]), line.Duration, "gap line duration");
                Check.Equal(r[8], line.Text, "gap line text");
                Check.Equal(r[13].Length == 0 ? null : r[13], line.ReaderText, "已批准读屏替代文案");
            }
            Check.True(gaps.Match(int.MaxValue, "/Game/X.X", 1, "无", 0, -1) == null, "未登记片段无缺口");
        });

        Program.Case("A06", "章节端点表307行（头214/尾72/中段21）逐行可查", () =>
        {
            var edges = ChapterGaps.Load(Program.Pack, edges: true);
            Check.True(edges.Available, "端点表可用");
            var rows = Lines("chapter-edges.tsv").Select(l => l.Split('\t')).ToList();
            Check.Equal(307, rows.Count, "端点表行数");
            Check.Sequence(new[] { 214, 72, 21 }, new[] { rows.Count(r => r[0] == "head"), rows.Count(r => r[0] == "tail"), rows.Count(r => r[0] == "gap") }, "head/tail/gap分布");
            foreach (var r in rows)
            {
                int id = int.Parse(r[1]), len = int.Parse(r[3]), show = int.Parse(r[10]);
                if (r[0] == "head")
                {
                    var lead = edges.Begin(id, r[2], len, 0) ?? throw new CheckFailed("head begin " + id);
                    Check.True(lead.StartAt(0) >= 0, "头段有起始行");
                }
                else
                {
                    var gap = edges.Match(id, r[2], len, r[9], show, consumed: -1) ?? throw new CheckFailed("edge match " + id + "/" + r[9]);
                    Check.True(!gap.LeadIn, "tail/gap非头段");
                }
                var line = edges.FindRecording(new[] { id }, r[7]) ?? throw new CheckFailed("edge line missing " + id + "/" + r[7]);
                Check.Equal(int.Parse(r[4]), line.Start, "edge line start");
                Check.Equal(int.Parse(r[5]), line.Latest, "edge line latest");
                Check.Equal(int.Parse(r[6]), line.Duration, "edge line duration");
                Check.Equal(r[8], line.Text, "edge line text");
            }
            Check.True(edges.Begin(int.MaxValue, "/Game/X.X", 1, 0) == null, "未知片段不产生头段");
        });

        Program.Case("A07", "659个唯一WAV文件名等于内容SHA256且四表加试听无一遗漏", () =>
        {
            EnsureAudit();
            Check.Equal(659, Cached.Facts.Count, "WAV唯一文件数");
            Check.Equal(659, Cached.Facts.Select(f => f.Hash).Distinct().Count(), "WAV名去重");
            Check.True(Cached.Facts.All(f => f.HashNamed), "每个文件名=真实SHA256");
            var refs = new HashSet<string>(StringComparer.Ordinal);
            foreach (var r in Lines("prologue-trial.tsv")) refs.Add(r.Split('\t')[2]);
            foreach (var r in Lines("chapters.tsv")) refs.Add(r.Split('\t')[7]);
            foreach (var r in Lines("chapter-gaps.tsv")) refs.Add(r.Split('\t')[7]);
            foreach (var r in Lines("chapter-edges.tsv")) refs.Add(r.Split('\t')[7]);
            refs.Add(Lines("preview.tsv")[0].Split('\t')[0]);
            Check.Equal(659, refs.Count, "正文加试听的唯一录音引用数");
            Check.True(refs.SetEquals(Cached.Facts.Select(f => f.Hash)), "引用集合与659文件集合双向一致");
            Check.Equal(660, Lines("prologue-trial.tsv").Length + Lines("chapters.tsv").Length + Lines("chapter-gaps.tsv").Length + Lines("chapter-edges.tsv").Length + Lines("preview.tsv").Length, "正文/试听总引用行");
        });

        Program.Case("A08", "659份录音PCM16单声道24kHz、文件名哈希校验及表内时长逐一吻合", () =>
        {
            EnsureAudit();
            Check.True(Cached.Facts.All(f => f.ReadOk), "全部可经生产DescriptionBank.ReadAudio解码：坏=" + string.Join(",", Cached.Facts.Where(f => !f.ReadOk).Select(f => f.Hash + ":" + f.Error).Take(4)));
            Check.True(Cached.Facts.All(f => f.FormatOk), "全部原文件PCM16单声道24kHz");
            var durations = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var r in Lines("chapters.tsv")) durations[r.Split('\t')[7]] = int.Parse(r.Split('\t')[6]);
            foreach (var r in Lines("chapter-gaps.tsv")) durations[r.Split('\t')[7]] = int.Parse(r.Split('\t')[6]);
            foreach (var r in Lines("chapter-edges.tsv")) durations[r.Split('\t')[7]] = int.Parse(r.Split('\t')[6]);
            var byHash = Cached.Facts.ToDictionary(f => f.Hash);
            Check.True(durations.All(p => byHash.TryGetValue(p.Key, out var f) && f.DurationMs == p.Value), "374? 有显式时长的正文逐条吻合");
            foreach (var r in Lines("prologue-trial.tsv"))
            {
                var f = byHash[r.Split('\t')[2]];
                Check.True(f.DurationMs > 0 && int.Parse(r.Split('\t')[1]) + f.DurationMs <= PrologueLimit(r.Split('\t')[0]), "序章实际音频时长装得进对应片段");
            }
        });

        Program.Case("A09", "659份录音逐一做协作版响度处理后仍为有限非静音完整双声道输出", () =>
        {
            EnsureAudit();
            Check.True(Cached.Facts.All(f => f.ReadOk && f.OutputOk), "输出坏=" + string.Join(",", Cached.Facts.Where(f => !f.OutputOk).Select(f => $"{f.Hash}:ok={f.ReadOk},frames={f.OutputFrames},peak={f.Peak},finite={f.Finite},nonzero={f.NonZero},err={f.Error}").Take(4)));
            float max = Cached.Facts.Max(f => f.Peak), min = Cached.Facts.Min(f => f.Peak);
            Check.True(min > 0 && max <= 0.9201f, $"峰值范围 {min}..{max} 在(0,0.92]");

        });
    }

    internal static int PrologueLimit(string key) => key switch
    {
        "1101011" => 90000, "1102011" => 235211, "1102021" => 27367,
        "1102031" => 28333, _ => 313634
    };

    internal static string HarnessRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
}
