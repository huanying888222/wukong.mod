using WkAccess.A11y;
using WkAccess.BM.UI;

internal static class SettingsCases
{
    private static SettingGroup Register()
    {
        var g = new SettingGroup { Name = "字幕朗读" };
        NarrationSettings.Register(g);
        return g;
    }

    internal static void Run()
    {
        Program.Case("D01", "F3本组三条稳定键顺序/名称/默认值/值文本正确，不含反馈或导出", () =>
        {
            Harness.Apply();
            var g = Register();
            Check.Sequence(new[] { "audio.description", "audio.description.narration", "audio.description.preview" }, g.Items.Select(i => i.Key), "三条稳定键与相对顺序");
            Check.Sequence(new[] { "剧情口述影像", "口述影像旁白开关", "试听口述影像，按确认播放" }, g.Items.Select(i => i.Name), "三条中文名");
            Check.Equal(SettingKind.Bool, g.Items[0].Kind, "画面口述是独立开关");
            Check.Equal(SettingKind.Bool, g.Items[1].Kind, "旁白是独立开关");
            Check.Equal(SettingKind.Action, g.Items[2].Kind, "试听是动作");
            Check.Equal(true, g.Items[0].ReadBool!(), "画面口述默认开启");
            Check.Equal(true, g.Items[1].ReadBool!(), "中文旁白默认开启");
            Check.Equal("开启，播放配音", g.Items[1].OnText, "旁白开启值文案");
            Check.Equal("关闭，读屏朗读文字", g.Items[1].OffText, "旁白关闭值文案");
            Check.Equal("开，序章过场自动试播至片名", g.Items[0].ValueProvider!(), "序章完整素材的状态值");
            Check.Equal("开启，播放配音，使用模组本地录音", g.Items[1].ValueProvider!(), "只接本地录音且值文案明确");
        });

        Program.Case("D02", "画面口述与旁白独立开关；关闭只影响自己，重新注册回到默认开启", () =>
        {
            Harness.Apply();
            var g = Register();
            g.Items[1].ApplyBool!(false);
            Check.Equal(false, AudioDescriptionHandler.NarrationEnabled, "旁白关");
            Check.Equal(true, AudioDescriptionHandler.Enabled, "旁白关不影响画面口述总开关");
            Check.Equal("关闭，读屏朗读文字", g.Items[1].ValueProvider!(), "关闭值文本");
            g.Items[0].ApplyBool!(false);
            Check.Equal(false, AudioDescriptionHandler.Enabled, "画面口述可单独关");
            Check.Equal(false, AudioDescriptionHandler.NarrationEnabled, "关总开关不改旁白自己的值");
            Check.Equal(false, g.Items[0].ReadBool!(), "菜单立即读到关闭");
            g.Items[0].ApplyBool!(true);
            Check.Equal(true, AudioDescriptionHandler.Enabled, "只重开总开关");
            Check.Equal(false, AudioDescriptionHandler.NarrationEnabled, "旁白仍保持关闭");
            g.Items[1].ApplyBool!(true);
            Check.Equal(true, AudioDescriptionHandler.NarrationEnabled, "旁白可重新开启");
            g.Items[0].ApplyBool!(false);
            var rebuilt = Register();
            Check.Equal(true, AudioDescriptionHandler.Enabled, "配置重建前恢复画面口述默认开");
            Check.Equal(true, AudioDescriptionHandler.NarrationEnabled, "配置重建前恢复旁白默认开");
            Check.Equal(true, rebuilt.Items[0].ReadBool!() && rebuilt.Items[1].ReadBool!(), "缺配置时默认开启");
        });

        Program.Case("D03", "F3试听：按动作走配套样例，不占其他声道；停止后清声部，再试听可重播", () =>
        {
            Harness.Apply();
            var g = Register();
            A11yTolk.Suppressed = true; // F3打开时全局静音闸开启，试听照样应响
            var preview = DescriptionBank.LoadPreview(Program.Pack)!;
            g.Items[2].RunAction!();
            Check.Equal(1, Harness.Devices.Count, "首次试听懒建专用设备");
            Check.True(NarrationAudio.IsPlaying, "试听活跃");
            Check.Equal(0, A11yTolk.Spoken.Count, "旁白开启试听不走读屏");
            var got = Harness.DrainCurrent();
            Check.True(Math.Abs(got.Peak - preview.Clip.Peak) < 1e-6 && got.Peak > 0, "试听实际输出即配套样例预览录音");
            int cmp = Math.Min(512, preview.Clip.Samples.Length);
            for (int i = 0; i < cmp; i++) Check.Equal(preview.Clip.Samples[i], got.Samples[i], "试听样本保真 " + i);
            AudioDescriptionHandler.StopPreview();
            Check.True(!NarrationAudio.IsPlaying, "停止试听清声部");
            Check.Equal(1, Harness.Devices.Count, "停试听不重建/不误占其他设备");
            g.Items[2].RunAction!();
            Check.True(NarrationAudio.IsPlaying, "再次回车可重听同一样例");
            Check.Equal(1, Harness.Devices.Count, "复用本路设备");
            AudioDescriptionHandler.StopPreview();
            Check.True(!NarrationAudio.IsPlaying, "再次停止");
        });

        Program.Case("D04", "关闭旁白时试听改用现有读屏读对应正文；禁用口述时给说明而不播音频", () =>
        {
            Harness.Apply();
            var g = Register();
            g.Items[1].ApplyBool!(false);
            g.Items[2].RunAction!();
            Check.Equal(0, Harness.Devices.Count, "旁白关试听不启动本地音频设备");
            Check.Sequence(new[] { DescriptionBank.LoadPreview(Program.Pack)!.Text }, A11yTolk.Spoken.Select(s => s.Text), "试听文本来自preview.tsv的同一行");
            Check.True(A11yTolk.Spoken[0].Interrupt && A11yTolk.Spoken[0].BypassSuppress && A11yTolk.Spoken[0].BypassBannerHold, "只切试听一句且走临时旁路");
            A11yTolk.Spoken.Clear();
            g.Items[0].ApplyBool!(false);
            g.Items[2].RunAction!();
            Check.Sequence(new[] { "请先开启剧情口述影像" }, A11yTolk.Spoken.Select(s => s.Text), "禁用试听提示");
            Check.Equal(0, Harness.Devices.Count, "禁用试听不触发音频");
        });

        Program.Case("D05", "录音中切到文字：已播句不重播，后续句改由读屏；关旁白即清当前声部", () =>
        {
            Harness.Apply();
            var g = Register();
            var m = OpeningCases.Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            OpeningCases.TickTo(m, 0.3); OpeningCases.TickTo(m, 0.6); OpeningCases.TickTo(m, 0.9);
            Check.Equal(1, Harness.Devices.Count, "首句录音已出");
            Check.True(NarrationAudio.IsPlaying, "切模式前录音在响");
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Check.True(!NarrationAudio.IsPlaying, "关闭旁白立清本路声部");
            Check.Equal(0, A11yTolk.Spoken.Count, "切模式不重播已经念过的首句");
            foreach (int t in new[] { 1200, 1500, 1800, 2100, 2400, 2700, 3000, 3300, 3600, 3900, 4200, 4500 })
                OpeningCases.TickTo(m, t / 1000.0);
            var pro = CatalogCases.Lines("prologue-trial.tsv").Select(l => l.Split('\t')).ToList();
            Check.Sequence(new[] { pro[1][3] }, A11yTolk.Spoken.Select(s => s.Text), "下一句4380ms改由文字出口且不重复首句");
            AudioDescriptionHandler.SetNarrationEnabled(true);
            Check.Equal(0, A11yTolk.Spoken.Count - 1, "重新开旁白不回放已读文字句");
            OpeningCases.TickTo(m, 4.8); OpeningCases.TickTo(m, 5.1);
            Check.Equal(1, A11yTolk.Spoken.Count, "模式切换后既有句游标保持");
        });

        Program.Case("D06", "未安装素材：五表加载安全返回不可用，菜单明说未安装，试听不抛异常", () =>
        {
            string lab = Lab("missing");
            Harness.ModRoot = lab;
            Harness.ApplyRaw();
            Check.True(!AudioDescriptionHandler.Available && !AudioDescriptionHandler.CanPreview && !AudioDescriptionHandler.Failed, "空目录安全判为未安装");
            var g = Register();
            Check.Equal("尚未安装口述影像素材", g.Items[0].ValueProvider!(), "状态明说尚未安装");
            g.Items[2].RunAction!();
            Check.Sequence(new[] { "尚未安装口述影像素材" }, A11yTolk.Spoken.Select(s => s.Text), "试听缺素材不抛错");
            Check.Equal(0, Harness.Devices.Count, "缺素材不创建音频设备");
            Check.Equal(0, GameFrameTick.Entries.Count, "缺素材不登记任务");
        });

        Program.Case("D07", "损坏的试听录音被哈希/格式校验拒绝并标记失败，不拿坏声硬播", () =>
        {
            string lab = Lab("bad-preview");
            string dir = Path.Combine(lab, "descriptions");
            Directory.CreateDirectory(dir);
            File.Copy(Path.Combine(Program.Pack, "preview.tsv"), Path.Combine(dir, "preview.tsv"));
            string hash = CatalogCases.Lines("preview.tsv")[0].Split('\t')[0];
            byte[] bytes = File.ReadAllBytes(Path.Combine(Program.Pack, hash + ".wav"));
            bytes[^1] ^= 0x5a;
            File.WriteAllBytes(Path.Combine(dir, hash + ".wav"), bytes);
            Harness.ModRoot = lab;
            Harness.ApplyRaw();
            Check.True(AudioDescriptionHandler.Failed && !AudioDescriptionHandler.CanPreview, "损坏样本被拒绝并标记Failed");
            var g = Register();
            Check.Equal("口述影像加载失败", g.Items[0].ValueProvider!(), "失败状态对玩家可见");
            g.Items[2].RunAction!();
            Check.Sequence(new[] { "口述影像加载失败" }, A11yTolk.Spoken.Select(s => s.Text), "试听失败有清晰说明");
            Check.True(A11yLog.Warnings.Any(w => w.Contains("description:preview", StringComparison.Ordinal)), "只留限频警告不崩");
            Check.Equal(0, Harness.Devices.Count, "坏样本不进入播放设备");
        });

        Program.Case("D08", "自动句录音被篡改：后台解码失败关闭本轮、记故障、撤销任务，绝不播坏WAV", () =>
        {
            string lab = Lab("bad-chapter");
            string dir = Path.Combine(lab, "descriptions");
            Directory.CreateDirectory(dir);
            File.Copy(Path.Combine(Program.Pack, "chapters.tsv"), Path.Combine(dir, "chapters.tsv"));
            var r = ChapterCases.Row("chapters.tsv", "start", 10101201);
            byte[] bytes = File.ReadAllBytes(Path.Combine(Program.Pack, r[7] + ".wav"));
            bytes[bytes.Length - 1] ^= 0x3c;
            File.WriteAllBytes(Path.Combine(dir, r[7] + ".wav"), bytes);
            Harness.ModRoot = lab;
            Harness.ApplyRaw();
            Check.True(AudioDescriptionHandler.Available && !AudioDescriptionHandler.Failed, "目录本身可读但录音待解码验证");
            var m = ChapterCases.FixedMovie(10101201, r[2], int.Parse(r[3]));
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            System.Threading.Thread.Sleep(150);
            m.Player.Position = 10.8;
            Harness.Advance(300);
            Check.True(AudioDescriptionHandler.Failed, "坏录音触发失败态");
            Check.Equal(0, GameFrameTick.Entries.Count, "失败关闭片段并撤销任务");
            Check.Equal(0, A11yTolk.Spoken.Count, "坏录音既不播放也不假装读一句");
            Check.Equal(0, Harness.Devices.Count, "坏录音到不了输出设备");
            Check.True(A11yLog.Warnings.Any(w => w.Contains("description:chapter-position", StringComparison.Ordinal)), "记稳定故障");
        });

        Program.Case("D09", "自动句录音缺失：同样安静失败并清理，不抛给游戏帧", () =>
        {
            string lab = Lab("missing-chapter");
            string dir = Path.Combine(lab, "descriptions");
            Directory.CreateDirectory(dir);
            File.Copy(Path.Combine(Program.Pack, "chapters.tsv"), Path.Combine(dir, "chapters.tsv"));
            var r = ChapterCases.Row("chapters.tsv", "start", 10101201);
            Harness.ModRoot = lab;
            Harness.ApplyRaw();
            var m = ChapterCases.FixedMovie(10101201, r[2], int.Parse(r[3]));
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            System.Threading.Thread.Sleep(150);
            m.Player.Position = 10.8;
            Harness.Advance(300);
            Check.True(AudioDescriptionHandler.Failed, "缺录音触发失败态");
            Check.Equal(0, GameFrameTick.Entries.Count, "缺失失败后无检查任务");
            Check.Equal(0, Harness.Devices.Count, "缺录音不建输出设备");
            Check.Equal(0, A11yTolk.Spoken.Count, "不拿文件名或猜测文字代替");
        });

        Program.Case("D10", "音频设备初始化抛错：只影响本句并替补提示，释放坏设备；下一句可重新打开", () =>
        {
            Harness.Apply();
            Harness.ConfigureNextDevice = p => p.ThrowInit = true;
            var m = OpeningCases.Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            OpeningCases.TickTo(m, 0.3); OpeningCases.TickTo(m, 0.6); OpeningCases.TickTo(m, 0.9);
            Check.Equal(1, Harness.Devices.Count, "只创建过一个失败设备");
            var bad = Harness.Devices[0];
            Check.True(bad.Events.Contains("init") && bad.Events.Contains("stop") && bad.Events.Contains("dispose") && !bad.Events.Contains("play"), "初始化失败后停止并释放，不假装播放");
            Check.True(!NarrationAudio.IsPlaying, "失败不占声部");
            Check.Sequence(new[] { "口述音频无法播放" }, A11yTolk.Spoken.Select(s => s.Text), "失败有固定替补提示");
            A11yTolk.Spoken.Clear();
            foreach (int t in new[] { 1200, 1500, 1800, 2100, 2400, 2700, 3000, 3300, 3600, 3900, 4200, 4500 })
                OpeningCases.TickTo(m, t / 1000.0);
            Check.True(Harness.Devices.Count == 2, "超过重试窗口下一句重新建输出");
            Check.True(NarrationAudio.IsPlaying, "下一句正常进入新设备");
            Check.Equal(0, A11yTolk.Spoken.Count, "新一句走录音不再重复报错");
        });

        Program.Case("D11", "设备Stop/Dispose自身抛错也被隔离，卸载仍清声部/空引用且可重入Stop", () =>
        {
            Harness.Apply();
            Harness.ConfigureNextDevice = p => { p.ThrowStop = true; p.ThrowDispose = true; };
            var m = OpeningCases.Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            OpeningCases.TickTo(m, 0.3); OpeningCases.TickTo(m, 0.6); OpeningCases.TickTo(m, 0.9);
            var d = Harness.LastDevice;
            Check.True(NarrationAudio.IsPlaying, "坏设备先成功发声");
            AudioDescriptionHandler.Stop();
            Check.True(!NarrationAudio.IsPlaying, "Stop抛错也先清本路声部");
            Check.True(d.Events.Contains("stop") && d.Events.Contains("dispose"), "仍尝试停止与释放");
            int events = d.Events.Count;
            AudioDescriptionHandler.Stop();
            Check.Equal(events, d.Events.Count, "重复Stop幂等不再触碰旧设备");
            Check.Equal(0, GameFrameTick.Entries.Count, "无残留任务");
            Check.True(A11yLog.Warnings.Any(w => w.Contains("narration:stop", StringComparison.Ordinal)) &&
                A11yLog.Warnings.Any(w => w.Contains("narration:dispose", StringComparison.Ordinal)), "两类释放错误分别限频记录");
        });
    }

    private static string Lab(string name)
    {
        string root = Path.Combine(CatalogCases.HarnessRoot, "tools", "NarrationCheck", "out", "lab-" + name);
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        return root;
    }
}
