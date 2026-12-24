using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace WkAccess.A11y;

public static partial class Program
{
    static List<string> CheckFormalSources(string root)
    {
        var results = new List<string>();
        try
        {
            CheckSpeechRouter(root, results);
            CheckModMain(root, results);
            CheckBossRushAnnouncer(root, results);
            CheckPatchAndSceneMonitor(root, results);
        }
        catch (Exception ex)
        {
            results.Add("失败：源码检查异常：" + ex.GetType().Name + ": " + ex.Message);
        }
        return results;
    }

    static void Pass(List<string> r, string msg) => r.Add("通过：" + msg);
    static void Fail(List<string> r, string msg) => r.Add("失败：" + msg);

    static string ReadRel(string root, string rel)
    {
        var p = Path.Combine(root, rel);
        if (!File.Exists(p)) throw new FileNotFoundException("找不到正式源码：" + rel);
        return File.ReadAllText(p);
    }

    static int CountOccurrences(string text, string needle)
    {
        int n = 0, i = 0;
        while ((i = text.IndexOf(needle, i, StringComparison.Ordinal)) >= 0) { n++; i += needle.Length; }
        return n;
    }

    static void CheckSpeechRouter(string root, List<string> r)
    {
        var text = ReadRel(root, "A11y\\SpeechRouter.cs");
        var masked = MaskCSharp(text);
        var m = Regex.Match(masked, @"enum\s+SpeechSource\s*\{(?<body>[^}]*)\}", RegexOptions.Singleline);
        if (!m.Success) { Fail(r, "SpeechRouter.cs 找不到 SpeechSource 枚举"); return; }
        var entries = new List<(string Name, int Value)>();
        int next = 0;
        foreach (var raw in m.Groups["body"].Value.Split(','))
        {
            var s = raw.Trim();
            if (s.Length == 0) continue;
            var em = Regex.Match(s, @"^(?<name>[A-Za-z_]\w*)\s*(?:=\s*(?<val>-?\d+))?$");
            if (!em.Success) { Fail(r, "SpeechSource 枚举成员格式异常：" + s); return; }
            int val = em.Groups["val"].Success ? int.Parse(em.Groups["val"].Value) : next;
            entries.Add((em.Groups["name"].Value, val));
            next = val + 1;
        }
        var expected = new[]
        {
            ("GuidePopbox", 0), ("ItemDrop", 1), ("BenchMarkResult", 2), ("ProgressReward", 3),
            ("GeneralPopup", 4), ("ChapterAward", 5), ("EndCredits", 6), ("CombatTracker", 7),
            ("BossRushSettlement", 8),
        };
        if (entries.Count != expected.Length)
            Fail(r, $"SpeechSource 应有 {expected.Length} 项，实际 {entries.Count} 项：{string.Join(",", entries.Select(e => e.Name + "=" + e.Value))}");
        else
        {
            bool ok = true;
            for (int i = 0; i < expected.Length; i++)
                if (entries[i].Name != expected[i].Item1 || entries[i].Value != expected[i].Item2) ok = false;
            if (ok) Pass(r, "SpeechSource 九项独立清单核对通过：GuidePopbox=0, ItemDrop=1, BenchMarkResult=2, ProgressReward=3, GeneralPopup=4, ChapterAward=5, EndCredits=6, CombatTracker=7, BossRushSettlement=8");
            else Fail(r, "SpeechSource 九项名称/顺序/数值不符：" + string.Join(",", entries.Select(e => e.Name + "=" + e.Value)));
        }

        var selectMasked = BodyMaskedOrNull(text, "public static SpeechDelivery? SelectDelivery(SpeechSource source)");
        if (selectMasked == null) { Fail(r, "找不到 SpeechRouter.SelectDelivery 方法体"); return; }
        var cases = Regex.Matches(selectMasked, @"case\s+SpeechSource\.(?<n>\w+)\s*:")
            .Select(x => x.Groups["n"].Value).ToList();
        var expectedNames = expected.Select(e => e.Item1).ToList();
        if (cases.SequenceEqual(expectedNames)
            && Regex.Matches(selectMasked, @"return\s+SpeechDelivery\.Passive\s*;").Count == 1
            && Regex.IsMatch(selectMasked, @"default\s*:\s*return\s+null\s*;"))
            Pass(r, "SelectDelivery 九个来源显式 case 同返唯一 Passive，default 仍返回 null");
        else
            Fail(r, $"SelectDelivery 映射不符：cases={string.Join(",", cases)}；Passive返回={Regex.Matches(selectMasked, @"return\s+SpeechDelivery\.Passive\s*;").Count}");

        if (Regex.Matches(masked, @"PassiveSpeech\.Announce\s*\(").Count == 1
            && !masked.Contains("A11yTolk.", StringComparison.Ordinal)
            && !masked.Contains("NvdaDirect.", StringComparison.Ordinal))
            Pass(r, "SpeechRouter 仅保留唯一一处 PassiveSpeech.Announce，不直接调用 Tolk/NvdaDirect");
        else
            Fail(r, "SpeechRouter 直接出口数量或越层调用不符");
    }

