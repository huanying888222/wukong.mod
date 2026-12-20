using System.Diagnostics;
using System.Text.Json;

namespace WkAccess.A11y;

public sealed class ScenarioFailure : Exception
{
    public ScenarioFailure(string message) : base(message) { }
}

public static class ScenarioCatalog
{
    const string A = "甲号，获得灵蕴";
    const string B = "乙号，等级提升";
    const string C = "丙号，获得材料";
    const string D = "丁号，开启宝箱";
    const string E = "戊号，获得精魄";

    static MessageSpec M(int index, string text, string role, int count = 1, string channel = "Any")
        => new() { Index = index, Text = text, Role = role, ExpectedCount = count, ExpectedChannel = channel };

    public static readonly IReadOnlyList<ScenarioSpec> All = new List<ScenarioSpec>
    {
        new()
        {
            Id = "N01",
            Title = "连续十句话正常排队",
            Messages = new List<MessageSpec>
            {
                M(1, "一号，获得灵蕴", "Normal", 1, "Direct"),
                M(2, "二号，等级提升", "Normal", 1, "Direct"),
                M(3, "三号，获得材料", "Normal", 1, "Direct"),
                M(4, "四号，开启宝箱", "Normal", 1, "Direct"),
                M(5, "五号，获得精魄", "Normal", 1, "Direct"),
                M(6, "六号，拾取丹药", "Normal", 1, "Direct"),
                M(7, "七号，发现宝箱", "Normal", 1, "Direct"),
                M(8, "八号，获得装备", "Normal", 1, "Direct"),
                M(9, "九号，获得灵光点", "Normal", 1, "Direct"),
                M(10, "十号，获得成就", "Normal", 1, "Direct"),
            },
        },
        new()
        {
            Id = "N02",
            Title = "没有NVDA直连时走备用通道",
            Messages = new List<MessageSpec>
            {
                M(1, "无直连一，获得灵蕴", "Normal", 1, "Tolk"),
                M(2, "无直连二，等级提升", "Normal", 1, "Tolk"),
                M(3, "无直连三，获得材料", "Normal", 1, "Tolk"),
            },
        },
        new()
        {
            Id = "N03",
            Title = "相同内容连续播报，防止错误去重",
            Messages = new List<MessageSpec>
            {
                M(1, "获得灵蕴", "Normal", 1, "Direct"),
                M(2, "获得灵蕴", "Normal", 1, "Direct"),
                M(3, "等级提升", "Normal", 1, "Direct"),
            },
        },
        new()
        {
            Id = "I01",
            Title = "玩家主动打断，不重复补播",
            Messages = new List<MessageSpec>
            {
                M(1, A, "InterruptedCurrent", 0, "Direct"),
                M(2, B, "Normal", 1, "Direct"),
                M(3, C, "Normal", 1, "Direct"),
            },
            ActiveQueryText = "主动查询",
        },
        new()
        {
            Id = "F01",
            Title = "直连故障导致当前句丢失",
            Messages = new List<MessageSpec>
            {
                M(1, A, "Previous", 1, "Direct"),
                M(2, B, "Current", 1, "Any"),
                M(3, C, "Queued1", 1, "Tolk"),
                M(4, D, "Queued2", 1, "Tolk"),
            },
        },
        new()
        {
            Id = "R01",
            Title = "直连停用后继续正常播报",
            Messages = new List<MessageSpec>
            {
                M(1, E, "AfterDegrade", 1, "Tolk"),
            },
        },
        new()
        {
            Id = "F02",
            Title = "开口前被取消，备用通道接手",
            Messages = new List<MessageSpec>
            {
                M(1, A, "CancelledTolk", 1, "Tolk"),
                M(2, B, "Normal", 1, "Direct"),
            },
        },
        new()
        {
            Id = "R02",
            Title = "新会话重新恢复直连",
            Messages = new List<MessageSpec>
            {
                M(1, "新会话一，获得灵蕴", "Normal", 1, "Direct"),
                M(2, "新会话二，等级提升", "Normal", 1, "Direct"),
            },
        },
    };

    static readonly Dictionary<string, ScenarioSpec> ById =
        All.ToDictionary(s => s.Id, StringComparer.Ordinal);

    public static readonly IReadOnlyList<ChildJob> Jobs = new List<ChildJob>
    {
        new() { Key = "N01", Title = "N01", Scenarios = new() { "N01" } },
        new() { Key = "N02", Title = "N02", Scenarios = new() { "N02" } },
        new() { Key = "N03", Title = "N03", Scenarios = new() { "N03" } },
        new() { Key = "I01", Title = "I01", Scenarios = new() { "I01" } },
        new() { Key = "F01R01", Title = "F01 + R01", Scenarios = new() { "F01", "R01" } },
        new() { Key = "F02", Title = "F02", Scenarios = new() { "F02" } },
        new() { Key = "R02", Title = "R02", Scenarios = new() { "R02" } },
    };

