using System.Text.Json;

namespace WkAccess.A11y;

public sealed class DeliveryItem
{
    public int Seq { get; set; }
    public string Text { get; set; } = "";
    public int InputIndex { get; set; }
    public string Channel { get; set; } = "";
    public string Role { get; set; } = "";
    public string RawText { get; set; } = "";
}

public sealed class CountMismatch
{
    public MessageSpec Spec { get; set; } = new();
    public int Expected { get; set; }
    public int Actual { get; set; }
}

public sealed class UnknownOutput
{
    public int Seq { get; set; }
    public string Raw { get; set; } = "";
    public string Channel { get; set; } = "";
}

public sealed class DeliveryAnalysis
{
    public List<string> ExpectedSequence { get; set; } = new();
    public List<DeliveryItem> Actual { get; set; } = new();
    public List<CountMismatch> Missing { get; set; } = new();
    public List<CountMismatch> Extra { get; set; } = new();
    public List<string> OutOfOrder { get; set; } = new();
    public List<UnknownOutput> UnknownOutputs { get; set; } = new();
}

public sealed class CheckResult
{
    public string ScenarioId { get; set; } = "";
    public string Title { get; set; } = "";
    public bool ToolFailure { get; set; }
    public string Error { get; set; } = "";
    public int ExitCode { get; set; }
    public List<Issue> Known { get; set; } = new();
    public List<Issue> New { get; set; } = new();
    public DeliveryAnalysis Delivery { get; set; } = new();
}

public static class Checker
{
    public static List<KnownIssueDef> LoadKnownIssues(string path)
    {
        string text = File.ReadAllText(path);
        var file = JsonSerializer.Deserialize<KnownIssuesFile>(text, JsonDefaults.Options);
        if (file == null) throw new InvalidDataException("known-issues.json 不是合法对象");
        foreach (var def in file.Issues)
        {
            if (string.IsNullOrEmpty(def.Id) || string.IsNullOrEmpty(def.Scenario)
                || string.IsNullOrEmpty(def.Problem) || string.IsNullOrEmpty(def.Role)
                || string.IsNullOrEmpty(def.Condition))
                throw new InvalidDataException("known-issues.json 存在缺少必填字段的条目");
        }
        return file.Issues;
    }