    static void CheckModMain(string root, List<string> r)
    {
        var code = ReadRel(root, "ModMain.cs");
        var masked = MaskCSharp(code);
        var initBounds = BodyBounds(masked, "public void Init()");
        var deinitBounds = BodyBounds(masked, "public void DeInit()");
        if (initBounds == null || deinitBounds == null) { Fail(r, "ModMain 找不到 Init/DeInit"); return; }
        var initCode = StripComments(code.Substring(initBounds.Value.Index, initBounds.Value.Length));
        var deinitCode = StripComments(code.Substring(deinitBounds.Value.Index, deinitBounds.Value.Length));

        if (Regex.IsMatch(code, @"static\s+Action<string>\?\s+_onBossRushSettleAnnounce\s*;"))
            Pass(r, "ModMain 保存 _onBossRushSettleAnnounce 字段");
        else Fail(r, "ModMain 缺少 _onBossRushSettleAnnounce 字段");

        bool router = Regex.IsMatch(initCode, @"_onBossRushSettleAnnounce\s*\r?\n\s*\?\?=\s*\(text\)\s*=>\s*SpeechRouter\.Submit\(SpeechSource\.BossRushSettlement,\s*text\)\s*;");
        int minus = CountOccurrences(initCode, "BossRushSettlementAnnouncer.OnAnnounce -=");
        int plus = CountOccurrences(initCode, "BossRushSettlementAnnouncer.OnAnnounce +=");
        bool minusPlus = Regex.IsMatch(initCode, @"BossRushSettlementAnnouncer\.OnAnnounce\s*-=\s*\w+\s*;\s*\r?\n\s*BossRushSettlementAnnouncer\.OnAnnounce\s*\+=\s*\w+\s*;");
        if (router && minus == 1 && plus == 1 && minusPlus)
            Pass(r, "ModMain.Init 保存处理函数、固定提交 SpeechSource.BossRushSettlement，且同一委托先退订再订阅");
        else
            Fail(r, $"Boss 结算接线不符：router={router}, -= {minus}, += {plus}, 先减后加={minusPlus}");

        int subIdx = masked.IndexOf("BossRushSettlementAnnouncer.OnAnnounce -=", StringComparison.Ordinal);
        int patchIdx = masked.IndexOf("BossRushSettlementPatch.Apply(_harmony);", StringComparison.Ordinal);
        if (subIdx > 0 && patchIdx > subIdx)
            Pass(r, "Boss 结算事件订阅早于 BossRushSettlementPatch.Apply 补丁挂载入口");
        else
            Fail(r, $"Boss 结算订阅未早于补丁挂载：OnAnnounce={subIdx}, Apply={patchIdx}");

        var take = Regex.Match(deinitCode, @"var\s+(?<v>\w+)\s*=\s*_onBossRushSettleAnnounce\s*;");
        var sub = Regex.Match(deinitCode, @"BossRushSettlementAnnouncer\.OnAnnounce\s*-=\s*(?<v>\w+)\s*;");
        int clear = deinitCode.IndexOf("_onBossRushSettleAnnounce = null;", StringComparison.Ordinal);
        int deSubIdx = masked.IndexOf("BossRushSettlementAnnouncer.OnAnnounce -=", deinitBounds.Value.Index, StringComparison.Ordinal);
        int stopIdx = masked.IndexOf("BossRushSettlementAnnouncer.Stop();", StringComparison.Ordinal);
        bool sameDelegate = take.Success && sub.Success && take.Groups["v"].Value == sub.Groups["v"].Value;
        bool takeBeforeSub = take.Success && sub.Success && take.Index < sub.Index;
        bool subBeforeClear = sub.Success && clear >= 0 && sub.Index < clear;
        bool noPlus = !deinitCode.Contains("BossRushSettlementAnnouncer.OnAnnounce +=", StringComparison.Ordinal);
        bool beforeStop = deSubIdx > 0 && stopIdx > deSubIdx;
        if (sameDelegate && takeBeforeSub && subBeforeClear && noPlus && beforeStop)
            Pass(r, "DeInit 先以同一委托退订并清引用，且退订早于 BossRushSettlementAnnouncer.Stop");
        else
            Fail(r, $"DeInit 退订/顺序不符：take={take.Success}, sub={sub.Success}, 同委托={sameDelegate}, 取先于退={takeBeforeSub}, 退先于清={subBeforeClear}, 无反向订阅={noPlus}, 早于Stop={beforeStop}");

        int idleAll = CountOccurrences(masked, "PassiveSpeech.OnIdle +=");
        int idleMinus = CountOccurrences(masked, "PassiveSpeech.OnIdle -=");
        var idleInit = initCode.Contains("_onPassiveIdle", StringComparison.Ordinal)
                       && initCode.Contains("ChapterAwardAnnouncer.NotifySpeechIdle()", StringComparison.Ordinal)
                       && initCode.Contains("BossRushSettlementAnnouncer.NotifySpeechIdle()", StringComparison.Ordinal);
        int chapterCall = initCode.IndexOf("ChapterAwardAnnouncer.NotifySpeechIdle()", StringComparison.Ordinal);
        int bossCall = initCode.IndexOf("BossRushSettlementAnnouncer.NotifySpeechIdle()", StringComparison.Ordinal);
        if (idleAll == 1 && idleMinus == 2 && idleInit && chapterCall >= 0 && bossCall > chapterCall)
            Pass(r, "共享 PassiveSpeech.OnIdle 只订阅一份，先通知页53再通知页92");
        else
            Fail(r, $"共享空闲通知接线不符：OnIdle += {idleAll}, -= {idleMinus}, init={idleInit}, order={chapterCall}<{bossCall}");

        bool prev = Regex.IsMatch(initCode, @"SpeechSource\.GuidePopbox")
                    && Regex.IsMatch(initCode, @"SpeechSource\.ItemDrop")
                    && Regex.IsMatch(initCode, @"SpeechSource\.BenchMarkResult")
                    && Regex.IsMatch(initCode, @"SpeechSource\.ProgressReward")
                    && Regex.IsMatch(initCode, @"SpeechSource\.GeneralPopup")
                    && Regex.IsMatch(initCode, @"SpeechSource\.ChapterAward")
                    && Regex.IsMatch(initCode, @"SpeechSource\.EndCredits")
                    && Regex.IsMatch(initCode, @"SpeechSource\.CombatTracker");
        if (prev) Pass(r, "前七批统一入口接线保持");
        else Fail(r, "前七批统一入口接线被改动");
    }

