using System.Globalization;

namespace WkAccess.LifecycleCheck;

public static class SelfTests
{
    static RepoLayout _layout = new();
    static IReadOnlyList<KnownIssueDef> _known = Array.Empty<KnownIssueDef>();
    static RuntimeFacts _facts = new();
    static string _aId = "";
    const string BId = "LifecycleCheck.Other";
    const string MainThreadName = "LifecycleCheckMain";
    const string PumpThreadName = "GameFrameTickPump";

    public static int Run(RepoLayout layout, IReadOnlyList<KnownIssueDef> known, RuntimeFacts facts, TextWriter output)
    {
        _layout = layout;
        _known = known;
        _facts = facts;
        _aId = facts.WkAccessHarmonyId;
        int pass = 0, fail = 0;
        void Check(string name, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            output.WriteLine((ok ? "通过：" : "未通过：") + name + "。实测：" + detail);
        }

        Check("已知问题登记包含两类且场景匹配",
            known.Any(k => k.Id == "LC-UNPATCH-OTHER" && k.Scenario == "H01")
            && known.Any(k => k.Id == "LC-PUMP-AFTER-STOP" && k.Scenario == "T03"),
            string.Join("、", known.Select(k => k.Id + "@" + k.Scenario)));
        using (var buffer = new MemoryStream())
        using (var recorder = new EventRecorder("T02", "memory", buffer))
        {
            int count = recorder.Complete();
            recorder.Record("log", "Info", "模拟已经取得记录器引用的迟到日志");
            Check("场景结束后不再插入后台日志", count == 2 && recorder.EventCount == count,
                $"完成时 {count} 条，迟到日志后 {recorder.EventCount} 条");
        }
        var states = SourceGuard.ReadStates(layout);
        Check("构建记录与实际源码哈希一致",
            states.Count == 4 && states.All(s => s.Matches),
            string.Join("；", states.Select(s => s.RelativePath + "=" + s.Matches)));
        Check("退出码聚合优先级 4>3>2>0",
            ExitCodes.Aggregate(new[] { 0, 2 }) == 2
            && ExitCodes.Aggregate(new[] { 2, 3 }) == 3
            && ExitCodes.Aggregate(new[] { 3, 4 }) == 4
            && ExitCodes.Aggregate(new[] { 0 }) == 0,
            "0/2=>2，2/3=>3，3/4=>4，0=>0");

        // ── H01 ──────────────────────────────────────────────────────────────
        Check("H01 健康合成记录：B 两处保留、A 消失、原方法执行", Healthy(CheckCase("H01", BuildH01(healthyUnload: true))),
            StatusOf("H01", BuildH01(healthyUnload: true)));
        var h01Known = CheckCase("H01", BuildH01());
        Check("H01 B 两处补丁丢失判为单一已知问题", IsKnownOnly(h01Known, "LC-UNPATCH-OTHER", 2),
            h01Known.Status + "；" + string.Join(",", h01Known.KnownIssues.Select(k => k.Code)));
        var h01One = CheckCase("H01", BuildH01(onlySharedLost: true));
        Check("H01 只丢 Shared 时必须写明影响范围",
            IsKnownOnly(h01One, "LC-UNPATCH-OTHER", 1)
            && h01One.KnownIssues[0].Message.Contains("Shared 一处", StringComparison.Ordinal),
            h01One.Status + "；" + h01One.KnownIssues.FirstOrDefault()?.Message);
        var h01Mixed = CheckCase("H01", BuildH01(aRemains: true));
        Check("H01 A 残留并把 B 两处一并误删时已知与新增并存",
            h01Mixed.ExitCode == 3 && h01Mixed.KnownIssues.Any(k => k.Code == "LC-UNPATCH-OTHER")
            && h01Mixed.NewIssues.Any(n => n.Code == "A_PATCH_REMAINS"),
            h01Mixed.Status + "；新增=" + string.Join(",", h01Mixed.NewIssues.Select(n => n.Code)));
        Check("H01 缺少卸载动作记录判为工具未完成",
            CheckCase("H01", BuildH01(omitUnload: true)).ToolFailure,
            CheckCase("H01", BuildH01(omitUnload: true)).Error);
        var h01NoB = CheckCase("H01", BuildH01(bNotInstalled: true));
        Check("H01 B 卸载前未装成功不能判为已知或健康",
            h01NoB.ToolFailure && h01NoB.KnownIssues.Count == 0,
            h01NoB.Status + "；" + h01NoB.Error);
        var h01NoHit = CheckCase("H01", BuildH01(bPresentNoHit: true));
        Check("H01 B 仍在但未命中判为新增异常",
            h01NoHit.ExitCode == 3 && h01NoHit.KnownIssues.Count == 0
            && h01NoHit.NewIssues.Any(n => n.Code == "B_PATCH_DID_NOT_RUN"),
            h01NoHit.Status + "；" + string.Join(",", h01NoHit.NewIssues.Select(n => n.Code)));
        var h01Dup = CheckCase("H01", BuildH01(bDuplicated: true));
        Check("H01 B 被重复调用判为新增异常",
            h01Dup.ExitCode == 3 && h01Dup.NewIssues.Any(n => n.Code == "B_PATCH_DUPLICATED"),
            h01Dup.Status);
        var h01Orig = CheckCase("H01", BuildH01(originalNotCalled: true));
        Check("H01 原方法未执行判为新增异常",
            h01Orig.ExitCode == 3 && h01Orig.NewIssues.Any(n => n.Code == "ORIGINAL_NOT_CALLED"),
            h01Orig.Status);
        var h01Empty = Checker.Check(ScenarioCatalog.Find("H01")!, BuildEmpty("H01"), known, facts);
        Check("H01 空记录判为证据不足", h01Empty.ToolFailure, h01Empty.Error);

        // ── H02 ──────────────────────────────────────────────────────────────
        Check("H02 按 A 的 ID 清理的对照健康", Healthy(CheckCase("H02", BuildH02())), StatusOf("H02", BuildH02()));
        var h02Bad = CheckCase("H02", BuildH02(bLostByAControl: true));
        Check("H02 按 ID 清理却误删 B 时为新增而非已知",
            h02Bad.ExitCode == 3 && h02Bad.KnownIssues.Count == 0
            && h02Bad.NewIssues.Any(n => n.Code == "CONTROL_B_NOT_RETAINED"),
            h02Bad.Status + "；" + string.Join(",", h02Bad.NewIssues.Select(n => n.Code)));

        // ── T01 ──────────────────────────────────────────────────────────────
        Check("T01 正常帧驱动、重复启动、取消登记与静默通过",
            Healthy(CheckCase("T01", BuildT01())), StatusOf("T01", BuildT01()));
        var t01Dup = CheckCase("T01", BuildT01(duplicateFrame1: true));
        Check("T01 一帧内任务重复执行判为新增",
            t01Dup.ExitCode == 3 && t01Dup.NewIssues.Any(n => n.Code == "FRAME_TASK_DUPLICATED"),
            t01Dup.Status);
        var t01Extra = CheckCase("T01", BuildT01(extraBetweenFrames: true));
        Check("T01 帧间空档出现额外回调判为新增",
            t01Extra.ExitCode == 3 && t01Extra.NewIssues.Any(n => n.Code == "CALLBACK_OUTSIDE_FRAMES"),
            t01Extra.Status);
        var t01Wrong = CheckCase("T01", BuildT01(wrongThread: true));
        Check("T01 回调不在送帧线程上判为新增",
            t01Wrong.ExitCode == 3 && t01Wrong.NewIssues.Any(n => n.Code == "WRONG_THREAD"),
            t01Wrong.Status);
        Check("T01 静默观察不足阈值判为工具未完成",
            CheckCase("T01", BuildT01(observationMs: _facts.SilentThresholdMs - 100)).ToolFailure,
            CheckCase("T01", BuildT01(observationMs: _facts.SilentThresholdMs - 100)).Error);

        // ── T02 ──────────────────────────────────────────────────────────────
        Check("T02 静默期后正常降级并连续执行", Healthy(CheckCase("T02", BuildT02())), StatusOf("T02", BuildT02()));
        var t02Missing = CheckCase("T02", BuildT02(noFallback: true));
        Check("T02 静默期后无回调判为新增",
            t02Missing.ExitCode == 3 && t02Missing.NewIssues.Any(n => n.Code == "FALLBACK_MISSING"),
            t02Missing.Status);
        var t02Early = CheckCase("T02", BuildT02(early: true));
        Check("T02 阈值前回调判为新增",
            t02Early.ExitCode == 3 && t02Early.NewIssues.Any(n => n.Code == "FALLBACK_TOO_EARLY"),
            t02Early.Status);
        var t02One = CheckCase("T02", BuildT02(onlyOne: true));
        Check("T02 降级只跑一次判为新增",
            t02One.ExitCode == 3 && t02One.NewIssues.Any(n => n.Code == "FALLBACK_NOT_CONTINUED"),
            t02One.Status);
        Check("T02 等待首次回调不足上限判为工具未完成",
            CheckCase("T02", BuildT02(noFallback: true, waitIncomplete: true)).ToolFailure,
            CheckCase("T02", BuildT02(noFallback: true, waitIncomplete: true)).Error);
        var t02Wrong = CheckCase("T02", BuildT02(wrongThread: true));
        Check("T02 回调来源不是备用线程判为新增",
            t02Wrong.ExitCode == 3 && t02Wrong.NewIssues.Any(n => n.Code == "WRONG_THREAD"),
            t02Wrong.Status);

        // ── T03 ──────────────────────────────────────────────────────────────
        Check("T03 停止后无回调判为健康", Healthy(CheckCase("T03", BuildT03())), StatusOf("T03", BuildT03()));
        var t03Known = CheckCase("T03", BuildT03(pumpLate: true));
        Check("T03 静默期后备用线程实际回调判为已知", IsKnownOnly(t03Known, "LC-PUMP-AFTER-STOP", 1),
            t03Known.Status + "；" + string.Join(",", t03Known.KnownIssues.Select(k => k.Code)));
        var t03Log = CheckCase("T03", BuildT03(logOnly: true));
        Check("T03 只有警告日志没有回调不能冒充已知或健康",
            t03Log.ExitCode == 3 && t03Log.KnownIssues.Count == 0
            && t03Log.NewIssues.Any(n => n.Code == "LATE_PUMP_WITHOUT_CALLBACK"),
            t03Log.Status + "；" + string.Join(",", t03Log.NewIssues.Select(n => n.Code)));
        var t03Early = CheckCase("T03", BuildT03(earlyPump: true));
        Check("T03 阈值前回调判为新增且不归已知",
            t03Early.ExitCode == 3 && t03Early.KnownIssues.Count == 0
            && t03Early.NewIssues.Any(n => n.Code == "STOPPED_TASK_RAN_EARLY"),
            t03Early.Status);
        var t03Wrong = CheckCase("T03", BuildT03(wrongThread: true));
        Check("T03 其他线程回调判为新增且不归已知",
            t03Wrong.ExitCode == 3 && t03Wrong.KnownIssues.Count == 0
            && t03Wrong.NewIssues.Any(n => n.Code == "WRONG_THREAD"),
            t03Wrong.Status);
        Check("T03 主动送帧判为工具未完成且不套已知",
            CheckCase("T03", BuildT03(withFrame: true)).ToolFailure,
            CheckCase("T03", BuildT03(withFrame: true)).Error);
        Check("T03 停止后观察时长不足判为工具未完成",
            CheckCase("T03", BuildT03(shortObservation: true)).ToolFailure,
            CheckCase("T03", BuildT03(shortObservation: true)).Error);
        var t03Mixed = CheckCase("T03", BuildT03(pumpLate: true, mainLate: true));
        Check("T03 已知备用线程回调与其他线程回调并存时两边保留",
            t03Mixed.ExitCode == 3 && t03Mixed.KnownIssues.Any(k => k.Code == "LC-PUMP-AFTER-STOP")
            && t03Mixed.NewIssues.Any(n => n.Code == "WRONG_THREAD"),
            t03Mixed.Status + "；新增=" + string.Join(",", t03Mixed.NewIssues.Select(n => n.Code)));
        var t03Pre = CheckCase("T03", BuildT03(beforeStopPump: true));
        Check("T03 停止前已有回调时不能套用已知",
            t03Pre.ExitCode == 3 && t03Pre.KnownIssues.Count == 0
            && t03Pre.NewIssues.Any(n => n.Code == "CALLBACK_BEFORE_STOP"),
            t03Pre.Status);

        var earlyContinuous = CheckCase("T03", BuildT03(earlyPump: true, pumpLate: true));
        Check("T03 提前启动并持续到阈值后仍只报新增",
            earlyContinuous.ExitCode == 3 && earlyContinuous.KnownIssues.Count == 0
            && earlyContinuous.NewIssues.Any(n => n.Code == "STOPPED_TASK_RAN_EARLY"), earlyContinuous.Status);
        var during = CheckCase("T03", BuildT03(duringStopPump: true, pumpLate: true));
        Check("T03 停止过程中已有回调不能算停止后才启动",
            during.ExitCode == 3 && during.KnownIssues.Count == 0
            && during.NewIssues.Any(n => n.Code == "CALLBACK_DURING_STOP"), during.Status);
        var missing = BuildT03();
        missing.Single(e => e.Name == "observationEnd").Data!["count"] = "1";
        var inconsistent = CheckCase("T03", missing);
        Check("T03 计数与原始回调矛盾时拒绝判健康", inconsistent.ToolFailure, inconsistent.Error);
        var missingHit = BuildH01();
        missingHit.First(e => e.Kind == "target-call" && e.Get("phase") == "afterUnload").Data!.Remove("bDelta");
        var noEvidence = CheckCase("H01", missingHit);
        Check("H01 缺少 B 命中增量不能当成零次", noEvidence.ToolFailure, noEvidence.Error);
        var duringRestart = BuildT04(oldAfterStop: true);
        duringRestart.Last(e => e.Kind == "callback" && e.Name == "T04-old").Ms = 100.5;
        Check("T04 停止返回前进入的回调与返回后的新回调分开",
            Healthy(CheckCase("T04", duringRestart)), StatusOf("T04", duringRestart));

        // ── T04 ──────────────────────────────────────────────────────────────
        Check("T04 同进程停止、Reset、重启后逐帧通过", Healthy(CheckCase("T04", BuildT04())), StatusOf("T04", BuildT04()));
        var t04OldFrame = CheckCase("T04", BuildT04(oldInFrame: true));
        Check("T04 第二轮 old 复活判为新增",
            t04OldFrame.ExitCode == 3 && t04OldFrame.NewIssues.Any(n => n.Code == "OLD_TASK_RAN_DURING_RESTART"),
            t04OldFrame.Status);
        var t04NewDup = CheckCase("T04", BuildT04(newDuplicated: true));
        Check("T04 第二轮 new 重复执行判为新增",
            t04NewDup.ExitCode == 3 && t04NewDup.NewIssues.Any(n => n.Code == "NEW_TASK_DUPLICATED"),
            t04NewDup.Status);
        var t04Wrong = CheckCase("T04", BuildT04(wrongThread: true));
        Check("T04 第二轮回调不在送帧线程判为新增",
            t04Wrong.ExitCode == 3 && t04Wrong.NewIssues.Any(n => n.Code == "WRONG_THREAD"),
            t04Wrong.Status);
        var t04Join = CheckCase("T04", BuildT04(joinFails: true));
        Check("T04 旧驱动未退出判为新增",
            t04Join.ExitCode == 3 && t04Join.NewIssues.Any(n => n.Code == "OLD_PUMP_NOT_EXITED"),
            t04Join.Status);
        var t04NoOld = CheckCase("T04", BuildT04(initialMissing: true));
        Check("T04 第一轮 old 从未运行不能误报健康",
            t04NoOld.ExitCode == 3 && t04NoOld.NewIssues.Any(n => n.Code == "INITIAL_PUMP_MISSING"),
            t04NoOld.Status);
        var t04AfterStop = CheckCase("T04", BuildT04(oldAfterStop: true));
        Check("T04 停止后 old 又回调判为新增",
            t04AfterStop.ExitCode == 3 && t04AfterStop.NewIssues.Any(n => n.Code == "OLD_TASK_AFTER_STOP"),
            t04AfterStop.Status);

        // ── T05 ──────────────────────────────────────────────────────────────
        var t05Baseline = CheckCase("T05", BuildT05());
        Check("T05 备用线程到游戏帧的普通/慢任务交接通过",
            Healthy(t05Baseline), t05Baseline.Status.ToString());
        var t05Extra = CheckCase("T05", BuildT05(extraPumpTick: true));
        Check("T05 首帧前多一次正常回调只改变动态记录",
            Healthy(t05Extra) && t05Baseline.StableLines.SequenceEqual(t05Extra.StableLines)
            && !t05Baseline.DynamicLines.SequenceEqual(t05Extra.DynamicLines),
            $"常规={t05Baseline.Status}，额外一次={t05Extra.Status}");
        var t05NoPump = CheckCase("T05", BuildT05(noPump: true));
        Check("T05 备用线程未接管判为新增",
            t05NoPump.ExitCode == 3 && t05NoPump.NewIssues.Any(n => n.Code == "PUMP_NOT_TAKEN_OVER"),
            t05NoPump.Status + "；新增=" + string.Join(",", t05NoPump.NewIssues.Select(n => n.Code)));
        var t05Early = CheckCase("T05", BuildT05(pumpEarly: true));
        Check("T05 备用线程在静默阈值前执行判为新增",
            t05Early.ExitCode == 3 && t05Early.NewIssues.Any(n => n.Code == "FALLBACK_TOO_EARLY"),
            t05Early.Status);
        var t05Missed = CheckCase("T05", BuildT05(normalMissed: true));
        Check("T05 首帧没有接手普通任务判为新增",
            t05Missed.ExitCode == 3 && t05Missed.NewIssues.Any(n => n.Code == "NORMAL_HANDOFF_MISSED"),
            t05Missed.Status);
        var t05Duplicated = CheckCase("T05", BuildT05(normalDuplicated: true));
        Check("T05 首帧普通任务重复执行判为新增",
            t05Duplicated.ExitCode == 3 && t05Duplicated.NewIssues.Any(n => n.Code == "NORMAL_HANDOFF_DUPLICATED"),
            t05Duplicated.Status);
        var t05Overlap = CheckCase("T05", BuildT05(slowOverlap: true));
        Check("T05 慢任务被重复进入判为新增",
            t05Overlap.ExitCode == 3 && t05Overlap.NewIssues.Any(n => n.Code == "SLOW_TASK_OVERLAP"),
            t05Overlap.Status + "；新增=" + string.Join(",", t05Overlap.NewIssues.Select(n => n.Code)));
        var t05Continue = CheckCase("T05", BuildT05(pumpContinues: true));
        Check("T05 交接后备用线程继续触发任务判为新增",
            t05Continue.ExitCode == 3 && t05Continue.NewIssues.Any(n => n.Code == "PUMP_CONTINUED_AFTER_HANDOFF")
            && t05Continue.NewIssues.Any(n => n.Code == "BACKUP_NOT_EXITED"),
            t05Continue.Status + "；新增=" + string.Join(",", t05Continue.NewIssues.Select(n => n.Code)));
        var t05Wrong = CheckCase("T05", BuildT05(wrongThread: true));
        Check("T05 交接后任务不在游戏线程判为新增",
            t05Wrong.ExitCode == 3 && t05Wrong.NewIssues.Any(n => n.Code == "WRONG_THREAD"),
            t05Wrong.Status);
        var t05Join = CheckCase("T05", BuildT05(joinFails: true));
        Check("T05 备用线程未退出判为新增",
            t05Join.ExitCode == 3 && t05Join.NewIssues.Any(n => n.Code == "BACKUP_NOT_EXITED"),
            t05Join.Status);
        Check("T05 备用线程接管等待未等满不能判为新增",
            CheckCase("T05", BuildT05(incompletePumpWait: true)).ToolFailure,
            CheckCase("T05", BuildT05(incompletePumpWait: true)).Error);

        output.WriteLine($"自测通过 {pass} 项，失败 {fail} 项。");
        return fail == 0 ? 0 : 4;
    }

