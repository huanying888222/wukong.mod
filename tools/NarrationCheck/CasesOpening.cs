using WkAccess.A11y;
using WkAccess.BM.UI;

internal static class OpeningCases
{
    internal static MovieInstance Opening(int sequence = DescriptionBank.TrialSequence, int movie = 0, string? asset = null)
    {
        Harness.Stories.Add((sequence, movie));
        Harness.CameraSequence = sequence;
        Harness.CameraReleased = false;
        var m = new MovieInstance
        {
            SequenceId = sequence,
            MovieId = movie,
            State = EMoviePlayState.Starting,
        };
        m.Player.Asset = asset ?? DescriptionBank.TrialAsset;
        m.Player.Duration = 90;
        return m;
    }

    internal static void TickTo(MovieInstance movie, double seconds, long step = 300)
    {
        movie.Player.Position = seconds;
        Harness.Advance(step);
    }

    internal static void Run()
    {
        Program.Case("Seq6", "返回标题后新存档，序章实例6在加载结束后按实际时钟播放", () =>
        {
            Harness.Apply();
            GameState.IsInGame = false;
            var intro = Opening(movie: 6);
            intro.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            Harness.Advance(24123);
            Check.True(!NarrationAudio.IsPlaying, "加载中不播");
            GameState.IsInGame = true;
            AudioDescriptionHandler.EnteredGame();
            Harness.Advance(0);
            AudioDescriptionHandler.Closed(DescriptionBank.TrialSequence, 0);
            Check.Equal(1, GameFrameTick.Count("A08 prologue"), "旧实例结束不撤掉当前开场");
            TickTo(intro, 0.9);
            Check.True(Harness.DrainCurrent().Peak > 0, "实例6首句真实音频");
            AudioDescriptionHandler.Closed(intro.SequenceId, 6);
            Check.Equal(0, GameFrameTick.Entries.Count, "正常结束不残留");
        });

        Program.Case("Seq7", "开战前实例7独立识别，不依赖上一场是否播完", () =>
        {
            Harness.Apply();
            var ranks = Opening(DescriptionBank.NextSequence, 7, DescriptionBank.NextAsset);
            ranks.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            Check.True(Harness.DrainCurrent().Peak > 0, "实例7零时刻播放真实列阵旁白");
            TickTo(ranks, 4.6);
            Check.True(NarrationAudio.IsPlaying, "第二句已到");
            ranks.Move(EMoviePlayState.Skipping);
            Check.True(!NarrationAudio.IsPlaying && GameFrameTick.Entries.Count == 0, "跳过立即收声");
        });

        Program.Case("SeqReplay", "同进程连续重开，0/1、6/7、非连续大编号均播对应文案", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var bank = DescriptionBank.Load(Program.Pack);
            var expected = new List<string>();
            foreach (var (a, b) in new[] { (0, 1), (6, 7), (301, 429) })
            {
                var intro = Opening(movie: a);
                intro.Move(EMoviePlayState.StartSequencePlaying);
                Harness.Advance(0);
                TickTo(intro, 0.9);
                expected.Add(bank.Intro.Lines[0].Text!);
                Check.Sequence(expected, A11yTolk.Spoken.Select(s => s.Text), "开场 " + a);
                intro.Move(EMoviePlayState.Skipping);
                var ranks = Opening(DescriptionBank.NextSequence, b, DescriptionBank.NextAsset);
                ranks.Move(EMoviePlayState.StartSequencePlaying);
                Harness.Advance(0);
                expected.Add(bank.Ranks.Lines[0].Text!);
                Check.Sequence(expected, A11yTolk.Spoken.Select(s => s.Text), "列阵 " + b);
                AudioDescriptionHandler.Closed(ranks.SequenceId, b);
            }
        });

