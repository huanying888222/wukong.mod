namespace WkAccess.NavMenuCheck;

/// <summary>
/// F2 浏览记忆专项用例的步骤构造器。只把每个动作交给既有 ScenarioContext，
/// 所有断言仍观察真实 NavMenu 状态、真实菜单入口和录制到的播报/调用。
/// </summary>
internal sealed class StoryCaseBuilder
{
    sealed class Entry
    {
        public string Name = "";
        public Action<ScenarioContext> Invoke = _ => { };
    }

    readonly string _id;
    readonly string _title;
    readonly StoryData.StoryChapter? _initialChapter;
    readonly List<Entry> _steps = new();

    public StoryCaseBuilder(string id, string title, StoryData.StoryChapter? initialChapter)
    {
        _id = id;
        _title = title;
        _initialChapter = initialChapter;
    }

    public StoryCaseBuilder Step(string name, string operation, Action action, Action<StepRecord>? assert = null)
    {
        _steps.Add(new Entry { Name = name, Invoke = ctx => ctx.Step(name, operation, action, assert) });
        return this;
    }

    public StoryCaseBuilder StepResult<T>(string name, string operation, Func<T> action,
        Action<StepRecord>? assert = null)
    {
        _steps.Add(new Entry { Name = name, Invoke = ctx => ctx.StepResult(name, operation, action, assert) });
        return this;
    }

    public ScenarioSpec Build()
    {
        var plan = new[] { "init" }.Concat(_steps.Select(s => s.Name)).ToArray();
        var snapshot = _steps.ToArray();
        return new ScenarioSpec
        {
            Id = _id,
            Title = _title,
            Plan = plan,
            Body = ctx =>
            {
                // 场景清单在父进程静态构建；子进程真正执行前重新认领本场景的初始数据与角色，
                // 不能用最后一个场景遗留的全局测试替身状态。
                H.Player(0, 0, 0);
                if (_initialChapter != null) StoryFixture.Use(_initialChapter);
                H.Init(ctx);
                foreach (var step in snapshot) step.Invoke(ctx);
            },
        };
    }
}

/// <summary>合成章节/线路/站点；与旧专项一样仅模拟游戏数据，所有行为由正式菜单入口执行。</summary>
internal static class StoryFixture
{
    static int _lineSerial;
    static StoryData.StoryChapter? _pendingChapter;

    public static StoryData.StoryLine MakeLine(string name, string stationPrefix, string labelPrefix,
        int count, float firstX = 1000f, float stepX = 1000f, bool resolve = true)
    {
        var stations = new StoryData.StoryStation[count];
        for (int i = 0; i < count; i++)
        {
            float x = firstX + i * stepX;
            int serial = System.Threading.Interlocked.Increment(ref _lineSerial);
            var st = H.Station($"{stationPrefix}{i + 1}", $"{labelPrefix}@{serial}#{i}", pos: new FVector(x, 0, 0));
            if (resolve) H.Resolve(st, x, 0, 0);
            stations[i] = st;
        }
        return H.Line(name, stations);
    }

    public static StoryData.StoryChapter Chapter(int id, string name, params StoryData.StoryLine[] lines)
        => new()
        {
            ChapterId = id,
            Name = name,
            Lines = lines.ToList(),
        };

    public static void Use(StoryData.StoryChapter chapter)
    {
        NavTestState.Chapter = chapter;
        NavTestState.CurrentChapter = chapter.ChapterId;
        _pendingChapter = chapter;
    }

    /// <summary>场景工厂接着 Case(...) 把初始章节交给子进程 Body 重放；避免父进程静态构建清单时相互覆盖。</summary>
    public static StoryData.StoryChapter? TakePendingChapter()
    {
        var chapter = _pendingChapter;
        _pendingChapter = null;
        return chapter;
    }

    /// <summary>示例用的三线路章：主线10站、支线一5站、支线二3站，站距按 10m 递增，方便核对播报距离。</summary>
    public static StoryData.StoryChapter Standard(int id, string name, int main = 10, int side1 = 5, int side2 = 3)
        => Chapter(id, name,
            MakeLine("主线", "主线站", $"c{id}l0", main),
            MakeLine("支线一", "支线一站", $"c{id}l1", side1),
            MakeLine("支线二", "支线二站", $"c{id}l2", side2));
}

/// <summary>专项断言：记忆观察/无副作用/按目标站向下浏览。</summary>
internal static class StoryCheck
{
    public static void LineIs(StepRecord r, int chapter, int expected)
    {
        int? actual = StateProbe.LineAt(r.StateAfter, chapter);
        if (actual != expected)
            throw new CaseFailureException($"第{chapter}章线路记忆：期望 {expected}，实际 {(actual.HasValue ? actual.Value.ToString() : "<无>")}");
    }

