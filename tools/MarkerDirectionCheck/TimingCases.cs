#if !BASELINE_AUDIO
using WaveOutEvent = WkAccess.A11y.LaneProbe;
#endif
using System.Reflection;
using NAudio.Wave;
using WkAccess.A11y;
using WkAccess.BM.Navigation;

namespace MarkerDirectionCheck;

internal static class TimingCases
{
    const long StartMs = 1_000_000;

    public static void RunAll()
    {
        Program.Case("P01", "33ms拍·近距3m：理论间隔、拍点与实际发令", Near);
        Program.Case("P02", "33ms拍·中距30m：理论间隔、拍点与实际发令", Mid);
        Program.Case("P03", "33ms拍·远距100m：理论间隔、拍点与实际发令", Far);
        Program.Case("P04", "上限：150/152/200m 的 1900ms 封顶", UpperBound);
        Program.Case("P05", "距离进入/离开远近段：不重置上次发令时刻", EnterLeaveRange);
        Program.Case("P06", "帧间抖动：12种帧间隔序列", Jitter);
        Program.Case("P07", "扫到新目标立即改钉并改用新距离节拍", SwitchTarget);
        Program.Case("P08", "目标消失后不再发令、临时开关保留，新扫描即可恢复", GoneThenRescan);
    }

    static int IntervalFormula(double distMeters)
    {
        const double NearMs = 100.0, FactorPer3m = 1.06, MetersPerStep = 3.0, MaxMs = 1900.0;
        if (distMeters < 0) distMeters = 0;
        double ms = NearMs * Math.Pow(FactorPer3m, distMeters / MetersPerStep);
        return (int)Math.Round(Math.Min(ms, MaxMs));
    }

    static long ToAbsolute(long relativeMs) => StartMs + relativeMs;

    static (WaveOutEvent marker, ScanTarget target, AActor actor) Setup(double initialDistMeters)
    {
        World.Reset();
        WaypointSonar.Stop();
        AudioHarness.Reset();
        World.Reset();
        TestClock.NowMs = StartMs;
        WaypointSonar.Enabled = true;
        var actor = new AActor { Location = new FVector((float)(initialDistMeters * 100), 0, 0) };
        var target = new ScanTarget
        {
            Actor = actor,
            Position = actor.Location,
            Name = "声呐目标",
        };
        EnvironmentScanner.LastSpokenKind = ScanKind.Enemy;
        EnvironmentScanner.LastSpokenEnemy = target;
        bool handled = WaypointSonar.HandleBackspace();
        Program.Require(handled, "POLL_SETUP_ATTACH", "真实退格入口未接上临时开关/最后目标");
        Program.Require(WaypointField<bool>("_temporaryOn"), "POLL_SETUP_TEMP", "临时开关未开启");
        return (Prod.MarkerPlayer, target, actor);
    }

