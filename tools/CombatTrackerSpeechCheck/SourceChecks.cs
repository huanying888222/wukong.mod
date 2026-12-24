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
            CheckCombatTracker(root, results);
            CheckIntegrations(root, results);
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
            Pass(r, "SelectDelivery 八个来源显式 case 同返唯一 Passive，default 仍返回 null");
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

        if (Regex.IsMatch(code, @"static\s+Action<string>\?\s+_onCombatTrackerAnnounce\s*;"))
            Pass(r, "ModMain 保存 _onCombatTrackerAnnounce 字段");
        else Fail(r, "ModMain 缺少 _onCombatTrackerAnnounce 字段");

        bool router = Regex.IsMatch(initCode, @"_onCombatTrackerAnnounce\s*\r?\n\s*\?\?=\s*\(text\)\s*=>\s*SpeechRouter\.Submit\(SpeechSource\.CombatTracker,\s*text\)\s*;");
        int minus = CountOccurrences(initCode, "CombatTracker.OnAnnounce -=");
        int plus = CountOccurrences(initCode, "CombatTracker.OnAnnounce +=");
        bool minusPlus = Regex.IsMatch(initCode, @"CombatTracker\.OnAnnounce\s*-=\s*\w+\s*;\s*\r?\n\s*CombatTracker\.OnAnnounce\s*\+=\s*\w+\s*;");
        if (router && minus == 1 && plus == 1 && minusPlus)
            Pass(r, "ModMain.Init 保存处理函数、固定提交 SpeechSource.CombatTracker，且同一委托先退订再订阅");
        else
            Fail(r, $"战斗追踪接线不符：router={router}, -= {minus}, += {plus}, 先减后加={minusPlus}");

        int subIdx = masked.IndexOf("CombatTracker.OnAnnounce -=", StringComparison.Ordinal);
        int tryInitIdx = masked.IndexOf("CombatTracker.TryInit();", StringComparison.Ordinal);
        if (subIdx > 0 && tryInitIdx > subIdx)
            Pass(r, "战斗追踪事件订阅早于 CombatTracker.TryInit 定时器入口");
        else
            Fail(r, $"战斗追踪订阅未早于 TryInit：OnAnnounce={subIdx}, TryInit={tryInitIdx}");

        var take = Regex.Match(deinitCode, @"var\s+(?<v>\w+)\s*=\s*_onCombatTrackerAnnounce\s*;");
        var sub = Regex.Match(deinitCode, @"CombatTracker\.OnAnnounce\s*-=\s*(?<v>\w+)\s*;");
        int clear = deinitCode.IndexOf("_onCombatTrackerAnnounce = null;", StringComparison.Ordinal);
        int deSubIdx = masked.IndexOf("CombatTracker.OnAnnounce -=", deinitBounds.Value.Index, StringComparison.Ordinal);
        int stopIdx = masked.IndexOf("CombatTracker.Stop();", StringComparison.Ordinal);
        bool sameDelegate = take.Success && sub.Success && take.Groups["v"].Value == sub.Groups["v"].Value;
        bool takeBeforeSub = take.Success && sub.Success && take.Index < sub.Index;
        bool subBeforeClear = sub.Success && clear >= 0 && sub.Index < clear;
        bool noPlus = !deinitCode.Contains("CombatTracker.OnAnnounce +=", StringComparison.Ordinal);
        bool beforeStop = deSubIdx > 0 && stopIdx > deSubIdx;
        if (sameDelegate && takeBeforeSub && subBeforeClear && noPlus && beforeStop)
            Pass(r, "DeInit 先以同一委托退订并清引用，且退订早于 CombatTracker.Stop");
        else
            Fail(r, $"DeInit 退订/顺序不符：take={take.Success}, sub={sub.Success}, 同委托={sameDelegate}, 取先于退={takeBeforeSub}, 退先于清={subBeforeClear}, 无反向订阅={noPlus}, 早于Stop={beforeStop}");

        int beginStop = masked.IndexOf("PassiveSpeech.BeginStop();", StringComparison.Ordinal);
        int passiveStop = masked.IndexOf("PassiveSpeech.Stop();", StringComparison.Ordinal);
        if (beginStop >= 0 && passiveStop > beginStop) Pass(r, "保留 PassiveSpeech.BeginStop 在前、PassiveSpeech.Stop 在后的卸载顺序");
        else Fail(r, "PassiveSpeech BeginStop/Stop 防护顺序不符");

        bool prev = Regex.IsMatch(initCode, @"SpeechSource\.GuidePopbox")
                    && Regex.IsMatch(initCode, @"SpeechSource\.ItemDrop")
                    && Regex.IsMatch(initCode, @"SpeechSource\.BenchMarkResult")
                    && Regex.IsMatch(initCode, @"SpeechSource\.ProgressReward")
                    && Regex.IsMatch(initCode, @"SpeechSource\.GeneralPopup")
                    && Regex.IsMatch(initCode, @"SpeechSource\.ChapterAward")
                    && Regex.IsMatch(initCode, @"SpeechSource\.EndCredits");
        int idlePlus = CountOccurrences(initCode, "PassiveSpeech.OnIdle +=");
        if (prev && idlePlus == 1 && initCode.Contains("ChapterAwardAnnouncer.NotifySpeechIdle()", StringComparison.Ordinal)
            && initCode.Contains("BossRushSettlementAnnouncer.NotifySpeechIdle()", StringComparison.Ordinal))
            Pass(r, "前六批统一入口接线与共享 OnIdle 保留");
        else
            Fail(r, $"前六批接线被改动：prev={prev}, idlePlus={idlePlus}");
    }

    static void CheckCombatTracker(string root, List<string> r)
    {
        var code = ReadRel(root, "BM\\Battle\\CombatTracker.cs");
        var masked = MaskCSharp(code);
        if (Regex.IsMatch(masked, @"public\s+static\s+event\s+Action<string>\?\s+OnAnnounce\s*;"))
            Pass(r, "CombatTracker 声明 Action<string> 静态 OnAnnounce 事件");
        else Fail(r, "CombatTracker 缺少 OnAnnounce 静态事件");

        if (!masked.Contains("PassiveSpeech.Announce", StringComparison.Ordinal))
            Pass(r, "CombatTracker 不再直接调用 PassiveSpeech.Announce");
        else Fail(r, "CombatTracker 仍直接调用 PassiveSpeech.Announce");

        int invokes = CountOccurrences(masked, "OnAnnounce?.Invoke(text)");
        if (invokes == 1) Pass(r, "Poll 只发布一次 OnAnnounce?.Invoke(text)");
        else Fail(r, $"OnAnnounce?.Invoke(text) 出现 {invokes} 次，预期 1");

        var poll = BodyMaskedOrNull(code, "public static void Poll()");
        if (poll == null) { Fail(r, "找不到 CombatTracker.Poll 方法体"); return; }
        int invIdx = poll.IndexOf("OnAnnounce?.Invoke(text)", StringComparison.Ordinal);
        int spokenIdx = poll.IndexOf("_spoken++", StringComparison.Ordinal);
        int hitIdx = poll.IndexOf("if (attack != null) _hitTicks++", StringComparison.Ordinal);
        if (invIdx >= 0 && spokenIdx > invIdx && hitIdx > invIdx)
            Pass(r, "保留计数点：发布后 _spoken++，命中时 _hitTicks++");
        else Fail(r, $"Poll 计数点或顺序不符：invoke={invIdx}, spoken={spokenIdx}, hits={hitIdx}");

        bool scans = poll.Contains("_scans++", StringComparison.Ordinal)
                     && poll.Contains("_totalScanMs += sw.ElapsedMilliseconds", StringComparison.Ordinal);
        if (scans) Pass(r, "保留扫描次数与扫描耗时累计点");
        else Fail(r, "扫描计数/耗时计数被改动");

        bool gates = poll.Contains("if (!Enabled) return;", StringComparison.Ordinal)
                     && poll.Contains("if (_cgMuted) return;", StringComparison.Ordinal)
                     && poll.Contains("if (!GameState.IsInGame)", StringComparison.Ordinal)
                     && poll.Contains("if (!CombatGate.IsActive)", StringComparison.Ordinal)
                     && poll.Contains("player == null || player.IsDestroyed", StringComparison.Ordinal)
                     && poll.Contains("NavMenu.CurrentMode != NavMenu.Mode.Idle", StringComparison.Ordinal)
                     && poll.Contains("EnvironmentScanSpeaker.IsInputPageBlocked()", StringComparison.Ordinal)
                     && poll.Contains("if (!QuietEnough())", StringComparison.Ordinal);
        if (gates) Pass(r, "保留开关、剧情、场景、战斗闸、玩家有效、菜单/输入页与忙时跳过全部前置闸");
        else Fail(r, "Poll 前置闸有缺失");

        var quiet = BodyMaskedOrNull(code, "static bool QuietEnough()");
        bool quietOk = quiet != null
                       && quiet.Contains("A11yTolk.Suppressed", StringComparison.Ordinal)
                       && quiet.Contains("A11yTolk.IsSpeaking()", StringComparison.Ordinal)
                       && quiet.Contains("A11yTolk.IsLikelySpeaking", StringComparison.Ordinal)
                       && quiet.Contains("PassiveSpeech.IsSpeaking", StringComparison.Ordinal);
        if (quietOk) Pass(r, "QuietEnough 保留静音、读屏忙、估计忙、被动忙四项跳过判据");
        else Fail(r, "QuietEnough 判据被改动");

        bool constants = Regex.IsMatch(masked, @"const\s+int\s+INTERVAL_MS\s*=\s*3000\s*;")
                         && Regex.IsMatch(masked, @"const\s+int\s+FRESH_SCAN_MIN_MS\s*=\s*2000\s*;")
                         && Regex.IsMatch(masked, @"const\s+double\s+VERTICAL_HINT_M\s*=\s*3\.0\s*;")
                         && Regex.IsMatch(masked, @"const\s+int\s+HIT_HOLD_MS\s*=\s*4500\s*;")
                         && Regex.IsMatch(masked, @"const\s+int\s+HIT_SPLASH_MS\s*=\s*1200\s*;");
        if (constants) Pass(r, "保留 3000ms 间隔、2000ms 补扫、3.0m 高差、4500ms 命中保持、1200ms 多目标窗口常量");
        else Fail(r, "战斗追踪时间/距离常量被改动");

        var tryInit = BodyMaskedOrNull(code, "public static void TryInit()");
        bool timer = tryInit != null
                     && tryInit.Contains("if (_started) return;", StringComparison.Ordinal)
                     && tryInit.Contains("var start = new object();", StringComparison.Ordinal)
                     && tryInit.Contains("_startToken = start;", StringComparison.Ordinal)
                     && tryInit.Contains("_timer = new Timer(TimerTick, start, INTERVAL_MS, INTERVAL_MS);", StringComparison.Ordinal)
                     && !tryInit.Contains("FThreading.RunOnGameThread(Poll)", StringComparison.Ordinal);
        if (timer) Pass(r, "TryInit 只建一份每3000ms定时器，创建时捕获独立启动身份并交给正式 TimerTick 回调");
        else Fail(r, "TryInit 的定时器/启动身份/正式回调入口结构不符");

        var tick = BodyMaskedOrNull(code, "internal static void TimerTick(object? state)");
        bool timerChecks = tick != null
                           && CountOccurrences(tick, "TimerStillCurrent(state, round)") == 2
                           && Regex.IsMatch(tick, @"if\s*\(!TimerStillCurrent\(state,\s*round\)\)\s*return;\s*\r?\n\s*FThreading\.RunOnGameThread")
                           && tick.Contains("FThreading.RunOnGameThread", StringComparison.Ordinal)
                           && tick.Contains("if (!TimerStillCurrent(state, round)) return;", StringComparison.Ordinal)
                           && tick.Contains("Poll();", StringComparison.Ordinal);
        if (timerChecks)
            Pass(r, "TimerTick 在投递前与游戏线程执行前各核对一次启动身份和开关轮次，失效在 Poll 之前返回");
        else
            Fail(r, "TimerTick 缺少投递前或执行前的身份/轮次保护");

        var still = BodyMaskedOrNull(code, "static bool TimerStillCurrent(object? start, int round)");
        bool stillOk = still != null
                       && still.Contains("Enabled", StringComparison.Ordinal)
                       && still.Contains("ReferenceEquals(start, _startToken)", StringComparison.Ordinal)
                       && still.Contains("round == Volatile.Read(ref _switchRound)", StringComparison.Ordinal);
        if (stillOk) Pass(r, "TimerStillCurrent 同时核对开关、启动身份与开关轮次");
        else Fail(r, "TimerStillCurrent 的身份/轮次判据缺失");

        var setEnabled = BodyMaskedOrNull(code, "public static void SetEnabled(bool on)");
        bool switchRound = setEnabled != null
                           && setEnabled.Contains("Enabled = false;", StringComparison.Ordinal)
                           && setEnabled.Contains("Interlocked.Increment(ref _switchRound);", StringComparison.Ordinal)
                           && setEnabled.Contains("ResetFight();", StringComparison.Ordinal);
        if (switchRound) Pass(r, "SetEnabled(false) 关闭时递增开关轮次，使关闭前已投递任务失效并保持清场");
        else Fail(r, "SetEnabled(false) 缺少开关轮次失效或清场");

        var stop = BodyMaskedOrNull(code, "public static void Stop()");
        int tokenIdx = stop?.IndexOf("_startToken = null;", StringComparison.Ordinal) ?? -1;
        int enabledIdx = stop?.IndexOf("Enabled = false;", StringComparison.Ordinal) ?? -1;
        int stopRoundIdx = stop?.IndexOf("Interlocked.Increment(ref _switchRound);", StringComparison.Ordinal) ?? -1;
        int disposeIdx = stop?.IndexOf("timer?.Dispose()", StringComparison.Ordinal) ?? -1;
        int resetIdx = stop?.IndexOf("ResetFight();", StringComparison.Ordinal) ?? -1;
        bool stopOrder = tokenIdx >= 0 && enabledIdx > tokenIdx && stopRoundIdx > enabledIdx
                         && disposeIdx > stopRoundIdx && resetIdx > disposeIdx;
        if (stopOrder) Pass(r, "Stop 先失效启动身份，再停表、递增轮次并复位");
        else Fail(r, "Stop 的启动身份失效/停表/复位顺序不符");

        bool boundaries = masked.Contains("now - _lastFreshScanMs < FRESH_SCAN_MIN_MS", StringComparison.Ordinal)
                          && masked.Contains("nowMs - kv.Value.Ms > HIT_HOLD_MS", StringComparison.Ordinal)
                          && masked.Contains("nowMs - kv.Value.Ms <= HIT_SPLASH_MS", StringComparison.Ordinal)
                          && masked.Contains("now - h.Ms <= HIT_SPLASH_MS", StringComparison.Ordinal);
        if (boundaries) Pass(r, "补扫2000ms(<)、命中保持4500ms(>)、多目标1200ms(<=)比较符保持原样");
        else Fail(r, "时间窗口比较符被改动");

        bool geometry = masked.Contains("Math.Abs(dzA) >= VERTICAL_HINT_M", StringComparison.Ordinal)
                        && masked.Contains("Math.Abs(dzM) >= VERTICAL_HINT_M", StringComparison.Ordinal)
                        && CountOccurrences(masked, "/ 100.0") >= 3;
        if (geometry) Pass(r, "高差3米门槛(>=)与厘米转米(/100.0)逻辑保持");
        else Fail(r, "高差或厘米转米逻辑被改动");

        bool barRank = masked.Contains("BossBar: return 3", StringComparison.Ordinal)
                       && masked.Contains("EliteBar: return 2", StringComparison.Ordinal)
                       && masked.Contains("EnemyBar: return 1", StringComparison.Ordinal)
                       && masked.Contains("PlayerBar: return -1", StringComparison.Ordinal);
        if (barRank) Pass(r, "血条档位映射 BossBar=3、EliteBar=2、EnemyBar=1、PlayerBar=-1 保持");
        else Fail(r, "血条档位映射被改动");

        bool methods = masked.Contains("public static void NotifyUnitKilled", StringComparison.Ordinal)
                       && masked.Contains("public static void NotePlayerHit", StringComparison.Ordinal)
                       && masked.Contains("public static void SetCgMuted", StringComparison.Ordinal)
                       && masked.Contains("public static void SetEnabled", StringComparison.Ordinal)
                       && masked.Contains("public static void Stop()", StringComparison.Ordinal);
        if (methods) Pass(r, "Keep NotifyUnitKilled/NotePlayerHit/SetCgMuted/SetEnabled/Stop 公开入口");
        else Fail(r, "公开入口缺失");
    }

    static void CheckIntegrations(string root, List<string> r)
    {
        var settings = MaskCSharp(ReadRel(root, "A11yMod\\SettingsRegistry.cs"));
        bool settingsOk = settings.Contains("CombatTracker.Enabled", StringComparison.Ordinal)
                          && settings.Contains("CombatTracker.SetEnabled", StringComparison.Ordinal);
        if (settingsOk) Pass(r, "SettingsRegistry 仍读取 CombatTracker.Enabled 并通过 SetEnabled 重新启用");
        else Fail(r, "设置菜单对 CombatTracker 的读取/重新启用接线缺失");

        var cg = MaskCSharp(ReadRel(root, "BM\\UI\\CgSpeaker.cs"));
        var dmg = MaskCSharp(ReadRel(root, "BM\\Battle\\BattleDamageMonitor.cs"));
        var defeat = MaskCSharp(ReadRel(root, "BM\\Battle\\DefeatSpeaker.cs"));
        bool calls = cg.Contains("CombatTracker.SetCgMuted", StringComparison.Ordinal)
                     && dmg.Contains("CombatTracker.NotePlayerHit", StringComparison.Ordinal)
                     && defeat.Contains("CombatTracker.NotifyUnitKilled", StringComparison.Ordinal);
        if (calls) Pass(r, "CgSpeaker/BattleDamageMonitor/DefeatSpeaker 仍分别对接静音、命中与击杀通知");
        else Fail(r, "CgSpeaker/BattleDamageMonitor/DefeatSpeaker 的 CombatTracker 外部接线缺失");
    }
}
