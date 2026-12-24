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
            CheckChapterAward(root, results);
            CheckPreservedHooks(root, results);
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

    static string RequireBody(string root, string rel, string signature, List<string> r)
    {
        var code = ReadRel(root, rel);
        var masked = MaskCSharp(code);
        var bounds = BodyBounds(masked, signature);
        if (bounds == null)
        {
            Fail(r, $"{rel} 找不到方法体 {signature}");
            return "";
        }
        var bodyMasked = masked.Substring(bounds.Value.Index, bounds.Value.Length);
        var bodyCode = StripComments(code.Substring(bounds.Value.Index, bounds.Value.Length));
        return bodyMasked + "\n/*CODE*/\n" + bodyCode;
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
            ("GuidePopbox", 0), ("ItemDrop", 1), ("BenchMarkResult", 2),
            ("ProgressReward", 3), ("GeneralPopup", 4), ("ChapterAward", 5),
            ("EndCredits", 6), ("CombatTracker", 7), ("BossRushSettlement", 8),
        };
        if (entries.Count != expected.Length)
            Fail(r, $"SpeechSource 应有 {expected.Length} 项，实际 {entries.Count} 项：{string.Join(",", entries.Select(e => e.Name + "=" + e.Value))}");
        else
        {
            bool ok = true;
            for (int i = 0; i < expected.Length; i++)
                if (entries[i].Name != expected[i].Item1 || entries[i].Value != expected[i].Item2) ok = false;
            if (ok) Pass(r, "SpeechSource 九项名称、顺序、数值独立清单核对通过：GuidePopbox=0, ItemDrop=1, BenchMarkResult=2, ProgressReward=3, GeneralPopup=4, ChapterAward=5, EndCredits=6, CombatTracker=7, BossRushSettlement=8");
            else Fail(r, "SpeechSource 九项名称/顺序/数值不符：" + string.Join(",", entries.Select(e => e.Name + "=" + e.Value)));
        }

        var sel = RequireBody(root, "A11y\\SpeechRouter.cs", "public static SpeechDelivery? SelectDelivery", r);
        if (sel.Length > 0)
        {
            var selMasked = sel.Split("/*CODE*/")[0];
            var cases = Regex.Matches(selMasked, @"case\s+SpeechSource\.(?<n>\w+)\s*:")
                .Select(x => x.Groups["n"].Value).ToList();
            var expectedNames = expected.Select(e => e.Item1).ToList();
            if (cases.SequenceEqual(expectedNames) && CountOccurrences(selMasked, "return SpeechDelivery.Passive;") == 1
                && CountOccurrences(selMasked, "return null;") == 1 && Regex.IsMatch(selMasked, @"default\s*:\s*return\s+null\s*;"))
                Pass(r, "SelectDelivery 六个来源显式 case 同返唯一 Passive，default 仍返回 null");
            else
                Fail(r, $"SelectDelivery 映射不符：cases={string.Join(",", cases)}；Passive返回={CountOccurrences(sel, "return SpeechDelivery.Passive;")}；null返回={CountOccurrences(sel, "return null;")}");

            if (CountOccurrences(masked, "PassiveSpeech.Announce") == 1 && !masked.Contains("A11yTolk.", StringComparison.Ordinal)
                && !masked.Contains("NvdaDirect.", StringComparison.Ordinal))
                Pass(r, "SpeechRouter 仅保留唯一一处 PassiveSpeech.Announce，不直接调用 Tolk/NvdaDirect");
            else
                Fail(r, "SpeechRouter 直接出口数量或越层调用不符");
        }

        var submit = RequireBody(root, "A11y\\SpeechRouter.cs", "public static void Submit", r);
        if (submit.Length > 0)
        {
            if (submit.Contains("string.IsNullOrEmpty(text)", StringComparison.Ordinal)
                && submit.Contains("SelectDelivery(source)", StringComparison.Ordinal)
                && submit.Contains("未登记的播报来源", StringComparison.Ordinal))
                Pass(r, "SpeechRouter.Submit 仍忽略空串/null，未知来源警告并拒绝");
            else
                Fail(r, "SpeechRouter.Submit 空文本或未知来源保护丢失");
        }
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

        // 字段
        bool fieldsOk = Regex.IsMatch(code, @"static\s+Action<string>\?\s+_onChapterAwardAnnounce\s*;")
                        && Regex.IsMatch(code, @"static\s+Action<string>\?\s+_onChapterAwardItemChanged\s*;")
                        && Regex.IsMatch(code, @"static\s+Action\?\s+_onPassiveIdle\s*;");
        if (fieldsOk) Pass(r, "ModMain 保存三个委托字段：_onChapterAwardAnnounce、_onChapterAwardItemChanged、_onPassiveIdle");
        else Fail(r, "ModMain 缺少通关结算/奖励格/共享空闲的保存委托字段");

        // 摘要接线
        bool summaryRouter = Regex.IsMatch(initCode, @"_onChapterAwardAnnounce\s*\r?\n\s*\?\?=\s*\(text\)\s*=>\s*SpeechRouter\.Submit\(SpeechSource\.ChapterAward,\s*text\)\s*;");
        bool summaryNoDirect = !Regex.IsMatch(initCode, @"(?:ChapterAwardAnnouncer\.OnAnnounce|_onChapterAwardAnnounce)[^\n]*PassiveSpeech\.Announce");
        bool summaryMinusPlus = Regex.IsMatch(initCode, @"ChapterAwardAnnouncer\.OnAnnounce\s*-=\s*\w+\s*;\s*\r?\n\s*ChapterAwardAnnouncer\.OnAnnounce\s*\+=\s*\w+\s*;");
        int sumMinus = CountOccurrences(initCode, "ChapterAwardAnnouncer.OnAnnounce -=");
        int sumPlus = CountOccurrences(initCode, "ChapterAwardAnnouncer.OnAnnounce +=");
        if (summaryRouter && summaryNoDirect && summaryMinusPlus && sumMinus == 1 && sumPlus == 1)
            Pass(r, "摘要接线固定提交 SpeechSource.ChapterAward，且同一委托先退订再订阅，不绕过路由");
        else
            Fail(r, $"摘要接线不符：router={summaryRouter}, 无直接Passive={summaryNoDirect}, 先减后加={summaryMinusPlus}, 减={sumMinus}, 加={sumPlus}");

        // 奖励格接线
        bool itemDirect = Regex.IsMatch(initCode, @"_onChapterAwardItemChanged\s*\r?\n\s*\?\?=\s*\(text\)\s*=>\s*A11yTolk\.Speak\(text,\s*true\)\s*;");
        bool itemMinusPlus = Regex.IsMatch(initCode, @"ChapterAwardAnnouncer\.OnItemChanged\s*-=\s*\w+\s*;\s*\r?\n\s*ChapterAwardAnnouncer\.OnItemChanged\s*\+=\s*\w+\s*;");
        int itemMinus = CountOccurrences(initCode, "ChapterAwardAnnouncer.OnItemChanged -=");
        int itemPlus = CountOccurrences(initCode, "ChapterAwardAnnouncer.OnItemChanged +=");
        if (itemDirect && itemMinusPlus && itemMinus == 1 && itemPlus == 1)
            Pass(r, "奖励格仍独立直接 A11yTolk.Speak(text, true)，并先退订再订阅防重复");
        else
            Fail(r, $"奖励格接线不符：直接Tolk={itemDirect}, 先减后加={itemMinusPlus}, 减={itemMinus}, 加={itemPlus}");

        // 共享 OnIdle
        int idlePlus = CountOccurrences(initCode, "PassiveSpeech.OnIdle +=");
        int idleMinus = CountOccurrences(initCode, "PassiveSpeech.OnIdle -=");
        bool idleMinusPlus = Regex.IsMatch(initCode, @"PassiveSpeech\.OnIdle\s*-=\s*\w+\s*;\s*\r?\n\s*PassiveSpeech\.OnIdle\s*\+=\s*\w+\s*;");
        int iChapterIdle = initCode.IndexOf("ChapterAwardAnnouncer.NotifySpeechIdle();", StringComparison.Ordinal);
        int iBossIdle = initCode.IndexOf("BossRushSettlementAnnouncer.NotifySpeechIdle();", StringComparison.Ordinal);
        if (idlePlus == 1 && idleMinus == 1 && idleMinusPlus && iChapterIdle >= 0 && iBossIdle > iChapterIdle)
            Pass(r, "共享 PassiveSpeech.OnIdle 只订一份，先减后加，仍先通知 ChapterAward 再通知 BossRush");
        else
            Fail(r, $"共享空闲接线不符：+= {idlePlus}, -= {idleMinus}, 先减后加={idleMinusPlus}, ChapterOrder={iChapterIdle}, BossOrder={iBossIdle}");

        // 订阅早于 SceneMonitor.Start 与补丁 Apply
        int iSub = masked.IndexOf("ChapterAwardAnnouncer.OnAnnounce -=", StringComparison.Ordinal);
        int iIdleSub = masked.IndexOf("PassiveSpeech.OnIdle -=", StringComparison.Ordinal);
        int iSceneStart = masked.IndexOf("SceneMonitor.Start();", StringComparison.Ordinal);
        int iPatch = masked.IndexOf("ChapterAwardPatch.Apply(_harmony);", StringComparison.Ordinal);
        if (iSub > 0 && iIdleSub > 0 && iSceneStart > iSub && iPatch > iSub && iIdleSub < iSceneStart)
            Pass(r, "通关结算摘要与共享空闲订阅位于 SceneMonitor.Start 和 ChapterAwardPatch.Apply 之前");
        else
            Fail(r, $"订阅顺序不符：OnAnnounce={iSub}, OnIdle={iIdleSub}, SceneStart={iSceneStart}, PatchApply={iPatch}");

        // DeInit：必须先取同一委托，再判空退订，最后清引用；不能先清再取，也不能反向订阅。
        bool DeInitOrder(string field, string eventExpr)
        {
            var take = Regex.Match(deinitCode, @"var\s+(?<v>\w+)\s*=\s*" + Regex.Escape(field) + @"\s*;");
            var sub = Regex.Match(deinitCode, Regex.Escape(eventExpr) + @"\s*-=\s*(?<v>\w+)\s*;");
            int clear = deinitCode.IndexOf(field + " = null;", StringComparison.Ordinal);
            return take.Success && sub.Success && take.Groups["v"].Value == sub.Groups["v"].Value
                   && take.Index < sub.Index && sub.Index < clear;
        }
        bool deSummary = DeInitOrder("_onChapterAwardAnnounce", "ChapterAwardAnnouncer.OnAnnounce");
        bool deItem = DeInitOrder("_onChapterAwardItemChanged", "ChapterAwardAnnouncer.OnItemChanged");
        bool deIdle = DeInitOrder("_onPassiveIdle", "PassiveSpeech.OnIdle");
        bool deNoPlus = !deinitCode.Contains("ChapterAwardAnnouncer.OnAnnounce +=", StringComparison.Ordinal)
                        && !deinitCode.Contains("ChapterAwardAnnouncer.OnItemChanged +=", StringComparison.Ordinal)
                        && !deinitCode.Contains("PassiveSpeech.OnIdle +=", StringComparison.Ordinal);
        if (deSummary && deItem && deIdle && deNoPlus)
            Pass(r, "DeInit 以保存的同一委托退订三条接线并清引用，未反向订阅");
        else
            Fail(r, $"DeInit 退订不符：摘要={deSummary}, 奖励格={deItem}, 空闲={deIdle}, 无反向订阅={deNoPlus}");
        int beginStop = masked.IndexOf("PassiveSpeech.BeginStop();", StringComparison.Ordinal);
        int stop = masked.IndexOf("PassiveSpeech.Stop();", StringComparison.Ordinal);
        if (beginStop >= 0 && stop > beginStop) Pass(r, "保留 PassiveSpeech.BeginStop 在前、PassiveSpeech.Stop 在后的卸载顺序");
        else Fail(r, "PassiveSpeech BeginStop/Stop 防护顺序不符");
    }

    static void CheckChapterAward(string root, List<string> r)
    {
        var code = ReadRel(root, "BM\\UI\\ChapterAwardAnnouncer.cs");
        var masked = MaskCSharp(code);
        if (!masked.Contains("PassiveSpeech.Announce", StringComparison.Ordinal)
            && !masked.Contains("A11yTolk.Speak", StringComparison.Ordinal))
            Pass(r, "ChapterAwardAnnouncer 不再直接调用 PassiveSpeech.Announce 或 A11yTolk.Speak");
        else
            Fail(r, "ChapterAwardAnnouncer 仍存在直接语音出口");

        var tryStart = RequireBody(root, "BM\\UI\\ChapterAwardAnnouncer.cs", "static void TryStart()", r);
        if (tryStart.Length > 0)
        {
            bool delay = tryStart.Contains("Task.Delay(1500)", StringComparison.Ordinal);
            bool session = tryStart.Contains("!_active", StringComparison.Ordinal) && tryStart.Contains("mySession != _session", StringComparison.Ordinal);
            bool pageGuard = tryStart.Contains("PageIndexOf(top) >= 3", StringComparison.Ordinal);
            bool invoke = tryStart.Contains("OnAnnounce?.Invoke(text!", StringComparison.Ordinal);
            if (delay && session && pageGuard && invoke)
                Pass(r, "TryStart 保留1.5秒一次性延时、场次号/活动保护、奖励页早退与 OnAnnounce 整句发布");
            else
                Fail(r, $"TryStart 关键保护缺失：延时={delay}, 场次={session}, 页码早退={pageGuard}, 发布={invoke}");
        }

        var idle = RequireBody(root, "BM\\UI\\ChapterAwardAnnouncer.cs", "public static void NotifySpeechIdle()", r);
        if (idle.Length > 0)
        {
            bool clear = idle.Contains("_pendingEntry = false;", StringComparison.Ordinal);
            bool topCheck = idle.Contains("GetStackTopUIPage()", StringComparison.Ordinal) && idle.Contains("UIChapterAward", StringComparison.Ordinal)
                            && idle.Contains("PageIndexOf(top) != 3", StringComparison.Ordinal);
            if (clear && topCheck) Pass(r, "NotifySpeechIdle 只补一次并校验活动/栈顶/第3页，离开或遮盖不补错页");
            else Fail(r, $"NotifySpeechIdle 保护缺失：清挂起={clear}, 栈顶与页码校验={topCheck}");
        }

        var focus = RequireBody(root, "BM\\UI\\ChapterAwardAnnouncer.cs", "public static void NotifyFocusChanged", r);
        if (focus.Length > 0)
        {
            if (focus.Contains("PageIndexOf(page) != 3", StringComparison.Ordinal)
                && focus.Contains("_pendingEntry = false;", StringComparison.Ordinal)
                && focus.Contains("AnnounceItem(page)", StringComparison.Ordinal))
                Pass(r, "NotifyFocusChanged 保持第3页过滤、清除挂起、立即跟手出口");
            else Fail(r, "NotifyFocusChanged 第3页/挂起清理/立即播报保护缺失");
        }

        var switchBody = RequireBody(root, "BM\\UI\\ChapterAwardAnnouncer.cs", "public static void NotifyPageSwitched", r);
        if (switchBody.Length > 0)
        {
            if (switchBody.Contains("SummaryStillSpeaking()", StringComparison.Ordinal)
                && switchBody.Contains("_pendingEntry = true; return;", StringComparison.Ordinal)
                && switchBody.Contains("OnAnnounce?.Invoke(endText)", StringComparison.Ordinal))
                Pass(r, "NotifyPageSwitched 保持摘要占用挂起、结束页提示经 OnAnnounce 发布");
            else Fail(r, "NotifyPageSwitched 挂起或结束提示发布丢失");
        }

        var item = RequireBody(root, "BM\\UI\\ChapterAwardAnnouncer.cs", "static void AnnounceItem", r);
        if (item.Length > 0)
        {
            bool empty = item.Contains("string.IsNullOrEmpty(name)) return;", StringComparison.Ordinal);
            bool dedupe = item.Contains("name == _lastItemName) return;", StringComparison.Ordinal)
                          && item.Contains("_lastItemName = name;", StringComparison.Ordinal);
            bool format = item.Contains("$\"获得{name}\"", StringComparison.Ordinal)
                          && item.Contains("$\"获得{name}，{quality}\"", StringComparison.Ordinal);
            bool ev = item.Contains("OnItemChanged?.Invoke(text)", StringComparison.Ordinal);
            if (empty && dedupe && format && ev) Pass(r, "AnnounceItem 保持空名早退、按名防重、获得名称/品质格式与独立 OnItemChanged 发布");
            else Fail(r, $"AnnounceItem 规则不符：空名={empty}, 防重={dedupe}, 格式={format}, 事件={ev}");
        }

        var stopListen = RequireBody(root, "BM\\UI\\ChapterAwardAnnouncer.cs", "static void StopListening()", r);
        if (stopListen.Length > 0 && stopListen.Contains("_pendingEntry = false;", StringComparison.Ordinal)
            && stopListen.Contains("_session++;", StringComparison.Ordinal))
            Pass(r, "StopListening 保留清挂起与作废旧场次延时任务");
        else Fail(r, "StopListening 清理/场次作废丢失");

        if (masked.Contains("GetCurrentDescription()", StringComparison.Ordinal))
            Pass(r, "Y键完整详情 GetCurrentDescription 保留");
        else Fail(r, "Y键完整详情入口丢失");
    }

    static void CheckPreservedHooks(string root, List<string> r)
    {
        var scene = MaskCSharp(ReadRel(root, "BM\\SceneMonitor.cs"));
        var polling = MaskCSharp(ReadRel(root, "BM\\SceneMonitor.Polling.cs"));
        var patch = StripComments(ReadRel(root, "A11yMod\\Patches\\UIChapterAward.cs"));
        if (scene.Contains("ChapterAwardAnnouncer.NotifyPageActivated", StringComparison.Ordinal)
            && polling.Contains("ChapterAwardAnnouncer.Poll();", StringComparison.Ordinal))
            Pass(r, "保留 SceneMonitor 页面激活通知与 2 秒后备轮询 ChapterAwardAnnouncer.Poll");
        else Fail(r, "SceneMonitor 激活通知或后备 Poll 丢失");

        bool hooks = patch.Contains("OnUIPageConstructImpl", StringComparison.Ordinal)
                     && patch.Contains("OnUIPageDestructImpl", StringComparison.Ordinal)
                     && patch.Contains("OnSwitchPage", StringComparison.Ordinal)
                     && patch.Contains("SetFocusItem", StringComparison.Ordinal)
                     && patch.Contains("NotifyPageBuilt", StringComparison.Ordinal)
                     && patch.Contains("NotifyPageTornDown", StringComparison.Ordinal)
                     && patch.Contains("NotifyPageSwitched", StringComparison.Ordinal)
                     && patch.Contains("NotifyFocusChanged", StringComparison.Ordinal);
        if (hooks) Pass(r, "保留 UIChapterAward 构造/销毁/翻页/格子焦点四条钩子转发");
        else Fail(r, "UIChapterAward 事件钩子不完整");
    }
}