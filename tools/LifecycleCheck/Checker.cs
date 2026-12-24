using System.Globalization;

namespace WkAccess.LifecycleCheck;

public static class Checker
{
    public const string PumpThreadName = "GameFrameTickPump";
    const int MinimumObservationMs = 12000;

    sealed class IncompleteException : Exception
    {
        public IncompleteException(string message) : base(message) { }
    }

    public static ScenarioResult Check(
        ScenarioSpec spec,
        IReadOnlyList<EventRecord> events,
        IReadOnlyList<KnownIssueDef> known,
        RuntimeFacts facts)
    {
        var result = new ScenarioResult
        {
            Scenario = spec.Id,
            Title = spec.Title,
            Executed = true,
            EventCount = events.Count,
        };
        try
        {
            ValidateBasic(spec, events);
            switch (spec.Id)
            {
                case "H01": CheckH01(events, facts, result); break;
                case "H02": CheckH02(events, facts, result); break;
                case "T01": CheckT01(events, facts, result); break;
                case "T02": CheckT02(events, facts, result); break;
                case "T03": CheckT03(events, facts, result); break;
                case "T04": CheckT04(events, facts, result); break;
                case "T05": CheckT05(events, facts, result); break;
                default: throw new IncompleteException("没有配置该场景的判定器：" + spec.Id);
            }
            result.ExitCode = result.NewIssues.Count > 0 ? 3 : result.KnownIssues.Count > 0 ? 2 : 0;
            result.Status = result.NewIssues.Count > 0 && result.KnownIssues.Count > 0
                ? "已知问题+新增异常"
                : result.NewIssues.Count > 0
                    ? "新增异常"
                    : result.KnownIssues.Count > 0
                        ? "已知问题"
                        : "通过";
        }
        catch (IncompleteException e)
        {
            result.ToolFailure = true;
            result.ExitCode = 4;
            result.Error = e.Message;
            result.Status = "未完成";
            result.StableLines.Add("未完成：" + e.Message);
        }
        return result;
    }

    static void ValidateBasic(ScenarioSpec spec, IReadOnlyList<EventRecord> events)
    {
        if (events.Count == 0) throw new IncompleteException("没有原始事件，不能判定。");
        if (events[0].Kind != "scenario-start") throw new IncompleteException("原始事件缺少 scenario-start。");
        if (events[^1].Kind != "scenario-complete") throw new IncompleteException("原始事件缺少 scenario-complete，场景未完成。");
        for (int i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (ev.Seq != i + 1) throw new IncompleteException($"原始事件序号不连续：第 {i + 1} 项序号为 {ev.Seq}。");
            if (ev.Scenario != spec.Id) throw new IncompleteException($"原始事件场景不匹配：期望 {spec.Id}，实际 {ev.Scenario}。");
            if (ev.Kind == "target-call" && (!ev.HasLong("originalDelta") || !ev.HasLong("aDelta") || !ev.HasLong("bDelta")))
                throw new IncompleteException($"第 {ev.Seq} 条调用记录缺少命中增量，不能按零次处理。");
            if (ev.Kind == "patch-info" && (ev.Get("owners") == null || !ev.HasLong("patchCount")
                || !ev.HasLong("aPatches") || !ev.HasLong("bPatches")))
                throw new IncompleteException($"第 {ev.Seq} 条补丁记录缺少所有者或计数。");
            if (ev.Kind is "error" or "cleanup-error") throw new IncompleteException("原始事件含错误：" + ev.Text);
        }
    }

    static void AddNew(ScenarioResult result, string code, string message, params string[] evidence)
    {
        result.NewIssues.Add(new IssueFinding { Code = code, Message = message, Evidence = evidence.ToList() });
    }

    static void AddKnown(ScenarioResult result, string code, string message, params string[] evidence)
    {
        result.KnownIssues.Add(new IssueFinding { Code = code, Message = message, Evidence = evidence.ToList() });
    }

    static List<EventRecord> FindAll(IReadOnlyList<EventRecord> events, Func<EventRecord, bool> predicate)
    {
        return events.Where(predicate).ToList();
    }

    static EventRecord NeedOne(IReadOnlyList<EventRecord> events, Func<EventRecord, bool> predicate, string what)
    {
        var matches = events.Where(predicate).ToList();
        if (matches.Count == 0) throw new IncompleteException("缺少" + what + "。");
        if (matches.Count > 1) throw new IncompleteException(what + "出现 " + matches.Count + " 次，无法确定实际证据。");
        return matches[0];
    }

    static EventRecord NeedState(IReadOnlyList<EventRecord> events, string name, int round, string what)
    {
        return NeedOne(events, e => e.Kind == "state" && e.Name == name && e.Round == round, what);
    }

    static List<EventRecord> Calls(IReadOnlyList<EventRecord> events, string name, string phase)
    {
        return events.Where(e => e.Kind == "call" && e.Name == name && e.Get("phase") == phase).ToList();
    }

    static EventRecord NeedCall(IReadOnlyList<EventRecord> events, string name, string phase, string what)
    {
        return NeedOne(events, e => e.Kind == "call" && e.Name == name && e.Get("phase") == phase, what);
    }

    static EventRecord NeedHookMounted(IReadOnlyList<EventRecord> events, int round)
    {
        var state = NeedState(events, "hookMounted", round, (round == 0 ? "HookMounted 状态" : $"第 {round} 轮 HookMounted 状态"));
        if (!state.Data!.ContainsKey("value")) throw new IncompleteException("HookMounted 状态记录缺少 value。");
        return state;
    }

    static (EventRecord Before, EventRecord After) NeedFrame(
        IReadOnlyList<EventRecord> events, string name, int round)
    {
        var before = NeedOne(events, e => e.Kind == "frame-before" && e.Name == name && e.Round == round, $"帧 {name} 前快照");
        var after = NeedOne(events, e => e.Kind == "frame-after" && e.Name == name && e.Round == round, $"帧 {name} 后快照");
        if (before.Seq >= after.Seq) throw new IncompleteException($"帧 {name} 的前后快照顺序不正确。");
        return (before, after);
    }

    static long SnapshotValue(EventRecord ev, string key)
    {
        if (!ev.HasLong(key)) throw new IncompleteException($"{ev.Kind} {ev.Name} 缺少计数 {key}。");
        return ev.GetLong(key);
    }

    static List<EventRecord> CallbacksBetween(
        IReadOnlyList<EventRecord> events, EventRecord start, EventRecord end)
    {
        return events.Where(e => e.Kind == "callback" && e.Seq > start.Seq && e.Seq < end.Seq).ToList();
    }

    static bool IsPumpThread(EventRecord ev, int mainThreadId)
    {
        return ev.ThreadId != mainThreadId && ev.ThreadName == PumpThreadName;
    }

