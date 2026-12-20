using System.Diagnostics;
using System.Reflection;

namespace WkAccess.A11y;

/// <summary>判断逻辑的表格自测。人工构造的事件只用于测试判断逻辑，不代替正式源码运行结果。</summary>
public static class SelfTests
{
    const string KnownId = "PS-DIRECT-CURRENT-LOST";

    sealed class EvBuilder
    {
        public readonly string Scenario;
        public readonly List<EventRecord> Events = new();
        int _seq;

        public EvBuilder(string scenario)
        {
            Scenario = scenario;
            Add("scenario-start");
        }

        public EventRecord Add(string kind, int inputIndex = 0, string text = "", string channel = "",
                               string result = "", int errorCode = 0, int attempts = 0,
                               bool interrupt = false, bool interrupted = false,
                               string role = "", string detail = "")
        {
            _seq++;
            var ev = new EventRecord
            {
                Seq = _seq,
                Scenario = Scenario,
                Kind = kind,
                InputIndex = inputIndex,
                Text = text,
                Channel = channel,
                Result = result,
                ErrorCode = errorCode,
                Attempts = attempts,
                Interrupt = interrupt,
                Interrupted = interrupted,
                Role = role,
                Detail = detail,
            };
            Events.Add(ev);
            return ev;
        }

        public void End() => Add("scenario-end");
    }

    public static int Run(RepoLayout layout, List<KnownIssueDef> known, TextWriter output)
    {
        int passed = 0, failed = 0;
        void Test(string name, Func<(bool ok, string detail)> body)
        {
            bool ok;
            string detail;
            try { (ok, detail) = body(); }
            catch (Exception e)
            {
                ok = false;
                detail = "异常：" + e.GetType().Name + ": " + e.Message;
            }
            if (ok)
            {
                passed++;
                string actual = string.IsNullOrWhiteSpace(detail) ? "自测通过" : detail;
                output.WriteLine("通过：" + name + "。实测：" + actual);
            }
            else
            {
                failed++;
                output.WriteLine("未通过：" + name + "：" + detail);
            }
        }

        output.WriteLine("SpeechCheck 判断逻辑自测");

        Test("正常序列按原序完整核对", () =>
        {
            var spec = Generic("SYN-NORMAL", ("一", "Normal", 1, "Any"), ("二", "Normal", 1, "Any"),
                               ("三", "Normal", 1, "Any"), ("四", "Normal", 1, "Any"));
            var b = new EvBuilder(spec.Id);
            foreach (var m in spec.Messages) AddDirect(b, m, "Marked");
            b.End();
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 0 && r.New.Count == 0 && r.Known.Count == 0
                    && r.Delivery.Actual.Count == 4, Summary(r));
        });

