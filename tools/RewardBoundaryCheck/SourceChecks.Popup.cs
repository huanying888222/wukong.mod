using System.Text.RegularExpressions;

namespace WkAccess.A11y;

public static partial class Program
{
    static void CheckPopupAndRouterSources(string root, List<string> results)
    {
        var popupFiles = LoadPopupSources(root);
        var router = File.ReadAllText(Path.Combine(root, "A11y", "SpeechRouter.cs"));
        var pm = string.Join("\n", popupFiles.Select(file => file.Masked));
        var rm = MaskCSharp(router);

        if (Regex.IsMatch(pm, @"public\s+static\s+event\s+Action<string>\?\s+OnPopupAnnounce\s*;"))
            Pass(results, "PopupSpeaker 声明 OnPopupAnnounce 为 Action<string> 静态事件");
        else
            Fail(results, "PopupSpeaker 缺少 OnPopupAnnounce 静态事件声明");

        int allNames = Regex.Matches(pm, @"\bOnPopupAnnounce\b").Count;
        if (allNames == 2)
            Pass(results, "整个 PopupSpeaker 只有 OnPopupAnnounce 声明和 TryAnnounce 内一次发布");
        else
            Fail(results, $"整个 PopupSpeaker 的 OnPopupAnnounce 标识出现 {allNames} 次，预期仅为声明加一次发布");

        int directPassive = Regex.Matches(pm, @"PassiveSpeech\.Announce\s*\(").Count;
        if (directPassive == 0)
            Pass(results, "PopupSpeaker 没有直接调用 PassiveSpeech.Announce");
        else
            Fail(results, $"PopupSpeaker 的直接 PassiveSpeech.Announce 数量为 {directPassive}，预期 0");

        var tryMasked = BodyMaskedOrNull(popupFiles, "static bool TryAnnounce()");
        if (tryMasked == null)
        {
            Fail(results, "找不到 PopupSpeaker.TryAnnounce 方法体");
        }
        else
        {
            int evInvoke = Regex.Matches(tryMasked, @"OnPopupAnnounce\s*\?\s*\.Invoke\s*\(\s*text\s*\)").Count;
            int histAdds = Regex.Matches(tryMasked, @"SpeechHistory\.Add\s*\(\s*text\s*\)").Count;
            bool direct = Regex.IsMatch(tryMasked, @"\b(PassiveSpeech|SpeechRouter|A11yTolk|NvdaDirect)\b");
            bool otherEvents = Regex.IsMatch(tryMasked, @"\b(OnDropAnnounce|OnProgressAnnounce)\b");

            if (evInvoke == 1)
                Pass(results, "TryAnnounce 内恰好一次 OnPopupAnnounce?.Invoke(text)");
            else
                Fail(results, $"TryAnnounce 内 OnPopupAnnounce?.Invoke(text) 次数为 {evInvoke}，预期 1");

            if (histAdds == 1)
                Pass(results, "TryAnnounce 内恰好一次 SpeechHistory.Add(text)");
            else
                Fail(results, $"TryAnnounce 内 SpeechHistory.Add(text) 次数为 {histAdds}，预期 1");

            if (!direct && !otherEvents)
                Pass(results, "TryAnnounce 不直接选通道，也不混入掉落或进度事件");
            else
                Fail(results, "TryAnnounce 混入直接播报、路由、读屏调用或其他事件");

            if (histAdds == 1 && evInvoke == 1)
            {
                int hIdx = tryMasked.IndexOf("SpeechHistory.Add(text)", StringComparison.Ordinal);
                var evMatch = Regex.Match(tryMasked, @"OnPopupAnnounce\s*\?\s*\.Invoke\s*\(\s*text\s*\)");
                int eIdx = evMatch.Success ? evMatch.Index : -1;
                if (hIdx >= 0 && eIdx > hIdx)
                    Pass(results, "TryAnnounce 先 SpeechHistory.Add 再发布 OnPopupAnnounce");
                else
                    Fail(results, "TryAnnounce 必须先 SpeechHistory.Add 再发布 OnPopupAnnounce");
                int retIdx = eIdx >= 0 ? tryMasked.IndexOf("return true;", eIdx, StringComparison.Ordinal) : -1;
                if (retIdx > eIdx)
                    Pass(results, "TryAnnounce 发布后返回 true，没有额外兜底通道");
                else
                    Fail(results, "TryAnnounce 发布后的 return true 路径异常");
            }

            if (Regex.IsMatch(tryMasked, @"if\s*\(\s*text\s*==\s*_lastSeenText\s*\)\s*return\s+false\s*;"))
                Pass(results, "TryAnnounce 保留 text == _lastSeenText 同文防重");
            else
                Fail(results, "TryAnnounce 缺少 text == _lastSeenText 同文防重");

            if (Regex.IsMatch(tryMasked, @"if\s*\(\s*CommTipsSpeaker\.WasJustAnnounced\s*\(\s*text\s*\)\s*\)\s*\{\s*_lastSeenText\s*=\s*text\s*;\s*return\s+true\s*;\s*\}"))
                Pass(results, "TryAnnounce 保留 CommTipsSpeaker.WasJustAnnounced 命中后写防重并返回的拦截");
            else
                Fail(results, "TryAnnounce 缺少 CommTipsSpeaker.WasJustAnnounced 命中后写防重并返回的拦截");

            if (Regex.IsMatch(tryMasked, @"if\s*\(\s*\(EnPageID\)page\.PageID\s*==\s*EnPageID\.MDropMain\s*\)\s*return\s+false\s*;"))
                Pass(results, "通用弹窗 TryAnnounce 仍保留 MDropMain 早退");
            else
                Fail(results, "通用弹窗 TryAnnounce 缺少 MDropMain 早退");

            var closed = BodyMaskedOrNull(popupFiles, "public static void NotifyPageClosed(EnPageID pageId)");
            if (closed != null && closed.Contains("_seenPageId == (int)pageId", StringComparison.Ordinal)
                && closed.Contains("_seenPageClosed = true", StringComparison.Ordinal)
                && tryMasked.Contains("ResetPopupText(page)", StringComparison.Ordinal)
                && tryMasked.Contains("if (_seenPageClosed) return false;", StringComparison.Ordinal)
                && tryMasked.Contains("if (IsPlaceholder(text)) return false;", StringComparison.Ordinal)
                && Regex.IsMatch(tryMasked, @"if\s*\(page == null\)\s*\{\s*ResetPopupText\(\);"))
                Pass(results, "TryAnnounce 按展示防重，关页按页号处理，无页复位，临时占位保留防重");
            else
                Fail(results, "通用弹窗缺少展示边界或临时占位保护");
        }

        var flushProgress = BodyMaskedOrNull(popupFiles, "static void FlushProgress()");
        if (flushProgress != null)
        {
            int adds = Regex.Matches(flushProgress, @"SpeechHistory\.Add\s*\(\s*text\s*\)").Count;
            int pubs = Regex.Matches(flushProgress, @"OnProgressAnnounce\s*\?\s*\.Invoke\s*\(\s*text\s*\)").Count;
            bool mixed = Regex.IsMatch(flushProgress, @"\b(PassiveSpeech|SpeechRouter|A11yTolk|NvdaDirect|OnDropAnnounce|OnPopupAnnounce)\b");
            if (adds == 1 && pubs == 1 && !mixed)
                Pass(results, "FlushProgress 保留一次复查和一次 OnProgressAnnounce，未混入其他通道或事件");
            else
                Fail(results, "FlushProgress 的复查、OnProgressAnnounce 发布或通道被改动");
        }
        else
        {
            Fail(results, "找不到 PopupSpeaker.FlushProgress 方法体");
        }

        var flushDrop = BodyMaskedOrNull(popupFiles, "static void FlushPendingDropSpeech(bool force = false)");
        if (flushDrop != null)
        {
            int pubs = Regex.Matches(flushDrop, @"OnDropAnnounce\s*\?\s*\.Invoke\s*\(\s*text\s*\)").Count;
            int adds = Regex.Matches(flushDrop, @"SpeechHistory\.Add\s*\(\s*text\s*\)").Count;
            bool mixed = Regex.IsMatch(flushDrop, @"\b(PassiveSpeech|SpeechRouter|A11yTolk|NvdaDirect|OnPopupAnnounce|OnProgressAnnounce)\b");
            if (pubs == 1 && adds == 1 && !mixed)
                Pass(results, "FlushPendingDropSpeech 保留一次复查和一次 OnDropAnnounce，未混入通用弹窗或进度事件");
            else
                Fail(results, "FlushPendingDropSpeech 的发布、复查或通道被改动");
        }
        else
        {
            Fail(results, "找不到 PopupSpeaker.FlushPendingDropSpeech 方法体");
        }

        int dropNames = Regex.Matches(pm, @"\bOnDropAnnounce\b").Count;
        int progressNames = Regex.Matches(pm, @"\bOnProgressAnnounce\b").Count;
        if (dropNames == 2 && progressNames == 2)
            Pass(results, "掉落与进度事件各自只有声明和一次发布，和通用弹窗事件互相独立");
        else
            Fail(results, $"掉落/进度事件标识次数异常：OnDropAnnounce={dropNames}，OnProgressAnnounce={progressNames}");

        if (!Regex.IsMatch(pm, @"\b(SpeechRouter|SpeechSource)\b"))
            Pass(results, "PopupSpeaker 不直接引用 SpeechRouter 或 SpeechSource");
        else
            Fail(results, "PopupSpeaker 直接引用了 SpeechRouter 或 SpeechSource");

        if (!Regex.IsMatch(pm, @"OnPopupAnnounce\s*=\s*null") && !Regex.IsMatch(pm, @"OnPopupAnnounce\s*=\s*[^=]"))
            Pass(results, "PopupSpeaker 没有重置 OnPopupAnnounce，其他观察订阅保留");
        else
            Fail(results, "PopupSpeaker 直接重置了 OnPopupAnnounce，可能误删其他订阅者");

        var gourd = BodyCodeOrNull(popupFiles, "static void FlushGourdDrink()");
        if (gourd != null && Regex.IsMatch(gourd, @"A11yTolk\.Speak\s*\(\s*text\s*,\s*interrupt:\s*true\s*\)"))
            Pass(results, "喝葫芦仍保留独立的主动 A11yTolk 播报");
        else
            Fail(results, "喝葫芦的独立主动播报被改动");

        if (pm.Contains("_progressTicket", StringComparison.Ordinal)
            && pm.Contains("CancelProgressTimer", StringComparison.Ordinal)
            && Regex.IsMatch(pm, @"ProgressCoalesceMs\s*=\s*60\s*;")
            && Regex.IsMatch(pm, @"Interlocked\.CompareExchange\s*\(\s*ref\s+_progressTicket")
            && Regex.IsMatch(pm, @"ProgressCoalesceMs\s*,\s*(?:System\.Threading\.)?Timeout\.Infinite"))
            Pass(results, "R01 的60ms、凭证、CompareExchange 与一次性计时标记保持");
        else
            Fail(results, "R01 进度计时凭证或一次性计时被改动");

        var requiredPages = new[]
        {
            "MDropMain", "Award", "DropSpecial", "GuideNormal", "CommTipsBlock", "SimpleTips", "NewGamePlusGuide",
        };
        if (requiredPages.All(id => pm.Contains("EnPageID." + id, StringComparison.Ordinal))
            && !pm.Contains("EnPageID.GuidePopbox", StringComparison.Ordinal))
            Pass(results, "PopupSpeaker 通用名单保留16/42/17/65/40/50/84，且不含67");
        else
            Fail(results, "PopupSpeaker 通用名单被改动（应保留16/42/17/65/40/50/84，且不含67）");

        // ── SpeechRouter ──
        var names = Enum.GetNames(typeof(SpeechSource));
        var expectedNames = new[] { "GuidePopbox", "ItemDrop", "BenchMarkResult", "ProgressReward", "GeneralPopup", "ChapterAward", "EndCredits", "CombatTracker", "BossRushSettlement" };
        if (names.SequenceEqual(expectedNames, StringComparer.Ordinal))
        {
            var values = expectedNames.Select(n => Convert.ToInt32(Enum.Parse(typeof(SpeechSource), n))).ToArray();
            if (values.SequenceEqual(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }))
                Pass(results, "SpeechSource 名称、顺序和数值保持0..3、GeneralPopup=4、ChapterAward=5、EndCredits=6并在末尾追加 CombatTracker=7、BossRushSettlement=8");
            else
                Fail(results, $"SpeechSource 数值顺序异常：{string.Join(",", values)}");
        }
        else
        {
            Fail(results, $"SpeechSource 名称/顺序异常：实际 {string.Join(",", names)}，预期 GuidePopbox,ItemDrop,BenchMarkResult,ProgressReward,GeneralPopup,ChapterAward,EndCredits,CombatTracker,BossRushSettlement");
        }

