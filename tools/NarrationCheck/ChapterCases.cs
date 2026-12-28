using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.BM.UI;

internal static class ChapterCases
{
    internal static string[] Row(string file, string kind, int id)
        => CatalogCases.Lines(file).Select(l => l.Split('\t')).First(r => r[0] == kind && int.Parse(r[1]) == id);

    internal static MovieInstance FixedMovie(int id, string asset, int lengthMs, int movieId = 1)
    {
        Harness.Stories.Add((id, movieId));
        Harness.CameraSequence = id;
        Harness.CameraReleased = false;
        var m = new MovieInstance { SequenceId = id, MovieId = movieId, State = EMoviePlayState.Starting };
        m.Player.Asset = asset;
        m.Player.Duration = lengthMs / 1000.0;
        return m;
    }

    internal static void Pump(MovieInstance m, int fromMs, int toMs, int step = 300)
    {
        for (int ms = fromMs; ms <= toMs; ms += step)
        {
            m.Player.Position = ms / 1000.0;
            Harness.Advance(step);
        }
    }

    internal static void Run()
    {
        Program.Case("C01", "章节start固定轨道：首个已批准窗口命中一次，普通句经读屏出口", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var r = Row("chapters.tsv", "start", 10101201);
            int len = int.Parse(r[3]);
            var m = FixedMovie(10101201, r[2], len);
            m.Move(EMoviePlayState.StartSequencePlaying);
            Check.Equal(1, GameFrameTick.Count("A08 chapter event"), "状态派生只登记一次性的begin请求");
            Harness.Advance(0);
            Check.Equal(1, GameFrameTick.Count("A08 chapter"), "固定轨道进入局部节奏");
            System.Threading.Thread.Sleep(80); // 等独立解码任务，不让生产同步阻塞游戏帧
            Pump(m, 300, 10100);
            Check.Equal(0, A11yTolk.Spoken.Count, "首窗口10707ms前不读");
            m.Player.Position = 10.8;
            Harness.Advance(300);
            Check.Sequence(new[] { r[8] }, A11yTolk.Spoken.Select(s => s.Text), "10707..11040窗口读批准正文");
            Check.True(A11yTolk.Spoken[0].BypassBannerHold && !A11yTolk.Spoken[0].Interrupt, "用现有读屏出口且普通句不抢断");
            for (int i = 0; i < 4; i++) Harness.Advance(300);
            Check.Equal(1, A11yTolk.Spoken.Count, "同cue不重复读");
        });