    public static CheckResult Check(ScenarioSpec spec, IReadOnlyList<EventRecord> allEvents,
                                    IReadOnlyList<KnownIssueDef> knownDefs)
    {
        var result = new CheckResult { ScenarioId = spec.Id, Title = spec.Title };
        var events = allEvents.Where(e => e.Scenario == spec.Id).OrderBy(e => e.Seq).ToList();
        bool hasStart = events.Any(e => e.Kind == "scenario-start");
        bool hasEnd = events.Any(e => e.Kind == "scenario-end");
        if (!hasStart || !hasEnd)
        {
            result.ToolFailure = true;
            result.Error = "缺少 scenario-start 或 scenario-end 记录，无法确认场景完整执行";
            result.ExitCode = 4;
            return result;
        }

        var analysis = Analyze(spec, events);
        result.Delivery = analysis;
        var issues = new List<Issue>();

        foreach (var unknown in analysis.UnknownOutputs)
            AddIssue(issues, spec.Id, "UnknownOutput",
                     $"通道收到无法识别的文本，序号 {unknown.Seq}，通道 {unknown.Channel}，原文：{unknown.Raw}",
                     messageText: unknown.Raw);

        foreach (var missing in analysis.Missing)
        {
            string detail = $"预期 {missing.Expected} 次，实际 {missing.Actual} 次";
            if (spec.Id == "F01" && missing.Spec.Role == "Current")
            {
                var failed = events.FirstOrDefault(e => e.Kind == "direct-result"
                    && e.InputIndex == missing.Spec.Index && e.Result == "Failed");
                detail += failed == null
                    ? "；缺少直连失败证据"
                    : $"；直连失败证据：错误码 {failed.ErrorCode}，尝试 {failed.Attempts} 次，被打断={failed.Interrupted}";
            }
            AddIssue(issues, spec.Id, "Missing", detail, missing.Spec);
        }

        foreach (var extra in analysis.Extra)
        {
            if (extra.Expected == 0)
                AddIssue(issues, spec.Id, "Replay",
                         $"该消息预期 0 次，实际送达 {extra.Actual} 次（被打断的当前句不应被补播）",
                         extra.Spec);
            else
                AddIssue(issues, spec.Id, "Duplicate",
                         $"预期 {extra.Expected} 次，实际 {extra.Actual} 次", extra.Spec);
        }

        foreach (var order in analysis.OutOfOrder)
            AddIssue(issues, spec.Id, "OutOfOrder", order);

        // 通道核对：只有在消息本身预期出现时才检查通道。
        foreach (var delivery in analysis.Actual)
        {
            var message = spec.Messages.FirstOrDefault(m => m.Text == delivery.Text);
            if (message == null) continue;
            int expectedCount = spec.Messages.Where(m => m.Text == delivery.Text).Sum(m => m.ExpectedCount);
            if (expectedCount == 0) continue;
            if (message.ExpectedChannel == "Any") continue;
            if (!string.Equals(delivery.Channel, message.ExpectedChannel, StringComparison.Ordinal))
                AddIssue(issues, spec.Id, "WrongChannel",
                         $"预期通道 {message.ExpectedChannel}，实际通道 {delivery.Channel}", message);
        }

        CheckScenario(spec, events, allEvents, analysis, issues);

        foreach (var issue in issues)
        {
            if (TryMatchKnown(issue, knownDefs, events, out var matched))
            {
                issue.Known = true;
                issue.KnownId = matched!.Id;
                result.Known.Add(issue);
            }
            else
            {
                result.New.Add(issue);
            }
        }

        result.ExitCode = result.New.Count > 0 ? 3 : result.Known.Count > 0 ? 2 : 0;
        return result;
    }