    static string Ms(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    static string Num(long value) => value.ToString(CultureInfo.InvariantCulture);

    // ── 补丁组 ───────────────────────────────────────────────────────────────

    static bool OwnersContain(EventRecord ev, string id)
    {
        string owners = ev.GetOrEmpty("owners");
        return owners.Split('|', StringSplitOptions.RemoveEmptyEntries)
            .Any(o => string.Equals(o, id, StringComparison.Ordinal));
    }

    static string OwnerText(EventRecord ev)
    {
        string owners = ev.GetOrEmpty("owners");
        return string.IsNullOrEmpty(owners) ? "无" : owners.Replace("|", "、");
    }

    static string PatchText(EventRecord ev)
    {
        string patches = ev.GetOrEmpty("patches");
        return string.IsNullOrEmpty(patches) ? "无" : patches.Replace("|", "；");
    }

    static (string AId, string BId) ReadHarmonySetup(IReadOnlyList<EventRecord> events, RuntimeFacts facts)
    {
        var h = NeedOne(events, e => e.Kind == "harmony" && e.Name == "setup", "Harmony 实例设置记录");
        string aId = h.GetOrEmpty("aId");
        string bId = h.GetOrEmpty("bId");
        if (string.IsNullOrEmpty(aId) || string.IsNullOrEmpty(bId))
            throw new IncompleteException("Harmony 设置记录缺少 A 或 B 的 ID。");
        if (aId == bId) throw new IncompleteException("A 与 B 使用了相同的 Harmony ID，不符合两个独立所有者的前提。");
        if (!string.Equals(h.GetOrEmpty("aInstanceId"), aId, StringComparison.Ordinal))
            throw new IncompleteException("A 的实际 Harmony 实例 ID 与正式 WkAccess ID 不一致。");
        if (!string.Equals(h.GetOrEmpty("bInstanceId"), bId, StringComparison.Ordinal))
            throw new IncompleteException("B 的实际 Harmony 实例 ID 与登记 ID 不一致。");
        if (!string.IsNullOrEmpty(facts.WkAccessHarmonyId)
            && !string.Equals(aId, facts.WkAccessHarmonyId, StringComparison.Ordinal))
            throw new IncompleteException($"A 的 Harmony ID 为 {aId}，不是正式 WkAccess 的 {facts.WkAccessHarmonyId}。");
        return (aId, bId);
    }

    static (EventRecord Info, EventRecord Call) NeedTargetPhase(
        IReadOnlyList<EventRecord> events, string phase, string target, string what)
    {
        var info = NeedOne(events, e => e.Kind == "patch-info" && e.Get("phase") == phase && e.Get("target") == target,
            what + " " + target + " 的补丁信息");
        var call = NeedOne(events, e => e.Kind == "target-call" && e.Get("phase") == phase && e.Get("target") == target,
            what + " " + target + " 的调用记录");
        return (info, call);
    }

    static void CheckPreconditions(
        IReadOnlyList<EventRecord> events, ScenarioResult result, string aId, string bId, string scenarioId)
    {
        foreach (string target in new[] { "Shared", "OtherOnly" })
        {
            var pre = NeedOne(events, e => e.Kind == "target-call" && e.Get("phase") == "prePatch" && e.Get("target") == target,
                "装补丁前的 " + target + " 调用记录");
            if (pre.GetLong("originalDelta") != 1 || pre.GetLong("aDelta") != 0 || pre.GetLong("bDelta") != 0)
                throw new IncompleteException("装补丁前调用增量不符合前置条件（" + target + "）。");
            result.StableLines.Add($"{scenarioId} {target} 装补丁前调用增量：原方法+{pre.GetLong("originalDelta")}、A+{pre.GetLong("aDelta")}、B+{pre.GetLong("bDelta")}。");

            var after = NeedTargetPhase(events, "afterPatch", target, "装补丁后");
            var info = after.Info;
            var call = after.Call;
            bool hasA = OwnersContain(info, aId);
            bool hasB = OwnersContain(info, bId);
            long aPatches = info.GetLong("aPatches", -1);
            long bPatches = info.GetLong("bPatches", -1);
            long expectedAPatches = target == "Shared" ? 1 : 0;
            long expectedBPatches = 1;
            long expectedBPatchTotal = target == "Shared" ? 2 : 1;
            if (!hasB || bPatches != expectedBPatches || aPatches != expectedAPatches
                || hasA != (expectedAPatches > 0) || info.GetLong("patchCount", -1) != expectedBPatchTotal)
                throw new IncompleteException($"{scenarioId} 装补丁后 {target} 的 Harmony 所有者/补丁数量不符合前置条件。");
            long expectedA = target == "Shared" ? 1 : 0;
            if (call.GetLong("originalDelta") != 1 || call.GetLong("aDelta") != expectedA || call.GetLong("bDelta") != 1)
                throw new IncompleteException($"{scenarioId} 装补丁后 {target} 的调用增量不符合前置条件。");
            result.StableLines.Add(
                $"{scenarioId} {target} 装补丁后：所有者={OwnerText(info)}；补丁数={info.GetLong("patchCount")}（A={aPatches}、B={bPatches}）；"
                + $"第二次调用增量：原方法+{call.GetLong("originalDelta")}、A+{call.GetLong("aDelta")}、B+{call.GetLong("bDelta")}。");
            result.StableLines.Add($"{scenarioId} {target} 装补丁后补丁方法：{PatchText(info)}。");
        }
    }

    static void CheckH01(IReadOnlyList<EventRecord> events, RuntimeFacts facts, ScenarioResult result)
    {
        var (aId, bId) = ReadHarmonySetup(events, facts);
        CheckPreconditions(events, result, aId, bId, "H01");

        var unload = NeedOne(events, e => e.Kind == "unload", "DeInit 卸载动作执行记录");
        if (!string.Equals(unload.GetOrEmpty("statement"), LifecycleSourceInfo.DeInitUnpatchStatement, StringComparison.Ordinal)
            || unload.GetLong("line") != LifecycleSourceInfo.DeInitUnpatchLine)
            throw new IncompleteException("H01 记录的卸载语句/行号与构建时从 DeInit 提取的不一致，不能作为正式源码卸载动作的证据。");
        result.StableLines.Add(
            $"H01 实际执行的卸载动作：DeInit 行 {LifecycleSourceInfo.DeInitUnpatchLine}，语句 {LifecycleSourceInfo.DeInitUnpatchStatement}（执行 1 次）。");

        var lostTargets = new List<string>();
        var knownEvidence = new List<string>();
        foreach (string target in new[] { "Shared", "OtherOnly" })
        {
            var before = NeedTargetPhase(events, "afterPatch", target, "卸载前");
            var after = NeedTargetPhase(events, "afterUnload", target, "卸载后");
            bool beforeHasA = OwnersContain(before.Info, aId);
            bool beforeHasB = OwnersContain(before.Info, bId);
            bool afterHasA = OwnersContain(after.Info, aId);
            bool afterHasB = OwnersContain(after.Info, bId);
            long bDelta = after.Call.GetLong("bDelta");
            long aDelta = after.Call.GetLong("aDelta");
            long originalDelta = after.Call.GetLong("originalDelta");

            result.StableLines.Add(
                $"H01 {target} 卸载前：所有者={OwnerText(before.Info)}；补丁数={before.Info.GetLong("patchCount")}；"
                + $"调用增量：原方法+{before.Call.GetLong("originalDelta")}、A+{before.Call.GetLong("aDelta")}、B+{before.Call.GetLong("bDelta")}；"
                + $"补丁方法={PatchText(before.Info)}。");
            result.StableLines.Add(
                $"H01 {target} 卸载后：所有者={OwnerText(after.Info)}；补丁数={after.Info.GetLong("patchCount")}；"
                + $"调用增量：原方法+{originalDelta}、A+{aDelta}、B+{bDelta}；补丁方法={PatchText(after.Info)}。");

            if (originalDelta != 1)
                AddNew(result, "ORIGINAL_NOT_CALLED", $"{target} 卸载后原方法应执行 1 次，实际增量 {originalDelta}。");
            if (target == "Shared")
            {
                if (afterHasA || after.Info.GetLong("aPatches") != 0 || aDelta != 0)
                    AddNew(result, "A_PATCH_REMAINS", $"A 自己的 Shared 补丁未清除干净：存在={afterHasA}，A 补丁数={after.Info.GetLong("aPatches")}，命中增量={aDelta}。");
            }
            else if (afterHasA || after.Info.GetLong("aPatches") != 0 || aDelta != 0)
            {
                AddNew(result, "UNEXPECTED_A_PATCH", $"OtherOnly 上不应有 A 的补丁：存在={afterHasA}，A 补丁数={after.Info.GetLong("aPatches")}，命中增量={aDelta}。");
            }
            long unexpectedOwners = after.Info.GetOrEmpty("owners").Split('|', StringSplitOptions.RemoveEmptyEntries)
                .Count(o => o != aId && o != bId);
            if (unexpectedOwners > 0)
                AddNew(result, "UNEXPECTED_PATCH_OWNER", $"{target} 卸载后出现 A/B 之外的补丁所有者。");

            if (afterHasB)
            {
                if (bDelta == 0)
                    AddNew(result, "B_PATCH_DID_NOT_RUN", $"{target} 的 B 补丁仍在，但卸载后调用时命中增量为 0。");
                else if (bDelta > 1)
                    AddNew(result, "B_PATCH_DUPLICATED", $"{target} 的 B 补丁卸载后命中增量为 {bDelta}，不是 1。");
                else if (after.Info.GetLong("bPatches") != 1)
                    AddNew(result, "B_PATCH_COUNT_MISMATCH", $"{target} 的 B 补丁数量为 {after.Info.GetLong("bPatches")}，应为 1。");
            }
            else
            {
                if (bDelta != 0)
                    AddNew(result, "B_PATCH_HIT_WITHOUT_OWNER", $"{target} 的 B 补丁已不在所有者中，但调用增量仍为 {bDelta}。");
                if (after.Info.GetLong("bPatches") != 0)
                    AddNew(result, "B_PATCH_COUNT_CONTRADICTION", $"{target} 的 B 补丁数仍为 {after.Info.GetLong("bPatches")}。");
                if (beforeHasB && before.Info.GetLong("bPatches") == 1 && before.Call.GetLong("bDelta") == 1 && bDelta == 0)
                {
                    lostTargets.Add(target);
                    knownEvidence.Add(
                        $"{target}：卸载前 B 补丁存在={beforeHasB}、B 补丁数={before.Info.GetLong("bPatches")}、卸载前命中增量+{before.Call.GetLong("bDelta")}；"
                        + $"卸载后 B 补丁存在={afterHasB}、B 补丁数={after.Info.GetLong("bPatches")}、命中增量+{bDelta}；"
                        + $"卸载后所有者={OwnerText(after.Info)}。");
                }
            }
        }

        if (lostTargets.Count > 0)
        {
            string scope = lostTargets.Count == 2
                ? "Shared 与 OtherOnly 两处"
                : lostTargets[0] + " 一处";
            AddKnown(result, "LC-UNPATCH-OTHER",
                $"执行 A 从 DeInit 取得的卸载语句后，B 的补丁在 {scope}消失且不再命中；卸载前 B 补丁真实存在并命中。"
                + (lostTargets.Count == 2 ? "两处证据保留为同一已知根因。" : "影响范围仅为该目标。"),
                knownEvidence.ToArray());
        }
        result.StableLines.Add("H01 已知问题判定：B 补丁丢失的卸载后证据与卸载前存在/命中证据分别记录在对应目标上。");
    }

    static void CheckH02(IReadOnlyList<EventRecord> events, RuntimeFacts facts, ScenarioResult result)
    {
        var (aId, bId) = ReadHarmonySetup(events, facts);
        CheckPreconditions(events, result, aId, bId, "H02");

        var ctlA = NeedOne(events, e => e.Kind == "control-unpatch" && e.Name == "A", "按 A 的 ID 清理的对照动作");
        var ctlB = NeedOne(events, e => e.Kind == "control-unpatch" && e.Name == "B", "按 B 的 ID 清理的对照动作");
        if (ctlA.GetOrEmpty("id") != aId || ctlA.GetOrEmpty("mode") != "byId"
            || ctlB.GetOrEmpty("id") != bId || ctlB.GetOrEmpty("mode") != "byId")
            throw new IncompleteException("H02 对照清理记录不是按各自 ID 清理。");
        result.StableLines.Add($"H02 对照动作：按 A 的 ID 清理（{aId}），再按 B 的 ID 清理（{bId}）；未使用无参全局清理。");

        var afterA = new Dictionary<string, (EventRecord Info, EventRecord Call)>();
        var afterB = new Dictionary<string, (EventRecord Info, EventRecord Call)>();
        foreach (string target in new[] { "Shared", "OtherOnly" })
        {
            var after = NeedTargetPhase(events, "afterAControl", target, "按 A 的 ID 清理后");
            afterA[target] = after;
            if (OwnersContain(after.Info, aId) || after.Info.GetLong("aPatches") != 0 || after.Call.GetLong("aDelta") != 0)
                AddNew(result, "CONTROL_A_RESIDUE", $"按 A 的 ID 清理后 {target} 仍有 A 补丁或 A 命中增量 {after.Call.GetLong("aDelta")}。");
            if (!OwnersContain(after.Info, bId) || after.Info.GetLong("bPatches") != 1 || after.Call.GetLong("bDelta") != 1)
                AddNew(result, "CONTROL_B_NOT_RETAINED", $"按 A 的 ID 清理后 {target} 的 B 补丁未保留或未命中一次：存在={OwnersContain(after.Info, bId)}，B 数={after.Info.GetLong("bPatches")}，B 增量={after.Call.GetLong("bDelta")}。");
            if (after.Call.GetLong("originalDelta") != 1)
                AddNew(result, "CONTROL_ORIGINAL_NOT_CALLED", $"按 A 的 ID 清理后 {target} 原方法增量不是 1。");

            var afterBData = NeedTargetPhase(events, "afterBControl", target, "按 B 的 ID 清理后");
            afterB[target] = afterBData;
            if (afterBData.Info.GetLong("patchCount") != 0 || OwnersContain(afterBData.Info, aId) || OwnersContain(afterBData.Info, bId))
                AddNew(result, "CONTROL_B_REMOVAL_FAILED", $"按 B 的 ID 清理后 {target} 仍存在补丁：所有者={OwnerText(afterBData.Info)}，补丁数={afterBData.Info.GetLong("patchCount")}。");
            if (afterBData.Call.GetLong("aDelta") != 0 || afterBData.Call.GetLong("bDelta") != 0)
                AddNew(result, "CONTROL_PATCH_HIT_AFTER_CLEANUP", $"按 B 的 ID 清理后 {target} 仍有补丁命中：A+{afterBData.Call.GetLong("aDelta")}、B+{afterBData.Call.GetLong("bDelta")}。");
            if (afterBData.Call.GetLong("originalDelta") != 1)
                AddNew(result, "CONTROL_ORIGINAL_NOT_CALLED_AFTER_B", $"按 B 的 ID 清理后 {target} 原方法增量不是 1。");
        }

        foreach (string target in new[] { "Shared", "OtherOnly" })
        {
            var a = afterA[target];
            var b = afterB[target];
            result.StableLines.Add(
                $"H02 {target} 按 A 的 ID 清理后：所有者={OwnerText(a.Info)}；补丁数={a.Info.GetLong("patchCount")}；"
                + $"调用增量：原方法+{a.Call.GetLong("originalDelta")}、A+{a.Call.GetLong("aDelta")}、B+{a.Call.GetLong("bDelta")}。");
            result.StableLines.Add(
                $"H02 {target} 按 B 的 ID 清理后：所有者={OwnerText(b.Info)}；补丁数={b.Info.GetLong("patchCount")}；"
                + $"调用增量：原方法+{b.Call.GetLong("originalDelta")}、A+{b.Call.GetLong("aDelta")}、B+{b.Call.GetLong("bDelta")}。");
        }
    }

    // ── 调度器组 ─────────────────────────────────────────────────────────────

    static void CheckT01(IReadOnlyList<EventRecord> events, RuntimeFacts facts, ScenarioResult result)
    {
        NeedCall(events, "reset", "required", "T01 的 Reset");
        var hook = NeedHookMounted(events, 0);
        if (!hook.GetBool("value")) throw new IncompleteException("T01 没有设置 HookMounted=true。");
        var startCalls = Calls(events, "startDriver", "required");
        if (startCalls.Count != 2) throw new IncompleteException($"T01 应调用 StartDriver 两次，实际记录 {startCalls.Count} 次。");
        NeedOne(events, e => e.Kind == "register" && e.Name == "T01-A", "T01 登记项 A");
        NeedOne(events, e => e.Kind == "register" && e.Name == "T01-B", "T01 登记项 B");
        NeedOne(events, e => e.Kind == "unregister" && e.Name == "T01-B", "T01 取消登记 B");
        int mainThread = events[0].ThreadId;
        var expected = new Dictionary<string, (long A, long B)>
        {
            ["F1"] = (1, 1),
            ["F2"] = (1, 1),
            ["F3"] = (1, 0),
        };
        var frames = new List<(string Name, EventRecord Before, EventRecord After)>();
        foreach (string name in new[] { "F1", "F2", "F3" })
        {
            var frame = NeedFrame(events, name, 0);
            frames.Add((name, frame.Before, frame.After));
            long aBefore = SnapshotValue(frame.Before, "T01-A");
            long aAfter = SnapshotValue(frame.After, "T01-A");
            long bBefore = SnapshotValue(frame.Before, "T01-B");
            long bAfter = SnapshotValue(frame.After, "T01-B");
            long aDelta = aAfter - aBefore;
            long bDelta = bAfter - bBefore;
            var callbacks = CallbacksBetween(events, frame.Before, frame.After);
            int aCallbacks = callbacks.Count(c => c.Name == "T01-A");
            int bCallbacks = callbacks.Count(c => c.Name == "T01-B");
            if (aCallbacks != aDelta || bCallbacks != bDelta)
                throw new IncompleteException($"T01 {name} 的快照增量与原始回调数不一致（A {aDelta}/{aCallbacks}，B {bDelta}/{bCallbacks}）。");
            bool threadsOk = callbacks.All(c => c.ThreadId == frame.After.ThreadId);
            var want = expected[name];
            result.StableLines.Add(
                $"T01 {name}：A增量={aDelta}、B增量={bDelta}（预期 A+{want.A}、B+{want.B}）；"
                + $"回调数 A={aCallbacks}、B={bCallbacks}；回调线程均为送帧线程={threadsOk.ToString().ToLowerInvariant()}。");
            if (aDelta != want.A) AddNew(result, aDelta < want.A ? "FRAME_TASK_MISSED" : "FRAME_TASK_DUPLICATED", $"T01 {name} 的 A 增量 {aDelta}，预期 {want.A}。");
            if (bDelta != want.B)
            {
                string code = bDelta < want.B
                    ? "FRAME_TASK_MISSED"
                    : want.B == 0 ? "REMOVED_TASK_RAN" : "FRAME_TASK_DUPLICATED";
                AddNew(result, code, $"T01 {name} 的 B 增量 {bDelta}，预期 {want.B}。");
            }
            if (!threadsOk)
                AddNew(result, "WRONG_THREAD", $"T01 {name} 的任务回调没有全部发生在送帧线程上。");
        }

        // 帧内和帧外分别检查。帧外任何任务回调都说明有人在不送帧时驱动了旧表。
        var outside = new List<EventRecord>();
        var f1 = frames[0];
        var f2 = frames[1];
        var f3 = frames[2];
        outside.AddRange(events.Where(e => e.Kind == "callback" && e.Seq < f1.Before.Seq));
        outside.AddRange(events.Where(e => e.Kind == "callback" && e.Seq > f1.After.Seq && e.Seq < f2.Before.Seq));
        outside.AddRange(events.Where(e => e.Kind == "callback" && e.Seq > f2.After.Seq && e.Seq < f3.Before.Seq));
        outside.AddRange(events.Where(e => e.Kind == "callback" && e.Seq > f3.After.Seq));
        if (outside.Count > 0)
        {
            AddNew(result, "CALLBACK_OUTSIDE_FRAMES", "T01 在没有送帧的时段仍有任务回调。",
                outside.GroupBy(e => e.Name).Select(g => $"{g.Key} 额外回调 {g.Count()} 次").ToArray());
        }
        result.StableLines.Add($"T01 无帧时段额外任务回调：{(outside.Count == 0 ? "无" : "有")}。");

        var obs = NeedOne(events, e => e.Kind == "observation" && e.Name == "silence", "T01 静默观察记录");
        double waited = obs.GetDouble("waitedMs", -1);
        if (waited < 0 || waited < facts.SilentThresholdMs + 250)
            throw new IncompleteException($"T01 静默观察时长 {waited}ms 未覆盖阈值 {facts.SilentThresholdMs}ms，不能判断之后不会误启动备用线程。");
        result.StableLines.Add($"T01 静默观察：等待覆盖阈值 {facts.SilentThresholdMs}ms；无帧时段额外任务回调={(outside.Count == 0 ? "无" : "有")}；HookMounted=true。");
        result.DynamicLines.Add($"动态：T01 静默观察等待 {waited}ms（帧 3 之后），StartDriver 调用 {startCalls.Count} 次，回调总数 {events.Count(e => e.Kind == "callback")}。");
    }

    // 监测线程在 StartDriver 内启动，最早只能从调用开始计时，不给提前启动额外放宽半秒。
    static double EarliestFallback(EventRecord start, RuntimeFacts facts)
    {
        double called = start.GetDouble("startedAtMs", -1);
        double returned = start.GetDouble("returnedAtMs", -1);
        if (!double.IsFinite(called) || !double.IsFinite(returned) || called < 0 || returned < called)
            throw new IncompleteException("StartDriver 调用时间记录不完整。");
        return called + facts.SilentThresholdMs;
    }

    static void CheckT02(IReadOnlyList<EventRecord> events, RuntimeFacts facts, ScenarioResult result)
    {
        NeedCall(events, "reset", "required", "T02 的 Reset");
        var hook = NeedHookMounted(events, 0);
        if (!hook.GetBool("value")) throw new IncompleteException("T02 没有设置 HookMounted=true。");
        if (Calls(events, "startDriver", "required").Count != 1)
            throw new IncompleteException("T02 的 StartDriver 调用次数不是 1。");
        NeedOne(events, e => e.Kind == "register" && e.Name == "T02-task", "T02 登记项");
        if (events.Any(e => e.Kind is "frame-before" or "frame-after"))
            throw new IncompleteException("T02 记录中出现送帧，不符合无帧降级场景。");
        int mainThread = events[0].ThreadId;
        var start = NeedCall(events, "startDriver", "required", "T02 的 StartDriver");
        double startReturned = start.GetDouble("returnedAtMs", -1);
        if (startReturned < 0) throw new IncompleteException("T02 的 StartDriver 记录缺少返回时刻。");
        var firstWait = NeedOne(events, e => e.Kind == "wait" && e.Name == "firstCallback", "T02 首次回调等待记录");
        bool firstFound = firstWait.GetBool("found");
        long firstLimit = firstWait.GetLong("limitMs", -1);
        double firstWaited = firstWait.GetDouble("waitedMs", -1);
        if (firstLimit < ScenarioRunner.T02FirstWaitMs) throw new IncompleteException("T02 首次回调等待上限短于 15 秒。");
        var callbacks = events.Where(e => e.Kind == "callback" && e.Name == "T02-task").OrderBy(e => e.Ms).ThenBy(e => e.Seq).ToList();

        if (!firstFound)
        {
            if (firstWaited < 0 || firstWaited < firstLimit - 50)
                throw new IncompleteException($"T02 无回调时只等待 {firstWaited}ms，未达到上限 {firstLimit}ms，不能断言监视逻辑缺失。");
            if (callbacks.Count > 0)
                throw new IncompleteException("T02 记录称等待超时无回调，但原始事件中仍有回调。");
            result.StableLines.Add($"T02 HookMounted=true、全程无帧；等待首次回调覆盖 {firstLimit}ms 上限后仍无任何任务回调。");
            AddNew(result, "FALLBACK_MISSING", "挂接成功且全程无帧时，静默期后备用线程没有实际驱动任务。");
            result.DynamicLines.Add($"动态：T02 首次回调等待 {firstWaited}ms（上限 {firstLimit}ms），回调总数 0。");
            return;
        }

        if (callbacks.Count == 0) throw new IncompleteException("T02 记录称已找到首次回调，但原始事件中没有回调。");
        var secondWait = NeedOne(events, e => e.Kind == "wait" && e.Name == "secondCallback", "T02 第二次回调等待记录");
        bool secondFound = secondWait.GetBool("found");
        long secondLimit = secondWait.GetLong("limitMs", -1);
        double secondWaited = secondWait.GetDouble("waitedMs", -1);
        if (secondLimit < ScenarioRunner.T02SecondWaitMs || secondWaited < 0)
            throw new IncompleteException("T02 第二次回调等待上限或等待时长不完整。");
        if (!secondFound)
        {
            if (secondWaited < 0 || secondWaited < secondLimit - 50)
                throw new IncompleteException($"T02 第二次回调等待不完整：{secondWaited}ms，上限 {secondLimit}ms。");
            if (callbacks.Count >= 2) throw new IncompleteException("T02 第二次等待记录为超时，但原始事件已有两次回调。");
            result.StableLines.Add($"T02 HookMounted=true、全程无帧；首次备用线程回调已出现，但第二次等待 {secondLimit}ms 后没有继续执行。");
            AddNew(result, "FALLBACK_NOT_CONTINUED", "备用线程触发任务后只运行了一次，未继续执行。");
        }
        else if (callbacks.Count < 2)
        {
            throw new IncompleteException("T02 记录称已拿到两次回调，但原始事件不足两次。");
        }

        var first = callbacks[0];
        double firstRelativeStart = first.Ms - startReturned;
        bool early = first.Ms < EarliestFallback(start, facts);
        bool threadsOk = callbacks.All(c => IsPumpThread(c, mainThread));
        if (early)
            AddNew(result, "FALLBACK_TOO_EARLY", $"T02 首次任务回调早于静默阈值 {facts.SilentThresholdMs}ms。");
        if (!threadsOk)
            AddNew(result, "WRONG_THREAD", "T02 的无帧回调不是来自备用线程 GameFrameTickPump。");

        result.StableLines.Add(
            $"T02 HookMounted=true、全程无帧；静默阈值前无回调={(!early).ToString().ToLowerInvariant()}；"
            + $"首次回调来源=GameFrameTickPump={threadsOk.ToString().ToLowerInvariant()}；"
            + $"首次回调发生在阈值后={(!early).ToString().ToLowerInvariant()}；两次回调继续执行={callbacks.Count >= 2}；"
            + $"首次等待上限={ScenarioRunner.T02FirstWaitMs}ms、第二次等待上限={ScenarioRunner.T02SecondWaitMs}ms。");
        result.DynamicLines.Add(
            $"动态：T02 首次回调相对 StartDriver 返回 {Ms(firstRelativeStart)}ms，相对场景开始 {Ms(first.Ms)}ms；"
            + $"线程 {first.ThreadId}/{first.ThreadName}；等待首次 {firstWaited}ms、第二次 {secondWaited}ms；回调总数 {callbacks.Count}；阈值 {facts.SilentThresholdMs}ms。");
    }

    static void CheckT03(IReadOnlyList<EventRecord> events, RuntimeFacts facts, ScenarioResult result)
    {
        NeedCall(events, "reset", "required", "T03 的 Reset");
        var hook = NeedHookMounted(events, 0);
        if (!hook.GetBool("value")) throw new IncompleteException("T03 没有设置 HookMounted=true。");
        var start = NeedCall(events, "startDriver", "required", "T03 的 StartDriver");
        var stop = NeedCall(events, "stopPump", "required", "T03 的 StopPump");
        if (events.Count(e => e.Kind == "call" && e.Name == "startDriver" && e.Get("phase") == "required") != 1)
            throw new IncompleteException("T03 记录出现多次启动，不能按“没有再次启动”的已知问题前提判断。");
        if (events.Any(e => e.Kind is "frame-before" or "frame-after"))
            throw new IncompleteException("T03 记录中出现主动送帧，不能判断静默期后是否自行重启。");
        NeedOne(events, e => e.Kind == "register" && e.Name == "T03-observer", "T03 观察登记项");
        double startReturned = start.GetDouble("returnedAtMs", -1);
        double stopCalled = stop.GetDouble("calledAtMs", -1);
        double stopReturned = stop.GetDouble("returnedAtMs", -1);
        double thresholdAt = EarliestFallback(start, facts);
        if (!double.IsFinite(stopCalled) || !double.IsFinite(stopReturned) || stopCalled < 0 || stopReturned < stopCalled)
            throw new IncompleteException("T03 的启动/停止时刻记录不完整。");
        if (stopCalled < startReturned)
            throw new IncompleteException("T03 的停止调用早于 StartDriver 返回，不是“返回后立刻停止”。");
        if (stopCalled - startReturned > 1000)
            throw new IncompleteException($"T03 的停止调用晚于 StartDriver 返回 {Ms(stopCalled - startReturned)}ms，不足以代表启动后立刻停止。");
        if (stop.GetLong("countBefore", -1) < 0 || stop.GetLong("countAfter", -1) < 0)
            throw new IncompleteException("T03 停止时缺少调用计数。");

        var stopReturn = NeedState(events, "stopReturn", 0, "T03 停止返回时的状态");
        var beforeThreshold = NeedState(events, "beforeThreshold", 0, "T03 静默阈值前的状态");
        var observationEnd = NeedState(events, "observationEnd", 0, "T03 观察结束时的状态");
        var complete = NeedOne(events, e => e.Kind == "observation" && e.Name == "complete", "T03 观察完成记录");
        if (!(start.Seq < stop.Seq && stop.Seq < stopReturn.Seq && stopReturn.Seq < beforeThreshold.Seq
            && beforeThreshold.Seq < observationEnd.Seq && observationEnd.Seq < complete.Seq)
            || events.Count(e => e.Kind == "call" && e.Name == "startDriver") != 1
            || events.Any(e => e.Kind == "call" && e.Name == "reset" && e.Seq > start.Seq))
            throw new IncompleteException("T03 启停与观察记录次序异常，或观察过程中发生重启或复位。");
        if (beforeThreshold.Ms > thresholdAt)
            throw new IncompleteException("T03 的静默阈值前快照晚于阈值，不能证明阈值前状态。");
        int requiredMs = Math.Max(MinimumObservationMs, facts.SilentThresholdMs + 2000);
        double observedMs = observationEnd.Ms - stopReturned;
        if (observedMs < requiredMs)
            throw new IncompleteException($"T03 停止后只观察了 {Ms(observedMs)}ms，少于要求的 {requiredMs}ms。");
        if (complete.Ms < observationEnd.Ms)
            throw new IncompleteException("T03 的观察完成记录早于观察结束状态。");
        if (events.Any(e => e.Kind == "cleanup" && e.Seq < observationEnd.Seq)
            || events.Any(e => e.Kind == "unregister" && e.Seq < observationEnd.Seq))
            throw new IncompleteException("T03 在完整观察结束前做了清理（Unregister/Reset 等），会掩盖停止后的行为。");
        result.StableLines.Add(
            "T03 挂接=true、无送帧；StartDriver 返回后立即执行从 DeInit 提取的 StopPump（间隔未超过 1000ms）；"
            + $"停止后完成完整观察窗口（要求至少 {requiredMs}ms，阈值 {facts.SilentThresholdMs}ms）。");

        var callbacks = events.Where(e => e.Kind == "callback" && e.Name == "T03-observer")
            .OrderBy(e => e.Ms).ThenBy(e => e.Seq).ToList();
        var beforeStop = callbacks.Where(c => c.Ms < stopCalled).ToList();
        var duringStop = callbacks.Where(c => c.Ms >= stopCalled && c.Ms < stopReturned).ToList();
        var afterStop = callbacks.Where(c => c.Ms >= stopReturned).ToList();
        if (stop.GetLong("countBefore") != beforeStop.Count
            || stop.GetLong("countAfter") != beforeStop.Count + duringStop.Count
            || SnapshotValue(stopReturn, "count") != stop.GetLong("countAfter")
            || SnapshotValue(beforeThreshold, "count") != callbacks.Count(c => c.Seq < beforeThreshold.Seq)
            || SnapshotValue(observationEnd, "count") != callbacks.Count(c => c.Seq < observationEnd.Seq)
            || SnapshotValue(complete, "callbackCount") != callbacks.Count(c => c.Seq < complete.Seq))
            throw new IncompleteException("T03 计数快照与实际回调记录不一致，不能判为健康或已知。");
        if (duringStop.Count > 0)
            AddNew(result, "CALLBACK_DURING_STOP", "T03 在停止调用过程中、返回前已出现旧任务回调。");
        int mainThread = events[0].ThreadId;
        if (beforeStop.Count > 0)
            AddNew(result, "CALLBACK_BEFORE_STOP", "T03 在停止调用之前就出现了旧任务回调。");
        if (afterStop.Count == 0)
        {
            bool latePumpLog = events.Any(e => e.Kind == "log" && e.Seq > stop.Seq
                && e.Text.Contains("退化为兜底泵线程", StringComparison.Ordinal));
            if (latePumpLog)
            {
                result.StableLines.Add("T03 停止后没有实际任务回调；日志出现备用线程启动记录（无回调，不计为已知问题）。");
                AddNew(result, "LATE_PUMP_WITHOUT_CALLBACK", "停止后只有备用线程启动日志，没有实际任务回调；日志不足以证明已知问题，但已显示停止后备用线程启动。");
            }
            else
            {
                result.StableLines.Add("T03 停止后完整观察期内没有旧任务回调，也没有备用线程启动证据。");
            }
            result.DynamicLines.Add(
                $"动态：T03 停止后回调总数 0；停止调用到返回 {Ms(stopReturned - stopCalled)}ms；"
                + $"停止前计数 {stop.GetLong("countBefore")}、停止返回计数 {stop.GetLong("countAfter")}、"
                + $"阈值前计数 {beforeThreshold.GetLong("count")}、观察结束计数 {observationEnd.GetLong("count")}；观察 {Ms(observedMs)}ms。");
            return;
        }

        var first = afterStop[0];
        var pumpAfter = afterStop.Where(c => IsPumpThread(c, mainThread)).ToList();
        var wrongThread = afterStop.Where(c => !IsPumpThread(c, mainThread)).ToList();
        var early = afterStop.Where(c => c.Ms < thresholdAt).ToList();
        if (early.Count > 0)
            AddNew(result, "STOPPED_TASK_RAN_EARLY", "T03 停止后、静默阈值之前出现了旧任务回调。");
        if (wrongThread.Count > 0)
            AddNew(result, "WRONG_THREAD", "T03 停止后的任务回调不是来自备用线程 GameFrameTickPump。");

        bool firstPumpLate = pumpAfter.Count > 0 && pumpAfter[0].Ms >= thresholdAt;
        if (firstPumpLate && beforeStop.Count == 0 && duringStop.Count == 0)
        {
            AddKnown(result, "LC-PUMP-AFTER-STOP",
                "挂接成功、全程无帧、启动后立即停止且未重启；静默期后备用线程实际执行旧任务。",
                "停止返回前没有回调，返回后首个备用线程回调在静默阈值后；完整次数与时刻见动态记录。");
        }
        result.StableLines.Add(
            $"T03 停止返回后出现备用线程实际回调={(pumpAfter.Count > 0)}，首个备用线程回调在静默阈值后={firstPumpLate}，"
            + $"停止前已有回调={beforeStop.Count > 0}，停止过程中出现回调={duringStop.Count > 0}。");
        result.DynamicLines.Add(
            $"动态：T03 首个停止后回调相对停止调用 {Ms(first.Ms - stopCalled)}ms、相对停止返回 {Ms(first.Ms - stopReturned)}ms、"
            + $"相对 StartDriver 返回 {Ms(first.Ms - startReturned)}ms；线程 {first.ThreadId}/{first.ThreadName}；"
            + $"停止后至清理前回调总数 {afterStop.Count}（观察结束前 {afterStop.Count(c => c.Ms <= observationEnd.Ms)}，"
            + $"观察结束后清理前 {afterStop.Count(c => c.Ms > observationEnd.Ms)}），其中备用线程 {pumpAfter.Count}；观察 {Ms(observedMs)}ms；"
            + $"停止调用到返回 {Ms(stopReturned - stopCalled)}ms、StartDriver 返回到停止调用 {Ms(stopCalled - startReturned)}ms；"
            + $"停止前计数 {stop.GetLong("countBefore")}、停止返回计数 {stop.GetLong("countAfter")}、"
            + $"阈值前计数 {beforeThreshold.GetLong("count")}、观察结束计数 {observationEnd.GetLong("count")}。");
    }

    static void CheckT04(IReadOnlyList<EventRecord> events, RuntimeFacts facts, ScenarioResult result)
    {
        NeedCall(events, "reset", "round1", "T04 第一轮 Reset");
        var hook1 = NeedHookMounted(events, 1);
        if (hook1.GetBool("value")) throw new IncompleteException("T04 第一轮应设置 HookMounted=false。");
        var start1 = NeedCall(events, "startDriver", "round1", "T04 第一轮 StartDriver");
        NeedOne(events, e => e.Kind == "register" && e.Name == "T04-old" && e.Round == 1, "T04 第一轮登记 old");
        var stop = NeedCall(events, "stopPump", "round1", "T04 第一轮 StopPump");
        double stopCalled = stop.GetDouble("calledAtMs", -1);
        double stopReturned = stop.GetDouble("returnedAtMs", -1);
        if (stopCalled < 0 || stopReturned < 0) throw new IncompleteException("T04 第一轮停止时刻记录不完整。");

        var oldCallbacks = events.Where(e => e.Kind == "callback" && e.Name == "T04-old" && e.Round == 1)
            .OrderBy(e => e.Ms).ThenBy(e => e.Seq).ToList();
        var oldBeforeStop = oldCallbacks.Where(c => c.Ms < stopCalled).ToList();
        int mainThread = events[0].ThreadId;
        if (oldBeforeStop.Count == 0)
        {
            AddNew(result, "INITIAL_PUMP_MISSING", "T04 第一轮 HookMounted=false 时，old 在停止前从未运行。");
            result.StableLines.Add("T04 第一轮：old 在停止前未运行；停止后旧驱动退出无法确认。");
        }
        else
        {
            bool oldThreadsOk = oldBeforeStop.All(c => IsPumpThread(c, mainThread));
            result.StableLines.Add(
                $"T04 第一轮：HookMounted=false，old 在停止前实际运行={oldBeforeStop.Count > 0}，来源=GameFrameTickPump={oldThreadsOk.ToString().ToLowerInvariant()}；"
                + "已核对停止前回调。");
            if (!oldThreadsOk)
                AddNew(result, "WRONG_THREAD", "T04 第一轮 old 回调不是来自备用线程 GameFrameTickPump。");
        }

        var threadExit = NeedOne(events, e => e.Kind == "thread-exit" && e.Name == "T04-old", "T04 旧驱动退出记录");
        bool threadObserved = threadExit.GetBool("threadObserved");
        bool joined = threadExit.GetBool("joined");
        if (oldBeforeStop.Count > 0 && !threadObserved)
            throw new IncompleteException("T04 已观察到 old 回调，但没有记到旧驱动线程。");
        if (oldBeforeStop.Count == 0 && threadObserved)
            throw new IncompleteException("T04 未观察到 old 回调，却记录了旧驱动线程。");
        if (oldBeforeStop.Count > 0 && !joined)
            AddNew(result, "OLD_PUMP_NOT_EXITED", "T04 StopPump 返回后，第一轮备用线程未在限定时间内退出。");
        result.StableLines.Add($"T04 第一轮停止后旧驱动线程退出={joined.ToString().ToLowerInvariant()}。");

        var oldAfterStop = oldCallbacks.Where(c => c.Ms >= stopReturned).ToList();
        if (oldAfterStop.Count > 0)
            AddNew(result, "OLD_TASK_AFTER_STOP", "T04 第一轮停止返回后，old 仍有新的回调。");
        result.StableLines.Add($"T04 第一轮停止后新增 old 回调：{(oldAfterStop.Count == 0 ? "无" : "有")}。");

        var reset2 = NeedCall(events, "reset", "round2", "T04 第二轮 Reset");
        var hook2 = NeedHookMounted(events, 2);
        if (!hook2.GetBool("value")) throw new IncompleteException("T04 第二轮没有设置 HookMounted=true。");
        NeedOne(events, e => e.Kind == "register" && e.Name == "T04-new" && e.Round == 2, "T04 第二轮登记 new");
        var start2 = events.Where(e => e.Kind == "call" && e.Name == "startDriver" && e.Get("phase") == "round2").ToList();
        if (start2.Count != 2) throw new IncompleteException($"T04 第二轮应调用 StartDriver 两次，实际 {start2.Count} 次。");
        if (!(reset2.Seq > threadExit.Seq && stop.Seq < reset2.Seq))
            throw new IncompleteException("T04 第二轮 Reset 不在第一轮停止之后，重启顺序不成立。");
        result.StableLines.Add("T04 第二轮：同一进程内 Reset 后设置 HookMounted=true、登记 new，并调用 StartDriver 两次。");

        var oldAfterReset = oldCallbacks.Where(c => c.Ms > reset2.GetDouble("returnedAtMs", reset2.Ms)).ToList();
        if (oldAfterReset.Count > 0)
            AddNew(result, "OLD_TASK_REVIVED", "T04 Reset 后 old 又出现回调。");
        result.StableLines.Add($"T04 Reset 后 old 复活：{(oldAfterReset.Count == 0 ? "无" : "有")}。");

        var frames = new List<(string Name, EventRecord Before, EventRecord After)>();
        foreach (string name in new[] { "F1", "F2", "F3" })
        {
            var frame = NeedFrame(events, name, 2);
            frames.Add((name, frame.Before, frame.After));
            long oldBefore = SnapshotValue(frame.Before, "T04-old");
            long oldAfter = SnapshotValue(frame.After, "T04-old");
            long newBefore = SnapshotValue(frame.Before, "T04-new");
            long newAfter = SnapshotValue(frame.After, "T04-new");
            long oldDelta = oldAfter - oldBefore;
            long newDelta = newAfter - newBefore;
            var frameCallbacks = CallbacksBetween(events, frame.Before, frame.After);
            int oldCallbacksInFrame = frameCallbacks.Count(c => c.Name == "T04-old");
            int newCallbacksInFrame = frameCallbacks.Count(c => c.Name == "T04-new");
            if (oldCallbacksInFrame != oldDelta || newCallbacksInFrame != newDelta)
                throw new IncompleteException($"T04 {name} 的快照增量与原始回调数不一致。");
            bool threadsOk = frameCallbacks.All(c => c.ThreadId == frame.After.ThreadId);
            result.StableLines.Add(
                $"T04 第二轮 {name}：old增量={oldDelta}、new增量={newDelta}（预期 old+0、new+1）；回调线程均为送帧线程={threadsOk.ToString().ToLowerInvariant()}。");
            if (oldDelta > 0)
                AddNew(result, "OLD_TASK_RAN_DURING_RESTART", $"T04 第二轮 {name} 中 old 增加了 {oldDelta} 次。");
            if (newDelta == 0)
                AddNew(result, "NEW_TASK_MISSED", $"T04 第二轮 {name} 中 new 没有增加。");
            else if (newDelta > 1)
                AddNew(result, "NEW_TASK_DUPLICATED", $"T04 第二轮 {name} 中 new 增加 {newDelta} 次，预期 1 次。");
            if (!threadsOk)
                AddNew(result, "WRONG_THREAD", $"T04 第二轮 {name} 的回调不都在送帧线程上。");
        }

        var extra = new List<EventRecord>();
        var f1 = frames[0];
        var f2 = frames[1];
        var f3 = frames[2];
        extra.AddRange(events.Where(e => e.Kind == "callback" && e.Ms > reset2.GetDouble("returnedAtMs", reset2.Ms) && e.Seq < f1.Before.Seq));
        extra.AddRange(events.Where(e => e.Kind == "callback" && e.Seq > f1.After.Seq && e.Seq < f2.Before.Seq));
        extra.AddRange(events.Where(e => e.Kind == "callback" && e.Seq > f2.After.Seq && e.Seq < f3.Before.Seq));
        extra.AddRange(events.Where(e => e.Kind == "callback" && e.Seq > f3.After.Seq));
        if (extra.Count > 0)
            AddNew(result, "CALLBACK_OUTSIDE_FRAMES", "T04 第二轮在没有送帧的时段仍有任务回调。",
                extra.GroupBy(e => e.Name).Select(g => $"{g.Key} 额外回调 {g.Count()} 次").ToArray());
        result.StableLines.Add($"T04 第二轮无帧时段额外回调：{(extra.Count == 0 ? "无" : "有")}。");

        result.DynamicLines.Add(
            $"动态：T04 第一轮 start={start1.Seq}，stop={stop.Seq}，reset2={reset2.Seq}；"
            + $"第一轮 old 回调总数 {oldCallbacks.Count}，停止前 {oldBeforeStop.Count}、停止过程中 {oldCallbacks.Count - oldBeforeStop.Count - oldAfterStop.Count}、返回后 {oldAfterStop.Count}；"
            + $"第二轮开始调用数 {start2.Count}；new 回调总数 {events.Count(e => e.Kind == "callback" && e.Name == "T04-new")}。");
    }

    static (bool Found, long Limit, double Waited) T05Wait(EventRecord wait, int minimumLimitMs, string what)
    {
        bool found = wait.GetBool("found");
        long limit = wait.GetLong("limitMs", -1);
        double waited = wait.GetDouble("waitedMs", -1);
        if (limit < minimumLimitMs)
            throw new IncompleteException($"{what}的等待上限 {limit}ms 小于 {minimumLimitMs}ms。");
        if (waited < 0)
            throw new IncompleteException($"{what}缺少等待时长。");
        if (!found && waited < limit - 50)
            throw new IncompleteException($"{what}未等满 {limit}ms（只等了 {Ms(waited)}ms），不能据此判失败。");
        return (found, limit, waited);
    }

    static (long Normal, long Slow) T05CheckFrameCounts(
        IReadOnlyList<EventRecord> events, (EventRecord Before, EventRecord After) frame, string frameName)
    {
        long normalBefore = SnapshotValue(frame.Before, "T05-normal");
        long normalAfter = SnapshotValue(frame.After, "T05-normal");
        long slowBefore = SnapshotValue(frame.Before, "T05-slow");
        long slowAfter = SnapshotValue(frame.After, "T05-slow");
        long normalEndsBefore = events.Count(e => e.Kind == "callback-end" && e.Name == "T05-normal" && e.Seq < frame.Before.Seq);
        long normalEndsAfter = events.Count(e => e.Kind == "callback-end" && e.Name == "T05-normal" && e.Seq < frame.After.Seq);
        long slowEndsBefore = events.Count(e => e.Kind == "callback-end" && e.Name == "T05-slow" && e.Seq < frame.Before.Seq);
        long slowEndsAfter = events.Count(e => e.Kind == "callback-end" && e.Name == "T05-slow" && e.Seq < frame.After.Seq);
        if (normalBefore != normalEndsBefore || normalAfter != normalEndsAfter
            || slowBefore != slowEndsBefore || slowAfter != slowEndsAfter)
            throw new IncompleteException(
                $"T05 {frameName} 的完成计数与原始 callback-end 记录不一致"
                + $"（normal {normalBefore}/{normalEndsBefore}->{normalAfter}/{normalEndsAfter}，"
                + $"slow {slowBefore}/{slowEndsBefore}->{slowAfter}/{slowEndsAfter}）。");
        return (normalAfter - normalBefore, slowAfter - slowBefore);
    }

    static bool T05InFrame(EventRecord ev, (EventRecord Before, EventRecord After) frame)
    {
        return ev.Seq > frame.Before.Seq && ev.Seq < frame.After.Seq;
    }

    static void CheckT05(IReadOnlyList<EventRecord> events, RuntimeFacts facts, ScenarioResult result)
    {
        var reset = NeedCall(events, "reset", "required", "T05 的 Reset");
        var hook = NeedHookMounted(events, 0);
        if (!hook.GetBool("value")) throw new IncompleteException("T05 没有设置 HookMounted=true。");
        var start = NeedCall(events, "startDriver", "required", "T05 的 StartDriver");
        if (events.Count(e => e.Kind == "call" && e.Name == "startDriver" && e.Get("phase") == "required") != 1)
            throw new IncompleteException("T05 的 StartDriver 调用次数不是 1。");
        if (events.Any(e => e.Kind == "call" && e.Name == "reset" && e.Seq > reset.Seq)
            || events.Any(e => e.Kind == "call" && e.Name == "stopPump"))
            throw new IncompleteException("T05 在观察过程中调用了 Reset 或 StopPump，不符合“不停止、不重置”的交接前提。");
        NeedOne(events, e => e.Kind == "register" && e.Name == "T05-normal", "T05 普通任务登记项");
        NeedOne(events, e => e.Kind == "register" && e.Name == "T05-slow", "T05 慢任务登记项");
        int mainThread = events[0].ThreadId;
        double startReturned = start.GetDouble("returnedAtMs", -1);
        if (startReturned < 0) throw new IncompleteException("T05 的 StartDriver 记录缺少返回时刻。");
        double thresholdAt = EarliestFallback(start, facts);

        var waitPump = NeedOne(events, e => e.Kind == "wait" && e.Name == "pumpReady", "T05 备用线程接管等待记录");
        var pumpWait = T05Wait(waitPump, ScenarioRunner.T05PumpWaitMs, "T05 备用线程接管等待");
        if (!pumpWait.Found)
        {
            if (events.Any(e => e.Kind == "callback-start" && e.Ms <= waitPump.Ms))
                throw new IncompleteException("T05 记录称备用线程未接管，但原始事件已有任务回调。");
            result.StableLines.Add(
                $"T05 阶段A：HookMounted=true、全程无帧；等待 {Ms(pumpWait.Waited)}ms（上限 {pumpWait.Limit}ms）后备用线程仍未执行任何普通/慢任务。");
            AddNew(result, "PUMP_NOT_TAKEN_OVER",
                $"T05 在钩子挂接且无帧的情况下，等待 {pumpWait.Limit}ms 后备用线程没有实际执行任务。");
            result.DynamicLines.Add(
                $"动态：T05 StartDriver 返回后等待备用线程接管 {Ms(pumpWait.Waited)}ms；阈值 {facts.SilentThresholdMs}ms；"
                + $"普通任务完成 {events.Count(e => e.Kind == "callback-end" && e.Name == "T05-normal")}、"
                + $"慢任务完成 {events.Count(e => e.Kind == "callback-end" && e.Name == "T05-slow")}。");
            return;
        }

        if (!events.Any(e => e.Kind == "callback-end" && e.Name == "T05-normal" && e.Seq < waitPump.Seq)
            || !events.Any(e => e.Kind == "callback-end" && e.Name == "T05-slow" && e.Seq < waitPump.Seq))
            throw new IncompleteException("T05 的备用线程接管等待记录与原始普通/慢任务完成记录不一致。");

        var waitSlow = NeedOne(events, e => e.Kind == "wait" && e.Name == "slowEntry", "T05 慢任务进入等待记录");
        var slowWait = T05Wait(waitSlow, ScenarioRunner.T05SlowEntryWaitMs, "T05 慢任务进入等待");
        if (!slowWait.Found)
        {
            if (events.Any(e => e.Kind == "callback-start" && e.Name == "T05-slow" && e.Get("blocked") == "true"))
                throw new IncompleteException("T05 记录称慢任务未进入，但原始事件已有慢任务阻塞开始记录。");
            result.StableLines.Add(
                $"T05 阶段A：备用线程已实际执行任务；阶段C：等待 {Ms(slowWait.Waited)}ms 后慢任务仍未进入门闩。");
            AddNew(result, "SLOW_TASK_NOT_ENTERED",
                $"T05 在备用线程接管并等待 {slowWait.Limit}ms 后，慢任务没有进入用于交接的门闩。");
            result.DynamicLines.Add(
                $"动态：T05 慢任务进入等待上限 {slowWait.Limit}ms，实际等待 {Ms(slowWait.Waited)}ms。");
            return;
        }

        var waitSlowEnd = NeedOne(events, e => e.Kind == "wait" && e.Name == "slowEnded", "T05 慢任务结束等待记录");
        var slowEndWait = T05Wait(waitSlowEnd, ScenarioRunner.T05SlowEndWaitMs, "T05 慢任务结束等待");
        if (!slowEndWait.Found)
        {
            if (events.Any(e => e.Kind == "callback-end" && e.Name == "T05-slow" && e.Get("blocked") == "true"))
                throw new IncompleteException("T05 记录称慢任务未结束，但原始事件已有阻塞慢任务的结束记录。");
            result.StableLines.Add(
                $"T05 阶段C：慢任务已进入门闩，但释放后等待 {Ms(slowEndWait.Waited)}ms 仍未结束。");
            AddNew(result, "SLOW_TASK_NOT_ENDED",
                $"T05 释放慢任务门闩后等待 {slowEndWait.Limit}ms，阻塞中的慢任务仍未结束。");
            result.DynamicLines.Add(
                $"动态：T05 慢任务结束等待上限 {slowEndWait.Limit}ms，实际等待 {Ms(slowEndWait.Waited)}ms。");
            return;
        }

        var handoff = NeedFrame(events, "Handoff", 0);
        var f2 = NeedFrame(events, "F2", 0);
        var f3 = NeedFrame(events, "F3", 0);
        if (!(handoff.After.Seq < f2.Before.Seq && f2.After.Seq < f3.Before.Seq))
            throw new IncompleteException("T05 的首帧、F2、F3 顺序不正确。");
        if (!(waitPump.Seq < handoff.Before.Seq && waitSlow.Seq < handoff.Before.Seq
            && handoff.After.Seq < waitSlowEnd.Seq))
            throw new IncompleteException("T05 的备用线程接管、慢任务进入、首帧与慢任务结束次序不正确。");

        var onFrames = events.Where(e => e.Kind == "call" && e.Name == "onFrame").ToList();
        if (onFrames.Count != 3)
            throw new IncompleteException($"T05 应发送首帧、F2、F3 三次 OnFrame，实际记录 {onFrames.Count} 次。");
        var onHandoff = NeedOne(events, e => e.Kind == "call" && e.Name == "onFrame" && e.Get("frame") == "Handoff", "T05 首帧调用记录");
        var onF2 = NeedOne(events, e => e.Kind == "call" && e.Name == "onFrame" && e.Get("frame") == "F2", "T05 F2 调用记录");
        var onF3 = NeedOne(events, e => e.Kind == "call" && e.Name == "onFrame" && e.Get("frame") == "F3", "T05 F3 调用记录");
        if (onFrames.Any(e => e.ThreadId != mainThread))
            throw new IncompleteException("T05 的 OnFrame 不由主线程调用，不能代表游戏线程恢复。");
        foreach (var (frameName, frame, call) in new[]
                 {
                     ("Handoff", handoff, onHandoff),
                     ("F2", f2, onF2),
                     ("F3", f3, onF3),
                 })
        {
            if (!(frame.Before.Seq < call.Seq && call.Seq < frame.After.Seq))
                throw new IncompleteException($"T05 {frameName} 的 OnFrame 调用记录不在前后快照之间。");
        }

        var statePump = NeedState(events, "pumpConfirmed", 0, "T05 接管确认状态");
        var stateArmed = NeedState(events, "slowArmed", 0, "T05 慢任务已准备状态");
        var stateBefore = NeedState(events, "beforeHandoff", 0, "T05 交接前状态");
        var stateAfter = NeedState(events, "afterHandoff", 0, "T05 交接后状态");
        var statePost = NeedState(events, "postHandoffWait", 0, "T05 交接后无帧等待状态");
        var stateRelease = NeedState(events, "slowRelease", 0, "T05 释放慢任务状态");
        var stateSlowEnd = NeedState(events, "afterSlowEnd", 0, "T05 慢任务结束状态");
        var stateFinal = NeedState(events, "final", 0, "T05 最终状态");
        if (statePump.Get("mode") != "pump" || stateBefore.Get("mode") != "pump"
            || stateAfter.Get("mode") != "game-frame" || statePost.Get("mode") != "game-frame"
            || stateSlowEnd.Get("mode") != "game-frame" || stateFinal.Get("mode") != "game-frame")
            throw new IncompleteException("T05 记录的驱动状态与备用线程/游戏帧交接阶段不一致。");
        if (statePump.GetLong("normalCompleted", -1) < 1 || statePump.GetLong("slowCompleted", -1) < 1)
            throw new IncompleteException("T05 接管确认状态缺少普通/慢任务完成次数。");
        if (stateArmed.Get("armed") != "true")
            throw new IncompleteException("T05 慢任务准备状态不是 armed=true。");
        if (!(waitPump.Seq < statePump.Seq && stateArmed.Seq < waitSlow.Seq
            && stateBefore.Seq < handoff.Before.Seq && stateAfter.Seq > handoff.After.Seq
            && statePost.Seq > stateAfter.Seq && stateRelease.Seq > statePost.Seq
            && stateSlowEnd.Seq > stateRelease.Seq && stateFinal.Seq > f3.After.Seq))
            throw new IncompleteException("T05 的阶段状态记录次序不正确。");

        var preStarts = events.Where(e => e.Kind == "callback-start" && e.Seq < handoff.Before.Seq).ToList();
        var pumpPreStarts = preStarts.Where(e => IsPumpThread(e, mainThread)).ToList();
        var pumpNormalStarts = pumpPreStarts.Where(e => e.Name == "T05-normal").ToList();
        var pumpSlowStarts = pumpPreStarts.Where(e => e.Name == "T05-slow").ToList();
        if (preStarts.Any(e => !IsPumpThread(e, mainThread)))
            AddNew(result, "WRONG_THREAD", "T05 备用线程接管阶段、首帧之前出现了非 GameFrameTickPump 的任务回调。",
                preStarts.Where(e => !IsPumpThread(e, mainThread))
                    .Select(e => $"{e.Name} 线程 {e.ThreadId}/{e.ThreadName}").ToArray());
        if (pumpNormalStarts.Count == 0 || pumpSlowStarts.Count == 0)
            throw new IncompleteException("T05 接管等待已记录，但原始事件中缺少备用线程执行普通/慢任务的开始记录。");
        var firstPumpStart = pumpPreStarts.OrderBy(e => e.Seq).First();
        if (preStarts.Any(e => e.Ms < thresholdAt))
            AddNew(result, "FALLBACK_TOO_EARLY",
                $"T05 在静默阈值 {facts.SilentThresholdMs}ms 之前就出现了任务回调。",
                preStarts.Where(e => e.Ms < thresholdAt).Select(e => $"{e.Name} {Ms(e.Ms)}ms").ToArray());

        var blockedStarts = events.Where(e => e.Kind == "callback-start" && e.Name == "T05-slow" && e.Get("blocked") == "true").ToList();
        if (blockedStarts.Count != 1)
            throw new IncompleteException($"T05 阻塞慢任务开始记录应恰好 1 次，实际 {blockedStarts.Count} 次。");
        var blockedStart = blockedStarts[0];
        if (blockedStart.Seq > waitSlow.Seq)
            throw new IncompleteException("T05 慢任务进入等待记录早于阻塞慢任务的实际开始。");
        if (!IsPumpThread(blockedStart, mainThread))
            AddNew(result, "WRONG_THREAD", "T05 进入门闩的慢任务不是由备用线程执行。");
        var blockedEnds = events.Where(e => e.Kind == "callback-end" && e.Name == "T05-slow"
            && e.Get("execution") == blockedStart.Get("execution")).ToList();
        if (blockedEnds.Count != 1)
            throw new IncompleteException($"T05 阻塞慢任务 execution={blockedStart.Get("execution")} 应有 1 条结束记录，实际 {blockedEnds.Count} 条。");
        var blockedEnd = blockedEnds[0];
        if (blockedEnd.Seq > waitSlowEnd.Seq)
            throw new IncompleteException("T05 慢任务结束等待记录早于阻塞慢任务的实际结束。");
        if (blockedStart.Seq >= handoff.Before.Seq || blockedEnd.Seq <= handoff.Before.Seq)
            throw new IncompleteException("T05 首帧交接时慢任务没有处于“已开始、未结束”的状态。");
        if (blockedEnd.ThreadId != blockedStart.ThreadId || blockedEnd.ThreadName != blockedStart.ThreadName)
            throw new IncompleteException("T05 阻塞慢任务的开始和结束线程不一致。");
        if (stateBefore.GetLong("blockedExecution", -1) != blockedStart.GetLong("execution", -1)
            || stateBefore.GetLong("activeSlow", -1) < 1
            || stateRelease.GetLong("blockedExecution", -1) != blockedStart.GetLong("execution", -1))
            throw new IncompleteException("T05 交接前状态/释放状态与阻塞慢任务记录不一致。");
        if (stateSlowEnd.GetLong("activeSlow", -1) != 0 || stateFinal.GetLong("activeSlow", -1) != 0
            || stateFinal.GetLong("activeNormal", -1) != 0 || stateFinal.GetLong("activeTotal", -1) != 0)
            throw new IncompleteException("T05 慢任务结束或最终状态下仍有任务在执行。");

        var handoffCounts = T05CheckFrameCounts(events, handoff, "Handoff");
        var f2Counts = T05CheckFrameCounts(events, f2, "F2");
        var f3Counts = T05CheckFrameCounts(events, f3, "F3");
        var handoffStarts = events.Where(e => e.Kind == "callback-start" && T05InFrame(e, handoff)).ToList();
        var handoffNormalStarts = handoffStarts.Where(e => e.Name == "T05-normal").ToList();
        if (handoffCounts.Normal != 1)
            AddNew(result, handoffCounts.Normal == 0 ? "NORMAL_HANDOFF_MISSED" : "NORMAL_HANDOFF_DUPLICATED",
                $"T05 首帧中普通任务完成增量为 {handoffCounts.Normal}，预期为 1。");

        foreach (var (frameName, counts, expectedNormal, expectedSlow) in new[]
                 {
                     ("F2", f2Counts, 1L, 1L),
                     ("F3", f3Counts, 1L, 1L),
                 })
        {
            if (counts.Normal != expectedNormal)
                AddNew(result, counts.Normal < expectedNormal ? "FRAME_TASK_MISSED" : "FRAME_TASK_DUPLICATED",
                    $"T05 {frameName} 普通任务完成增量 {counts.Normal}，预期 {expectedNormal}。");
            if (counts.Slow != expectedSlow)
                AddNew(result, counts.Slow < expectedSlow ? "FRAME_TASK_MISSED" : "FRAME_TASK_DUPLICATED",
                    $"T05 {frameName} 慢任务完成增量 {counts.Slow}，预期 {expectedSlow}。");
        }

        var startsAfterHandoff = events.Where(e => e.Kind == "callback-start" && e.Seq > handoff.Before.Seq).ToList();
        var pumpStartsAfterHandoff = startsAfterHandoff.Where(e => IsPumpThread(e, mainThread)).ToList();
        var wrongThreadAfterHandoff = startsAfterHandoff.Where(e => e.ThreadId != mainThread).ToList();
        if (pumpStartsAfterHandoff.Count > 0)
            AddNew(result, "PUMP_CONTINUED_AFTER_HANDOFF",
                "T05 首帧交接后备用线程仍启动了新的任务。",
                pumpStartsAfterHandoff.GroupBy(e => e.Name)
                    .Select(g => $"{g.Key} 新开始 {g.Count()} 次，首个时间 {Ms(g.OrderBy(e => e.Seq).First().Ms)}ms").ToArray());
        if (wrongThreadAfterHandoff.Count > 0)
            AddNew(result, "WRONG_THREAD",
                "T05 首帧交接后的任务回调没有全部发生在游戏帧主线程上。",
                wrongThreadAfterHandoff.GroupBy(e => $"{e.Name}@{e.ThreadId}/{e.ThreadName}")
                    .Select(g => $"{g.Key} 共 {g.Count()} 次").ToArray());
        var outsideFrames = startsAfterHandoff
            .Where(e => !T05InFrame(e, handoff) && !T05InFrame(e, f2) && !T05InFrame(e, f3)).ToList();
        if (outsideFrames.Count > 0)
            AddNew(result, "CALLBACK_OUTSIDE_FRAMES",
                "T05 首帧交接后的无帧时段仍有任务回调开始。",
                outsideFrames.GroupBy(e => e.Name).Select(g => $"{g.Key} 额外回调 {g.Count()} 次").ToArray());

        var threadExit = NeedOne(events, e => e.Kind == "thread-exit" && e.Name == "T05-pump", "T05 备用线程退出记录");
        if (!threadExit.GetBool("threadObserved"))
            throw new IncompleteException("T05 已抓到阻塞慢任务，却没有记录到备用线程。");
        if (!threadExit.GetBool("joined"))
            AddNew(result, "BACKUP_NOT_EXITED", "T05 首帧交接后，旧备用线程没有在限定时间内退出。");
        if (threadExit.GetOrEmpty("pumpThreadName") != PumpThreadName)
            AddNew(result, "WRONG_THREAD", $"T05 被记录的备用线程名是 {threadExit.GetOrEmpty("pumpThreadName")}，不是 {PumpThreadName}。");
        if (threadExit.Seq < blockedEnd.Seq)
            throw new IncompleteException("T05 备用线程退出记录早于阻塞慢任务结束。");

        // 逐项核对开始/结束配对与并发上限。备用线程的阻塞慢任务和游戏帧里的普通任务可以总并发为 2，
        // 但同一个登记项绝不允许同时出现两个回调。
        var open = new Dictionary<string, (EventRecord Start, int ThreadId, string ThreadName)>(StringComparer.Ordinal);
        int activeNormal = 0, activeSlow = 0, activeTotal = 0;
        int maxNormal = 0, maxSlow = 0, maxTotal = 0;
        int normalStartsTotal = 0, normalEndsTotal = 0, slowStartsTotal = 0, slowEndsTotal = 0;
        foreach (var ev in events.OrderBy(e => e.Seq))
        {
            if (ev.Kind == "callback-start" && ev.Name is "T05-normal" or "T05-slow")
            {
                string execution = ev.GetOrEmpty("execution");
                if (string.IsNullOrEmpty(execution))
                    throw new IncompleteException("T05 任务开始记录缺少 execution。");
                string key = ev.Name + "#" + execution;
                if (open.ContainsKey(key))
                    throw new IncompleteException("T05 出现重复的 execution 开始记录：" + key);
                open[key] = (ev, ev.ThreadId, ev.ThreadName);
                if (ev.Name == "T05-normal") { normalStartsTotal++; activeNormal++; }
                else { slowStartsTotal++; activeSlow++; }
                activeTotal++;
                maxNormal = Math.Max(maxNormal, activeNormal);
                maxSlow = Math.Max(maxSlow, activeSlow);
                maxTotal = Math.Max(maxTotal, activeTotal);
            }
            else if (ev.Kind == "callback-end" && ev.Name is "T05-normal" or "T05-slow")
            {
                string key = ev.Name + "#" + ev.GetOrEmpty("execution");
                if (!open.TryGetValue(key, out var opened))
                    throw new IncompleteException("T05 出现没有对应开始的结束记录：" + key);
                if (opened.ThreadId != ev.ThreadId || opened.ThreadName != ev.ThreadName)
                    throw new IncompleteException("T05 同一次执行在线程不同的线程上结束：" + key);
                open.Remove(key);
                if (ev.Name == "T05-normal") { normalEndsTotal++; activeNormal--; }
                else { slowEndsTotal++; activeSlow--; }
                activeTotal--;
            }
        }
        if (open.Count > 0)
            AddNew(result, "CALLBACK_INCOMPLETE",
                $"T05 有 {open.Count} 次任务回调没有完整结束记录。",
                open.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        if (maxNormal > 1)
            AddNew(result, "NORMAL_TASK_OVERLAP", $"T05 普通任务最大同时执行数为 {maxNormal}，同一个登记项出现重叠。");
        if (maxSlow > 1)
            AddNew(result, "SLOW_TASK_OVERLAP", $"T05 慢任务最大同时执行数为 {maxSlow}，同一个登记项出现重叠。");

        result.StableLines.Add(
            $"T05 阶段A：HookMounted=true、全程无帧；静默阈值 {facts.SilentThresholdMs}ms；"
            + $"备用线程已执行普通任务和慢任务，首个回调线程={firstPumpStart.ThreadName}，发生在阈值后={firstPumpStart.Ms >= thresholdAt}。");
        result.StableLines.Add(
            $"T05 阶段B：主线程发送首帧 Handoff；普通任务完成增量 {handoffCounts.Normal}，该帧普通任务开始 {handoffNormalStarts.Count} 次、线程均为主线程="
            + $"{handoffNormalStarts.Count > 0 && handoffNormalStarts.All(e => e.ThreadId == mainThread)}；"
            + $"首帧交接后备用线程新开始 {pumpStartsAfterHandoff.Count} 次。");
        result.StableLines.Add(
            $"T05 阶段C：阻塞慢任务在首帧前开始、交接时仍在执行；"
            + $"开始线程={blockedStart.ThreadName}，结束线程={blockedEnd.ThreadName}；"
            + $"释放后结束={blockedEnd.Seq > stateRelease.Seq}；同任务最大并发 normal={maxNormal}、slow={maxSlow}、总最大并发={maxTotal}。");
        result.StableLines.Add(
            $"T05 延续：F2 完成增量 normal={f2Counts.Normal}、slow={f2Counts.Slow}；F3 完成增量 normal={f3Counts.Normal}、slow={f3Counts.Slow}；"
            + $"所有首帧后任务回调均在主线程={wrongThreadAfterHandoff.Count == 0}；备用线程退出={threadExit.GetBool("joined")}；"
            + $"首帧后无帧时段新回调={outsideFrames.Count}。");
        result.StableLines.Add(
            $"T05 回调记录：每个开始都有对应结束={open.Count == 0}；驱动状态 pump->game-frame 已由场景状态记录。");

        // 首帧前的备用线程运行次数随调度变化，连带改变累计数和执行编号。逐次核验后只比较交接行为。
        result.DynamicLines.Add(
            $"动态：T05 首帧前备用线程 {firstPumpStart.ThreadId}/{firstPumpStart.ThreadName}，普通任务 {pumpNormalStarts.Count} 次、慢任务 {pumpSlowStarts.Count} 次；"
            + $"主线程 {mainThread} 首帧普通任务完成数 {handoff.Before.GetLong("T05-normal", -1)}->{handoff.After.GetLong("T05-normal", -1)}；"
            + $"阻塞慢任务 execution={blockedStart.GetOrEmpty("execution")}，开始/结束线程 {blockedStart.ThreadId}/{blockedEnd.ThreadId}；"
            + $"普通任务开始/结束 {normalStartsTotal}/{normalEndsTotal}，慢任务开始/结束 {slowStartsTotal}/{slowEndsTotal}。");
        result.DynamicLines.Add(
            $"动态：T05 StartDriver 返回 {Ms(startReturned)}ms，首次备用线程回调相对返回 {Ms(firstPumpStart.Ms - startReturned)}ms；"
            + $"等待接管 {Ms(pumpWait.Waited)}ms；首帧 Handoff 调用于 {Ms(onHandoff.GetDouble("calledAtMs", -1))}ms、返回 {Ms(onHandoff.GetDouble("returnedAtMs", -1))}ms；"
            + $"阻塞慢任务开始 {Ms(blockedStart.Ms)}ms、结束 {Ms(blockedEnd.Ms)}ms；等待慢任务进入 {Ms(slowWait.Waited)}ms、释放后等待结束 {Ms(slowEndWait.Waited)}ms；"
            + $"F2 调用于 {Ms(onF2.GetDouble("calledAtMs", -1))}ms，F3 调用于 {Ms(onF3.GetDouble("calledAtMs", -1))}ms；"
            + $"备用线程 {threadExit.GetOrEmpty("pumpThreadId")}/{threadExit.GetOrEmpty("pumpThreadName")}；"
            + $"普通/慢任务回调次数 {normalStartsTotal}/{slowStartsTotal}，总最大并发 {maxTotal}。");
    }
}
