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
        Program.Case("D01", "F3本组两条稳定键顺序/名称/默认值/值文本正确，不含反馈或导出", () =>
        {
            Harness.Apply();
            var g = Register();
            Check.Sequence(new[] { "audio.description", "audio.description.narration" }, g.Items.Select(i => i.Key), "两条稳定键与相对顺序");
            Check.Sequence(new[] { "剧情口述影像", "口述影像旁白开关" }, g.Items.Select(i => i.Name), "两条中文名");
            Check.Equal(SettingKind.Bool, g.Items[0].Kind, "画面口述是独立开关");
            Check.Equal(SettingKind.Bool, g.Items[1].Kind, "旁白是独立开关");
            Check.True(g.Items.All(i => i.RunAction == null), "不注册试听动作");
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

        Program.Case("D03", "F3 浏览两个开关不播放旁白样本", () =>
        {
            Harness.Apply();
            var g = Register();
            A11yTolk.Suppressed = true;
            foreach (var item in g.Items) _ = item.ValueProvider!();
            Check.Equal(1, Harness.Devices.Count, "仅保留共享设备：浏览菜单不打开旁白音频设备");
            Check.True(!NarrationAudio.IsPlaying && Harness.LastDevice.PeakOfFrames(512) == 0, "共享设备静音");
            Check.True(!NarrationAudio.IsPlaying, "没有试听声部");
            Check.Equal(0, A11yTolk.Spoken.Count, "无额外读屏");
        });

        Program.Case("D04", "关闭旁白再切换口述开关不会触发文字试听", () =>
        {
            Harness.Apply();
            var g = Register();
            g.Items[1].ApplyBool!(false);
            g.Items[0].ApplyBool!(false);
            g.Items[0].ApplyBool!(true);
            Check.True(g.Items.All(i => i.Kind == SettingKind.Bool && i.RunAction == null), "只有两个开关");
            Check.Equal(0, A11yTolk.Spoken.Count, "不附加朗读样本");
            Check.Equal(1, Harness.Devices.Count, "仅保留共享设备：不创建音频设备");
            Check.True(!NarrationAudio.IsPlaying && Harness.LastDevice.PeakOfFrames(512) == 0, "共享设备静音");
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

        Program.Case("D06", "未安装素材：菜单明说未安装且不创建设备", () =>
        {
            string lab = Lab("missing");
            Harness.ModRoot = lab;
            Harness.ApplyRaw();
            Check.True(!AudioDescriptionHandler.Available && !AudioDescriptionHandler.Failed, "空目录安全判为未安装");
            var g = Register();
            Check.Equal("尚未安装口述影像素材", g.Items[0].ValueProvider!(), "状态明说尚未安装");
            Check.Equal("尚未安装口述影像素材", g.Items[0].VetoSetBool!(true), "缺素材不允许假开启");
            Check.Equal(1, Harness.Devices.Count, "仅保留共享设备：缺素材不创建音频设备");
            Check.True(!NarrationAudio.IsPlaying && Harness.LastDevice.PeakOfFrames(512) == 0, "共享设备静音");
            Check.Equal(0, GameFrameTick.Entries.Count, "缺素材不登记任务");
        });

        Program.Case("D07", "升级残留的损坏试听索引不会触发加载或改变菜单状态", () =>
        {
            string lab = Lab("bad-preview");
            string dir = Path.Combine(lab, "descriptions");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "preview.tsv"), "broken");
            Harness.ModRoot = lab;
            Harness.ApplyRaw();
            Check.True(!AudioDescriptionHandler.Failed && !AudioDescriptionHandler.Available, "旧试听文件不影响正式素材状态");
            var g = Register();
            Check.Equal("尚未安装口述影像素材", g.Items[0].ValueProvider!(), "只检查正式素材");
            Check.True(!A11yLog.Warnings.Any(w => w.Contains("description:preview", StringComparison.Ordinal)), "不解析旧索引");
            Check.Equal(1, Harness.Devices.Count, "仅保留共享设备：不播放");
            Check.True(!NarrationAudio.IsPlaying && Harness.LastDevice.PeakOfFrames(512) == 0, "共享设备静音");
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
            Check.Equal(1, Harness.Devices.Count, "仅保留共享设备：坏录音到不了输出设备");
            Check.True(!NarrationAudio.IsPlaying && Harness.LastDevice.PeakOfFrames(512) == 0, "共享设备静音");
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
            Check.Equal(1, Harness.Devices.Count, "仅保留共享设备：缺录音不建输出设备");
            Check.True(!NarrationAudio.IsPlaying && Harness.LastDevice.PeakOfFrames(512) == 0, "共享设备静音");
            Check.Equal(0, A11yTolk.Spoken.Count, "不拿文件名或猜测文字代替");
        });

        Program.Case("D10", "音频设备初始化抛错：只影响本句并替补提示，释放坏设备；下一句可重新打开", () =>
        {
            Harness.Apply();
            Harness.Devices.Clear();
            ResidentAudio.Start(_ => {
                if (Harness.Devices.Count < 2) Harness.ConfigureNextDevice = p => p.ThrowInit = true;
                return Harness.CreateDevice();
            });
            var m = OpeningCases.Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            OpeningCases.TickTo(m, 0.3); OpeningCases.TickTo(m, 0.6); OpeningCases.TickTo(m, 0.9);
            Check.Equal(2, Harness.Devices.Count, "主设备和兼容设备均失败，退避期间没有再次尝试");
            Check.True(Harness.Devices.All(d => d.Events.SequenceEqual(new[] { "init", "stop", "dispose" })), "两次失败均完整释放");
            var bad = Harness.Devices[0];
            Check.True(bad.Events.Contains("init") && bad.Events.Contains("stop") && bad.Events.Contains("dispose") && !bad.Events.Contains("play"), "初始化失败后停止并释放，不假装播放");
            Check.True(!NarrationAudio.IsPlaying, "失败不占声部");
            Check.Sequence(new[] { "口述音频无法播放" }, A11yTolk.Spoken.Select(s => s.Text), "失败有固定替补提示");
            A11yTolk.Spoken.Clear();
            foreach (int t in new[] { 1200, 1500, 1800, 2100, 2400, 2700, 3000, 3300, 3600, 3900, 4200, 4500 })
                OpeningCases.TickTo(m, t / 1000.0);
            Check.True(Harness.Devices.Count == 3, "超过重试窗口下一句重新建输出");
            Check.True(NarrationAudio.IsPlaying, "下一句正常进入新设备");
            Check.Equal(0, A11yTolk.Spoken.Count, "新一句走录音不再重复报错");
        });

        Program.Case("D11", "设备Stop/Dispose自身抛错也被隔离，卸载仍清声部/空引用且可重入Stop", () =>
        {
            Harness.Apply();
            Harness.LastDevice.ThrowStop = Harness.LastDevice.ThrowDispose = true;
            var m = OpeningCases.Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            OpeningCases.TickTo(m, 0.3); OpeningCases.TickTo(m, 0.6); OpeningCases.TickTo(m, 0.9);
            var d = Harness.LastDevice;
            Check.True(NarrationAudio.IsPlaying, "坏设备先成功发声");
            AudioDescriptionHandler.Stop();
            ResidentAudio.Stop();
            Check.True(!NarrationAudio.IsPlaying, "Stop抛错也先清本路声部");
            Check.True(d.Events.Contains("stop") && d.Events.Contains("dispose"), "仍尝试停止与释放");
            int events = d.Events.Count;
            AudioDescriptionHandler.Stop();
            ResidentAudio.Stop();
            Check.Equal(events, d.Events.Count, "重复Stop幂等不再触碰旧设备");
            Check.Equal(0, GameFrameTick.Entries.Count, "无残留任务");
            Check.True(A11yLog.Warnings.Any(w => w.Contains("audio:stop", StringComparison.Ordinal)) &&
                A11yLog.Warnings.Any(w => w.Contains("audio:dispose", StringComparison.Ordinal)), "两类释放错误分别限频记录");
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