        var select = BodyMaskedOrNull(router, "public static SpeechDelivery? SelectDelivery(SpeechSource source)");
        if (select == null)
        {
            Fail(results, "找不到 SpeechRouter.SelectDelivery 方法体");
        }
        else
        {
            bool grouped = Regex.IsMatch(select,
                @"case\s+SpeechSource\.GuidePopbox\s*:\s*case\s+SpeechSource\.ItemDrop\s*:\s*case\s+SpeechSource\.BenchMarkResult\s*:\s*case\s+SpeechSource\.ProgressReward\s*:\s*case\s+SpeechSource\.GeneralPopup\s*:\s*case\s+SpeechSource\.ChapterAward\s*:\s*case\s+SpeechSource\.EndCredits\s*:\s*case\s+SpeechSource\.CombatTracker\s*:\s*case\s+SpeechSource\.BossRushSettlement\s*:\s*return\s+SpeechDelivery\.Passive\s*;");
            int cases = Regex.Matches(select, @"case\s+SpeechSource\.\w+\s*:").Count;
            int passiveReturns = Regex.Matches(select, @"return\s+SpeechDelivery\.Passive\s*;").Count;
            bool defaultNull = Regex.IsMatch(select, @"default\s*:\s*return\s+null\s*;");
            if (grouped && cases == 9 && passiveReturns == 1 && defaultNull)
                Pass(results, "SelectDelivery 将九来源明确共同映射为 Passive，默认仍返回 null");
            else
                Fail(results, "SelectDelivery 未把 GuidePopbox、ItemDrop、BenchMarkResult、ProgressReward、GeneralPopup、ChapterAward、EndCredits、CombatTracker、BossRushSettlement 明确共同映射为 Passive，或默认分支被改动");
        }