    static ScenarioResult CheckCase(string id, List<EventRecord> events)
    {
        return Checker.Check(ScenarioCatalog.Find(id)!, events, _known, _facts);
    }

    static bool Healthy(ScenarioResult result)
    {
        return !result.ToolFailure && result.ExitCode == 0 && result.KnownIssues.Count == 0 && result.NewIssues.Count == 0;
    }

    static bool IsKnownOnly(ScenarioResult result, string code, int scenarioCount)
    {
        return !result.ToolFailure && result.ExitCode == 2
               && result.NewIssues.Count == 0
               && result.KnownIssues.Count == 1
               && result.KnownIssues[0].Code == code
               && scenarioCount > 0;
    }

    static string StatusOf(string id, List<EventRecord> events)
    {
        var r = CheckCase(id, events);
        return r.Status + "；已知=" + string.Join(",", r.KnownIssues.Select(k => k.Code))
               + "；新增=" + string.Join(",", r.NewIssues.Select(n => n.Code));
    }

    static List<EventRecord> BuildEmpty(string scenario)
    {
        var b = new EvList(scenario);
        return b.Finish();
    }

    static Dictionary<string, string> D(params (string Key, string Value)[] pairs)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in pairs) d[pair.Key] = pair.Value;
        return d;
    }

    static string I(long value) => value.ToString(CultureInfo.InvariantCulture);
    static string B(bool value) => value ? "true" : "false";

    sealed class EvList
    {
        readonly string _scenario;
        readonly List<EventRecord> _items = new();
        int _seq;
        public EvList(string scenario)
        {
            _scenario = scenario;
            Add("scenario-start", threadId: 1, threadName: MainThreadName);
        }

        public EventRecord Add(
            string kind,
            string name = "",
            double ms = 0,
            int round = 0,
            int threadId = 1,
            string threadName = MainThreadName,
            string text = "",
            Dictionary<string, string>? data = null)
        {
            var ev = new EventRecord
            {
                Seq = ++_seq,
                Scenario = _scenario,
                Kind = kind,
                Name = name,
                Round = round,
                Ms = ms,
                ThreadId = threadId,
                ThreadName = threadName,
                Text = text,
                Data = data,
            };
            _items.Add(ev);
            return ev;
        }

        public List<EventRecord> Finish()
        {
            Add("scenario-complete", ms: 50000);
            return _items;
        }
    }

    static Dictionary<string, string> TargetCallData(
        string phase, string target, long originalDelta, long aDelta, long bDelta)
    {
        return D(
            ("phase", phase),
            ("target", target),
            ("originalBefore", "0"),
            ("originalAfter", I(originalDelta)),
            ("originalDelta", I(originalDelta)),
            ("aBefore", "0"),
            ("aAfter", I(aDelta)),
            ("aDelta", I(aDelta)),
            ("bBefore", "0"),
            ("bAfter", I(bDelta)),
            ("bDelta", I(bDelta)));
    }

    static Dictionary<string, string> PatchInfoData(
        string phase, string target, string owners, long aPatches, long bPatches, long patchCount)
    {
        string patches = owners.Length == 0 ? "" : owners.Replace("|", ":Prefix;") + ":Prefix";
        return D(
            ("phase", phase),
            ("target", target),
            ("owners", owners),
            ("patchCount", I(patchCount)),
            ("aPatches", I(aPatches)),
            ("bPatches", I(bPatches)),
            ("patches", patches));
    }

    static void AddHPreconditionsForBuild(EvList b, bool bInstalled)
    {
        b.Add("harmony", "setup", data: D(
            ("aId", _aId), ("bId", BId), ("aInstanceId", _aId), ("bInstanceId", BId),
            ("legacyIds", "WkAccess.08.22.6"), ("aIdSource", "synthetic")));
        b.Add("target-call", "Shared", data: TargetCallData("prePatch", "Shared", 1, 0, 0));
        b.Add("target-call", "OtherOnly", data: TargetCallData("prePatch", "OtherOnly", 1, 0, 0));
        if (bInstalled)
        {
            b.Add("patch-info", "Shared", data: PatchInfoData("afterPatch", "Shared", _aId + "|" + BId, 1, 1, 2));
            b.Add("patch-info", "OtherOnly", data: PatchInfoData("afterPatch", "OtherOnly", BId, 0, 1, 1));
            b.Add("target-call", "Shared", data: TargetCallData("afterPatch", "Shared", 1, 1, 1));
            b.Add("target-call", "OtherOnly", data: TargetCallData("afterPatch", "OtherOnly", 1, 0, 1));
        }
        else
        {
            b.Add("patch-info", "Shared", data: PatchInfoData("afterPatch", "Shared", _aId, 1, 0, 1));
            b.Add("patch-info", "OtherOnly", data: PatchInfoData("afterPatch", "OtherOnly", "", 0, 0, 0));
            b.Add("target-call", "Shared", data: TargetCallData("afterPatch", "Shared", 1, 1, 0));
            b.Add("target-call", "OtherOnly", data: TargetCallData("afterPatch", "OtherOnly", 1, 0, 0));
        }
    }

    static List<EventRecord> BuildH01(
        bool healthyUnload = false,
        bool onlySharedLost = false,
        bool aRemains = false,
        bool bNotInstalled = false,
        bool bPresentNoHit = false,
        bool bDuplicated = false,
        bool originalNotCalled = false,
        bool omitUnload = false)
    {
        var b = new EvList("H01");
        AddHPreconditionsForBuild(b, !bNotInstalled);
        if (!omitUnload)
        {
            b.Add("unload", "DeInit", text: LifecycleSourceInfo.DeInitUnpatchStatement,
                data: D(("statement", LifecycleSourceInfo.DeInitUnpatchStatement),
                    ("line", I(LifecycleSourceInfo.DeInitUnpatchLine)), ("phase", "required")));
        }
        if (healthyUnload)
        {
            b.Add("patch-info", "Shared", data: PatchInfoData("afterUnload", "Shared", BId, 0, 1, 1));
            b.Add("patch-info", "OtherOnly", data: PatchInfoData("afterUnload", "OtherOnly", BId, 0, 1, 1));
            b.Add("target-call", "Shared", data: TargetCallData("afterUnload", "Shared", 1, 0, 1));
            b.Add("target-call", "OtherOnly", data: TargetCallData("afterUnload", "OtherOnly", 1, 0, 1));
        }
        else if (bPresentNoHit)
        {
            b.Add("patch-info", "Shared", data: PatchInfoData("afterUnload", "Shared", BId, 0, 1, 1));
            b.Add("patch-info", "OtherOnly", data: PatchInfoData("afterUnload", "OtherOnly", BId, 0, 1, 1));
            b.Add("target-call", "Shared", data: TargetCallData("afterUnload", "Shared", 1, 0, 0));
            b.Add("target-call", "OtherOnly", data: TargetCallData("afterUnload", "OtherOnly", 1, 0, 0));
        }
        else if (bDuplicated)
        {
            b.Add("patch-info", "Shared", data: PatchInfoData("afterUnload", "Shared", BId, 0, 1, 1));
            b.Add("patch-info", "OtherOnly", data: PatchInfoData("afterUnload", "OtherOnly", BId, 0, 1, 1));
            b.Add("target-call", "Shared", data: TargetCallData("afterUnload", "Shared", 1, 0, 2));
            b.Add("target-call", "OtherOnly", data: TargetCallData("afterUnload", "OtherOnly", 1, 0, 1));
        }
        else if (aRemains)
        {
            b.Add("patch-info", "Shared", data: PatchInfoData("afterUnload", "Shared", _aId, 1, 0, 1));
            b.Add("patch-info", "OtherOnly", data: PatchInfoData("afterUnload", "OtherOnly", "", 0, 0, 0));
            b.Add("target-call", "Shared", data: TargetCallData("afterUnload", "Shared", 1, 1, 0));
            b.Add("target-call", "OtherOnly", data: TargetCallData("afterUnload", "OtherOnly", 1, 0, 0));
        }
        else if (onlySharedLost)
        {
            b.Add("patch-info", "Shared", data: PatchInfoData("afterUnload", "Shared", "", 0, 0, 0));
            b.Add("patch-info", "OtherOnly", data: PatchInfoData("afterUnload", "OtherOnly", BId, 0, 1, 1));
            b.Add("target-call", "Shared", data: TargetCallData("afterUnload", "Shared", 1, 0, 0));
            b.Add("target-call", "OtherOnly", data: TargetCallData("afterUnload", "OtherOnly", 1, 0, 1));
        }
        else
        {
            b.Add("patch-info", "Shared", data: PatchInfoData("afterUnload", "Shared", "", 0, 0, 0));
            b.Add("patch-info", "OtherOnly", data: PatchInfoData("afterUnload", "OtherOnly", "", 0, 0, 0));
            b.Add("target-call", "Shared", data: TargetCallData("afterUnload", "Shared", originalNotCalled ? 0 : 1, 0, 0));
            b.Add("target-call", "OtherOnly", data: TargetCallData("afterUnload", "OtherOnly", originalNotCalled ? 0 : 1, 0, 0));
        }
        return b.Finish();
    }

    static List<EventRecord> BuildH02(bool bLostByAControl = false)
    {
        var b = new EvList("H02");
        AddHPreconditionsForBuild(b, true);
        b.Add("control-unpatch", "A", data: D(
            ("id", _aId), ("harmonyId", _aId), ("statement", "harmonyA.UnpatchAll(aId);"),
            ("phase", "afterAControl"), ("mode", "byId")));
        b.Add("patch-info", "Shared", data: PatchInfoData("afterAControl", "Shared", bLostByAControl ? "" : BId, 0, bLostByAControl ? 0 : 1, bLostByAControl ? 0 : 1));
        b.Add("patch-info", "OtherOnly", data: PatchInfoData("afterAControl", "OtherOnly", bLostByAControl ? "" : BId, 0, bLostByAControl ? 0 : 1, bLostByAControl ? 0 : 1));
        b.Add("target-call", "Shared", data: TargetCallData("afterAControl", "Shared", 1, 0, bLostByAControl ? 0 : 1));
        b.Add("target-call", "OtherOnly", data: TargetCallData("afterAControl", "OtherOnly", 1, 0, bLostByAControl ? 0 : 1));
        b.Add("control-unpatch", "B", data: D(
            ("id", BId), ("harmonyId", BId), ("statement", "harmonyB.UnpatchAll(BId);"),
            ("phase", "afterBControl"), ("mode", "byId")));
        b.Add("patch-info", "Shared", data: PatchInfoData("afterBControl", "Shared", "", 0, 0, 0));
        b.Add("patch-info", "OtherOnly", data: PatchInfoData("afterBControl", "OtherOnly", "", 0, 0, 0));
        b.Add("target-call", "Shared", data: TargetCallData("afterBControl", "Shared", 1, 0, 0));
        b.Add("target-call", "OtherOnly", data: TargetCallData("afterBControl", "OtherOnly", 1, 0, 0));
        return b.Finish();
    }

    static Dictionary<string, string> Counts(string a, long aValue, string b, long bValue)
    {
        return D((a, I(aValue)), (b, I(bValue)));
    }

    static List<EventRecord> BuildT01(
        bool duplicateFrame1 = false,
        bool wrongThread = false,
        bool extraBetweenFrames = false,
        double? observationMs = null)
    {
        var b = new EvList("T01");
        b.Add("call", "reset", data: D(("phase", "required"), ("statement", "GameFrameTick.Reset();"), ("line", "81"), ("startedAtMs", "1"), ("returnedAtMs", "2")));
        b.Add("state", "hookMounted", data: D(("value", "true")));
        b.Add("register", "T01-A", data: D(("intervalMs", "100")));
        b.Add("register", "T01-B", data: D(("intervalMs", "100")));
        b.Add("call", "startDriver", data: D(("phase", "required"), ("statement", "GameFrameTick.StartDriver();"), ("line", "426"), ("startedAtMs", "3"), ("returnedAtMs", "4")));
        b.Add("call", "startDriver", data: D(("phase", "required"), ("statement", "GameFrameTick.StartDriver();"), ("line", "426"), ("startedAtMs", "5"), ("returnedAtMs", "6")));
        long ca = 0, cb = 0;
        void Frame(string name, bool frame1Dup, bool includeB, Action? extraBeforeAfter = null)
        {
            b.Add("frame-before", name, data: Counts("T01-A", ca, "T01-B", cb));
            int aTimes = frame1Dup ? 2 : 1;
            for (int i = 0; i < aTimes; i++)
            {
                ca++;
                b.Add("callback", "T01-A", threadId: wrongThread ? 5 : 1, threadName: wrongThread ? PumpThreadName : MainThreadName);
            }
            if (includeB)
            {
                cb++;
                b.Add("callback", "T01-B", threadId: wrongThread ? 5 : 1, threadName: wrongThread ? PumpThreadName : MainThreadName);
            }
            b.Add("frame-after", name, data: Counts("T01-A", ca, "T01-B", cb));
        }
        Frame("F1", duplicateFrame1, true);
        if (extraBetweenFrames)
        {
            ca++;
            b.Add("callback", "T01-A");
        }
        Frame("F2", false, true);
        b.Add("unregister", "T01-B");
        Frame("F3", false, false);
        double waited = observationMs ?? (_facts.SilentThresholdMs + 750);
        b.Add("observation", "silence", data: D(("frame3AtMs", "100"), ("thresholdMs", I(_facts.SilentThresholdMs)), ("waitedMs", waited.ToString("0.###", CultureInfo.InvariantCulture))));
        return b.Finish();
    }

    static List<EventRecord> BuildT02(
        bool noFallback = false,
        bool early = false,
        bool onlyOne = false,
        bool waitIncomplete = false,
        bool wrongThread = false)
    {
        var b = new EvList("T02");
        double startReturned = 100;
        b.Add("call", "reset", data: D(("phase", "required"), ("statement", "GameFrameTick.Reset();"), ("line", "81"), ("startedAtMs", "1"), ("returnedAtMs", "2")));
        b.Add("state", "hookMounted", data: D(("value", "true")));
        b.Add("register", "T02-task", data: D(("intervalMs", "100")));
        b.Add("call", "startDriver", data: D(("phase", "required"), ("statement", "GameFrameTick.StartDriver();"), ("line", "426"),
            ("startedAtMs", "99"), ("returnedAtMs", startReturned.ToString("0.###", CultureInfo.InvariantCulture))));
        if (noFallback)
        {
            b.Add("wait", "firstCallback", ms: startReturned + 15000, data: D(
                ("found", waitIncomplete ? "false" : "false"),
                ("limitMs", I(ScenarioRunner.T02FirstWaitMs)),
                ("waitedMs", waitIncomplete ? "1000" : "15000"),
                ("startReturnedMs", startReturned.ToString("0.###", CultureInfo.InvariantCulture))));
        }
        else
        {
            double firstAt = startReturned + (early ? 500 : _facts.SilentThresholdMs + 300);
            double secondAt = firstAt + 100;
            b.Add("callback", "T02-task", ms: firstAt, threadId: wrongThread ? 1 : 5, threadName: wrongThread ? MainThreadName : PumpThreadName);
            b.Add("wait", "firstCallback", ms: firstAt, data: D(
                ("found", "true"), ("limitMs", I(ScenarioRunner.T02FirstWaitMs)),
                ("waitedMs", (firstAt - startReturned).ToString("0.###", CultureInfo.InvariantCulture)),
                ("startReturnedMs", startReturned.ToString("0.###", CultureInfo.InvariantCulture))));
            if (!onlyOne)
            {
                b.Add("callback", "T02-task", ms: secondAt, threadId: wrongThread ? 1 : 5, threadName: wrongThread ? MainThreadName : PumpThreadName);
                b.Add("wait", "secondCallback", ms: secondAt, data: D(
                    ("found", "true"), ("limitMs", I(ScenarioRunner.T02SecondWaitMs)), ("waitedMs", "100")));
            }
            else
            {
                b.Add("wait", "secondCallback", ms: firstAt + ScenarioRunner.T02SecondWaitMs, data: D(
                    ("found", "false"), ("limitMs", I(ScenarioRunner.T02SecondWaitMs)),
                    ("waitedMs", I(ScenarioRunner.T02SecondWaitMs))));
            }
        }
        b.Add("state", "threshold", data: D(("thresholdMs", I(_facts.SilentThresholdMs)), ("noFramesSent", "true")));
        return b.Finish();
    }

    static List<EventRecord> BuildT03(
        bool pumpLate = false,
        bool mainLate = false,
        bool logOnly = false,
        bool earlyPump = false,
        bool wrongThread = false,
        bool withFrame = false,
        bool shortObservation = false,
        bool beforeStopPump = false,
        bool duringStopPump = false)
    {
        var b = new EvList("T03");
        double startReturned = 100;
        double stopCalled = 101;
        double stopReturned = 102;
        int required = Math.Max(12000, _facts.SilentThresholdMs + 2000);
        b.Add("call", "reset", ms: 1, data: D(("phase", "required"), ("statement", "GameFrameTick.Reset();"), ("line", "81"), ("startedAtMs", "0"), ("returnedAtMs", "1")));
        b.Add("state", "hookMounted", data: D(("value", "true")));
        b.Add("register", "T03-observer", data: D(("intervalMs", "100")));
        if (withFrame) b.Add("frame-before", "F1", data: Counts("T01-A", 0, "T01-B", 0));
        b.Add("call", "startDriver", ms: startReturned, data: D(
            ("phase", "required"), ("statement", "GameFrameTick.StartDriver();"), ("line", "426"),
            ("startedAtMs", "99"), ("returnedAtMs", startReturned.ToString("0.###", CultureInfo.InvariantCulture))));
        if (beforeStopPump)
            b.Add("callback", "T03-observer", ms: startReturned + 0.5, threadId: 5, threadName: PumpThreadName);
        if (duringStopPump)
            b.Add("callback", "T03-observer", ms: stopCalled + 0.5, threadId: 5, threadName: PumpThreadName);
        int before = beforeStopPump ? 1 : 0;
        int atReturn = before + (duringStopPump ? 1 : 0);
        int earlyCount = atReturn + (earlyPump ? 1 : 0);
        int total = earlyCount + (pumpLate ? 2 : 0) + (mainLate ? 1 : 0) + (wrongThread ? 1 : 0);
        b.Add("call", "stopPump", ms: stopReturned, data: D(
            ("phase", "required"), ("statement", "GameFrameTick.StopPump();"), ("line", "608"),
            ("calledAtMs", stopCalled.ToString("0.###", CultureInfo.InvariantCulture)),
            ("returnedAtMs", stopReturned.ToString("0.###", CultureInfo.InvariantCulture)),
            ("countBefore", I(before)), ("countAfter", I(atReturn))));
        b.Add("state", "stopReturn", ms: stopReturned, data: D(("count", I(atReturn))));
        if (logOnly)
            b.Add("log", "Warning", ms: stopCalled + 100, text: "[每帧钩子] ⚠ 退化为兜底泵线程（每帧钩子挂上了但 10 秒一次都没响）：功能照旧，节拍 33ms");
        if (earlyPump)
            b.Add("callback", "T03-observer", ms: startReturned + 500, threadId: 5, threadName: PumpThreadName);
        b.Add("state", "beforeThreshold", ms: startReturned + _facts.SilentThresholdMs - 1000, data: D(("count", I(earlyCount)), ("thresholdMs", I(_facts.SilentThresholdMs))));
        if (pumpLate)
        {
            b.Add("callback", "T03-observer", ms: startReturned + _facts.SilentThresholdMs + 100, threadId: 5, threadName: PumpThreadName);
            b.Add("callback", "T03-observer", ms: startReturned + _facts.SilentThresholdMs + 200, threadId: 5, threadName: PumpThreadName);
        }
        if (mainLate)
            b.Add("callback", "T03-observer", ms: startReturned + _facts.SilentThresholdMs + 150, threadId: 1, threadName: MainThreadName);
        if (wrongThread)
            b.Add("callback", "T03-observer", ms: startReturned + _facts.SilentThresholdMs + 100, threadId: 1, threadName: MainThreadName);
        double observationEndMs = stopReturned + (shortObservation ? 5000 : required);
        b.Add("state", "observationEnd", ms: observationEndMs, data: D(
            ("count", I(total)),
            ("requiredMs", I(required)), ("thresholdMs", I(_facts.SilentThresholdMs))));
        b.Add("observation", "complete", ms: observationEndMs + 1, data: D(
            ("stopReturnedMs", stopReturned.ToString("0.###", CultureInfo.InvariantCulture)),
            ("requiredMs", I(required)), ("callbackCount", I(total))));
        b.Add("unregister", "T03-observer");
        b.Add("cleanup", "stopPump");
        b.Add("cleanup", "reset");
        return b.Finish();
    }

    static List<EventRecord> BuildT04(
        bool oldInFrame = false,
        bool newDuplicated = false,
        bool wrongThread = false,
        bool joinFails = false,
        bool initialMissing = false,
        bool oldAfterStop = false)
    {
        var b = new EvList("T04");
        b.Add("call", "reset", ms: 1, round: 1, data: D(("phase", "round1"), ("statement", "GameFrameTick.Reset();"), ("line", "81"), ("startedAtMs", "0"), ("returnedAtMs", "1")));
        b.Add("state", "hookMounted", ms: 2, round: 1, data: D(("value", "false")));
        b.Add("register", "T04-old", ms: 3, round: 1, data: D(("intervalMs", "100")));
        b.Add("call", "startDriver", ms: 10, round: 1, data: D(("phase", "round1"), ("statement", "GameFrameTick.StartDriver();"), ("line", "426"), ("startedAtMs", "9"), ("returnedAtMs", "10")));
        if (!initialMissing)
        {
            b.Add("callback", "T04-old", ms: 50, round: 1, threadId: 5, threadName: PumpThreadName);
            if (oldAfterStop)
                b.Add("callback", "T04-old", ms: 105, round: 1, threadId: 5, threadName: PumpThreadName);
        }
        b.Add("wait", "oldFirstCallback", ms: 60, round: 1, data: D(("found", initialMissing ? "false" : "true"), ("limitMs", "5000"), ("count", "0")));
        b.Add("call", "stopPump", ms: 101, round: 1, data: D(
            ("phase", "round1"), ("statement", "GameFrameTick.StopPump();"), ("line", "608"),
            ("calledAtMs", "100"), ("returnedAtMs", "101")));
        b.Add("thread-exit", "T04-old", ms: 102, round: 1, data: D(
            ("threadObserved", B(!initialMissing)), ("joined", B(!initialMissing && !joinFails)), ("stopReturnedMs", "101")));
        b.Add("call", "reset", ms: 110, round: 2, data: D(("phase", "round2"), ("statement", "GameFrameTick.Reset();"), ("line", "81"), ("startedAtMs", "109"), ("returnedAtMs", "110")));
        b.Add("state", "hookMounted", ms: 111, round: 2, data: D(("value", "true")));
        b.Add("register", "T04-new", ms: 112, round: 2, data: D(("intervalMs", "100")));
        b.Add("call", "startDriver", ms: 113, round: 2, data: D(("phase", "round2"), ("statement", "GameFrameTick.StartDriver();"), ("line", "426"), ("startedAtMs", "112"), ("returnedAtMs", "113")));
        b.Add("call", "startDriver", ms: 114, round: 2, data: D(("phase", "round2"), ("statement", "GameFrameTick.StartDriver();"), ("line", "426"), ("startedAtMs", "113"), ("returnedAtMs", "114")));
        long oldCount = 0, newCount = 0;
        for (int i = 1; i <= 3; i++)
        {
            b.Add("frame-before", "F" + i, round: 2, data: Counts("T04-old", oldCount, "T04-new", newCount));
            if (i == 2 && oldInFrame)
            {
                oldCount++;
                b.Add("callback", "T04-old", round: 2, threadId: 5, threadName: PumpThreadName);
            }
            int times = i == 2 && newDuplicated ? 2 : 1;
            for (int j = 0; j < times; j++)
            {
                newCount++;
                b.Add("callback", "T04-new", round: 2, threadId: wrongThread ? 5 : 1, threadName: wrongThread ? PumpThreadName : MainThreadName);
            }
            b.Add("frame-after", "F" + i, round: 2, data: Counts("T04-old", oldCount, "T04-new", newCount));
        }
        return b.Finish();
    }

    static List<EventRecord> BuildT05(
        bool noPump = false,
        bool incompletePumpWait = false,
        bool pumpEarly = false,
        bool normalMissed = false,
        bool normalDuplicated = false,
        bool slowOverlap = false,
        bool pumpContinues = false,
        bool wrongThread = false,
        bool joinFails = false,
        bool extraPumpTick = false)
    {
        var b = new EvList("T05");
        int normalCompleted = 0, slowCompleted = 0;
        long execution = 0;

        long Start(string task, int threadId, string threadName, double ms, bool blocked = false, bool overlap = false)
        {
            execution++;
            b.Add("callback-start", task, ms: ms, threadId: threadId, threadName: threadName,
                data: D(("execution", I(execution)), ("blocked", B(blocked)), ("overlap", B(overlap))));
            return execution;
        }

        void End(string task, int threadId, string threadName, double ms, long id, bool blocked = false, bool overlap = false)
        {
            if (task == "T05-normal") normalCompleted++;
            else slowCompleted++;
            b.Add("callback-end", task, ms: ms, threadId: threadId, threadName: threadName,
                data: D(("execution", I(id)), ("blocked", B(blocked)), ("overlap", B(overlap))));
        }

        void OnFrame(string frameName, double calledAtMs, double returnedAtMs, double ms)
        {
            b.Add("call", "onFrame", ms: ms,
                data: D(
                    ("frame", frameName),
                    ("phase", frameName == "Handoff" ? "handoff" : "afterHandoff"),
                    ("calledAtMs", calledAtMs.ToString("0.###", CultureInfo.InvariantCulture)),
                    ("returnedAtMs", returnedAtMs.ToString("0.###", CultureInfo.InvariantCulture))));
        }

        void State(string name, double ms, string mode, int activeNormal, int activeSlow, int activeTotal, long blockedExecution)
        {
            b.Add("state", name, ms: ms,
                data: D(
                    ("mode", mode),
                    ("normalCompleted", I(normalCompleted)),
                    ("slowCompleted", I(slowCompleted)),
                    ("activeNormal", I(activeNormal)),
                    ("activeSlow", I(activeSlow)),
                    ("activeTotal", I(activeTotal)),
                    ("maxNormal", "1"),
                    ("maxSlow", "1"),
                    ("maxTotal", "2"),
                    ("blockedExecution", I(blockedExecution))));
        }

        b.Add("call", "reset", ms: 1, data: D(
            ("phase", "required"), ("statement", "GameFrameTick.Reset();"), ("line", "81"),
            ("startedAtMs", "0"), ("returnedAtMs", "1")));
        b.Add("state", "hookMounted", ms: 2, data: D(("value", "true")));
        b.Add("register", "T05-normal", ms: 3, data: D(("intervalMs", I(ScenarioRunner.T05NormalIntervalMs))));
        b.Add("register", "T05-slow", ms: 4, data: D(("intervalMs", I(ScenarioRunner.T05SlowIntervalMs))));
        b.Add("call", "startDriver", ms: 100, data: D(
            ("phase", "required"), ("statement", "GameFrameTick.StartDriver();"), ("line", "426"),
            ("startedAtMs", "99"), ("returnedAtMs", "100")));

        if (noPump || incompletePumpWait)
        {
            double waited = incompletePumpWait ? 1000 : ScenarioRunner.T05PumpWaitMs;
            b.Add("wait", "pumpReady", ms: 100 + waited, data: D(
                ("found", "false"),
                ("limitMs", I(ScenarioRunner.T05PumpWaitMs)),
                ("waitedMs", waited.ToString("0.###", CultureInfo.InvariantCulture)),
                ("startReturnedMs", "100"),
                ("thresholdMs", I(_facts.SilentThresholdMs))));
            b.Add("state", "complete", ms: 100 + waited + 1,
                data: D(("phase", "pump-wait"), ("normalCompleted", "0"), ("slowCompleted", "0")));
            b.Add("cleanup", "stopPump");
            b.Add("cleanup", "reset");
            return b.Finish();
        }

        double first = pumpEarly ? 5000 : 10500;
        long n1 = Start("T05-normal", 5, PumpThreadName, first);
        End("T05-normal", 5, PumpThreadName, first + 10, n1);
        long s1 = Start("T05-slow", 5, PumpThreadName, first + 15);
        End("T05-slow", 5, PumpThreadName, first + 20, s1);
        long n2 = Start("T05-normal", 5, PumpThreadName, first + 40);
        End("T05-normal", 5, PumpThreadName, first + 50, n2);
        b.Add("wait", "pumpReady", ms: first + 100, data: D(
            ("found", "true"),
            ("limitMs", I(ScenarioRunner.T05PumpWaitMs)),
            ("waitedMs", (first + 100 - 100).ToString("0.###", CultureInfo.InvariantCulture)),
            ("startReturnedMs", "100"),
            ("thresholdMs", I(_facts.SilentThresholdMs))));
        State("pumpConfirmed", first + 110, "pump", 0, 0, 0, 0);
        b.Add("state", "slowArmed", ms: first + 120, data: D(("armed", "true")));
        if (extraPumpTick)
        {
            long extra = Start("T05-normal", 5, PumpThreadName, first + 140);
            End("T05-normal", 5, PumpThreadName, first + 150, extra);
        }

        double blockMs = first + 200;
        long blockedId = Start("T05-slow", 5, PumpThreadName, blockMs, blocked: true);
        b.Add("wait", "slowEntry", ms: blockMs + 0.5, data: D(
            ("found", "true"), ("limitMs", I(ScenarioRunner.T05SlowEntryWaitMs)), ("waitedMs", "100")));
        State("beforeHandoff", blockMs + 160, "pump", 0, 1, 1, blockedId);

        b.Add("frame-before", "Handoff", ms: blockMs + 170,
            data: Counts("T05-normal", normalCompleted, "T05-slow", slowCompleted));
        double callbackAt = blockMs + 180;
        if (!normalMissed)
        {
            int times = normalDuplicated ? 2 : 1;
            for (int i = 0; i < times; i++)
            {
                long id = Start("T05-normal", 1, MainThreadName, callbackAt + i * 10);
                End("T05-normal", 1, MainThreadName, callbackAt + i * 10 + 5, id);
            }
        }
        if (slowOverlap)
        {
            long id = Start("T05-slow", 1, MainThreadName, callbackAt + 15, blocked: false, overlap: true);
            End("T05-slow", 1, MainThreadName, callbackAt + 25, id, blocked: false, overlap: true);
        }
        OnFrame("Handoff", blockMs + 170, blockMs + 210, blockMs + 205);
        b.Add("frame-after", "Handoff", ms: blockMs + 215,
            data: Counts("T05-normal", normalCompleted, "T05-slow", slowCompleted));
        State("afterHandoff", blockMs + 220, "game-frame", 0, 1, 1, blockedId);
        State("postHandoffWait", blockMs + 330, "game-frame", 0, 1, 1, blockedId);
        b.Add("state", "slowRelease", ms: blockMs + 340,
            data: D(("blockedExecution", I(blockedId)), ("releasedAtMs", "10900")));

        End("T05-slow", 5, PumpThreadName, blockMs + 350, blockedId, blocked: true);
        b.Add("wait", "slowEnded", ms: blockMs + 360, data: D(
            ("found", "true"), ("limitMs", I(ScenarioRunner.T05SlowEndWaitMs)), ("waitedMs", "10")));
        State("afterSlowEnd", blockMs + 370, "game-frame", 0, 0, 0, blockedId);

        if (pumpContinues)
        {
            long id = Start("T05-normal", 5, PumpThreadName, blockMs + 430);
            End("T05-normal", 5, PumpThreadName, blockMs + 440, id);
        }
        bool joined = !joinFails && !pumpContinues;
        b.Add("thread-exit", "T05-pump", ms: blockMs + 450, data: D(
            ("threadObserved", "true"), ("joined", B(joined)),
            ("pumpThreadId", "5"), ("pumpThreadName", PumpThreadName)));

        double f2 = blockMs + 600;
        b.Add("frame-before", "F2", ms: f2,
            data: Counts("T05-normal", normalCompleted, "T05-slow", slowCompleted));
        long f2n = Start("T05-normal", 1, MainThreadName, f2 + 5);
        End("T05-normal", 1, MainThreadName, f2 + 10, f2n);
        int slowThread = wrongThread ? 6 : 1;
        string slowThreadName = wrongThread ? "OtherWorker" : MainThreadName;
        long f2s = Start("T05-slow", slowThread, slowThreadName, f2 + 15);
        End("T05-slow", slowThread, slowThreadName, f2 + 20, f2s);
        OnFrame("F2", f2, f2 + 25, f2 + 24);
        b.Add("frame-after", "F2", ms: f2 + 30,
            data: Counts("T05-normal", normalCompleted, "T05-slow", slowCompleted));

        double f3 = f2 + 150;
        b.Add("frame-before", "F3", ms: f3,
            data: Counts("T05-normal", normalCompleted, "T05-slow", slowCompleted));
        long f3n = Start("T05-normal", 1, MainThreadName, f3 + 5);
        End("T05-normal", 1, MainThreadName, f3 + 10, f3n);
        long f3s = Start("T05-slow", 1, MainThreadName, f3 + 15);
        End("T05-slow", 1, MainThreadName, f3 + 20, f3s);
        OnFrame("F3", f3, f3 + 25, f3 + 24);
        b.Add("frame-after", "F3", ms: f3 + 30,
            data: Counts("T05-normal", normalCompleted, "T05-slow", slowCompleted));
        State("final", f3 + 180, "game-frame", 0, 0, 0, blockedId);
        b.Add("cleanup", "stopPump");
        b.Add("cleanup", "reset");
        return b.Finish();
    }
}