    static readonly Dictionary<string, ChildJob> JobsByKey =
        Jobs.ToDictionary(j => j.Key, StringComparer.Ordinal);

    public static ScenarioSpec Get(string id) => ById[id];

    public static ChildJob GetJob(string key) => JobsByKey[key];

    public static bool HasJob(string key) => JobsByKey.ContainsKey(key);
}

public static class ScenarioRunner
{
    static Recorder Rec => Sim.Recorder!;

    static bool HasEvent(string scenario, string kind, Func<EventRecord, bool>? predicate = null)
        => Rec.Snapshot().Any(e => e.Scenario == scenario && e.Kind == kind && (predicate == null || predicate(e)));

    static EventRecord? FirstEvent(string scenario, string kind, Func<EventRecord, bool>? predicate = null)
        => Rec.Snapshot().FirstOrDefault(e => e.Scenario == scenario && e.Kind == kind && (predicate == null || predicate(e)));

    static void CheckErrors()
    {
        if (Sim.HasError) throw new ScenarioFailure("替身或回调报告错误：" + Sim.LastError);
        if (Rec.WriteError.Length > 0) throw new ScenarioFailure("事件写入失败：" + Rec.WriteError);
    }

    static void WaitFor(string scenario, Func<bool> condition, int timeoutMs, string what)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            CheckErrors();
            if (condition()) return;
            FThreading.PumpAll();
            CheckErrors();
            if (condition()) return;
            int remaining = timeoutMs - (int)sw.ElapsedMilliseconds;
            if (remaining <= 0) throw new ScenarioFailure($"等待超时（{timeoutMs}ms）：{what}");
            Rec.WaitForChange(remaining);
        }
    }

    static void Submit(MessageSpec message, string scenario)
    {
        Sim.Record("submit", inputIndex: message.Index, text: message.Text,
                   channel: "PassiveSpeech.Announce", role: message.Role);
        PassiveSpeech.Announce(message.Text);
    }

    static void StartDirectProbe(string scenario)
    {
        Sim.NvdaAvailable = true;
        PassiveSpeech.EnsureDirectProbe();
        WaitFor(scenario, () => HasEvent(scenario, "probe-result", e => e.Result == "on"),
                5000, "等待直连探测成功");
    }

    static void WaitForIdleAfter(string scenario, int afterSeq, string what)
    {
        WaitFor(scenario, () => HasEvent(scenario, "idle", e => e.Seq > afterSeq), 5000, what);
        while (FThreading.PumpOne()) { }
    }

    static void RecordState()
    {
        Sim.Record("state", channel: "Test",
                   detail: $"DirectOn={Sim.DirectOn};IsSpeaking={PassiveSpeech.IsSpeaking};PendingGameCallbacks={FThreading.PendingCount}");
    }

    static DirectReply Marked(int attempts = 1)
        => new() { Result = NvdaDirect.SpeakResult.Marked, Attempts = attempts };

    static DirectReply NoMark(int attempts = 1)
        => new() { Result = NvdaDirect.SpeakResult.NoMark, Attempts = attempts };

    static DirectReply Cancelled(int errorCode, int attempts)
        => new() { Result = NvdaDirect.SpeakResult.Cancelled, ErrorCode = errorCode, Attempts = attempts };

    static DirectReply Failed(int errorCode, int attempts)
        => new() { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = errorCode, Attempts = attempts };

    public static int RunChild(string childKey, string resultPath, string eventsPath)
    {
        var job = ScenarioCatalog.GetJob(childKey);
        var recorder = new Recorder();
        recorder.Init(eventsPath);
        Sim.Recorder = recorder;
        Sim.ResetAllForChild();
        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
        Sim.TolkRole = "passive";
        A11yTolk.Suppressed = false;

        Action idleHandler = () =>
        {
            try
            {
                Sim.Record("idle", detail: $"IsSpeaking={PassiveSpeech.IsSpeaking}");
            }
            catch (Exception e)
            {
                Sim.Fail($"空闲回调异常：{e.GetType().Name}: {e.Message}");
            }
        };
        PassiveSpeech.OnIdle += idleHandler;

        bool completed = true;
        string error = "";
        try
        {
            foreach (string scenarioId in job.Scenarios)
            {
                var spec = ScenarioCatalog.Get(scenarioId);
                recorder.CurrentScenario = scenarioId;
                Sim.ResetForScenario(spec);
                Sim.Record("scenario-start", detail: spec.Title);
                RunPhaseBody(scenarioId, spec);
                CheckErrors();
                Sim.Record("scenario-end", detail: "完成");
            }
        }
        catch (Exception e)
        {
            completed = false;
            error = e.GetType().Name + ": " + e.Message;
            try { Sim.Record("error", channel: "Test", detail: error); } catch { }
        }
        finally
        {
            try { PassiveSpeech.OnIdle -= idleHandler; } catch { }
            Sim.ReleaseAllGates();
            try { PassiveSpeech.Stop(); } catch { }
            try
            {
                FThreading.PumpAll();
                recorder.Flush();
                CheckErrors();
            }
            catch (Exception e)
            {
                if (completed) error = e.Message;
                completed = false;
            }
        }

        try
        {
            var dto = new ChildResultDto
            {
                Child = childKey,
                EventCount = recorder.Snapshot().Count,
                Completed = completed,
                Error = error,
                Scenarios = new List<string>(job.Scenarios),
            };
            using var output = RepoLayout.CreateOutput(resultPath);
            JsonSerializer.Serialize(output, dto, JsonDefaults.Options);
        }
        catch (Exception e)
        {
            try { Console.Error.WriteLine("写子进程结果失败：" + e.Message); } catch { }
            return 4;
        }
        return completed ? 0 : 4;
    }

    static void RunPhaseBody(string scenarioId, ScenarioSpec spec)
    {
        switch (scenarioId)
        {
            case "N01": RunDirectBatch(scenarioId, spec); break;
            case "N02": RunN02(scenarioId, spec); break;
            case "N03": RunDirectBatch(scenarioId, spec); break;
            case "I01": RunI01(scenarioId, spec); break;
            case "F01": RunF01(scenarioId, spec); break;
            case "R01": RunR01(scenarioId, spec); break;
            case "F02": RunF02(scenarioId, spec); break;
            case "R02": RunDirectBatch(scenarioId, spec); break;
            default: throw new ScenarioFailure("没有为场景配置执行脚本：" + scenarioId);
        }
    }

    // 先阻塞首句，保证只有整批处理完才有空闲通知。缺句也要进入核对，不能等到凑齐正确答案。
    static void RunDirectBatch(string id, ScenarioSpec spec)
    {
        var messages = spec.Messages;
        var firstGate = Sim.NewGate();
        Sim.DirectHandler = req =>
        {
            if (req.InputIndex == messages[0].Index)
            {
                if (!firstGate.Wait(5000)) throw new TimeoutException($"{id} 第一句放行信号超时");
                return Marked();
            }
            return Marked();
        };

        StartDirectProbe(id);
        Submit(messages[0], id);
        WaitFor(id, () => HasEvent(id, "direct-enter", e => e.InputIndex == messages[0].Index),
                5000, "第一句进入直连");
        for (int i = 1; i < messages.Count; i++) Submit(messages[i], id);
        Sim.Record("marker", detail: "release-first");
        int release = Rec.Snapshot().Last().Seq;
        firstGate.Set();
        WaitForIdleAfter(id, release, id + " 整批空闲回调");
        RecordState();
    }

    static void RunN02(string id, ScenarioSpec spec)
    {
        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
        Sim.DirectHandler = _ => Marked();
        Sim.TolkRole = "passive";
        foreach (var message in spec.Messages) Submit(message, id);
        // 此分支的 Announce 直接调用 Tolk，返回时同步输出已经结束。
        FThreading.PumpAll();
        RecordState();
    }

    static void RunI01(string id, ScenarioSpec spec)
    {
        var a = spec.FindByRole("InterruptedCurrent")
                ?? throw new ScenarioFailure("I01 缺少被主动打断的当前句");
        var aGate = Sim.NewGate();
        Sim.DirectHandler = req =>
        {
            if (req.InputIndex == a.Index)
            {
                if (!aGate.Wait(5000)) throw new TimeoutException("I01 当前句放行信号超时");
                return NoMark();
            }
            return Marked();
        };
        Sim.TolkRole = "passive";

        StartDirectProbe(id);
        Submit(a, id);
        WaitFor(id, () => HasEvent(id, "direct-enter", e => e.InputIndex == a.Index),
                5000, "A 进入直连");
        foreach (var message in spec.Messages.Where(m => m.Index != a.Index))
            Submit(message, id);

        Sim.TolkRole = "active";
        try
        {
            Sim.Record("marker", detail: "active-query");
            A11yTolk.Speak(spec.ActiveQueryText, interrupt: true);
        }
        finally
        {
            Sim.TolkRole = "passive";
        }
        WaitFor(id, () => HasEvent(id, "tolk-receive", e => e.Role == "active"),
                5000, "主动查询交给 Tolk");
        WaitFor(id, () => HasEvent(id, "active-notify", e => e.Text == spec.ActiveQueryText),
                5000, "主动查询通知正式 NotifyActiveInterrupt");

        Sim.Record("marker", detail: "release-A");
        aGate.Set();
        WaitFor(id, () => HasEvent(id, "direct-result",
                                   e => e.InputIndex == a.Index && e.Result == "NoMark"),
                5000, "A 返回 NoMark");
        WaitForIdleAfter(id, FirstEvent(id, "direct-result", e => e.InputIndex == a.Index)!.Seq,
                         "I01 空闲回调");
        RecordState();
    }

    static void RunF01(string id, ScenarioSpec spec)
    {
        var a = spec.FindByRole("Previous") ?? throw new ScenarioFailure("F01 缺少 A");
        var b = spec.FindByRole("Current") ?? throw new ScenarioFailure("F01 缺少 B");
        var aGate = Sim.NewGate();
        var bGate = Sim.NewGate();
        Sim.DirectHandler = req =>
        {
            if (req.Role == "Previous")
            {
                if (!aGate.Wait(5000)) throw new TimeoutException("F01 A 放行信号超时");
                return Marked();
            }
            if (req.Role == "Current")
            {
                if (!bGate.Wait(5000)) throw new TimeoutException("F01 B 放行信号超时");
                return Failed(1717, 1);
            }
            return Marked();
        };
        Sim.TolkRole = "passive";

        StartDirectProbe(id);
        Submit(a, id);
        WaitFor(id, () => HasEvent(id, "direct-enter", e => e.InputIndex == a.Index),
                5000, "A 进入直连");
        Submit(b, id);
        Sim.Record("marker", detail: "release-A");
        aGate.Set();
        WaitFor(id, () => HasEvent(id, "direct-result",
                                   e => e.InputIndex == a.Index && e.Result == "Marked"),
                5000, "A 返回 Marked");
        WaitFor(id, () => HasEvent(id, "direct-enter", e => e.InputIndex == b.Index),
                5000, "B 已被取出并进入直连");

        foreach (var message in spec.Messages.Where(m => m.Index != a.Index && m.Index != b.Index))
            Submit(message, id);

        Sim.Record("marker", detail: "release-B-fail");
        bGate.Set();
        int bResultSeq = 0;
        WaitFor(id, () =>
        {
            var failed = FirstEvent(id, "direct-result",
                                    e => e.InputIndex == b.Index && e.Result == "Failed");
            if (failed == null) return false;
            bResultSeq = failed.Seq;
            return true;
        }, 5000, "B 返回 Failed 1717");
        WaitForIdleAfter(id, bResultSeq, "降级后的空闲回调");
        RecordState();
    }

    static void RunR01(string id, ScenarioSpec spec)
    {
        if (PassiveSpeech.IsSpeaking)
            throw new ScenarioFailure("F01 后通道未空闲，不能提交 R01 的 E");
        if (FThreading.PendingCount != 0)
            throw new ScenarioFailure("F01 后游戏线程回调队列未排空，不能提交 R01 的 E");
        Sim.DirectHandler = _ => Marked();
        Sim.TolkRole = "passive";
        RecordState();
        Sim.Record("marker", detail: "r01-start");
        foreach (var message in spec.Messages) Submit(message, id);
        FThreading.PumpAll();
        RecordState();
    }

    static void RunF02(string id, ScenarioSpec spec)
    {
        var a = spec.FindByRole("CancelledTolk") ?? throw new ScenarioFailure("F02 缺少 A");
        var b = spec.FindByRole("Normal") ?? throw new ScenarioFailure("F02 缺少 B");
        Sim.DirectHandler = req =>
        {
            if (req.InputIndex == a.Index) return Cancelled(1223, 3);
            return Marked();
        };
        Sim.TolkRole = "passive";

        StartDirectProbe(id);
        Submit(a, id);
        WaitForIdleAfter(id, FirstEvent(id, "submit")!.Seq, "F02 第一轮空闲回调");
        // 必须先确认 A 已转交，才能按场景要求提交 B。若 A 丢失，交给 Checker 报错。
        if (HasEvent(id, "tolk-receive", e => e.Role == "passive" && e.Text == a.Text))
        {
            Sim.Record("marker", detail: "after-A-tolk");
            Submit(b, id);
            WaitForIdleAfter(id, FirstEvent(id, "submit", e => e.InputIndex == b.Index)!.Seq,
                             "F02 第二轮空闲回调");
        }
        RecordState();
    }
}