        if (Regex.Matches(rm, @"PassiveSpeech\.Announce\s*\(").Count == 1)
            Pass(results, "SpeechRouter 仍只保留一个 PassiveSpeech.Announce 出口");
        else
            Fail(results, "SpeechRouter 的 PassiveSpeech.Announce 出口数量异常");

        if (rm.Contains("string.IsNullOrEmpty(text)", StringComparison.Ordinal)
            && rm.Contains("SelectDelivery(source)", StringComparison.Ordinal)
            && Regex.IsMatch(rm, @"if\s*\(\s*delivery\s*==\s*null\s*\)\s*\{[^}]*A11yLog\.Warning[^}]*return\s*;"))
            Pass(results, "SpeechRouter 保留空文本忽略、未知来源留痕并忽略");
        else
            Fail(results, "SpeechRouter 的空文本或未知来源处理被改动");

        if (!rm.Contains("NvdaDirect", StringComparison.Ordinal)
            && !rm.Contains("A11yTolk.Speak", StringComparison.Ordinal)
            && !rm.Contains("Suppressed", StringComparison.Ordinal)
            && !rm.Contains("Timer", StringComparison.Ordinal)
            && !rm.Contains("Thread", StringComparison.Ordinal)
            && !rm.Contains("HashSet", StringComparison.Ordinal))
            Pass(results, "SpeechRouter 没有第二套读屏选择、静音判断、计时器、去重或队列");
        else
            Fail(results, "SpeechRouter 出现读屏选择、静音、计时器、去重或队列实现");
    }
}