        Test("完全重复的文本两次都保留", () =>
        {
            var spec = Generic("SYN-REPEAT", ("获得灵蕴", "Normal", 1, "Any"),
                               ("获得灵蕴", "Normal", 1, "Any"), ("等级提升", "Normal", 1, "Any"));
            var b = new EvBuilder(spec.Id);
            foreach (var m in spec.Messages) AddDirect(b, m, "Marked");
            b.End();
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 0 && r.New.Count == 0
                    && r.Delivery.Actual.Count(d => d.Text == "获得灵蕴") == 2, Summary(r));
        });

        Test("合并输出按预先声明的消息精确拆分", () =>
        {
            var spec = Generic("SYN-MERGED", ("丙号，获得材料", "Normal", 1, "Any"),
                               ("丁号，开启宝箱", "Normal", 1, "Any"));
            var b = new EvBuilder(spec.Id);
            AddTolk(b, "丙号，获得材料。丁号，开启宝箱");
            b.End();
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 0 && r.New.Count == 0 && r.Delivery.Actual.Count == 2
                    && r.Delivery.Actual[0].Text == "丙号，获得材料"
                    && r.Delivery.Actual[1].Text == "丁号，开启宝箱", Summary(r));
        });

        Test("正文原有句号不被误当成新消息", () =>
        {
            var merged = Generic("SYN-PERIOD-MERGED", ("甲。乙", "Normal", 1, "Any"),
                                 ("丙。丁", "Normal", 1, "Any"));
            var b1 = new EvBuilder(merged.Id);
            AddTolk(b1, "甲。乙。丙。丁");
            b1.End();
            var r1 = Checker.Check(merged, b1.Events, known);

            var single = Generic("SYN-PERIOD-SINGLE", ("甲。乙", "Normal", 1, "Any"));
            var b2 = new EvBuilder(single.Id);
            AddTolk(b2, "甲。乙");
            b2.End();
            var r2 = Checker.Check(single, b2.Events, known);
            return (r1.ExitCode == 0 && r1.Delivery.Actual.Count == 2
                    && r1.Delivery.Actual[0].Text == "甲。乙"
                    && r1.Delivery.Actual[1].Text == "丙。丁"
                    && r2.ExitCode == 0 && r2.Delivery.Actual.Count == 1, Summary(r1) + "；" + Summary(r2));
        });

        Test("只入队但未执行的Tolk回调不算送达", () =>
        {
            var spec = ScenarioCatalog.Get("N02");
            var b = new EvBuilder("N02");
            AddTolk(b, spec.Messages[0].Text);
            AddTolk(b, spec.Messages[1].Text);
            b.Add("game-queued", channel: "GameThread", detail: "只入队，未执行");
            b.End();
            var r = Checker.Check(spec, b.Events, known);
            bool missingC = r.Delivery.Missing.Any(m => m.Spec.Index == 3);
            return (r.ExitCode == 3 && r.Delivery.Actual.Count == 2 && missingC, Summary(r));
        });

        Test("固定相同场景重复判断结论一致", () =>
        {
            var spec = ScenarioCatalog.Get("F01");
            var b = BuildF01Known(spec);
            var r1 = Checker.Check(spec, b.Events, known);
            var r2 = Checker.Check(spec, b.Events, known);
            bool same = r1.ExitCode == r2.ExitCode
                && r1.Known.Select(k => k.KnownId).SequenceEqual(r2.Known.Select(k => k.KnownId))
                && r1.New.Select(k => k.Category).SequenceEqual(r2.New.Select(k => k.Category));
            return (same && r1.ExitCode == 2, Summary(r1));
        });

        Test("仅当前句直连失败未送达判为已知", () =>
        {
            var spec = ScenarioCatalog.Get("F01");
            var b = BuildF01Known(spec);
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 2 && r.New.Count == 0
                    && r.Known.Count == 1 && r.Known[0].KnownId == KnownId
                    && r.Known[0].Category == "Missing" && r.Known[0].Role == "Current", Summary(r));
        });

        Test("当前句经Tolk送达后场景健康", () =>
        {
            var spec = ScenarioCatalog.Get("F01");
            var b = BuildF01HealthyB(spec);
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 0 && r.Known.Count == 0 && r.New.Count == 0
                    && r.Delivery.Actual.Count == 4, Summary(r));
        });

        Test("当前句重复送达判新增", () =>
        {
            var spec = ScenarioCatalog.Get("F01");
            var b = BuildF01BDuplicate(spec);
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 3 && r.Known.Count == 0
                    && r.New.Any(i => i.Category == "Duplicate" && i.Role == "Current"), Summary(r));
        });

        Test("更换中文内容后判定不依赖示例文字", () =>
        {
            var spec = ScenarioCatalog.Get("F01").CloneWithTexts(
                new[] { "阿尔法，获得灵蕴", "贝塔，等级提升", "伽马，获得材料", "德尔塔，开启宝箱" });
            var b = BuildF01Known(spec);
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 2 && r.Known.Count == 1 && r.Known[0].KnownId == KnownId
                    && r.New.Count == 0, Summary(r));
        });

        Test("当前句已知漏送同时另一消息重复", () =>
        {
            var spec = ScenarioCatalog.Get("F01");
            var b = BuildF01CReplay(spec);
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 3 && r.Known.Count == 1 && r.Known[0].KnownId == KnownId
                    && r.New.Any(i => i.Category == "Duplicate"),
                    Summary(r));
        });

        Test("当前句已知漏送同时另一消息丢失", () =>
        {
            var spec = ScenarioCatalog.Get("F01");
            var b = BuildF01DMissing(spec);
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 3 && r.Known.Count == 1 && r.Known[0].KnownId == KnownId
                    && r.New.Any(i => i.Category == "Missing" && i.Role == "Queued2"), Summary(r));
        });

        Test("当前句已知漏送同时C与D互换", () =>
        {
            var spec = ScenarioCatalog.Get("F01");
            var b = BuildF01Swapped(spec);
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 3 && r.Known.Count == 1 && r.Known[0].KnownId == KnownId
                    && r.New.Any(i => i.Category == "OutOfOrder"), Summary(r));
        });

        Test("只有D丢失且B正常交付时不能误判成已知", () =>
        {
            var spec = ScenarioCatalog.Get("F01");
            var b = BuildF01DMissingBHealthy(spec);
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 3 && r.Known.Count == 0
                    && r.New.Any(i => i.Category == "Missing" && i.Role == "Queued2"), Summary(r));
        });

        Test("当前句已知漏送同时E改走错误通道最终退出3", () =>
        {
            var f01 = ScenarioCatalog.Get("F01");
            var r01 = ScenarioCatalog.Get("R01");
            var b1 = BuildF01Known(f01);
            var rf = Checker.Check(f01, b1.Events, known);

            var e = r01.Messages[0];
            var b2 = new EvBuilder("R01");
            b2.Add("submit", inputIndex: e.Index, text: e.Text,
                   channel: "PassiveSpeech.Announce", role: e.Role);
            AddDirect(b2, e, "Marked");
            b2.End();
            foreach (var ev in b2.Events) ev.Seq += 100;
            var allEvents = b1.Events.Concat(b2.Events).ToList();
            var rr = Checker.Check(r01, allEvents, known);
            int total = ExitCodes.Aggregate(new[] { rf.ExitCode, rr.ExitCode });
            return (rf.ExitCode == 2 && rf.Known.Any(k => k.KnownId == KnownId)
                    && rr.New.Any(i => i.Category == "WrongChannel")
                    && total == 3, Summary(rf) + "；" + Summary(rr) + $"；汇总={total}");
        });

        Test("缺少直连失败证据时不得套用已知问题", () =>
        {
            var spec = ScenarioCatalog.Get("F01");
            var b = BuildF01NoEvidence(spec);
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 3 && r.Known.Count == 0
                    && r.New.Any(i => i.Category == "Missing" && i.Role == "Current")
                    && r.New.Any(i => i.Category == "Evidence"), Summary(r));
        });

        Test("主动打断场景健康且主动查询不计入被动消息", () =>
        {
            var spec = ScenarioCatalog.Get("I01");
            var b = BuildI01Healthy(spec);
            var r = Checker.Check(spec, b.Events, known);
            var texts = r.Delivery.Actual.Select(d => d.Text).ToList();
            var expected = new List<string> { spec.Messages[1].Text, spec.Messages[2].Text };
            return (r.ExitCode == 0 && r.Known.Count == 0 && r.New.Count == 0
                    && texts.SequenceEqual(expected)
                    && b.Events.Count(e => e.Kind == "tolk-receive" && e.Role == "active") == 1,
                    Summary(r));
        });

        Test("被打断的当前句被额外重播判新增", () =>
        {
            var spec = ScenarioCatalog.Get("I01");
            var b = BuildI01Healthy(spec);
            var a = spec.FindByRole("InterruptedCurrent")!;
            AddTolk(b, a.Text);
            b.End();
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 3 && r.Known.Count == 0
                    && r.New.Any(i => i.Category == "Replay" && i.Role == "InterruptedCurrent"),
                    Summary(r));
        });

        Test("主动打断场景错误停用直连判新增", () =>
        {
            var spec = ScenarioCatalog.Get("I01");
            var b = BuildI01Healthy(spec);
            b.Add("disable", channel: "NvdaDirect", result: "on->off", detail: "错误停用");
            b.End();
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 3 && r.New.Any(i => i.Category == "Behavior"), Summary(r));
        });

        Test("场景记录不完整时判工具执行失败", () =>
        {
            var spec = Generic("SYN-TOOL-FAIL", ("甲", "Normal", 1, "Any"));
            var b = new EvBuilder(spec.Id);
            AddDirect(b, spec.Messages[0], "Marked");
            var r = Checker.Check(spec, b.Events, known);
            return (r.ToolFailure && r.ExitCode == 4 && r.Error.Length > 0, Summary(r));
        });

        Test("仅序号相符但失败原文不符时不得套用已知问题", () =>
        {
            var spec = ScenarioCatalog.Get("F01");
            var b = BuildF01Known(spec);
            b.Events.Single(e => e.Result == "Failed").Text = "其他消息";
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 3 && r.Known.Count == 0, Summary(r));
        });

        Test("正文句号与相邻句前缀重叠时只接受完整切分", () =>
        {
            var spec = Generic("SYN-PREFIX", ("甲。乙", "Normal", 1, "Any"),
                               ("甲", "Normal", 1, "Any"), ("乙丙", "Normal", 1, "Any"));
            var b = new EvBuilder(spec.Id);
            AddTolk(b, "甲。乙。甲。乙丙");
            b.End();
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 0 && r.Delivery.Actual.Count == 3, Summary(r));
        });

        Test("未知原文完整保留，不能按子串认作送达", () =>
        {
            var spec = Generic("SYN-UNKNOWN", ("获得灵蕴", "Normal", 1, "Any"));
            var b = new EvBuilder(spec.Id);
            AddTolk(b, "获得灵蕴。额外文字");
            b.End();
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 3 && r.Delivery.Actual.Count == 0
                    && r.Delivery.UnknownOutputs.Single().Raw == "获得灵蕴。额外文字", Summary(r));
        });

        Test("主动查询重复通知不能算一次打断", () =>
        {
            var spec = ScenarioCatalog.Get("I01");
            var b = BuildI01Healthy(spec);
            b.Add("active-notify", text: spec.ActiveQueryText, interrupt: true);
            var r = Checker.Check(spec, b.Events, known);
            return (r.ExitCode == 3 && r.New.Any(i => i.Category == "InterruptAttribution"), Summary(r));
        });

        Test("空场景不能算全部健康", () =>
        {
            int code = ExitCodes.Aggregate(Array.Empty<int>());
            return (code == 4, $"退出码={code}");
        });

        Test("父进程退出码按4、3、2、0聚合", () =>
        {
            bool ok = ExitCodes.Aggregate(new[] { 0, 2 }) == 2
                && ExitCodes.Aggregate(new[] { 2, 3, 0 }) == 3
                && ExitCodes.Aggregate(new[] { 2, 3, 4 }) == 4
                && ExitCodes.Aggregate(new[] { 0, 0 }) == 0;
            return (ok, "聚合顺序检查");
        });

        Test("子进程未写出结果时判为未完成", () =>
        {
            string dir = Path.Combine(layout.ReportsDir, "verification", "selftest");
            Directory.CreateDirectory(dir);
            string resultPath = Path.Combine(dir, "incomplete.result.json");
            string eventsPath = Path.Combine(dir, "incomplete.events.jsonl");
            TryDelete(resultPath);
            TryDelete(eventsPath);
            int exit = SpawnChild("__incomplete__", resultPath, eventsPath);
            var loaded = ChildResultReader.TryLoad(resultPath);
            return (exit == 0 && loaded == null,
                    $"退出码={exit}，结果文件存在={File.Exists(resultPath)}，TryLoad={(loaded == null ? "null" : "非空")}");
        });

        Test("未配置场景明确报工具执行失败", () =>
        {
            string dir = Path.Combine(layout.ReportsDir, "verification", "selftest");
            Directory.CreateDirectory(dir);
            string resultPath = Path.Combine(dir, "unknown.result.json");
            string eventsPath = Path.Combine(dir, "unknown.events.jsonl");
            TryDelete(resultPath);
            TryDelete(eventsPath);
            int exit = SpawnChild("__unknown__", resultPath, eventsPath);
            return (exit == 4 && !File.Exists(resultPath), $"退出码={exit}");
        });

        output.WriteLine($"自测通过 {passed} 项，失败 {failed} 项。");
        return failed == 0 ? 0 : 1;
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    static int SpawnChild(string key, string resultPath, string eventsPath)
    {
        string dll = Assembly.GetExecutingAssembly().Location;
        var psi = new ProcessStartInfo
        {
            FileName = Program.GetDotnetPath(),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.ArgumentList.Add(dll);
        psi.ArgumentList.Add("--child");
        psi.ArgumentList.Add(key);
        psi.ArgumentList.Add("--result");
        psi.ArgumentList.Add(resultPath);
        psi.ArgumentList.Add("--events");
        psi.ArgumentList.Add(eventsPath);
        using var process = Process.Start(psi)
                            ?? throw new InvalidOperationException("无法启动子进程");
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        if (!process.WaitForExit(30000))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            return 4;
        }
        return process.ExitCode;
    }

    static string Summary(CheckResult r)
    {
        string actual = string.Join("→", r.Delivery.Actual.Select(d => d.Text));
        return $"退出码={r.ExitCode}，已知={r.Known.Count}，新增={r.New.Count}，实际={actual}";
    }

    static ScenarioSpec Generic(string id, params (string Text, string Role, int Count, string Channel)[] messages)
    {
        var spec = new ScenarioSpec { Id = id, Title = id };
        int index = 1;
        foreach (var m in messages)
        {
            spec.Messages.Add(new MessageSpec
            {
                Index = index++,
                Text = m.Text,
                Role = m.Role,
                ExpectedCount = m.Count,
                ExpectedChannel = m.Channel,
            });
        }
        return spec;
    }

    static void AddDirect(EvBuilder b, MessageSpec m, string result, int errorCode = 0,
                          int attempts = 1, bool interrupted = false)
    {
        b.Add("direct-enter", inputIndex: m.Index, text: m.Text, channel: "Direct", role: m.Role);
        b.Add("direct-result", inputIndex: m.Index, text: m.Text, channel: "Direct", result: result,
              errorCode: errorCode, attempts: attempts, interrupted: interrupted, role: m.Role);
    }

    static void AddTolk(EvBuilder b, string raw, string role = "passive", bool interrupt = true)
    {
        b.Add("tolk-receive", text: raw, channel: "Tolk", result: "received",
              interrupt: interrupt, role: role);
    }

    static void AddSubmitsAndProbe(EvBuilder b, ScenarioSpec spec)
    {
        b.Add("probe", channel: "NvdaDirect");
        b.Add("probe-result", channel: "NvdaDirect", result: "on");
    }

    static EvBuilder StartF01(ScenarioSpec spec, bool addFailure = true)
    {
        var b = new EvBuilder("F01");
        AddSubmitsAndProbe(b, spec);
        var a = spec.FindByRole("Previous")!;
        var bm = spec.FindByRole("Current")!;
        b.Add("submit", inputIndex: a.Index, text: a.Text, channel: "PassiveSpeech.Announce", role: a.Role);
        AddDirect(b, a, "Marked");
        b.Add("submit", inputIndex: bm.Index, text: bm.Text, channel: "PassiveSpeech.Announce", role: bm.Role);
        b.Add("direct-enter", inputIndex: bm.Index, text: bm.Text, channel: "Direct", role: bm.Role);
        if (addFailure)
            b.Add("direct-result", inputIndex: bm.Index, text: bm.Text, channel: "Direct",
                  result: "Failed", errorCode: 1717, attempts: 1, role: bm.Role);
        return b;
    }

    static void AddQueuedSubmits(EvBuilder b, ScenarioSpec spec)
    {
        foreach (var role in new[] { "Queued1", "Queued2" })
        {
            var m = spec.FindByRole(role)!;
            b.Add("submit", inputIndex: m.Index, text: m.Text, channel: "PassiveSpeech.Announce", role: m.Role);
        }
    }

    static void AddF01Degrade(EvBuilder b, string joinedText)
    {
        b.Add("disable", channel: "NvdaDirect", result: "on->off", detail: "返回码 1717");
        AddTolk(b, joinedText);
        b.Add("idle", detail: "IsSpeaking=False");
    }

    static EvBuilder BuildF01Known(ScenarioSpec spec)
    {
        var b = StartF01(spec);
        AddQueuedSubmits(b, spec);
        string c = spec.FindByRole("Queued1")!.Text;
        string d = spec.FindByRole("Queued2")!.Text;
        AddF01Degrade(b, c + "。" + d);
        b.End();
        return b;
    }

    static EvBuilder BuildF01HealthyB(ScenarioSpec spec)
    {
        var b = StartF01(spec);
        AddQueuedSubmits(b, spec);
        string bm = spec.FindByRole("Current")!.Text;
        string c = spec.FindByRole("Queued1")!.Text;
        string d = spec.FindByRole("Queued2")!.Text;
        AddTolk(b, bm);
        AddF01Degrade(b, c + "。" + d);
        b.End();
        return b;
    }

    static EvBuilder BuildF01BDuplicate(ScenarioSpec spec)
    {
        var b = BuildF01HealthyB(spec);
        // BuildF01HealthyB 已 End；移除最后一个 scenario-end，追加重复的 B 后再结束。
        var end = b.Events[^1];
        b.Events.RemoveAt(b.Events.Count - 1);
        AddTolk(b, spec.FindByRole("Current")!.Text);
        b.Events.Add(end);
        return b;
    }

    static EvBuilder BuildF01CReplay(ScenarioSpec spec)
    {
        var b = BuildF01Known(spec);
        var end = b.Events[^1];
        b.Events.RemoveAt(b.Events.Count - 1);
        AddTolk(b, spec.FindByRole("Queued1")!.Text);
        b.Events.Add(end);
        return b;
    }

    static EvBuilder BuildF01DMissing(ScenarioSpec spec)
    {
        var b = StartF01(spec);
        AddQueuedSubmits(b, spec);
        string c = spec.FindByRole("Queued1")!.Text;
        AddF01Degrade(b, c);
        b.End();
        return b;
    }

    static EvBuilder BuildF01Swapped(ScenarioSpec spec)
    {
        var b = StartF01(spec);
        AddQueuedSubmits(b, spec);
        string c = spec.FindByRole("Queued1")!.Text;
        string d = spec.FindByRole("Queued2")!.Text;
        AddF01Degrade(b, d + "。" + c);
        b.End();
        return b;
    }

    static EvBuilder BuildF01DMissingBHealthy(ScenarioSpec spec)
    {
        var b = StartF01(spec);
        AddQueuedSubmits(b, spec);
        string bm = spec.FindByRole("Current")!.Text;
        string c = spec.FindByRole("Queued1")!.Text;
        AddTolk(b, bm);
        AddF01Degrade(b, c);
        b.End();
        return b;
    }

    static EvBuilder BuildF01NoEvidence(ScenarioSpec spec)
    {
        var b = StartF01(spec, addFailure: false);
        AddQueuedSubmits(b, spec);
        string c = spec.FindByRole("Queued1")!.Text;
        string d = spec.FindByRole("Queued2")!.Text;
        AddF01Degrade(b, c + "。" + d);
        b.End();
        return b;
    }

    static EvBuilder BuildI01Healthy(ScenarioSpec spec)
    {
        var b = new EvBuilder("I01");
        AddSubmitsAndProbe(b, spec);
        var a = spec.FindByRole("InterruptedCurrent")!;
        var bm = spec.FindByIndex(2)!;
        var c = spec.FindByIndex(3)!;
        b.Add("submit", inputIndex: a.Index, text: a.Text, channel: "PassiveSpeech.Announce", role: a.Role);
        b.Add("direct-enter", inputIndex: a.Index, text: a.Text, channel: "Direct", role: a.Role);
        b.Add("active-notify", text: spec.ActiveQueryText, channel: "Tolk", interrupt: true);
        b.Add("tolk-receive", text: spec.ActiveQueryText, channel: "Tolk", result: "received",
              interrupt: true, role: "active");
        b.Add("direct-result", inputIndex: a.Index, text: a.Text, channel: "Direct",
              result: "NoMark", attempts: 1, interrupted: true, role: a.Role);
        b.Add("submit", inputIndex: bm.Index, text: bm.Text, channel: "PassiveSpeech.Announce", role: bm.Role);
        AddDirect(b, bm, "Marked");
        b.Add("submit", inputIndex: c.Index, text: c.Text, channel: "PassiveSpeech.Announce", role: c.Role);
        AddDirect(b, c, "Marked");
        b.Add("idle", detail: "IsSpeaking=False");
        b.End();
        return b;
    }
}