    static T WaypointField<T>(string name)
    {
        var field = typeof(WaypointSonar).GetField(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                    ?? throw new MissingFieldException(typeof(WaypointSonar).FullName, name);
        return (T)field.GetValue(null)!;
    }

    static List<int> Gaps(List<long> times)
    {
        var gaps = new List<int>();
        for (int i = 1; i < times.Count; i++) gaps.Add((int)(times[i] - times[i - 1]));
        return gaps;
    }

    static List<long> ExpectedFixed(IEnumerable<long> relativeTicks, Func<int, double> distanceAt)
    {
        var expected = new List<long>();
        long lastPing = 0;
        int index = 0;
        foreach (long rel in relativeTicks)
        {
            long now = ToAbsolute(rel);
            if (now - lastPing >= IntervalFormula(distanceAt(index)))
            {
                expected.Add(rel);
                lastPing = now;
            }
            index++;
        }
        return expected;
    }

    static void RequireSameTickList(List<long> actual, List<long> expected, string token, string label)
    {
        string a = string.Join(',', actual.Take(30));
        string e = string.Join(',', expected.Take(30));
        Program.Require(actual.Count == expected.Count && actual.SequenceEqual(expected), token,
            $"{label}：实际拍点[{a}]，按原公式独立预测[{e}]（各前30项）");
    }

    static Observation RecordTimeline(string name, string description, IReadOnlyList<long> relativeTicks,
        Func<int, long, double> beforePoll, WaveOutEvent marker)
    {
        var observation = new Observation { Name = name, Description = description };
        int lastPlay = 0, lastStop = 0;
        for (int i = 0; i < relativeTicks.Count; i++)
        {
            long rel = relativeTicks[i];
            TestClock.NowMs = ToAbsolute(rel);
            double dist = beforePoll(i, rel);
            WaypointSonar.Poll();
            int plays = marker.PlayCalls, stops = marker.StopCalls;
            string kind = "poll-no-play";
            if (plays > lastPlay)
            {
                kind = "play";
                observation.PlayAtMs.Add(rel);
                observation.TheoreticalIntervalAtPlayMs.Add(IntervalFormula(dist));
            }
            else if (stops > lastStop)
            {
                kind = "stop";
                observation.StopAtMs.Add(rel);
            }
            observation.TickAtMs.Add(rel);
            observation.DistanceAtTickMeters.Add(dist);
            observation.TickKinds.Add(kind);
            lastPlay = plays;
            lastStop = stops;
        }
        observation.TotalTicks = relativeTicks.Count;
        observation.PlayCount = observation.PlayAtMs.Count;
        observation.ActualGapsMs = Gaps(observation.PlayAtMs);
        int stopOnly = observation.TickKinds.Count(k => k == "stop");
        observation.NonPlayPollCount = observation.TotalTicks - observation.PlayCount - stopOnly;
        Program.Observe(observation);
        return observation;
    }

    static (string, object?) FixedScenario(string id, string label, double dist, int durationMs, int tickMs, string token)
    {
        var (marker, target, actor) = Setup(dist);
        var ticks = new List<long>();
        for (long rel = 0; rel <= durationMs; rel += tickMs) ticks.Add(rel);
        var observation = RecordTimeline(label, $"{tickMs}ms均匀拍，距离{dist}m，{durationMs}ms", ticks,
            (i, rel) =>
            {
                actor.Location = new FVector((float)(dist * 100), 0, 0);
                return dist;
            }, marker);
        var expected = ExpectedFixed(ticks, _ => dist);
        RequireSameTickList(observation.PlayAtMs, expected, token, label);
        int theory = IntervalFormula(dist);
        int firstGap = observation.ActualGapsMs.Count > 0 ? observation.ActualGapsMs[0] : -1;
        Program.Require(observation.PlayCount >= 2 && observation.NonPlayPollCount > 0, token,
            $"{label}发声次数{observation.PlayCount}、更新拍{observation.NonPlayPollCount}不足");
        string detail = $"{label}：d={dist}m，理论间隔{theory}ms；{tickMs}ms拍点下实际发令{observation.PlayCount}次，实际间隔分布[{string.Join(',', observation.ActualGapsMs.Distinct().OrderBy(x => x))}]ms（首个间隔{firstGap}ms，理论只决定何时够格，33ms栅格把发令向上取整）；非发声拍更新{observation.NonPlayPollCount}次";
        return (detail, new
        {
            observation.Name,
            distMeters = dist,
            tickMs,
            durationMs,
            theoreticalIntervalMs = theory,
            playCount = observation.PlayCount,
            nonPlayPollCount = observation.NonPlayPollCount,
            actualGapsMs = observation.ActualGapsMs,
            firstPlayOffsetsMs = observation.PlayAtMs.Take(12).ToList(),
            actualPlayTimesMs = observation.PlayAtMs,
        });
    }

    static (string, object?) Near() => FixedScenario("P01", "P01-near-3m", 3, 2000, 33, "TIMING_NEAR_MATCH");
    static (string, object?) Mid() => FixedScenario("P02", "P02-mid-30m", 30, 3000, 33, "TIMING_MID_MATCH");
    static (string, object?) Far() => FixedScenario("P03", "P03-far-100m", 100, 8000, 33, "TIMING_FAR_MATCH");

    static (string, object?) UpperBound()
    {
        double[] distances = { 150, 152, 200 };
        var summaries = new List<object>();
        var details = new List<string>();
        foreach (double dist in distances)
        {
            var (marker, target, actor) = Setup(dist);
            var ticks = new List<long>();
            for (long rel = 0; rel <= 12000; rel += 33) ticks.Add(rel);
            string label = $"P04-cap-{dist:R}m";
            var observation = RecordTimeline(label, $"33ms均匀拍，距离{dist}m，12000ms", ticks, (i, rel) =>
            {
                actor.Location = new FVector((float)(dist * 100), 0, 0);
                return dist;
            }, marker);
            var expected = ExpectedFixed(ticks, _ => dist);
            RequireSameTickList(observation.PlayAtMs, expected, "TIMING_CAP_MATCH", label);
            int theory = IntervalFormula(dist);
            Program.Require(dist < 152 ? theory < 1900 : theory == 1900, "TIMING_CAP_FORMULA",
                $"{label}：独立公式={theory}ms");
            summaries.Add(new
            {
                distMeters = dist,
                theoreticalIntervalMs = theory,
                playCount = observation.PlayCount,
                actualGapsMs = observation.ActualGapsMs,
                actualPlayTimesMs = observation.PlayAtMs,
            });
            details.Add($"{dist}m理论{theory}ms→实际{observation.PlayCount}次、间隔{(observation.ActualGapsMs.Count > 0 ? string.Join('/', observation.ActualGapsMs.Distinct().OrderBy(x => x)) : "无")}ms");
        }
        return ("上限核对：" + string.Join("；", details), new { cases = summaries });
    }

    static (string, object?) EnterLeaveRange()
    {
        double Distance(long rel) => rel < 330 ? 3 : rel < 2640 ? 150 : rel < 3630 ? 50 : 8;
        var (marker, target, actor) = Setup(3);
        var ticks = new List<long>();
        for (long rel = 0; rel <= 8000; rel += 33) ticks.Add(rel);
        var observation = RecordTimeline("P05-enter-leave", "33ms拍，0..329ms=3m；330..2639ms=150m；2640..3629ms=50m；3630ms起=8m", ticks,
            (i, rel) =>
            {
                double d = Distance(rel);
                actor.Location = new FVector((float)(d * 100), 0, 0);
                return d;
            }, marker);
        var expected = ExpectedFixed(ticks, i => Distance(ticks[i]));
        RequireSameTickList(observation.PlayAtMs, expected, "TIMING_ENTER_LEAVE_MATCH", "P05入远段→回近段");
        Program.Require(observation.PlayCount >= 6 && observation.ActualGapsMs.Max() > observation.ActualGapsMs.Min() * 2,
            "TIMING_ENTER_LEAVE_RANGE", $"次数{observation.PlayCount}，间隔[{string.Join(',', observation.ActualGapsMs)}]");
        string detail = $"同一时间线3m→150m→50m→8m：理论间隔分别{IntervalFormula(3)}/{IntervalFormula(150)}/{IntervalFormula(50)}/{IntervalFormula(8)}ms；实际发令{observation.PlayCount}次、间隔[{string.Join(',', observation.ActualGapsMs)}]ms；距离变化没有重置上次发令时刻，按当前距离重新够格";
        return (detail, new
        {
            observation.Name,
            theoreticalIntervals = new[] { 3, 150, 50, 8 }.Select(d => new { distance = d, intervalMs = IntervalFormula(d) }),
            playCount = observation.PlayCount,
            playAtMs = observation.PlayAtMs,
            actualGapsMs = observation.ActualGapsMs,
            distanceAtPlay = observation.PlayAtMs.Select(t => new { at = t, dist = Distance(t) }).ToList(),
            nonPlayPollCount = observation.NonPlayPollCount,
        });
    }

    static (string, object?) Jitter()
    {
        int[] deltas = { 33, 16, 17, 50, 21, 45, 16, 34, 70, 12, 28, 39 };
        var ticks = new List<long> { 0 };
        long rel = 0;
        int k = 0;
        while (true)
        {
            rel += deltas[k % deltas.Length];
            if (rel > 5200) break;
            ticks.Add(rel);
            k++;
        }
        double dist = 18;
        var (marker, target, actor) = Setup(dist);
        var observation = RecordTimeline("P06-jitter", "抖动帧间隔循环[33,16,17,50,21,45,16,34,70,12,28,39]ms，距离18m，约5.2秒", ticks,
            (i, t) =>
            {
                actor.Location = new FVector((float)(dist * 100), 0, 0);
                return dist;
            }, marker);
        var expected = ExpectedFixed(ticks, _ => dist);
        RequireSameTickList(observation.PlayAtMs, expected, "TIMING_JITTER_MATCH", "P06抖动");
        int theory = IntervalFormula(dist);
        int minGap = observation.ActualGapsMs.Min();
        int maxGap = observation.ActualGapsMs.Max();
        Program.Require(observation.PlayCount >= 4 && maxGap - minGap > 0 && minGap >= theory, "TIMING_JITTER_GAPS",
            $"次数{observation.PlayCount}，理论{theory}ms，实际[{string.Join(',', observation.ActualGapsMs)}]");
        string detail = $"18m理论间隔{theory}ms；抖动帧下实际发令{observation.PlayCount}次，实际间隔[{string.Join(',', observation.ActualGapsMs)}]ms（范围{minGap}..{maxGap}，因拍点不规则不可能恒等理论值）；更新拍{observation.NonPlayPollCount}，逐拍与原公式独立预测一致";
        return (detail, new
        {
            observation.Name,
            deltas,
            theoreticalIntervalMs = theory,
            playCount = observation.PlayCount,
            playAtMs = observation.PlayAtMs,
            actualGapsMs = observation.ActualGapsMs,
            minGap,
            maxGap,
            nonPlayPollCount = observation.NonPlayPollCount,
        });
    }

    static (string, object?) SwitchTarget()
    {
        var (marker, targetA, actorA) = Setup(30);
        const long switchAt = 660;
        const double newDist = 60;
        ScanTarget? targetB = null;
        var ticks = new List<long>();
        for (long rel = 0; rel <= 4000; rel += 33) ticks.Add(rel);
        bool switched = false;
        var observation = RecordTimeline("P07-switch-target", "33ms拍；0..659ms目标A=30m；660ms扫描新目标B=60m", ticks,
            (i, rel) =>
            {
                if (!switched && rel >= switchAt)
                {
                    switched = true;
                    actorA.Location = new FVector(3000, 0, 0);
                    var actorB = new AActor { Location = new FVector((float)(newDist * 100), 0, 0) };
                    targetB = new ScanTarget { Actor = actorB, Position = actorB.Location, Name = "新目标" };
                    WaypointSonar.OnTargetSpoken(ScanKind.Enemy, targetB);
                }
                if (rel < switchAt) return 30;
                return newDist;
            }, marker);

        // 独立模型：首拍挂上立即响；660ms改钉后 lastPing 回到 0，下一拍立刻响；此后按新距离。
        var expected = new List<long>();
        long lastPing = 0;
        foreach (long rel in ticks)
        {
            if (rel == switchAt) lastPing = 0;
            double d = rel < switchAt ? 30 : newDist;
            if (ToAbsolute(rel) - lastPing >= IntervalFormula(d))
            {
                expected.Add(rel);
                lastPing = ToAbsolute(rel);
            }
        }
        RequireSameTickList(observation.PlayAtMs, expected, "TIMING_SWITCH_MATCH", "P07换目标");
        var before = observation.PlayAtMs.Where(x => x < switchAt).ToList();
        var after = observation.PlayAtMs.Where(x => x >= switchAt).ToList();
        Program.Require(after.Count > 0 && after[0] == switchAt && before.Count > 0 && marker.ActiveCount == 1,
            "TIMING_SWITCH_IMMEDIATE", $"改钉前发令{before.Count}次，改钉后最早发令{(after.Count > 0 ? after[0] : -1)}ms（应{switchAt}），Active={marker.ActiveCount}");
        int newTheory = IntervalFormula(newDist);
        int afterGap = after.Count > 1 ? (int)(after[1] - after[0]) : -1;
        string detail = $"目标A(30m)发令{before.Count}次后，660ms扫到新目标B(60m)：改钉当拍立即发令（不等旧节拍），之后理论间隔{newTheory}ms、实际首间隔{afterGap}ms；共{observation.PlayCount}次，活动voice始终1个";
        return (detail, new
        {
            observation.Name,
            switchAtMs = switchAt,
            newDistanceMeters = newDist,
            beforeSwitchPlays = before,
            afterSwitchPlays = after,
            activeAfterSwitch = marker.ActiveCount,
            theoreticalIntervalAfter = newTheory,
            actualGapsAfterMs = Gaps(after),
            totalPlays = observation.PlayCount,
        });
    }

    static (string, object?) GoneThenRescan()
    {
        var (marker, targetA, actorA) = Setup(20);
        const long goneAt = 495;
        const long rescanAt = 1320;
        const double newDist = 10;
        bool markedGone = false, rescanned = false;
        bool tempOnAfterGone = false, anchorNullAfterGone = false;
        var ticks = new List<long>();
        for (long rel = 0; rel <= 3000; rel += 33) ticks.Add(rel);
        var observation = RecordTimeline("P08-gone-then-rescan", "33ms拍；495ms目标A销毁后不再发令；1320ms重新扫到目标B=10m；临时开关应一直保留", ticks,
            (i, rel) =>
            {
                if (!markedGone && rel >= goneAt)
                {
                    markedGone = true;
                    actorA.IsDestroyed = true;
                }
                if (!rescanned && rel >= rescanAt)
                {
                    rescanned = true;
                    tempOnAfterGone = WaypointField<bool>("_temporaryOn");
                    anchorNullAfterGone = WaypointField<object?>("_anchor") == null;
                    var actorB = new AActor { Location = new FVector((float)(newDist * 100), 0, 0) };
                    var targetB = new ScanTarget { Actor = actorB, Position = actorB.Location, Name = "新目标" };
                    WaypointSonar.OnTargetSpoken(ScanKind.Enemy, targetB);
                }
                return rel < rescanAt ? 20 : newDist;
            }, marker);

        var expected = new List<long>();
        long lastPing = 0;
        bool active = true;
        foreach (long rel in ticks)
        {
            if (rel == goneAt)
            {
                lastPing = 0;
                active = false;
                continue;
            }
            if (rel == rescanAt)
            {
                lastPing = 0;
                active = true;
            }
            if (!active) continue;
            double d = rel < rescanAt ? 20 : newDist;
            if (ToAbsolute(rel) - lastPing >= IntervalFormula(d))
            {
                expected.Add(rel);
                lastPing = ToAbsolute(rel);
            }
        }
        RequireSameTickList(observation.PlayAtMs, expected, "TIMING_GONE_RESCAN_MATCH", "P08失效/重扫");
        bool anyPlayWhileGone = observation.PlayAtMs.Any(x => x >= goneAt && x < rescanAt);
        Program.Require(!anyPlayWhileGone && !observation.PlayAtMs.Contains(goneAt),
            "TIMING_GONE_NO_NEW_PLAYS", $"销毁后至重扫前仍发令[{string.Join(',', observation.PlayAtMs.Where(x => x >= goneAt && x < rescanAt))}], actorDestroyed={actorA.IsDestroyed}, sameActor={ReferenceEquals(targetA.Actor, actorA)}");
        Program.Require(tempOnAfterGone && anchorNullAfterGone, "TIMING_GONE_TEMP_KEPT",
            $"失效后临时开关={tempOnAfterGone}，anchor清空={anchorNullAfterGone}");
        Program.Require(observation.PlayAtMs.Contains(rescanAt) && marker.ActiveCount == 1,
            "TIMING_RESCAN_AUTO_PLAYS", $"重扫拍{rescanAt}ms发令={observation.PlayAtMs.Contains(rescanAt)}，Active={marker.ActiveCount}");
        var playsBeforeGone = observation.PlayAtMs.Where(x => x < goneAt).ToList();
        var playsAfterRescan = observation.PlayAtMs.Where(x => x >= rescanAt).ToList();
        long lastBeforeGone = playsBeforeGone.Count > 0 ? playsBeforeGone[^1] : -1;
        string detail = $"20m目标在前{playsBeforeGone.Count}声（最后一响{lastBeforeGone}ms）后于495ms销毁：此后至重扫前0次新发令，锚点清空但临时开关保持=true；1320ms扫到10m新目标无需再按键立即发令，后续按{IntervalFormula(newDist)}ms（33ms拍实发间隔[{string.Join(',', Gaps(playsAfterRescan))}]ms），共{observation.PlayCount}声。原失效机制不打断已开始的单发尾音，只阻止后续新声";
        return (detail, new
        {
            observation.Name,
            goneAtMs = goneAt,
            rescanAtMs = rescanAt,
            playsBeforeGone,
            lastPlayBeforeGoneMs = lastBeforeGone,
            playsWhileGone = observation.PlayAtMs.Where(x => x >= goneAt && x < rescanAt).ToList(),
            stopTimesMs = observation.StopAtMs,
            tempOnAfterGone,
            anchorNullAfterGone,
            playsAfterRescan,
            actualGapsAfterRescanMs = Gaps(playsAfterRescan),
            totalPlays = observation.PlayCount,
        });
    }
}