    static DeliveryAnalysis Analyze(ScenarioSpec spec, List<EventRecord> events)
    {
        var analysis = new DeliveryAnalysis();
        analysis.ExpectedSequence = spec.Messages
            .Where(m => m.ExpectedCount > 0)
            .SelectMany(m => Enumerable.Repeat(m.Text, m.ExpectedCount))
            .ToList();
        var expectedCounts = analysis.ExpectedSequence
            .GroupBy(t => t, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var knownTexts = spec.Messages.Select(m => m.Text).ToHashSet(StringComparer.Ordinal);
        var actualCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var ev in events)
        {
            if (ev.Kind == "direct-result" && ev.Result == "Marked")
            {
                var message = spec.FindByIndex(ev.InputIndex);
                if (message == null || message.Text != ev.Text)
                {
                    analysis.UnknownOutputs.Add(new UnknownOutput
                        { Seq = ev.Seq, Raw = ev.Text, Channel = "Direct" });
                    continue;
                }
                AddDelivery(analysis, actualCounts, ev.Seq, message.Text, "Direct",
                            message.Index, message.Role, ev.Text);
            }
            else if (ev.Kind == "tolk-receive" && ev.Role == "passive")
            {
                var parsed = ParseTolkText(ev.Text, spec.Messages);
                if (parsed == null)
                {
                    analysis.UnknownOutputs.Add(new UnknownOutput
                        { Seq = ev.Seq, Raw = ev.Text, Channel = "Tolk" });
                    continue;
                }
                foreach (var message in parsed)
                    AddDelivery(analysis, actualCounts, ev.Seq, message.Text, "Tolk",
                                message.Index, message.Role, ev.Text);
            }
        }

        var allTexts = expectedCounts.Keys.Union(actualCounts.Keys).Union(knownTexts).ToList();
        foreach (var text in allTexts)
        {
            int expected = expectedCounts.GetValueOrDefault(text, 0);
            int actual = actualCounts.GetValueOrDefault(text, 0);
            if (actual < expected)
            {
                analysis.Missing.Add(new CountMismatch
                {
                    Spec = spec.Messages.First(m => m.Text == text),
                    Expected = expected,
                    Actual = actual,
                });
            }
            else if (actual > expected)
            {
                analysis.Extra.Add(new CountMismatch
                {
                    Spec = spec.Messages.First(m => m.Text == text),
                    Expected = expected,
                    Actual = actual,
                });
            }
        }

        // 先按预期出现次数裁掉多余副本，再把剩下的实际序列与预期序列做子序列比较：
        // 只有 B 缺失时不会把 C、D 误报成乱序；C、D 互换会报乱序。
        var trimmed = new List<string>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var delivery in analysis.Actual)
        {
            int expected = expectedCounts.GetValueOrDefault(delivery.Text, 0);
            if (expected == 0) continue;
            seen.TryGetValue(delivery.Text, out int count);
            count++;
            seen[delivery.Text] = count;
            if (count <= expected) trimmed.Add(delivery.Text);
        }
        if (!IsSubsequence(trimmed, analysis.ExpectedSequence))
        {
            analysis.OutOfOrder.Add(
                $"实际顺序：{string.Join(" → ", trimmed)}；预期顺序：{string.Join(" → ", analysis.ExpectedSequence)}");
        }
        return analysis;
    }

    static void AddDelivery(DeliveryAnalysis analysis, Dictionary<string, int> actualCounts,
                            int seq, string text, string channel, int inputIndex, string role, string raw)
    {
        analysis.Actual.Add(new DeliveryItem
        {
            Seq = seq,
            Text = text,
            InputIndex = inputIndex,
            Channel = channel,
            Role = role,
            RawText = raw,
        });
        actualCounts.TryGetValue(text, out int count);
        actualCounts[text] = count + 1;
    }

    /// <summary>
    /// 把 Tolk 实际收到的原文按“预先声明的消息原文”精确核对。
    /// 允许一次发送多句（用“。”连接），也允许逐句发送；不按“。”盲拆，正文里的句号不会被误当成新消息。
    /// 无法完全匹配时返回 null，由调用方记为未知输出。
    /// </summary>
    static List<MessageSpec>? ParseTolkText(string raw, List<MessageSpec> messages)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        var candidates = messages
            .GroupBy(m => m.Text, StringComparer.Ordinal)
            .Select(g => g.First())
            .Where(m => m.Text.Length > 0)
            .ToList();

        // 从尾部求完整切分，避免较长的前缀吞掉下一句。多种切法都成立时保留原文，拒绝猜测。
        var ways = new int[raw.Length + 1];
        var chosen = new MessageSpec?[raw.Length];
        ways[raw.Length] = 1;
        for (int pos = raw.Length - 1; pos >= 0; pos--)
        {
            if (pos != 0 && raw[pos - 1] != '。') continue;
            foreach (var candidate in candidates)
            {
                if (!raw.AsSpan(pos).StartsWith(candidate.Text, StringComparison.Ordinal)) continue;
                int end = pos + candidate.Text.Length;
                if (end != raw.Length && (raw[end] != '。' || end + 1 == raw.Length)) continue;
                int next = end == raw.Length ? end : end + 1;
                if (ways[next] == 0) continue;
                chosen[pos] = candidate;
                ways[pos] = Math.Min(2, ways[pos] + ways[next]);
            }
        }
        if (ways[0] != 1) return null;
        var result = new List<MessageSpec>();
        for (int pos = 0; pos < raw.Length;)
        {
            var message = chosen[pos]!;
            result.Add(message);
            pos += message.Text.Length + 1;
        }
        return result;
    }

    static bool IsSubsequence(List<string> actual, List<string> expected)
    {
        int j = 0;
        foreach (var item in actual)
        {
            while (j < expected.Count && !string.Equals(expected[j], item, StringComparison.Ordinal)) j++;
            if (j >= expected.Count) return false;
            j++;
        }
        return true;
    }

    static void AddIssue(List<Issue> issues, string scenario, string category, string detail,
                         MessageSpec? message = null, string? messageText = null)
    {
        issues.Add(new Issue
        {
            Scenario = scenario,
            Category = category,
            InputIndex = message?.Index ?? 0,
            Role = message?.Role ?? "",
            Message = message?.Text ?? messageText ?? "",
            Detail = detail,
        });
    }

    static bool TryMatchKnown(Issue issue, IReadOnlyList<KnownIssueDef> defs,
                              IReadOnlyList<EventRecord> events, out KnownIssueDef? matched)
    {
        matched = null;
        if (issue.Scenario != "F01" || issue.Category != "Missing" || issue.Role != "Current") return false;
        foreach (var def in defs)
        {
            if (!string.Equals(def.Scenario, issue.Scenario, StringComparison.Ordinal)) continue;
            if (!string.Equals(def.Problem, issue.Category, StringComparison.Ordinal)) continue;
            if (!string.Equals(def.Role, issue.Role, StringComparison.Ordinal)) continue;
            if (!string.Equals(def.Condition, "DirectFailedBeforeSpeech", StringComparison.OrdinalIgnoreCase))
                continue;

            var failed = events.FirstOrDefault(e => e.Kind == "direct-result"
                && e.InputIndex == issue.InputIndex && e.Result == "Failed"
                && e.Text == issue.Message && e.Role == issue.Role && e.Attempts > 0
                && e.ErrorCode == 1717 && e.ErrorCode == def.ErrorCode && !e.Interrupted);
            if (failed == null) continue;
            var enter = events.LastOrDefault(e => e.Kind == "direct-enter"
                && e.InputIndex == issue.InputIndex && e.Text == issue.Message
                && e.Role == issue.Role && e.Seq < failed.Seq);
            if (enter == null) continue;
            bool interrupted = events.Any(e => e.Kind == "active-notify"
                && e.Seq > enter.Seq && e.Seq < failed.Seq);
            if (interrupted) continue;
            matched = def;
            return true;
        }
        return false;
    }

    static int Count(List<EventRecord> events, string kind, Func<EventRecord, bool>? predicate = null)
        => events.Count(e => e.Kind == kind && (predicate == null || predicate(e)));

    static bool Any(List<EventRecord> events, string kind, Func<EventRecord, bool>? predicate = null)
        => events.Any(e => e.Kind == kind && (predicate == null || predicate(e)));

    static EventRecord? First(List<EventRecord> events, string kind, Func<EventRecord, bool>? predicate = null)
        => events.FirstOrDefault(e => e.Kind == kind && (predicate == null || predicate(e)));

    static void CheckScenario(ScenarioSpec spec, List<EventRecord> events,
                              IReadOnlyList<EventRecord> allEvents, DeliveryAnalysis analysis,
                              List<Issue> issues)
    {
        string id = spec.Id;
        int probe = Count(events, "probe");
        int disable = Count(events, "disable");
        int directEnter = Count(events, "direct-enter");
        int tolkPassive = Count(events, "tolk-receive", e => e.Role == "passive");
        int tolkActive = Count(events, "tolk-receive", e => e.Role == "active");
        int stillSpeaking = Count(events, "still-speaking-called");

        void Expect(bool ok, string category, string detail, MessageSpec? message = null)
        {
            if (!ok) AddIssue(issues, id, category, detail, message);
        }

        if (id == "N01" || id == "N03" || id == "I01" || id == "F01" || id == "F02" || id == "R02")
        {
            var idles = events.Where(e => e.Kind == "idle").ToList();
            Expect(idles.Count > 0, "Behavior", "缺少 OnIdle 空闲回调记录");
            Expect(idles.All(e => e.Detail == "IsSpeaking=False"), "Behavior",
                   "空闲回调执行时 PassiveSpeech.IsSpeaking 仍为真");
        }

        switch (id)
        {
            case "N01":
                Expect(probe == 1, "Behavior", $"直连探测次数应为 1，实际 {probe}");
                Expect(disable == 0, "Behavior", $"直连不应被停用，实际停用 {disable} 次");
                Expect(directEnter == spec.Messages.Count, "Behavior",
                       $"直连尝试次数应为 {spec.Messages.Count}，实际 {directEnter}");
                Expect(Count(events, "tolk-receive") == 0, "Behavior",
                       $"N01 不应调用 Tolk，实际调用 {Count(events, "tolk-receive")} 次");
                Expect(events.Where(e => e.Kind == "direct-result").All(e => e.Result == "Marked"),
                       "Behavior", "存在没有返回 Marked 的直连结果");
                var releaseMarker = First(events, "marker", e => e.Detail == "release-first");
                if (releaseMarker == null)
                {
                    Expect(false, "Behavior", "缺少 N01 第一句放行控制事件");
                }
                else
                {
                    int before = events.Count(e => e.Kind == "direct-enter" && e.Seq < releaseMarker.Seq);
                    Expect(before == 1, "Behavior",
                           $"第一句尚未放行时只应有 1 次直连进入，实际 {before} 次");
                }
                break;

            case "N02":
                Expect(probe == 0, "Behavior", $"N02 不应启动直连探测，实际探测 {probe} 次");
                Expect(directEnter == 0, "Behavior", $"N02 不应调用直连，实际尝试 {directEnter} 次");
                Expect(disable == 0, "Behavior", $"N02 不应停用直连，实际停用 {disable} 次");
                Expect(tolkPassive == spec.Messages.Count, "Behavior",
                       $"Tolk 接收次数应为 {spec.Messages.Count}，实际 {tolkPassive}");
                Expect(tolkActive == 0, "Behavior", $"N02 不应出现主动查询，实际 {tolkActive} 次");
                Expect(events.Where(e => e.Kind == "tolk-receive" && e.Role == "passive")
                             .All(e => e.Interrupt), "Behavior",
                       "存在 interrupt=false 的 Tolk 调用");
                break;

            case "N03":
                Expect(probe == 1, "Behavior", $"直连探测次数应为 1，实际 {probe}");
                Expect(disable == 0, "Behavior", $"直连不应被停用，实际停用 {disable} 次");
                Expect(directEnter == spec.Messages.Count, "Behavior",
                       $"直连尝试次数应为 {spec.Messages.Count}，实际 {directEnter}");
                Expect(Count(events, "tolk-receive") == 0, "Behavior",
                       $"N03 不应调用 Tolk，实际调用 {Count(events, "tolk-receive")} 次");
                Expect(events.Where(e => e.Kind == "direct-result").All(e => e.Result == "Marked"),
                       "Behavior", "存在没有返回 Marked 的直连结果");
                break;

            case "I01":
            {
                var a = spec.FindByRole("InterruptedCurrent");
                if (a == null)
                {
                    Expect(false, "Behavior", "I01 缺少被主动打断的当前句定义");
                    break;
                }
                int aEnter = Count(events, "direct-enter", e => e.InputIndex == a.Index);
                int aNoMark = Count(events, "direct-result",
                    e => e.InputIndex == a.Index && e.Result == "NoMark");
                int aMarked = Count(events, "direct-result",
                    e => e.InputIndex == a.Index && e.Result == "Marked");
                var aResult = First(events, "direct-result",
                    e => e.InputIndex == a.Index && e.Result == "NoMark");
                var aEnterEvent = First(events, "direct-enter", e => e.InputIndex == a.Index);
                Expect(probe == 1, "Behavior", $"直连探测次数应为 1，实际 {probe}");
                Expect(disable == 0, "Behavior", $"直连应保持开启，实际停用 {disable} 次");
                Expect(aEnter == 1, "Behavior",
                       $"被打断的当前句应只有 1 次直连开始，实际 {aEnter} 次", a);
                Expect(aNoMark == 1, "Behavior",
                       $"被打断的当前句应恰好 1 次返回 NoMark，实际 {aNoMark} 次", a);
                Expect(aMarked == 0, "Behavior",
                       $"被打断的当前句不应出现 Marked，实际 {aMarked} 次", a);
                if (aResult == null)
                {
                    Expect(false, "Behavior", "被打断的当前句没有 NoMark 结果", a);
                }
                else
                {
                    Expect(aResult.Interrupted, "InterruptAttribution",
                           "NoMark 结果没有记录到主动打断归因", a);
                    if (aEnterEvent != null)
                    {
                        bool notify = events.Any(e => e.Kind == "active-notify"
                            && e.Seq > aEnterEvent.Seq && e.Seq < aResult.Seq);
                        Expect(notify, "InterruptAttribution",
                               "直连期间的 NoMark 之前没有记录到 NotifyActiveInterrupt 调用", a);
                    }
                }
                Expect(tolkPassive == 0, "Behavior",
                       $"I01 不应出现被动 Tolk 接收，实际 {tolkPassive} 次");
                Expect(Count(events, "active-notify", e => e.Text == spec.ActiveQueryText && e.Interrupt) == 1
                       && Count(events, "tolk-receive", e => e.Role == "active" && e.Text == spec.ActiveQueryText) == 1,
                       "InterruptAttribution", "主动查询的通知或接收原文、次数不符");
                Expect(tolkActive == 1, "Behavior",
                       $"主动查询应恰好 1 次，实际 {tolkActive} 次");
                Expect(events.Where(e => e.Kind == "tolk-receive" && e.Role == "active")
                             .All(e => e.Interrupt), "Behavior",
                       "主动查询没有以 interrupt=true 交给 Tolk");
                Expect(stillSpeaking == 0, "InterruptAttribution",
                       $"被打断的 NoMark 不应进入 StillSpeaking 分支，实际调用 {stillSpeaking} 次");
                Expect(directEnter == spec.Messages.Count, "Behavior",
                       $"I01 直连尝试次数应为 {spec.Messages.Count}，实际 {directEnter}");
                break;
            }

            case "F01":
            {
                var a = spec.FindByRole("Previous");
                var b = spec.FindByRole("Current");
                if (a == null || b == null)
                {
                    Expect(false, "Behavior", "F01 缺少 Previous 或 Current 消息定义");
                    break;
                }
                var aMarked = First(events, "direct-result",
                    e => e.InputIndex == a.Index && e.Result == "Marked");
                var bFailed = First(events, "direct-result",
                    e => e.InputIndex == b.Index && e.Result == "Failed");
                Expect(probe == 1, "Behavior", $"直连探测次数应为 1，实际 {probe}");
                Expect(directEnter == 2, "Behavior",
                       $"F01 直连尝试应为 A、B 共 2 次，实际 {directEnter} 次");
                Expect(aMarked != null, "Behavior", "A 没有返回 Marked", a);
                Expect(bFailed != null && bFailed.ErrorCode == 1717 && bFailed.Text == b.Text
                       && !bFailed.Interrupted && bFailed.Attempts == 1, "Evidence",
                       bFailed == null
                           ? "没有出现预期的 B 直连失败记录"
                           : $"B 应开口前失败一次且未被打断，实际 {bFailed.Text}，错误码 {bFailed.ErrorCode}，尝试 {bFailed.Attempts}，打断 {bFailed.Interrupted}", b);
                Expect(disable == 1, "Behavior",
                       $"直连应在 B 失败后停用 1 次，实际停用 {disable} 次");
                if (bFailed != null)
                {
                    Expect(events.Any(e => e.Kind == "disable" && e.Seq > bFailed.Seq && e.Result == "on->off"),
                           "Behavior", "没有在 B 失败后从直连切换到备用通道");
                    string cText = spec.FindByRole("Queued1")!.Text;
                    string dText = spec.FindByRole("Queued2")!.Text;
                    var tolkCd = analysis.Actual
                        .Where(d => d.Channel == "Tolk" && (d.Text == cText || d.Text == dText))
                        .ToList();
                    Expect(tolkCd.All(d => d.Seq > bFailed.Seq), "Behavior",
                           "C、D 在 B 失败之前就已经送达");
                }
                break;
            }

            case "R01":
            {
                Expect(probe == 0, "Behavior", $"R01 不应再次探测，实际探测 {probe} 次");
                Expect(directEnter == 0, "Behavior", $"R01 不应再调用直连，实际尝试 {directEnter} 次");
                Expect(disable == 0, "Behavior", $"R01 不应再次停用直连，实际停用 {disable} 次");
                Expect(tolkPassive == spec.Messages.Count, "Behavior",
                       $"R01 应由 Tolk 接收 {spec.Messages.Count} 次，实际 {tolkPassive} 次");
                Expect(tolkActive == 0, "Behavior", $"R01 不应出现主动查询，实际 {tolkActive} 次");
                int f01LastTolk = allEvents
                    .Where(e => e.Scenario == "F01" && e.Kind == "tolk-receive" && e.Role == "passive")
                    .Select(e => e.Seq).DefaultIfEmpty(0).Max();
                var eTolk = First(events, "tolk-receive", e => e.Role == "passive");
                if (f01LastTolk > 0 && eTolk != null)
                    Expect(eTolk.Seq > f01LastTolk, "Behavior", "E 没有排在 F01 的 C、D 之后");
                break;
            }

            case "F02":
            {
                var a = spec.FindByRole("CancelledTolk");
                var b = spec.FindByRole("Normal");
                if (a == null || b == null)
                {
                    Expect(false, "Behavior", "F02 缺少 A 或 B 消息定义");
                    break;
                }
                var aCancelled = First(events, "direct-result",
                    e => e.InputIndex == a.Index && e.Result == "Cancelled");
                Expect(aCancelled != null && aCancelled.ErrorCode == 1223 && aCancelled.Attempts == 3,
                       "Evidence",
                       aCancelled == null
                           ? "没有出现 A 的 Cancelled 结果"
                           : $"A 的取消结果应为错误码 1223、尝试 3 次，实际错误码 {aCancelled.ErrorCode}、尝试 {aCancelled.Attempts}",
                       a);
                int aTolk = Count(events, "tolk-receive",
                    e => e.Role == "passive" && e.Text == a.Text);
                Expect(aTolk == 1, "Behavior",
                       $"A 应恰好交给 Tolk 1 次，实际 {aTolk} 次", a);
                var aTolkEvent = First(events, "tolk-receive",
                    e => e.Role == "passive" && e.Text == a.Text);
                var bSubmit = First(events, "submit", e => e.InputIndex == b.Index);
                if (aTolkEvent != null && bSubmit != null)
                    Expect(aTolkEvent.Seq < bSubmit.Seq, "Behavior",
                           "B 在 A 的 Tolk 回调执行之前就被提交", b);
                Expect(probe == 1, "Behavior", $"直连探测次数应为 1，实际 {probe}");
                Expect(disable == 0, "Behavior", $"直连不应被停用，实际停用 {disable} 次");
                Expect(tolkPassive == 1, "Behavior",
                       $"F02 只应有一次被动 Tolk 接收，实际 {tolkPassive} 次");
                Expect(tolkActive == 0, "Behavior", $"F02 不应出现主动查询，实际 {tolkActive} 次");
                Expect(directEnter == 2, "Behavior",
                       $"F02 直连尝试应为 A、B 共 2 次，实际 {directEnter} 次");
                var bMarked = First(events, "direct-result",
                    e => e.InputIndex == b.Index && e.Result == "Marked");
                Expect(bMarked != null, "Behavior", "B 没有走直连返回 Marked", b);
                break;
            }

            case "R02":
                Expect(probe == 1, "Behavior", $"直连探测次数应为 1，实际 {probe}");
                Expect(disable == 0, "Behavior", $"直连不应被停用，实际停用 {disable} 次");
                Expect(directEnter == spec.Messages.Count, "Behavior",
                       $"直连尝试次数应为 {spec.Messages.Count}，实际 {directEnter}");
                Expect(Count(events, "tolk-receive") == 0, "Behavior",
                       $"R02 不应调用 Tolk，实际调用 {Count(events, "tolk-receive")} 次");
                Expect(events.Where(e => e.Kind == "direct-result").All(e => e.Result == "Marked"),
                       "Behavior", "存在没有返回 Marked 的直连结果");
                break;
        }
    }
}