        Program.Case("SeqLate", "实例6加载24秒，按画面可见时刻起算；可见后错过的句子不补播", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            GameState.IsInGame = false;
            var m = Opening(movie: 6);
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            TickTo(m, 24.123, 24123);
            GameState.IsInGame = true;
            AudioDescriptionHandler.EnteredGame();
            Harness.Advance(0);
            TickTo(m, 24.423);
            Check.Equal(0, A11yTolk.Spoken.Count, "画面可见300毫秒时不抢播");
            var lines = DescriptionBank.Load(Program.Pack).Intro.Lines;
            TickTo(m, 25.023, 600);
            Check.Sequence(new[] { lines[0].Text! }, A11yTolk.Spoken.Select(s => s.Text), "可见900毫秒时只读首句");
            TickTo(m, 29.523, 4500);
            Check.Equal(1, A11yTolk.Spoken.Count, "错过第二句不补播");
            TickTo(m, 32.523, 3000);
            Check.Sequence(new[] { lines[0].Text!, lines[2].Text! }, A11yTolk.Spoken.Select(s => s.Text), "按可见时钟命中第三句");
        });

        Program.Case("SeqAll", "实例6、7完整跑两段，无对白占用时按顺序命中全部30句", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var bank = DescriptionBank.Load(Program.Pack);
            var expected = new List<string>();
            foreach (var (seq, movie, asset, part) in new[] {
                (DescriptionBank.TrialSequence, 6, DescriptionBank.TrialAsset, bank.Intro),
                (DescriptionBank.NextSequence, 7, DescriptionBank.NextAsset, bank.Ranks) })
            {
                var m = Opening(seq, movie, asset);
                m.Player.Duration = part.Limit / 1000f;
                m.Move(EMoviePlayState.StartSequencePlaying);
                Harness.Advance(0);
                for (int ms = 300; ms < part.Limit; ms += 300) TickTo(m, ms / 1000.0);
                expected.AddRange(part.Lines.Select(line => line.Text!));
                Check.Sequence(expected, A11yTolk.Spoken.Select(s => s.Text), "整段文案次序 " + seq);
                AudioDescriptionHandler.Closed(seq, movie);
            }
            Check.Equal(30, A11yTolk.Spoken.Count, "两段全部命中");
        });

        Program.Case("SeqGuard", "错资源、负实例、错剧情号都不触发开场旁白", () =>
        {
            Harness.Apply();
            foreach (var (seq, number, asset) in new[] {
                (DescriptionBank.TrialSequence, 6, DescriptionBank.NextAsset),
                (DescriptionBank.NextSequence, 7, DescriptionBank.TrialAsset),
                (DescriptionBank.TrialSequence, -1, DescriptionBank.TrialAsset),
                (DescriptionBank.NextSequence, -1, DescriptionBank.NextAsset),
                (9999999, 6, DescriptionBank.TrialAsset) })
            {
                var m = Opening(seq, number, asset);
                m.Move(EMoviePlayState.StartSequencePlaying);
                Harness.Advance(0);
                TickTo(m, 0.9);
                Check.True(!NarrationAudio.IsPlaying && GameFrameTick.Entries.Count == 0, "拒绝误播 " + seq + "/" + number);
                AudioDescriptionHandler.Closed(seq, number);
            }
        });

        Program.Case("B01", "非剧情跑图战斗零登记；Apply本身不挂常驻任务", () =>
        {
            Check.Equal(0, GameFrameTick.Entries.Count, "初始零任务");
            Harness.Apply();
            Check.Equal(0, GameFrameTick.Entries.Count, "加载素材后仍零任务");
            var notStory = new MovieInstance { SequenceId = 777777, MovieId = 4, State = EMoviePlayState.Starting };
            notStory.Player.Asset = "/Game/NotACinematic";
            notStory.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(1000);
            Check.Equal(0, GameFrameTick.Entries.Count, "非剧情电影不登记检查");
            Check.Equal(0, A11yTolk.Spoken.Count, "非剧情不口述");
            Check.Equal(0, Harness.Devices.Count, "非剧情不创建设备");
            Check.True(!NarrationAudio.IsPlaying, "旁白未启动");
        });

        Program.Case("B02", "序章首句按真实830ms触发；错时/平时不补播，关闭旁白走现有读屏出口", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var m = Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Check.Equal(1, GameFrameTick.Count("AudioDescription"), "只登记一个待发任务");
            Harness.Advance(0);
            Check.Equal(1, GameFrameTick.Count("A08 prologue"), "进入片段后只挂一个约300ms任务");
            var rows = CatalogCases.Lines("prologue-trial.tsv").Select(r => r.Split('\t')).ToList();
            Check.Equal(1, m.Player.Reads, "首次读取游戏进度");
            TickTo(m, 0.3); TickTo(m, 0.6);
            Check.Equal(0, A11yTolk.Spoken.Count, "前两拍未到830ms不开口");
            TickTo(m, 0.9);
            Check.Sequence(new[] { rows[0][3] }, A11yTolk.Spoken.Select(s => s.Text), "到830ms的下一拍读首句");
            Check.True(A11yTolk.Spoken[0].BypassBannerHold && !A11yTolk.Spoken[0].Interrupt && !A11yTolk.Spoken[0].BypassSuppress, "普通朗读用现有出口且不抢断");
            TickTo(m, 1.2); TickTo(m, 1.5); TickTo(m, 1.8);
            Check.Equal(1, A11yTolk.Spoken.Count, "已播首句不重复");
            TickTo(m, 0.9);
            Check.Equal(1, A11yTolk.Spoken.Count, "时间回退不重读已播/旧句");
            Check.Equal(0, GameFrameTick.Entries.Count, "回退后撤销帧任务");
        });

        Program.Case("B03", "序章第二句4380ms正常命中，间隔来自真实样本时钟而非固定每300ms读一句", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var m = Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            var rows = CatalogCases.Lines("prologue-trial.tsv").Select(r => r.Split('\t')).ToList();
            for (int t = 300; t <= 4500; t += 300) TickTo(m, t / 1000.0);
            Check.Sequence(new[] { rows[0][3], rows[1][3] }, A11yTolk.Spoken.Select(s => s.Text), "实际朗读前两句正文");
            Check.Equal(2, A11yTolk.Spoken.Count, "每句一次");
            int fires = GameFrameTick.Fired;
            Check.True(fires <= 17, "约300ms局部检查，非逐帧/常驻");
        });

        Program.Case("B04", "旁白开启时首句提交到独立本地音频，不借读屏念同文", () =>
        {
            Harness.Apply();
            var m = Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            Check.Equal(0, Harness.Devices.Count, "未到首句前不创建设备");
            Check.True(!NarrationAudio.IsPlaying, "旁白未启动");
            TickTo(m, 0.3); TickTo(m, 0.6); TickTo(m, 0.9);
            Check.Equal(1, Harness.Devices.Count, "首句按需打开设备");
            Check.True(Harness.LastDevice.Events.SequenceEqual(new[] { "init", "play" }), "设备先初始化再播放");
            Check.True(NarrationAudio.IsPlaying, "首句在独立声部中活跃");
            Check.Equal(0, A11yTolk.Spoken.Count, "旁白开启不重复读屏");
            var bank = DescriptionBank.Load(Program.Pack);
            var expected = bank.Opening[0].Clip;
            var got = Harness.DrainCurrent();
            Check.True(got.Peak > 0 && got.Peak <= 0.9201f, "实际浮点输出非静音且未越峰值");
            Check.True(Math.Abs(got.Peak - expected.Peak) < 1e-6, "实际输出峰值等于已批准录音处理结果");
            int cmp = Math.Min(512, expected.Samples.Length);
            for (int i = 0; i < cmp; i++) Check.Equal(expected.Samples[i], got.Samples[i], "输出样本保真 i=" + i);
            Check.True(!NarrationAudio.IsPlaying, "消费至音频尾端后声部自然清空");
        });

        Program.Case("B05", "序章对白开始即停止开场口述，之后不再朗读或补播", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var m = Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            TickTo(m, 0.3); TickTo(m, 0.6); TickTo(m, 0.9);
            Check.Equal(1, A11yTolk.Spoken.Count, "首句已出");
            var item = new VISubfixItem { Text = "对白字幕", Showing = true };
            AudioDescriptionHandler.Caption(item, showing: true);
            Check.Equal(0, GameFrameTick.Entries.Count, "对白开始撤销开场任务");
            for (int t = 1200; t <= 6000; t += 300) TickTo(m, t / 1000.0);
            Check.Equal(1, A11yTolk.Spoken.Count, "对白期间不回补任何开场句");
        });

        Program.Case("B06", "对白忙时字幕开关关着仍避让；错过的窗口不补播", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var r = ChapterCases.Row("chapters.tsv", "start", 10101201);
            var m = ChapterCases.FixedMovie(10101201, r[2], int.Parse(r[3]));
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            System.Threading.Thread.Sleep(80);
            // 字幕模块的屏幕字幕朗读可独立关闭；它仍会发出“对白忙”的 StoryCaption 通知。
            // 本功能不读取字幕开关，也不另挂对白钩子，只依据这份通知避让。
            var item = new VISubfixItem { Showing = true, Text = "正在说话的剧情对白" };
            AudioDescriptionHandler.Caption(item, showing: true);
            ChapterCases.Pump(m, 300, 11000); // 10707..11040 的首句窗口全程对白忙
            Check.Equal(0, A11yTolk.Spoken.Count, "对白忙时口述让路且不抢读屏");
            item.Showing = false;
            m.Player.Position = 11.1;
            AudioDescriptionHandler.Caption(item, showing: false);
            ChapterCases.Pump(m, 11100, 13200);
            Check.Equal(0, A11yTolk.Spoken.Count, "对白结束后已错过的首句不补播");
            Check.Equal(1, GameFrameTick.Count("A08 chapter"), "只保留当前片段内局部节奏，不额外排队补播");
        });

        Program.Case("B07", "序章暂停不误播，恢复后仅按当前真实时钟决定", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var m = Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            TickTo(m, 0.3); TickTo(m, 0.6); TickTo(m, 0.9);
            Check.Equal(1, A11yTolk.Spoken.Count, "暂停前首句");
            BGW_PauseGameMgr.Current.IsBattlePaused = true;
            // 暂停期间游戏的画面时钟即使已落在下一句窗口内，也不能在暂停中开口。
            for (int i = 0; i < 12; i++) TickTo(m, 4.5);
            Check.Equal(1, A11yTolk.Spoken.Count, "战斗暂停期间不新播");
            BGW_PauseGameMgr.Current.IsBattlePaused = false;
            TickTo(m, 4.5);
            Check.Sequence(new[] { CatalogCases.Lines("prologue-trial.tsv")[0].Split('\t')[3], CatalogCases.Lines("prologue-trial.tsv")[1].Split('\t')[3] }, A11yTolk.Spoken.Select(s => s.Text), "恢复时4380ms仍在时限，正常命中");
        });

        Program.Case("B08", "序章暂停越过后一句的批准时限时跳过不补", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var m = Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            TickTo(m, 0.9);
            Check.Equal(1, A11yTolk.Spoken.Count, "首句");
            BGW_PauseGameMgr.Current.IsBattlePaused = true;
            for (int i = 0; i < 6; i++) TickTo(m, 0.9);
            BGW_PauseGameMgr.Current.IsBattlePaused = false;
            TickTo(m, 5.2); // 第二句4380ms，窗口到4980ms；5200ms已经错过
            Check.Equal(1, A11yTolk.Spoken.Count, "超过批准时限不补播第二句");
            TickTo(m, 5.5); TickTo(m, 5.8);
            Check.Equal(1, A11yTolk.Spoken.Count, "继续前进也不倒回补");
        });

        Program.Case("B09", "序章跳过即撤销局部任务并停止本路声部，旧回调静默", () =>
        {
            Harness.Apply();
            var m = Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            TickTo(m, 0.9);
            Check.True(NarrationAudio.IsPlaying, "跳过前有活跃声部");
            m.Move(EMoviePlayState.Skipping);
            Check.Equal(0, GameFrameTick.Entries.Count, "跳过撤销任务");
            Check.True(!NarrationAudio.IsPlaying, "跳过清本路声部");
            Check.True(!NarrationAudio.IsPlaying, "跳过后播放槽为空（设备留待下一句或统一卸载）");
            Harness.Advance(5000); TickTo(m, 9);
            Check.Equal(0, A11yTolk.Spoken.Count, "跳过不补读");
            Check.True(!NarrationAudio.IsPlaying, "旧回调不能复活声部");
        });

        Program.Case("B10", "关闭画面口述立即撤销当前任务/声部，反复开启后续播当前片段且不补响", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var m = Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            TickTo(m, 0.9);
            Check.Equal(1, A11yTolk.Spoken.Count, "关闭前一拍");
            AudioDescriptionHandler.SetEnabled(false);
            Check.Equal(0, GameFrameTick.Entries.Count, "关闭撤销任务");
            Harness.Advance(5000); TickTo(m, 5.0);
            Check.Equal(1, A11yTolk.Spoken.Count, "关闭期间无新播");
            A11yTolk.Suppressed = true;
            for (int i = 0; i < 10; i++)
            {
                AudioDescriptionHandler.SetEnabled(false);
                AudioDescriptionHandler.SetEnabled(true);
            }
            Check.Equal(0, GameFrameTick.Entries.Count, "设置静音期间不调度");
            A11yTolk.Suppressed = false;
            AudioDescriptionHandler.ResumeDescription();
            AudioDescriptionHandler.ResumeDescription();
            Harness.Advance(0);
            Check.Equal(1, A11yTolk.Spoken.Count, "跳过关闭期间错过的第二句");
            Check.Equal(1, GameFrameTick.Count("A08 prologue"), "仅恢复一个任务");
            TickTo(m, 8.3);
            Check.Equal(2, A11yTolk.Spoken.Count, "续播第三句");
            AudioDescriptionHandler.SetEnabled(false);
            AudioDescriptionHandler.Closed(m.SequenceId, m.MovieId);
            AudioDescriptionHandler.SetEnabled(true);
            Harness.Advance(0);
            Check.Equal(0, GameFrameTick.Entries.Count, "关闭期间已结束的片段不能复活");
        });

        Program.Case("B11", "卸载释放听感设备、全部任务和状态；旧时钟推进/旧回调无输出，可重新装载", () =>
        {
            Harness.Apply();
            var m = Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0); TickTo(m, 0.9);
            var d = Harness.LastDevice;
            Check.True(NarrationAudio.IsPlaying, "卸载前有声部");
            AudioDescriptionHandler.Stop();
            ResidentAudio.Stop();
            Check.Equal(0, GameFrameTick.Entries.Count, "卸载后零任务");
            Check.True(d.Events.Contains("stop") && d.Events.Contains("dispose"), "设备停止并释放");
            Check.True(!NarrationAudio.IsPlaying, "声部清空");
            TickTo(m, 1.2); Harness.Advance(2000);
            Check.Equal(0, A11yTolk.Spoken.Count, "卸载后旧镜头不输出");
            Check.Equal(1, d.Events.Count(e => e == "dispose"), "设备只释放一次");
            Harness.Advance(2000); // 超过重试窗口，重建是显式的下一轮
            Harness.Apply();
            Harness.StartOutput();
            var m2 = Opening();
            m2.Move(EMoviePlayState.StartSequencePlaying); Harness.Advance(0); TickTo(m2, 0.9);
            Check.Equal(1, Harness.Devices.Count - 1, "新一轮可重新创建设备");
            Check.True(NarrationAudio.IsPlaying, "新一轮可正常发声");
        });
    }
}