    public static void StationIs(StepRecord r, int chapter, int line, int expected)
    {
        int? actual = StateProbe.StationAt(r.StateAfter, chapter, line);
        if (actual != expected)
            throw new CaseFailureException($"第{chapter}章线路{line + 1}站点记忆：期望 {expected}，实际 {(actual.HasValue ? actual.Value.ToString() : "<无>")}");
    }

    public static void LineIsAbsent(StepRecord r, int chapter)
    {
        int? actual = StateProbe.LineAt(r.StateAfter, chapter);
        if (actual.HasValue)
            throw new CaseFailureException($"第{chapter}章不应有线路记忆，实际 {actual.Value}");
    }

    public static void NoStation(StepRecord r, int chapter, int line)
    {
        int? actual = StateProbe.StationAt(r.StateAfter, chapter, line);
        if (actual.HasValue)
            throw new CaseFailureException($"第{chapter}章线路{line + 1}不应有站点记忆，实际 {actual.Value}");
    }

    public static string MemoryText(StateSnapshot s)
    {
        string lines = string.Join(",", s.LineMemory.Select(e => $"{e.Chapter}:{e.Line}"));
        string stations = string.Join(",", s.StationMemory.Select(e => $"{e.Chapter}/{e.Line}:{e.Station}"));
        return "L[" + lines + "] S[" + stations + "]";
    }

    public static void MemoryUnchanged(StepRecord r)
    {
        string before = MemoryText(r.StateBefore);
        string after = MemoryText(r.StateAfter);
        if (!string.Equals(before, after, StringComparison.Ordinal))
            throw new CaseFailureException($"记忆不应改变：前 {before}，后 {after}");
    }

    /// <summary>纯浏览/恢复不允许引起锁定、寻路、导航、传送、镜头、近距声或窗口登记。</summary>
    public static void Quiet(StepRecord r)
    {
        if (r.NewRouteCalls.Count != 0)
            throw new CaseFailureException("纯浏览/恢复不得调用导航：" + string.Join(", ", r.NewRouteCalls.Select(c => c.Kind)));
        if (r.NewTeleportCalls.Count != 0)
            throw new CaseFailureException("纯浏览/恢复不得调用传送：" + string.Join(", ", r.NewTeleportCalls.Select(c => c.Kind)));
        if (r.NewLogs.Any(l => l.Text.Contains("[NavMenu] 锁定剧情", StringComparison.Ordinal)))
            throw new CaseFailureException("纯浏览/恢复不得进入 LockStationCore 成功锁定路径");
        var side = r.NewGenericCalls.Where(c =>
            c.Kind.StartsWith("CameraTurnKeys.", StringComparison.Ordinal) ||
            c.Kind.StartsWith("SpatialBeep.", StringComparison.Ordinal) ||
            c.Kind == "GameFrameTick.RegisterWindow").Select(c => c.Kind).ToArray();
        if (side.Length != 0)
            throw new CaseFailureException("纯浏览/恢复不得改变镜头、播放提示音或登记窗口：" + string.Join(", ", side));
    }

    public static void NoSpeeches(StepRecord r) => H.NoSpeech(r);

    public static void MemoryHintNone(StepRecord r)
    {
        string[] forbidden =
        {
            "已恢复", "正在恢复", "恢复上次", "上次浏览", "上次位置", "已记住", "已保存",
            "浏览记录", "记忆", "已记住当前位置", "恢复位置",
        };
        foreach (var speech in r.NewSpeeches)
            foreach (var word in forbidden)
                if (speech.Contains(word, StringComparison.Ordinal))
                    throw new CaseFailureException($"不得增加记忆提示“{word}”，实际播报：{speech}");
    }

    /// <summary>标准合成站的向下浏览：从 from 的下一个站翻到 to（含），每步核对原格式播报与零副作用。</summary>
    public static void BrowseDown(StoryCaseBuilder b, string label, string stationPrefix, int from, int to,
        int? chapter = null, int? lineIndex = null)
    {
        for (int station = from + 1; station <= to; station++)
        {
            int captured = station;
            b.Step($"{label}-down-{captured}", $"向下浏览{stationPrefix}到第{captured}站", () => NavMenu.OnDown(), r =>
            {
                H.Speech(r, $"{captured}、{stationPrefix}{captured}，{captured * 10}米");
                Quiet(r);
                if (chapter.HasValue && lineIndex.HasValue)
                {
                    LineIs(r, chapter.Value, lineIndex.Value);
                    StationIs(r, chapter.Value, lineIndex.Value, captured - 1);
                }
            });
        }
    }

    public static void BrowseDownStep(StoryCaseBuilder b, string name, string operation, string stationPrefix,
        int station, int chapter, int lineIndex, int expectedStationIndex)
    {
        int captured = station;
        b.Step(name, operation, () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, $"{captured}、{stationPrefix}{captured}，{captured * 10}米");
            Quiet(r);
            LineIs(r, chapter, lineIndex);
            StationIs(r, chapter, lineIndex, expectedStationIndex);
        });
    }
}