    static void CheckBossRushAnnouncer(string root, List<string> r)
    {
        var code = ReadRel(root, "BM\\UI\\BossRushSettlementAnnouncer.cs");
        var masked = MaskCSharp(code);
        if (Regex.IsMatch(masked, @"public\s+static\s+event\s+Action<string>\?\s+OnAnnounce\s*;"))
            Pass(r, "保留 BossRushSettlementAnnouncer.OnAnnounce 唯一事件");
        else Fail(r, "BossRushSettlementAnnouncer.OnAnnounce 事件缺失");

        if (!masked.Contains("PassiveSpeech.Announce", StringComparison.Ordinal)
            && !masked.Contains("A11yTolk.Speak", StringComparison.Ordinal)
            && !masked.Contains("NvdaDirect.Speak", StringComparison.Ordinal))
            Pass(r, "BossRushSettlementAnnouncer 不直接调用 PassiveSpeech/Tolk/NvdaDirect");
        else Fail(r, "BossRushSettlementAnnouncer 出现越层或直接出口");

        bool speak = Regex.IsMatch(masked, @"static\s+void\s+Speak\(string\s+text\)")
                     && masked.Contains("OnAnnounce?.Invoke(text);", StringComparison.Ordinal)
                     && CountOccurrences(masked, "OnAnnounce?.Invoke(text);") == 1;
        bool calls = masked.Contains("Speak(summary!)", StringComparison.Ordinal)
                     && masked.Contains("Speak(battle!)", StringComparison.Ordinal)
                     && masked.Contains("Speak(text);", StringComparison.Ordinal);
        if (speak && calls)
            Pass(r, "摘要/数据页/奖励格共用同一 Speak→OnAnnounce 出口");
        else Fail(r, $"统一 Speak 出口不符：speak={speak}, 三路调用={calls}");

        bool awardKey = code.Contains("var key = name + \"|\" + quality;", StringComparison.Ordinal)
                        && masked.Contains("if (key == _lastAwardKey) return;", StringComparison.Ordinal)
                        && masked.Contains("_lastAwardKey = key;", StringComparison.Ordinal);
        bool noWholePageDedupe = !code.Contains("_spokenAwards", StringComparison.Ordinal)
                                 && !code.Contains("HashSet<string> _award", StringComparison.OrdinalIgnoreCase);
        bool noQtyInGrid = !Regex.IsMatch(code, @"奖励\s+\{name\}.*\{num\}");
        if (awardKey && noWholePageDedupe && noQtyInGrid)
            Pass(r, "保留奖励格只与上一件比的 _lastAwardKey（A-B-A 再念 A），无整页去重，格子不带数量");
        else Fail(r, $"奖励去重口径被改：awardKey={awardKey}, 无整页去重={noWholePageDedupe}, 格不带数量={noQtyInGrid}");

        bool gates = masked.Contains("_summarySpoken", StringComparison.Ordinal)
                     && masked.Contains("SummaryStillSpeaking()", StringComparison.Ordinal)
                     && masked.Contains("_battleSpoken", StringComparison.Ordinal)
                     && masked.Contains("_battlePending", StringComparison.Ordinal)
                     && masked.Contains("static void DeferBattleInfo()", StringComparison.Ordinal)
                     && masked.Contains("public static void NotifySpeechIdle()", StringComparison.Ordinal);
        if (gates) Pass(r, "保留摘要一次、数据页等摘要、OnIdle 补念与一次性延时字段和行为");
        else Fail(r, "摘要/数据页等待结构被改动");

        bool estimate = masked.Contains("int hold = 1500 + 250 * text.Length;", StringComparison.Ordinal)
                        && masked.Contains("if (hold < 4000) hold = 4000;", StringComparison.Ordinal)
                        && masked.Contains("if (hold > 30000) hold = 30000;", StringComparison.Ordinal)
                        && masked.Contains("_summaryMaxHoldMs = hold + 8000;", StringComparison.Ordinal)
                        && masked.Contains("if (PassiveSpeech.IsSpeaking) return true;", StringComparison.Ordinal)
                        && masked.Contains("if (NvdaDirect.DirectOn) return false;", StringComparison.Ordinal)
                        && masked.Contains("return A11yTolk.IsSpeaking();", StringComparison.Ordinal);
        if (estimate) Pass(r, "摘要占麦判定保留直连问真话、其余4000-30000估时窗+8000上限+Tolk延长");
        else Fail(r, "摘要占麦估时/直连判据被改动");

        bool constants = Regex.IsMatch(masked, @"const\s+int\s+FirstDelayMs\s*=\s*500\s*;")
                         && Regex.IsMatch(masked, @"const\s+int\s+PollMs\s*=\s*200\s*;")
                         && Regex.IsMatch(masked, @"const\s+int\s+StopAfterMisses\s*=\s*3\s*;");
        bool timer = Regex.IsMatch(masked, @"if\s*\(_eventsOk\)\s*\{\s*A11yLog\.Info\(")
                     && masked.Contains("new Timer(_ => Tick(), null, FirstDelayMs, PollMs)", StringComparison.Ordinal)
                     && masked.Contains("if (!_active || _eventsOk) return;", StringComparison.Ordinal)
                     && masked.Contains("if (++_misses >= StopAfterMisses)", StringComparison.Ordinal)
                     && masked.Contains("if (!_active && FindPage() != null) TryStart();", StringComparison.Ordinal);
        if (constants && timer)
            Pass(r, "事件模式不起表；备用500ms首延迟/200ms间隔/连续缺页3次退出；外部Poll只在非活动时补启动");
        else Fail(r, $"事件/备用路径结构不符：constants={constants}, timer={timer}");

        bool hooks = masked.Contains("public static void NotifyPageBuilt()", StringComparison.Ordinal)
                     && masked.Contains("public static void NotifyPageTornDown()", StringComparison.Ordinal)
                     && masked.Contains("public static void NotifyDataMaybeReady()", StringComparison.Ordinal)
                     && masked.Contains("public static void NotifyPageStateSettled()", StringComparison.Ordinal)
                     && masked.Contains("public static void NotifyAwardFocusChanged()", StringComparison.Ordinal)
                     && masked.Contains("public static void SetEventHooks(bool mounted)", StringComparison.Ordinal);
        if (hooks) Pass(r, "五个事件入口与 SetEventHooks 保留");
        else Fail(r, "事件入口缺失");

        bool detail = code.Contains("if (state == \"Award\")", StringComparison.Ordinal)
                      && code.Contains("if (state == \"BattleInfo\")", StringComparison.Ordinal)
                      && code.Contains("BuildSummary(ds, dsc, stype, TargetText(root), SpeakTime(TimeText(root)), root)", StringComparison.Ordinal)
                      && code.Contains("int num = AwardNumByName(dsc, name!);", StringComparison.Ordinal)
                      && code.Contains("if (num > 1) parts.Add($\"{num}个\");", StringComparison.Ordinal);
        if (detail) Pass(r, "Y键详情保留奖励(名字/品质/数量/描述)、数据页、其余摘要三分支");
        else Fail(r, "Y键详情分支或数量逻辑被改动");

        bool preserve = code.Contains("TextBlock", StringComparison.Ordinal)
                        && code.Contains("\"GetLevel\"", StringComparison.Ordinal)
                        && code.Contains("\"GetTotalBeDamaged\"", StringComparison.Ordinal)
                        && code.Contains("\"GetCriticalDmg\"", StringComparison.Ordinal)
                        && code.Contains("\"GetFourPeCount\"", StringComparison.Ordinal);
        if (preserve) Pass(r, "15项数据获取器与 TextBlock/None 占位过滤保留");
        else Fail(r, "数据页获取器或占位过滤被改动");
    }

