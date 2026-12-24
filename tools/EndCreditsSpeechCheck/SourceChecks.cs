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
            CheckEndCredits(root, results);
            CheckPreviousBatches(root, results);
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
            ("GeneralPopup", 4), ("ChapterAward", 5), ("EndCredits", 6),
            ("CombatTracker", 7), ("BossRushSettlement", 8),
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
            Pass(r, "SelectDelivery 七个来源显式 case 同返唯一 Passive，default 仍返回 null");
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

        if (Regex.IsMatch(code, @"static\s+Action<string,\s*SpeechTicket>\?\s+_onEndCreditsAnnounce\s*;"))
            Pass(r, "ModMain 保存 _onEndCreditsAnnounce 字段");
        else Fail(r, "ModMain 缺少 _onEndCreditsAnnounce 字段");

        bool router = Regex.IsMatch(initCode, @"_onEndCreditsAnnounce\s*\r?\n\s*\?\?=\s*\(text,\s*ticket\)\s*=>\s*SpeechRouter\.Submit\(SpeechSource\.EndCredits,\s*text,\s*ticket\)\s*;");
        int minus = CountOccurrences(initCode, "EndCreditsAnnouncer.OnAnnounce -=");
        int plus = CountOccurrences(initCode, "EndCreditsAnnouncer.OnAnnounce +=");
        bool minusPlus = Regex.IsMatch(initCode, @"EndCreditsAnnouncer\.OnAnnounce\s*-=\s*\w+\s*;\s*\r?\n\s*EndCreditsAnnouncer\.OnAnnounce\s*\+=\s*\w+\s*;");
        if (router && minus == 1 && plus == 1 && minusPlus)
            Pass(r, "ModMain.Init 保存处理函数、固定提交 SpeechSource.EndCredits 且原样转交凭据，同一委托先退订再订阅");
        else
            Fail(r, $"片尾接线不符：router={router}, -= {minus}, += {plus}, 先减后加={minusPlus}");

        int subIdx = masked.IndexOf("EndCreditsAnnouncer.OnAnnounce -=", StringComparison.Ordinal);
        int applyIdx = masked.IndexOf("EndCreditsAnnouncer.Apply();", StringComparison.Ordinal);
        if (subIdx > 0 && applyIdx > subIdx)
            Pass(r, "片尾事件订阅位于 EndCreditsAnnouncer.Apply 之前");
        else
            Fail(r, $"片尾订阅未早于 Apply：OnAnnounce={subIdx}, Apply={applyIdx}");

        var take = Regex.Match(deinitCode, @"var\s+(?<v>\w+)\s*=\s*_onEndCreditsAnnounce\s*;");
        var sub = Regex.Match(deinitCode, @"EndCreditsAnnouncer\.OnAnnounce\s*-=\s*(?<v>\w+)\s*;");
        int clear = deinitCode.IndexOf("_onEndCreditsAnnounce = null;", StringComparison.Ordinal);
        int deSubIdx = masked.IndexOf("EndCreditsAnnouncer.OnAnnounce -=", deinitBounds.Value.Index, StringComparison.Ordinal);
        int stopIdx = masked.IndexOf("EndCreditsAnnouncer.Stop();", StringComparison.Ordinal);
        bool sameDelegate = take.Success && sub.Success && take.Groups["v"].Value == sub.Groups["v"].Value;
        bool takeBeforeSub = take.Success && sub.Success && take.Index < sub.Index;
        bool subBeforeClear = sub.Success && clear >= 0 && sub.Index < clear;
        bool noPlus = !deinitCode.Contains("EndCreditsAnnouncer.OnAnnounce +=", StringComparison.Ordinal);
        bool beforeStop = deSubIdx > 0 && stopIdx > deSubIdx;
        bool deOk = sameDelegate && takeBeforeSub && subBeforeClear && noPlus && beforeStop;
        if (deOk)
            Pass(r, "DeInit 先以同一委托退订并清引用，且退订早于 EndCreditsAnnouncer.Stop");
        else
            Fail(r, $"DeInit 退订/顺序不符：take={take.Success}, sub={sub.Success}, 同委托={sameDelegate}, 取先于退={takeBeforeSub}, 退先于清={subBeforeClear}, 无反向订阅={noPlus}, 早于Stop={beforeStop}");

        int beginStop = masked.IndexOf("PassiveSpeech.BeginStop();", StringComparison.Ordinal);
        int passiveStop = masked.IndexOf("PassiveSpeech.Stop();", StringComparison.Ordinal);
        if (beginStop >= 0 && passiveStop > beginStop) Pass(r, "保留 PassiveSpeech.BeginStop 在前、PassiveSpeech.Stop 在后的卸载顺序");
        else Fail(r, "PassiveSpeech BeginStop/Stop 防护顺序不符");
    }

    static void CheckEndCredits(string root, List<string> r)
    {
        var code = ReadRel(root, "BM\\UI\\EndCreditsAnnouncer.cs");
        var masked = MaskCSharp(code);
        if (Regex.IsMatch(masked, @"public\s+static\s+event\s+Action<string,\s*SpeechTicket>\?\s+OnAnnounce\s*;"))
            Pass(r, "EndCreditsAnnouncer 声明 Action<string, SpeechTicket> 静态 OnAnnounce 事件");
        else Fail(r, "EndCreditsAnnouncer 缺少 OnAnnounce 静态事件");

        if (!masked.Contains("PassiveSpeech.Announce", StringComparison.Ordinal))
            Pass(r, "EndCreditsAnnouncer 不再直接调用 PassiveSpeech.Announce");
        else Fail(r, "EndCreditsAnnouncer 仍直接调用 PassiveSpeech.Announce");

        int pub = CountOccurrences(masked, "OnAnnounce?.Invoke(line, ticket)");
        if (pub == 1) Pass(r, "直连排队模式只发布整行与凭据 OnAnnounce?.Invoke(line, ticket) 一次");
        else Fail(r, $"OnAnnounce?.Invoke(line, ticket) 出现 {pub} 次，预期 1");

        if (Regex.IsMatch(masked, @"A11yTolk\.Speak\s*\(\s*First\s*,\s*interrupt\s*:\s*true\s*\)"))
            Pass(r, "开场仍直接 Tolk 立即打断（interrupt: true）");
        else Fail(r, "开场 Tolk 立即打断调用被改动");

        if (Regex.IsMatch(masked, @"A11yTolk\.Speak\s*\(\s*fb\s*,\s*interrupt\s*:\s*false\s*\)"))
            Pass(r, "无直连备用逐行仍直接 A11yTolk.Speak(fb, interrupt: false)");
        else Fail(r, "无直连备用逐行被改动或误走排队通道");

        bool constants = Regex.IsMatch(masked, @"const\s+int\s+TickMs\s*=\s*100\s*;")
                         && Regex.IsMatch(masked, @"const\s+int\s+FallbackLineMs\s*=\s*800\s*;");
        bool state = masked.Contains("_idx++", StringComparison.Ordinal)
                     && masked.Contains("_speechChars +=", StringComparison.Ordinal)
                     && masked.Contains("_lastSent =", StringComparison.Ordinal)
                     && masked.Contains("_lastTicket =", StringComparison.Ordinal)
                     && masked.Contains("_nextDueMs = Environment.TickCount + FallbackLineMs", StringComparison.Ordinal);
        if (constants && state)
            Pass(r, "保留100ms检查、800ms备用间隔、首句估时、_idx/_speechChars/_lastSent/_lastTicket与防重入状态");
        else
            Fail(r, $"片尾节奏或状态字段缺失：constants={constants}, state={state}");

        bool queueMode = masked.Contains("A11yTolk.IsNvdaReader() && NvdaDirect.DirectOn", StringComparison.Ordinal);
        bool busy = masked.Contains("PassiveSpeech.IsSpeaking", StringComparison.Ordinal)
                    && masked.Contains("A11yTolk.IsLikelySpeaking", StringComparison.Ordinal);
        if (queueMode && busy) Pass(r, "QueueMode 仍要求 NVDA+直连可用；Busy 仍同时检查被动与Tolk估计占用");
        else Fail(r, $"QueueMode/Busy 判据被改动：queueMode={queueMode}, busy={busy}");

        var tick = BodyMaskedOrNull(code, "static void Tick(object install, object scene)");
        bool ticketFlow = tick != null
                          && tick.Contains("var ticket = new SpeechTicket();", StringComparison.Ordinal)
                          && tick.Contains("_lastTicket = ticket;", StringComparison.Ordinal)
                          && tick.Contains("OnAnnounce?.Invoke(line, ticket);", StringComparison.Ordinal)
                          && tick.Contains("_lastTicket = null;", StringComparison.Ordinal);
        if (ticketFlow)
            Pass(r, "直连逐行每次新建独立凭据并随事件发布；备用逐行清空可撤回凭据");
        else
            Fail(r, "直连逐行的独立凭据生成/发布，或备用行清空凭据缺失");

        int due = tick?.IndexOf("if (Environment.TickCount - _nextDueMs < 0) return;", StringComparison.Ordinal) ?? -1;
        int guard = tick?.IndexOf("if (PassiveSpeech.IsQueued(_lastTicket)) return;", StringComparison.Ordinal) ?? -1;
        int advance = tick?.IndexOf("var fb = lines[_idx++];", StringComparison.Ordinal) ?? -1;
        int clear = tick?.IndexOf("_lastTicket = null;", StringComparison.Ordinal) ?? -1;
        int speak = tick?.IndexOf("A11yTolk.Speak(fb,", StringComparison.Ordinal) ?? -1;
        if (due >= 0 && due < guard && guard < advance && advance < clear && clear < speak)
            Pass(r, "备用到期后先核对上一行凭据，再推进索引、清凭据和发声");
        else
            Fail(r, "备用分支缺少上一行待播保护或保护顺序不符");

        bool stopCleanup = masked.Contains("if (_lastTicket != null) PassiveSpeech.TryRemoveQueued(_lastTicket);", StringComparison.Ordinal)
                           && !masked.Contains("PassiveSpeech.TryRemoveQueued(_lastSent)", StringComparison.Ordinal)
                           && masked.Contains("PassiveSpeech.NotifyActiveInterrupt()", StringComparison.Ordinal)
                           && masked.Contains("A11yTolk.Silence()", StringComparison.Ordinal)
                           && masked.Contains("GameFrameTick.Unregister", StringComparison.Ordinal);
        if (stopCleanup) Pass(r, "StopCore 按凭据精确撤回末条，保留主动打断、Silence、注销任务，且不再按文本删除");
        else Fail(r, "StopCore 的凭据撤回/打断/Silence/注销清理缺失或仍按文本撤队");

        bool applyIdentity = masked.Contains("var install = new object();", StringComparison.Ordinal)
                             && masked.Contains("new Action<GSUIPage>(page => OnPageBuilt(page, install))", StringComparison.Ordinal)
                             && masked.Contains("_installToken = install;", StringComparison.Ordinal)
                             && masked.Contains("_pageBuiltHandler = handler;", StringComparison.Ordinal)
                             && masked.Contains("GSUIPagePropWatch.Subscribe(handler);", StringComparison.Ordinal)
                             && masked.Contains("_installed = true;", StringComparison.Ordinal);
        if (applyIdentity)
            Pass(r, "Apply 为本次安装建立独立身份、保存唯一原委托并只订阅一次");
        else
            Fail(r, "Apply 的安装身份/唯一原委托/订阅结构缺失");

        var stopMasked = BodyMaskedOrNull(code, "public static void Stop()");
        bool stopUnsub = stopMasked != null
                         && stopMasked.Contains("var handler = _pageBuiltHandler;", StringComparison.Ordinal)
                         && stopMasked.Contains("_pageBuiltHandler = null;", StringComparison.Ordinal)
                         && stopMasked.Contains("_installToken = null;", StringComparison.Ordinal)
                         && stopMasked.Contains("_installed = false;", StringComparison.Ordinal)
                         && stopMasked.Contains("GSUIPagePropWatch.Unsubscribe(handler);", StringComparison.Ordinal)
                         && !stopMasked.Contains("if (_page == null && _tick == null) return;", StringComparison.Ordinal);
        if (stopUnsub)
            Pass(r, "Stop 无页面时也先使安装失效，并以保存的同一委托对称退订 GSUIPagePropWatch");
        else
            Fail(r, "Stop 的安装失效/对称退订结构不符");

        var pageBuiltMasked = BodyMaskedOrNull(code, "static void OnPageBuilt(GSUIPage page, object install)");
        bool pageIdentity = pageBuiltMasked != null
                            && pageBuiltMasked.Contains("if (!ReferenceEquals(install, _installToken) || !_installed) return;", StringComparison.Ordinal);
        if (pageIdentity)
            Pass(r, "OnPageBuilt 入口核对本次安装身份与当前安装，旧页面回调失效");
        else
            Fail(r, "OnPageBuilt 缺少安装身份核对");

        var tickMasked = BodyMaskedOrNull(code, "static void Tick(object install, object scene)");
        bool tickIdentity = tickMasked != null
                            && tickMasked.Contains("if (!ReferenceEquals(install, _installToken) || !ReferenceEquals(scene, _sceneToken) || !_installed) return;", StringComparison.Ordinal);
        if (tickIdentity)
            Pass(r, "Tick 入口同时核对安装身份与场身份，旧帧回调不能推进新场");
        else
            Fail(r, "Tick 缺少安装身份/场身份核对");

        bool freshTick = masked.Contains("_tick = GameFrameTick.Register(", StringComparison.Ordinal)
                         && masked.Contains("() => Tick(install, scene)", StringComparison.Ordinal)
                         && !masked.Contains("_tick ??=", StringComparison.Ordinal);
        if (freshTick)
            Pass(r, "每次换页新建帧身份与任务，不复用 _tick ??= 的旧回调");
        else
            Fail(r, "帧任务仍复用旧回调或未绑定本场身份");
    }

    static void CheckPreviousBatches(string root, List<string> r)
    {
        var mod = MaskCSharp(ReadRel(root, "ModMain.cs"));
        bool routes = Regex.IsMatch(mod, @"SpeechSource\.GuidePopbox")
                      && Regex.IsMatch(mod, @"SpeechSource\.ItemDrop")
                      && Regex.IsMatch(mod, @"SpeechSource\.BenchMarkResult")
                      && Regex.IsMatch(mod, @"SpeechSource\.ProgressReward")
                      && Regex.IsMatch(mod, @"SpeechSource\.GeneralPopup")
                      && Regex.IsMatch(mod, @"SpeechSource\.ChapterAward");
        if (routes) Pass(r, "前五批统一入口接线（引导/掉落/性能/进度/通用弹窗/通关结算）全部保留");
        else Fail(r, "前五批统一入口接线有缺失");

        int idlePlus = CountOccurrences(mod, "PassiveSpeech.OnIdle +=");
        bool idleBoth = mod.Contains("ChapterAwardAnnouncer.NotifySpeechIdle()", StringComparison.Ordinal)
                        && mod.Contains("BossRushSettlementAnnouncer.NotifySpeechIdle()", StringComparison.Ordinal);
        if (idlePlus == 1 && idleBoth) Pass(r, "共享 PassiveSpeech.OnIdle 只保留一份并继续通知两个结算页");
        else Fail(r, $"共享 OnIdle 被改动：+= {idlePlus}, both={idleBoth}");

        if (Regex.IsMatch(mod, @"A11yTolk\.Speak\(\s*text\s*,\s*true\s*\)")
            && mod.Contains("ChapterAwardAnnouncer.OnItemChanged", StringComparison.Ordinal))
            Pass(r, "通关结算奖励格仍保留独立立即通道");
        else Fail(r, "通关结算奖励格立即通道被改动");
    }
}