        Program.Case("C02", "条件缺口：真实字幕两边界吻合、播三句且不越过尾界，段末撤销任务", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var rows = CatalogCases.Lines("chapter-gaps.tsv").Select(l => l.Split('\t')).Where(r => r[1] == "10210051").ToList();
            var r = rows[0];
            int len = int.Parse(r[3]), show = int.Parse(r[10]), hide = int.Parse(r[11]);
            var m = FixedMovie(10210051, r[2], len);
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            Check.Equal(0, GameFrameTick.Entries.Count, "仅进入场景不预挂缺口任务");
            var item = new VISubfixItem { Anchor = r[9], Showing = true, Text = r[9] };
            m.Player.Position = (show + 1) / 1000.0;
            AudioDescriptionHandler.Caption(item, true);
            Harness.Advance(0);
            Check.Equal(0, GameFrameTick.Entries.Count, "只有可见文字不能启动口述");
            m.Player.Position = (hide + 1) / 1000.0;
            item.Showing = false;
            AudioDescriptionHandler.Caption(item, false);
            Harness.Advance(0);
            Check.Equal(1, GameFrameTick.Count("A08 chapter"), "两边界均吻合后才挂一个局部任务");
            System.Threading.Thread.Sleep(120);
            for (int ms = 36800; ms <= 46000 && GameFrameTick.Count("A08 chapter") > 0; ms += 300)
            {
                m.Player.Position = ms / 1000.0;
                System.Threading.Thread.Sleep(8); // 让前一句消费后预取到的第三句离线解码完成
                Harness.Advance(300);
            }
            Check.Sequence(rows.Select(x => x[8]), A11yTolk.Spoken.Select(s => s.Text), "葫芦缺口三句依批准顺序各一次");
            Check.Equal(0, GameFrameTick.Entries.Count, "缺口尾句后立即撤销");
            Harness.Advance(3000);
            Check.Equal(3, A11yTolk.Spoken.Count, "尾界后不再补句");
        });

        Program.Case("C03", "章节头段（edge head）：开场171ms入内只按本段真实位置命中一次", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var r = Row("chapter-edges.tsv", "head", 10108101);
            int len = int.Parse(r[3]);
            var m = FixedMovie(10108101, r[2], len);
            m.Player.Position = 0.171; // 实际进入时已经171ms，仍允许开头的lead-in
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            Check.Equal(1, GameFrameTick.Count("A08 chapter"), "lead-in进入片段内局部检查");
            System.Threading.Thread.Sleep(100);
            foreach (int ms in new[] { 471, 771, 1071, 1371 })
            {
                m.Player.Position = ms / 1000.0;
                Harness.Advance(300);
            }
            Check.Sequence(new[] { r[8] }, A11yTolk.Spoken.Select(s => s.Text), "1027ms窗口首句读一次");
            Check.Equal(0, GameFrameTick.Entries.Count, "唯一句完成后无任务");
            m.Player.Position = 3.2;
            Harness.Advance(3000);
            Check.Equal(1, A11yTolk.Spoken.Count, "后续不重复");
        });

        Program.Case("C04", "暂停并关闭口述后新字幕使旧缺口失效，恢复后旧三句不误播", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var r = CatalogCases.Lines("chapter-gaps.tsv").Select(l => l.Split('\t')).First(x => x[1] == "10210051");
            int len = int.Parse(r[3]), show = int.Parse(r[10]), hide = int.Parse(r[11]);
            var m = FixedMovie(10210051, r[2], len);
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            var item = new VISubfixItem { Anchor = r[9], Showing = true };
            m.Player.Position = (show + 1) / 1000.0;
            AudioDescriptionHandler.Caption(item, true); Harness.Advance(0);
            m.Player.Position = (hide + 1) / 1000.0;
            item.Showing = false; AudioDescriptionHandler.Caption(item, false); Harness.Advance(0);
            Check.Equal(1, GameFrameTick.Count("A08 chapter"), "暂停前条件轨道已挂");
            m.Move(EMoviePlayState.Paused);
            Check.Equal(0, GameFrameTick.Entries.Count, "暂停立即撤销条件检查");
            AudioDescriptionHandler.SetEnabled(false);
            item.Showing = true;
            AudioDescriptionHandler.Caption(item, true);
            item.Showing = false;
            AudioDescriptionHandler.Caption(item, false);
            AudioDescriptionHandler.SetEnabled(true);
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            for (int ms = 36800; ms <= 50000; ms += 300)
            {
                m.Player.Position = ms / 1000.0;
                Harness.Advance(300);
            }
            Check.Equal(0, A11yTolk.Spoken.Count, "暂停恢复不能借用旧缺口光标或旧轨道");
            Check.Equal(0, GameFrameTick.Entries.Count, "恢复后不残留旧任务");
        });

        Program.Case("C05", "两套变速时序同时吻合时保守跳过；更贴近的单一配对才可选（id90007010）", () =>
        {
            var book = ChapterGaps.Load(Program.Pack, edges: false);
            var r = CatalogCases.Lines("chapter-gaps.tsv").Select(l => l.Split('\t'))
                .First(x => x[1] == "90007010" && x[11] == "69242");
            int id = 90007010, len = 162383;
            var gap = book.Match(id, r[2], len, r[9], 59348, -1) ?? throw new CheckFailed("真实变速缺口未载入");
            Check.Equal(69242, gap.Hide, "原始批准结束点");
            foreach (int drift in new[] { 0, -30, 30 })
            {
                var ambiguous = book.Open(gap, 59348 + drift, 69200 + drift);
                Check.True(ambiguous == null, $"两时钟跨度误差相等时必须跳过 drift={drift}");
            }
            foreach (var (end, expected) in new[] { (69158, 78333), (69188, 78363), (69212, 80612), (69242, 80642) })
            {
                var selected = book.Open(gap, 59348, end) ?? throw new CheckFailed("更贴近的配对应可选 end=" + end);
                Check.Equal(expected, selected.Current.Start, "按更贴近两边界选择时钟 end=" + end);
                selected.Retire();
            }
        });

        Program.Case("C06", "第二回实际不规则帧（310/335/302/330ms）仍命中两段已批准窗口", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var rows = CatalogCases.Lines("chapter-edges.tsv").Select(l => l.Split('\t')).Where(x => x[1] == "10210061").ToList();
            Check.Equal(2, rows.Count, "第二回该短遭遇两条真实时序");
            var m = FixedMovie(10210061, rows[0][2], int.Parse(rows[0][3]));
            m.Player.Position = 0.171;
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            System.Threading.Thread.Sleep(120);
            var steps = Enumerable.Repeat(310, 8).Append(335).Concat(Enumerable.Repeat(302, 6)).Append(330).ToArray();
            int videoMs = 171;
            foreach (int dt in steps)
            {
                videoMs += dt;
                m.Player.Position = videoMs / 1000.0;
                Harness.Advance(dt);
            }
            Check.Sequence(rows.Select(x => x[8]), A11yTolk.Spoken.Select(s => s.Text), "不规则帧仍依次命中两窗口");
            Check.Equal(0, GameFrameTick.Entries.Count, "第二段尾后撤销");
        });

        Program.Case("C07", "章节Bink影片确认：真实帧时钟命中首句，结束即撤销", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            Harness.MediaActive = true;
            var r = Row("chapters.tsv", "bink", 1003);
            int id = 1003, len = 8700, rate = 60, frames = (int)Math.Round(len * rate / 1000.0);
            var page = new UIChapterMovie();
            page.ChapterMovieData.MovieId.Value = id;
            page.ChapterMovieData.OpenSource.Value = EOpenSource.ChapterMovie;
            page.BinkMediaPlayState = EGSBinkMediaPlayState.Playing;
            page.BinkMediaFrameRateDiv = 1d / rate;
            page.BinkMediaTotalFrames = frames;
            page.BinkMediaPlayer.Frame = 0;
            AudioDescriptionHandler.ChapterConfirmed(page, r[2]);
            Check.Equal(1, GameFrameTick.Count("A08 chapter event"), "确认了实际资源才登记一次film事件");
            Harness.Advance(0);
            Check.Equal(1, GameFrameTick.Count("A08 chapter"), "影片内局部节奏");
            System.Threading.Thread.Sleep(120);
            page.BinkMediaPlayer.Frame = (int)Math.Round(460 * rate / 1000.0);
            Harness.Advance(300);
            Check.Sequence(new[] { r[8] }, A11yTolk.Spoken.Select(s => s.Text), "440..800ms窗口在约467ms读首句");
            AudioDescriptionHandler.ChapterEnded(page);
            Check.Equal(0, GameFrameTick.Entries.Count, "影片结束撤销");
            Check.Equal(1, A11yTolk.Spoken.Count, "影片内不重读");
        });

        Program.Case("C08", "本地媒体影片确认与Bink共用批准口述，但只读实际可播放媒体时钟", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            Harness.MediaActive = true;
            var r = Row("chapters.tsv", "bink", 1003);
            string mediaAsset = File.ReadAllLines(Path.Combine(CatalogCases.HarnessRoot, "tools", "audio_description", "film-routes.tsv"))
                .Select(l => l.Split('\t')).First(c => c[0] == "1003")[2];
            var page = new UIChapterMovie();
            page.ChapterMovieData.MovieId.Value = 1003;
            page.ChapterMovieData.OpenSource.Value = EOpenSource.Ending;
            page.BinkMediaPlayState = EGSBinkMediaPlayState.Default; // 走 UMediaPlayer 分支
            page.Player.Duration = 8.7;
            page.Player.Time = 0f;
            AudioDescriptionHandler.ChapterConfirmed(page, mediaAsset);
            Harness.Advance(0);
            System.Threading.Thread.Sleep(120);
            page.Player.Time = 0.46f;
            Harness.Advance(300);
            Check.Sequence(new[] { r[8] }, A11yTolk.Spoken.Select(s => s.Text), "媒体实际时间460ms命中440..800ms");
            AudioDescriptionHandler.ChapterEnded(page);
            Check.Equal(0, GameFrameTick.Entries.Count, "media结束时撤销");
        });

        Program.Case("C09", "章节固定轨道旁白开启：自动句走本地录音输出，原文不变且不重复读屏", () =>
        {
            Harness.Apply();
            var r = Row("chapters.tsv", "start", 10101201);
            var m = FixedMovie(10101201, r[2], int.Parse(r[3]));
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            System.Threading.Thread.Sleep(100);
            Pump(m, 300, 10100);
            m.Player.Position = 10.8;
            Harness.Advance(300);
            Check.True(NarrationAudio.IsPlaying, "旁白声部活跃");
            Check.Equal(0, A11yTolk.Spoken.Count, "未借读屏念同文");
            long budget = 0;
            var expected = DescriptionBank.ReadAudio(Program.Pack, r[7], ref budget).Clip;
            var got = Harness.DrainCurrent();
            Check.True(Math.Abs(got.Peak - expected.Peak) < 1e-6 && got.Peak > 0, "章节录音实际浮点峰值一致");
            int cmp = Math.Min(256, expected.Samples.Length);
            for (int i = 0; i < cmp; i++) Check.Equal(expected.Samples[i], got.Samples[i], "章节本地输出保真 i=" + i);
        });

        Program.Case("C10", "章节固定轨道暂停撤销；恢复不重播上一句；跳过撤销当前段", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var r = Row("chapters.tsv", "start", 10101201);
            var m = FixedMovie(10101201, r[2], int.Parse(r[3]));
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0); System.Threading.Thread.Sleep(80);
            Pump(m, 300, 10100);
            m.Player.Position = 10.8; Harness.Advance(300);
            Check.Equal(1, A11yTolk.Spoken.Count, "暂停前已读首句");
            m.Move(EMoviePlayState.Paused);
            Check.Equal(0, GameFrameTick.Entries.Count, "固定轨道暂停撤销");
            for (int i = 0; i < 100; i++)
            {
                AudioDescriptionHandler.SetEnabled(false);
                AudioDescriptionHandler.SetEnabled(true);
            }
            Check.Equal(0, GameFrameTick.Entries.Count, "反复切换不在暂停中登记任务");
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            for (int i = 0; i < 4; i++) Harness.Advance(300);
            Check.Equal(1, A11yTolk.Spoken.Count, "恢复不重播已消费句");
            Check.Equal(1, GameFrameTick.Count("A08 chapter"), "只恢复一个任务");
            Pump(m, 11100, 13500);
            var expected = CatalogCases.Lines("chapters.tsv").Select(l => l.Split('\t'))
                .Where(x => x[1] == "10101201").Take(2).Select(x => x[8]);
            Check.Sequence(expected, A11yTolk.Spoken.Select(x => x.Text), "按原进度续播第二句");
            m.Move(EMoviePlayState.Skipping);
            Check.Equal(0, GameFrameTick.Entries.Count, "跳过撤销固定轨道");
            for (int i = 0; i < 8; i++) Harness.Advance(300);
            Check.Equal(2, A11yTolk.Spoken.Count, "跳过后不补播");
        });
    }
}