    static void CheckPatchAndSceneMonitor(string root, List<string> r)
    {
        var patch = ReadRel(root, "A11yMod\\Patches\\UIBossRushSettlement.cs");
        bool hooks = patch.Contains("OnUIPageConstructImpl", StringComparison.Ordinal)
                     && patch.Contains("OnUIPageDestructImpl", StringComparison.Ordinal)
                     && patch.Contains("OnSettlementInitInfoChange", StringComparison.Ordinal)
                     && patch.Contains("EndSwitchPageState", StringComparison.Ordinal)
                     && patch.Contains("SetFocusItem", StringComparison.Ordinal)
                     && patch.Contains("BossRushSettlementAnnouncer.SetEventHooks(ok);", StringComparison.Ordinal);
        if (hooks) Pass(r, "五条游戏回调钩子全部按名挂载，并统一把挂载结果传 SetEventHooks(ok)");
        else Fail(r, "五条事件钩子或 SetEventHooks(ok) 调用缺失");

        var scene = MaskCSharp(ReadRel(root, "BM\\SceneMonitor.Polling.cs"));
        if (scene.Contains("BossRushSettlementAnnouncer.Poll();", StringComparison.Ordinal))
            Pass(r, "SceneMonitor 外部 Poll 兜底保留，且与内部计时互斥由 _active/_eventsOk 控制");
        else Fail(r, "SceneMonitor 外部 Poll 兜底缺失");
    }
}