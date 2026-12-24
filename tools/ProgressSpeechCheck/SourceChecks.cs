using System.Text;
using System.Text.RegularExpressions;

namespace WkAccess.A11y;

public static partial class Program
{
    static List<string> CheckFormalSources(string root)
    {
        var results = new List<string>();
        void Pass(string message) => results.Add("通过：" + message);
        void Fail(string message) => results.Add("失败：" + message);

        try
        {
            var popupFiles = LoadPopupSources(root);
            var router = File.ReadAllText(Path.Combine(root, "A11y", "SpeechRouter.cs"));
            var mod = File.ReadAllText(Path.Combine(root, "ModMain.cs"));
            var guide = File.ReadAllText(Path.Combine(root, "BM", "UI", "GuidePopboxSpeaker.cs"));
            var settings = File.ReadAllText(Path.Combine(root, "A11yMod", "SettingsMenu.cs"));
            var pm = string.Join("\n", popupFiles.Select(file => file.Masked));
            var rm = MaskCSharp(router);
            var mm = MaskCSharp(mod);
            var gm = MaskCSharp(guide);

            // ── PopupSpeaker：事件、FlushProgress 与原有兜底 ──
            if (Regex.IsMatch(pm, @"public\s+static\s+event\s+Action<string>\?\s+OnProgressAnnounce\s*;"))
                Pass("PopupSpeaker 声明 OnProgressAnnounce 为 Action<string> 静态事件");
            else
                Fail("PopupSpeaker 缺少 OnProgressAnnounce 静态事件声明");

            int allProgressNames = Regex.Matches(pm, @"\bOnProgressAnnounce\b").Count;
            if (allProgressNames == 2)
                Pass("整个 PopupSpeaker 只有 OnProgressAnnounce 声明和 FlushProgress 内一次发布");
            else
                Fail($"PopupSpeaker 的 OnProgressAnnounce 标识出现 {allProgressNames} 次，预期仅为声明加一次发布");

            var policy = File.ReadAllText(Path.Combine(root, "A11yMod", "Features", "Reward", "ProgressRewardPolicy.cs"));
            var flushProgressMasked = BodyMaskedOrNull(popupFiles, "static void FlushProgress()");
            var flushProgressCode = BodyCodeOrNull(popupFiles, "static void FlushProgress()");
            if (flushProgressMasked == null || flushProgressCode == null)
            {
                Fail("找不到 PopupSpeaker.FlushProgress 方法体");
            }
            else
            {
                int historyAdds = Regex.Matches(flushProgressMasked, @"SpeechHistory\.Add\s*\(\s*text\s*\)").Count;
                int publishCount = Regex.Matches(flushProgressMasked, @"OnProgressAnnounce\s*\?\s*\.Invoke\s*\(\s*text\s*\)").Count;
                bool directPassive = Regex.IsMatch(flushProgressMasked, @"PassiveSpeech\.Announce\s*\(");
                bool dropEvent = Regex.IsMatch(flushProgressMasked, @"OnDropAnnounce");
                if (directPassive)
                    Fail("PopupSpeaker.FlushProgress 直接调用 PassiveSpeech.Announce，缺少 OnProgressAnnounce 发布");
                if (publishCount != 1)
                    Fail($"PopupSpeaker.FlushProgress 的 OnProgressAnnounce 发布次数为 {publishCount}，预期 1");
                if (historyAdds != 1)
                    Fail($"PopupSpeaker.FlushProgress 的 SpeechHistory.Add 次数为 {historyAdds}，预期 1");
                if (!directPassive && publishCount == 1 && historyAdds == 1)
                {
                    int hIdx = Regex.Match(flushProgressMasked, @"SpeechHistory\.Add\s*\(\s*text\s*\)").Index;
                    int pIdx = Regex.Match(flushProgressMasked, @"OnProgressAnnounce\s*\?\s*\.Invoke\s*\(\s*text\s*\)").Index;
                    if (hIdx < pIdx) Pass("FlushProgress 保留一次 SpeechHistory.Add，之后恰好发布一次 OnProgressAnnounce");
                    else Fail("FlushProgress 必须先 SpeechHistory.Add 再发布 OnProgressAnnounce");
                }
                if (dropEvent) Fail("FlushProgress 误走 OnDropAnnounce 掉落事件");
                else Pass("FlushProgress 不走掉落事件");

                if (!flushProgressCode.Contains("RewardRules.Progress.Compose(med, xp, lv, tp)", StringComparison.Ordinal))
                    Fail("FlushProgress 未将真实部位按约定交给进度策略");
                flushProgressCode = BodyCodeOrNull(policy, "public string? Compose(bool med, string? xp, string? lv, string? tp)") ?? "";
                int medIdx = flushProgressCode.IndexOf("if (med)", StringComparison.Ordinal);
                int elseIdx = medIdx >= 0 ? flushProgressCode.IndexOf("else", medIdx, StringComparison.Ordinal) : -1;
                string medCode = medIdx >= 0 && elseIdx > medIdx
                    ? flushProgressCode.Substring(medIdx, elseIdx - medIdx)
                    : flushProgressCode;
                string levelCode = elseIdx >= 0 ? flushProgressCode.Substring(elseIdx) : "";
                int xpPos = Regex.Match(medCode, @"if\s*\(\s*xp\s*!=\s*null\s*\)\s*parts\.Add\s*\(\s*xp\s*\)\s*;").Index;
                int tpPos = Regex.Match(medCode, @"if\s*\(\s*tp\s*!=\s*null\s*\)\s*parts\.Add\s*\(\s*tp\s*\)\s*;").Index;
                int lvPos = Regex.Match(medCode, @"if\s*\(\s*lv\s*!=\s*null\s*\)\s*parts\.Add\s*\(\s*lv\s*\)\s*;").Index;
                bool medOrderOk = medCode.Contains("parts.Add(xp)") && medCode.Contains("parts.Add(tp)") && medCode.Contains("parts.Add(lv)")
                                  && xpPos >= 0 && tpPos >= 0 && lvPos >= 0 && xpPos < tpPos && tpPos < lvPos;
                if (medOrderOk) Pass("FlushProgress 打坐输出顺序为经验、灵光点、等级");
                else Fail("FlushProgress 打坐输出顺序不是经验、灵光点、等级");

                int lvLevelPos = Regex.Match(levelCode, @"if\s*\(\s*lv\s*!=\s*null\s*\)\s*parts\.Add\s*\(\s*lv\s*\)\s*;").Index;
                int tpLevelPos = Regex.Match(levelCode, @"if\s*\(\s*tp\s*!=\s*null\s*\)\s*parts\.Add\s*\(\s*tp\s*\)\s*;").Index;
                if (levelCode.Contains("parts.Add(lv)") && levelCode.Contains("parts.Add(tp)")
                    && lvLevelPos >= 0 && tpLevelPos >= 0 && lvLevelPos < tpLevelPos)
                    Pass("FlushProgress 普通升级输出顺序为等级、灵光点");
                else
                    Fail("FlushProgress 普通升级输出顺序不是等级、灵光点");

                if (flushProgressCode.Contains("string.Join(\"，\", parts)", StringComparison.Ordinal))
                    Pass("FlushProgress 保持中文逗号连接整句");
                else
                    Fail("FlushProgress 的整句连接符被改动");

                if (!flushProgressMasked.Contains("_announcedDropKeys", StringComparison.Ordinal)
                    && !flushProgressMasked.Contains("_pendingDropSpeech", StringComparison.Ordinal))
                    Pass("进度句没有套用掉落防重键或掉落待念队列");
                else
                    Fail("进度句误用了掉落防重键或掉落待念队列");
            }

            int popupPassiveCount = Regex.Matches(pm, @"PassiveSpeech\.Announce\s*\(").Count;
            var tryAnnounceMasked = BodyMaskedOrNull(popupFiles, "static bool TryAnnounce()");
            if (popupPassiveCount == 0)
                Pass("PopupSpeaker 的直接 PassiveSpeech.Announce 数为 0");
            else
                Fail($"PopupSpeaker 的直接 PassiveSpeech.Announce 数量为 {popupPassiveCount}，预期 0");

            if (tryAnnounceMasked != null
                && Regex.Matches(tryAnnounceMasked, @"OnPopupAnnounce\s*\?\s*\.Invoke\s*\(\s*text\s*\)").Count == 1
                && !tryAnnounceMasked.Contains("OnProgressAnnounce", StringComparison.Ordinal)
                && !tryAnnounceMasked.Contains("OnDropAnnounce", StringComparison.Ordinal)
                && !tryAnnounceMasked.Contains("SpeechRouter", StringComparison.Ordinal)
                && !tryAnnounceMasked.Contains("PassiveSpeech", StringComparison.Ordinal))
                Pass("通用弹窗 TryAnnounce 只发布一次 OnPopupAnnounce，未混入掉落、进度或直接路由");
            else
                Fail("通用弹窗 TryAnnounce 的 OnPopupAnnounce 发布或通道边界被改动");

            if (tryAnnounceMasked != null
                && Regex.IsMatch(tryAnnounceMasked, @"if\s*\(\s*\(EnPageID\)page\.PageID\s*==\s*EnPageID\.MDropMain\s*\)\s*return\s+false\s*;"))
                Pass("通用弹窗 TryAnnounce 仍保留 MDropMain 早退");
            else
                Fail("通用弹窗的 MDropMain 早退丢失");

            var flushDropMasked = BodyMaskedOrNull(popupFiles, "static void FlushPendingDropSpeech(bool force = false)");
            if (flushDropMasked != null
                && Regex.Matches(flushDropMasked, @"OnDropAnnounce\s*\?\s*\.Invoke\s*\(\s*text\s*\)").Count == 1
                && !flushDropMasked.Contains("OnProgressAnnounce", StringComparison.Ordinal)
                && !flushDropMasked.Contains("PassiveSpeech.Announce", StringComparison.Ordinal))
                Pass("FlushPendingDropSpeech 仍只发布一次 OnDropAnnounce，未走进度事件或直接播报");
            else
                Fail("FlushPendingDropSpeech 的掉落发布被改动");

            // ── 原筛选、合并和计时规则未被改动 ──
            if (Regex.IsMatch(pm, @"const\s+int\s+ProgressCoalesceMs\s*=\s*60\s*;"))
                Pass("ProgressCoalesceMs 仍为 60");
            else
                Fail("ProgressCoalesceMs 不是 60");

            var filter = BodyCodeOrNull(policy, "public ProgressSource? SourceFor(ProgressPart part, int r, int oldValue, int newValue)") ?? "";
            bool common = filter.Contains("r == 206 || newValue <= oldValue") &&
                filter.Contains("r == 114 ? ProgressSource.Meditation : ProgressSource.Level");
            bool UsesPart(string handler, string kind) =>
                BodyCodeOrNull(popupFiles, $"static void On{handler}Changed(ChangeReason reason, int oldValue, int newValue)")?
                    .Contains($"QueueProgressPart(ProgressPart.{kind}, reason?.Value ?? 0, oldValue, newValue)") == true;
            if (common && UsesPart("Xp", "Xp") && filter.Contains("part == ProgressPart.Xp && r != 114"))
                Pass("OnXpChanged 保留 206/非114/只认上升过滤和 med 归组");
            else Fail("OnXpChanged 的过滤或归组被改动");
            if (common && UsesPart("Level", "Level"))
                Pass("OnLevelChanged 保留 206/只认上升/114 归打坐规则");
            else Fail("OnLevelChanged 的过滤或归组被改动");
            if (!filter.Contains("part == ProgressPart.Talent && r == 105"))
                Fail("OnTalentPointChanged 丢失对原因 105 的过滤");
            else if (!common || !UsesPart("TalentPoint", "Talent"))
                Fail("OnTalentPointChanged 的其他过滤或归组被改动");
            else Pass("OnTalentPointChanged 保留 206/105/只认上升和 114 归打坐规则");

            var queue = BodyMaskedOrNull(popupFiles, "static void QueueProgressPart(ProgressPart kind, int r, int oldValue, int newValue)");
            var queueCode = BodyCodeOrNull(popupFiles, "static void QueueProgressPart(ProgressPart kind, int r, int oldValue, int newValue)");
            if (queue != null && queueCode != null
                && queue.Contains("rules.ShouldFlush(_progressLogTag, path)")
                && queue.Contains("rules.SourceFor(kind, r, oldValue, newValue)")
                && MaskCSharp(policy).Contains("current != null && current != next")
                && Regex.IsMatch(queue, @"FlushProgress\s*\(\s*\)")
                && Regex.IsMatch(queue, @"new\s+System\.Threading\.Timer")
                && Regex.IsMatch(queue, @"\}\s*,\s*null\s*,\s*ProgressCoalesceMs\s*,\s*(?:System\.Threading\.)?Timeout\.Infinite\s*\)")
                && queueCode.Contains("case ProgressPart.Xp: _progXpPart = rules.XpGain(newValue - oldValue)")
                && queueCode.Contains("case ProgressPart.Level: _progLevelPart = rules.LevelGain()")
                && queueCode.Contains("case ProgressPart.Talent: _progTalentPart = rules.TalentGain(newValue - oldValue)"))
                Pass("QueueProgressPart 保留来源切换先交、同部位覆盖、一次性 60ms 定时器和部位识别");
            else
                Fail("QueueProgressPart 的来源切换、定时或部位识别被改动");
            // ── SpeechRouter：四项枚举、映射与唯一出口 ──
            var names = Enum.GetNames(typeof(SpeechSource));
            var expectedNames = new[] { "GuidePopbox", "ItemDrop", "BenchMarkResult", "ProgressReward", "GeneralPopup", "ChapterAward", "EndCredits", "CombatTracker", "BossRushSettlement" };
            if (names.SequenceEqual(expectedNames, StringComparer.Ordinal))
            {
                var values = expectedNames.Select(n => Convert.ToInt32(Enum.Parse(typeof(SpeechSource), n))).ToArray();
                if (values.SequenceEqual(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }))
                    Pass("SpeechSource 名称、顺序和数值保持 0..3、GeneralPopup=4、ChapterAward=5、EndCredits=6 并在末尾追加 CombatTracker=7、BossRushSettlement=8");
                else
                    Fail($"SpeechSource 数值顺序异常：{string.Join(",", values)}");
            }
            else
            {
                Fail($"SpeechSource 名称/顺序异常：实际 {string.Join(",", names)}，预期 GuidePopbox,ItemDrop,BenchMarkResult,ProgressReward,GeneralPopup,ChapterAward,EndCredits,CombatTracker,BossRushSettlement");
            }

            var select = BodyMaskedOrNull(router, "public static SpeechDelivery? SelectDelivery(SpeechSource source)");
            if (select == null)
            {
                Fail("找不到 SpeechRouter.SelectDelivery 方法体");
            }
            else
            {
                bool grouped = Regex.IsMatch(select,
                    @"case\s+SpeechSource\.GuidePopbox\s*:\s*case\s+SpeechSource\.ItemDrop\s*:\s*case\s+SpeechSource\.BenchMarkResult\s*:\s*case\s+SpeechSource\.ProgressReward\s*:\s*case\s+SpeechSource\.GeneralPopup\s*:\s*case\s+SpeechSource\.ChapterAward\s*:\s*case\s+SpeechSource\.EndCredits\s*:\s*case\s+SpeechSource\.CombatTracker\s*:\s*case\s+SpeechSource\.BossRushSettlement\s*:\s*return\s+SpeechDelivery\.Passive\s*;");
                int cases = Regex.Matches(select, @"case\s+SpeechSource\.\w+\s*:").Count;
                int passiveReturns = Regex.Matches(select, @"return\s+SpeechDelivery\.Passive\s*;").Count;
                bool defaultNull = Regex.IsMatch(select, @"default\s*:\s*return\s+null\s*;");
                if (grouped && cases == 9 && passiveReturns == 1 && defaultNull)
                    Pass("SelectDelivery 将 GuidePopbox、ItemDrop、BenchMarkResult、ProgressReward、GeneralPopup、ChapterAward、EndCredits、CombatTracker、BossRushSettlement 明确共同映射为 Passive，默认仍返回 null");
                else
                    Fail("SelectDelivery 未把 GuidePopbox、ItemDrop、BenchMarkResult、ProgressReward、GeneralPopup、ChapterAward、EndCredits、CombatTracker、BossRushSettlement 明确共同映射为 Passive，或默认分支被改动");
            }

            if (Regex.Matches(rm, @"PassiveSpeech\.Announce\s*\(").Count == 1)
                Pass("SpeechRouter 仍只保留一个 PassiveSpeech.Announce 出口");
            else
                Fail("SpeechRouter 的 PassiveSpeech.Announce 出口数量异常");

            if (rm.Contains("string.IsNullOrEmpty(text)", StringComparison.Ordinal)
                && rm.Contains("SelectDelivery(source)", StringComparison.Ordinal)
                && Regex.IsMatch(rm, @"if\s*\(\s*delivery\s*==\s*null\s*\)\s*\{[^}]*A11yLog\.Warning[^}]*return\s*;"))
                Pass("SpeechRouter 保留空文本忽略、未知来源留痕并忽略");
            else
                Fail("SpeechRouter 的空文本或未知来源处理被改动");

            if (!rm.Contains("NvdaDirect", StringComparison.Ordinal)
                && !rm.Contains("A11yTolk.Speak", StringComparison.Ordinal)
                && !rm.Contains("Suppressed", StringComparison.Ordinal)
                && !rm.Contains("Timer", StringComparison.Ordinal)
                && !rm.Contains("Thread", StringComparison.Ordinal)
                && !rm.Contains("HashSet", StringComparison.Ordinal))
                Pass("SpeechRouter 没有第二套读屏选择、静音判断、计时器、去重或队列");
            else
                Fail("SpeechRouter 出现读屏选择、静音、计时器、去重或队列实现");

            // ── ModMain：字段、Init 接线、DeInit 退订与顺序 ──
            if (Regex.IsMatch(mm, @"static\s+Action<string>\?\s+_onProgressAnnounce\s*;"))
                Pass("ModMain 声明可复用的 _onProgressAnnounce 处理函数字段");
            else
                Fail("ModMain 缺少 _onProgressAnnounce 字段");

            var initMasked = BodyMaskedOrNull(mod, "public void Init()");
            var initCode = BodyCodeOrNull(mod, "public void Init()");
            var deinitMasked = BodyMaskedOrNull(mod, "public void DeInit()");
            var deinitCode = BodyCodeOrNull(mod, "public void DeInit()");
            if (initMasked == null || initCode == null || deinitMasked == null || deinitCode == null)
            {
                Fail("找不到 ModMain.Init/DeInit 方法体");
            }
            else
            {
                var handlerMatch = Regex.Match(initMasked,
                    @"var\s+progressAnnounce\s*=\s*_onProgressAnnounce\s*\?\?=\s*\(\s*text\s*\)\s*=>\s*SpeechRouter\.Submit\(\s*SpeechSource\.(\w+)\s*,\s*text\s*\)\s*;");
                if (!handlerMatch.Success)
                {
                    var assignment = Regex.Match(initMasked,
                        @"var\s+progressAnnounce\s*=\s*_onProgressAnnounce\s*\?\?=\s*[^;]*;",
                        RegexOptions.Singleline).Value;
                    if (assignment.Contains("PassiveSpeech.Announce", StringComparison.Ordinal))
                        Fail("ModMain.Init 的进度处理函数改回直接 PassiveSpeech.Announce，预期 SpeechRouter.Submit(SpeechSource.ProgressReward, text)");
                    else
                        Fail("ModMain.Init 的进度处理函数或来源未按本批接线");
                }
                else if (handlerMatch.Groups[1].Value != "ProgressReward")
                {
                    Fail($"ModMain.Init 的进度来源是 SpeechSource.{handlerMatch.Groups[1].Value}，预期 SpeechSource.ProgressReward");
                }
                else
                {
                    Pass("ModMain.Init 保存 _onProgressAnnounce 并以 SpeechSource.ProgressReward 提交");
                }

                int initMinus = Regex.Matches(initMasked, @"PopupSpeaker\.OnProgressAnnounce\s*-=\s*progressAnnounce\s*;").Count;
                int initPlus = Regex.Matches(initMasked, @"PopupSpeaker\.OnProgressAnnounce\s*\+=\s*progressAnnounce\s*;").Count;
                if (initMinus == 1) Pass("ModMain.Init 保留一次进度先退订（-=）");
                else Fail($"ModMain.Init 缺少或重复进度先退订（-=）：实际 {initMinus} 次，预期 1");
                if (initPlus == 1) Pass("ModMain.Init 只有一次进度正式订阅（+=）");
                else Fail($"ModMain.Init 的进度正式订阅（+=）次数为 {initPlus}，预期 1");

                int benchPlus = initMasked.IndexOf("BenchMarkAnnouncer.OnAnnounce += benchMarkAnnounce;", StringComparison.Ordinal);
                int progressWire = initMasked.IndexOf("var progressAnnounce = _onProgressAnnounce", StringComparison.Ordinal);
                int progressMinusPos = initMasked.IndexOf("PopupSpeaker.OnProgressAnnounce -= progressAnnounce;", StringComparison.Ordinal);
                int progressPlusPos = initMasked.IndexOf("PopupSpeaker.OnProgressAnnounce += progressAnnounce;", StringComparison.Ordinal);
                int sceneStart = initMasked.IndexOf("SceneMonitor.Start()", StringComparison.Ordinal);
                if (benchPlus >= 0 && progressWire > benchPlus && progressMinusPos > progressWire
                    && progressPlusPos > progressMinusPos && sceneStart > progressPlusPos)
                    Pass("ModMain.Init 的进度接线位于性能测试结果订阅之后、SceneMonitor.Start 之前，先摘再订");
                else
                    Fail("ModMain.Init 的进度接线位置或先摘再订顺序不正确");

                int progressSourceCount = Regex.Matches(mm, @"SpeechSource\.ProgressReward").Count;
                if (progressSourceCount == 1)
                    Pass("ModMain 只在保存的进度处理函数中使用一次 SpeechSource.ProgressReward");
                else
                    Fail($"SpeechSource.ProgressReward 在 ModMain 出现 {progressSourceCount} 次，预期一次");

                if (!Regex.IsMatch(mm, @"PopupSpeaker\s*\.\s*(Start|Stop)\s*\("))
                    Pass("ModMain 没有再启动或停止 PopupSpeaker（仍由 SceneMonitor 负责）");
                else
                    Fail("ModMain 擅自启动或停止 PopupSpeaker");

                if (!Regex.IsMatch(mm, @"PopupSpeaker\.OnProgressAnnounce\s*=\s*null")
                    && !Regex.IsMatch(mm, @"PopupSpeaker\.OnProgressAnnounce\s*=\s*[^=]"))
                    Pass("ModMain 没有直接重置 OnProgressAnnounce，其他订阅者保留");
                else
                    Fail("ModMain 直接重置了 OnProgressAnnounce，可能误删其他订阅者");

                int deinitMinus = Regex.Matches(deinitMasked, @"PopupSpeaker\.OnProgressAnnounce\s*-=\s*progressAnnounce\s*;").Count;
                var deinitSaved = Regex.Match(deinitMasked, @"var\s+progressAnnounce\s*=\s*_onProgressAnnounce\s*;");
                var deinitGuard = Regex.Match(deinitMasked,
                    @"if\s*\(\s*progressAnnounce\s*!=\s*null\s*\)\s*PopupSpeaker\.OnProgressAnnounce\s*-=\s*progressAnnounce\s*;");
                var deinitClear = Regex.Match(deinitMasked, @"_onProgressAnnounce\s*=\s*null\s*;");
                if (deinitMinus == 0)
                {
                    Fail("DeInit 的进度卸载退订（-=）次数为 0，预期 1");
                }
                else if (deinitMinus == 1 && deinitSaved.Success && deinitGuard.Success && deinitClear.Success
                         && deinitSaved.Index < deinitGuard.Index && deinitGuard.Index < deinitClear.Index)
                {
                    Pass("DeInit 先取出进度处理函数，再判空退订，最后清空 _onProgressAnnounce");
                }
                else
                {
                    Fail("DeInit 必须先取出进度处理函数，再判空退订，最后清空引用一次");
                }

                int dropClear = deinitMasked.IndexOf("_onDropAnnounce = null;", StringComparison.Ordinal);
                int progressSavedPos = deinitMasked.IndexOf("var progressAnnounce = _onProgressAnnounce;", StringComparison.Ordinal);
                int progressGuardPos = deinitMasked.IndexOf("if (progressAnnounce != null) PopupSpeaker.OnProgressAnnounce -= progressAnnounce;", StringComparison.Ordinal);
                int progressClearPos = deinitMasked.IndexOf("_onProgressAnnounce = null;", StringComparison.Ordinal);
                int bannerStop = deinitMasked.IndexOf("BannerHold.Stop()", StringComparison.Ordinal);
                int sceneStop = deinitMasked.IndexOf("SceneMonitor.Stop()", StringComparison.Ordinal);
                int passiveStop = deinitMasked.IndexOf("PassiveSpeech.Stop()", StringComparison.Ordinal);
                int beginStop = deinitMasked.IndexOf("PassiveSpeech.BeginStop()", StringComparison.Ordinal);
                bool firstStop = deinitMasked.TrimStart().StartsWith("PassiveSpeech.BeginStop();", StringComparison.Ordinal);
                if (firstStop && beginStop >= 0 && dropClear >= 0 && progressSavedPos > dropClear
                    && progressGuardPos > progressSavedPos && progressClearPos > progressGuardPos
                    && bannerStop > progressClearPos && sceneStop > bannerStop && passiveStop > sceneStop)
                    Pass("DeInit 进度退订位于掉落退订清引用之后、SceneMonitor.Stop 之前，并保留 PassiveSpeech.BeginStop/Stop 顺序");
                else
                    Fail("DeInit 的进度退订时机或 BeginStop/BannerHold.Stop/SceneMonitor.Stop/PassiveSpeech.Stop 顺序不正确");

                int allPlus = Regex.Matches(mm, @"PopupSpeaker\.OnProgressAnnounce\s*\+=").Count;
                int allMinus = Regex.Matches(mm, @"PopupSpeaker\.OnProgressAnnounce\s*-=").Count;
                if (allPlus == 1 && allMinus == 2)
                    Pass("ModMain 全程只有一个进度订阅点和一个卸载退订点，另有 Init 内的先退订");
                else
                    Fail($"ModMain 的进度事件接线次数异常：全部 += {allPlus}，全部 -= {allMinus}");

                if (Regex.Matches(deinitMasked, @"BannerHold\.Stop\(\)").Count == 1
                    && Regex.Matches(deinitMasked, @"SceneMonitor\.Stop\(\)").Count == 1
                    && Regex.Matches(deinitMasked, @"PassiveSpeech\.Stop\(\)").Count == 1)
                    Pass("DeInit 保留 BannerHold.Stop、SceneMonitor.Stop、PassiveSpeech.Stop 各一次");
                else
                    Fail("DeInit 的 BannerHold.Stop、SceneMonitor.Stop 或 PassiveSpeech.Stop 次数异常");
            }

            // ── 既有三批接线未被顺手改动 ──
            if (Regex.IsMatch(mm, @"SpeechRouter\.Submit\(\s*SpeechSource\.GuidePopbox\s*,\s*text\s*\)")
                && Regex.IsMatch(mm, @"SpeechRouter\.Submit\(\s*SpeechSource\.ItemDrop\s*,\s*text\s*\)")
                && Regex.IsMatch(mm, @"SpeechRouter\.Submit\(\s*SpeechSource\.BenchMarkResult\s*,\s*text\s*\)"))
                Pass("ModMain 保留引导、掉落、性能结果三批统一入口接线");
            else
                Fail("ModMain 的引导、掉落或性能结果接线缺失");

            if (gm.Contains("OnAnnounce?.Invoke(text)", StringComparison.Ordinal)
                && !Regex.IsMatch(gm, @"A11yTolk\.Speak\s*\("))
                Pass("GuidePopbox 仍只发布原有 OnAnnounce");
            else
                Fail("GuidePopbox 统一入口接线被改动");

            if (MaskCSharp(settings).Contains(
                "A11yTolk.Speak(text, interrupt: true, bypassSuppress: true)", StringComparison.Ordinal))
                Pass("SettingsMenu.Speak 保持 interrupt=true、bypassSuppress=true，没有额外绕过横幅");
            else
                Fail("SettingsMenu.Speak 的主动通道参数被改动");
            // ── R01 专项：进度计时任务凭证（补在原有 37 项之后）──
            if (Regex.IsMatch(pm, @"static\s+object\?\s+_progressTicket\s*;"))
                Pass("PopupSpeaker 声明每次计时专属的 _progressTicket 凭证字段");
            else
                Fail("PopupSpeaker 缺少 _progressTicket 凭证字段");

            var cancelProgressTimer = BodyCodeOrNull(popupFiles, "static void CancelProgressTimer()");
            if (cancelProgressTimer != null
                && Regex.IsMatch(cancelProgressTimer, @"(?:System\.Threading\.)?Interlocked\.Exchange\s*\(\s*ref\s+_progressTicket\s*,\s*null\s*\)")
                && Regex.IsMatch(cancelProgressTimer, @"_progressFlushTimer\s*\?\.Dispose\s*\(\s*\)")
                && Regex.IsMatch(cancelProgressTimer, @"_progressFlushTimer\s*=\s*null\s*;")
                && !cancelProgressTimer.Contains("_progXpPart", StringComparison.Ordinal)
                && !cancelProgressTimer.Contains("_progLevelPart", StringComparison.Ordinal)
                && !cancelProgressTimer.Contains("_progTalentPart", StringComparison.Ordinal)
                && !cancelProgressTimer.Contains("_progressLogTag", StringComparison.Ordinal))
                Pass("CancelProgressTimer 作废旧凭证并释放旧计时器，不清掉正在合并的文字");
            else
                Fail("CancelProgressTimer 的凭证作废、旧表释放或不清文字边界不正确");

            var resetProgressState = BodyCodeOrNull(popupFiles, "static void ResetProgressState()");
            if (resetProgressState != null
                && Regex.IsMatch(resetProgressState, @"CancelProgressTimer\s*\(\s*\)")
                && Regex.IsMatch(resetProgressState, @"_progXpPart\s*=\s*_progLevelPart\s*=\s*_progTalentPart\s*=\s*null")
                && Regex.IsMatch(resetProgressState, @"_progressLogTag\s*=\s*null\s*;"))
                Pass("ResetProgressState 复用凭证作废并清空进度暂存字段");
            else
                Fail("ResetProgressState 未完整清理凭证与进度暂存字段");

            var startBody = BodyCodeOrNull(popupFiles, "public static void Start()");
            var stopBody = BodyCodeOrNull(popupFiles, "public static void Stop()");
            bool startOrderOk = false;
            bool stopOrderOk = false;
            if (startBody != null && stopBody != null)
            {
                int startReset = startBody.IndexOf("ResetProgressState();", StringComparison.Ordinal);
                int startRunning = startBody.IndexOf("_running = true;", StringComparison.Ordinal);
                int stopRunning = stopBody.IndexOf("_running = false;", StringComparison.Ordinal);
                int stopReset = stopBody.IndexOf("ResetProgressState();", StringComparison.Ordinal);
                startOrderOk = startReset >= 0 && startRunning > startReset;
                stopOrderOk = stopRunning >= 0 && stopReset > stopRunning;
            }
            if (startOrderOk && stopOrderOk)
                Pass("Start 在重新允许接收前、Stop 在停止接收后清理进度凭证与暂存字段");
            else
                Fail("Start/Stop 的进度凭证清理时机不正确");

            if (queue != null && queueCode != null)
            {
                int timerIdx = queue.IndexOf("new System.Threading.Timer", StringComparison.Ordinal);
                string? beforeTimer = timerIdx > 0 ? queue.Substring(0, timerIdx) : null;
                // 只认投递到游戏线程后的委托体。外层 Timer 里的检查拦不住已经排队的旧任务。
                var timerBody = BodyMaskedOrNull(queue, "new System.Threading.Timer");
                var dispatch = Regex.Match(timerBody ?? "", @"FThreading\.RunOnGameThread\s*\(\s*\(\s*\)\s*=>\s*(?=\{)");
                var timerCallback = dispatch.Success ? BodyMaskedOrNull(timerBody!, dispatch.Value) : null;
                bool renewEachChange = beforeTimer != null
                    && Regex.Matches(beforeTimer, @"CancelProgressTimer\s*\(\s*\)").Count == 1
                    && Regex.Matches(beforeTimer, @"var\s+ticket\s*=\s*new\s+object\s*\(\s*\)\s*;").Count == 1
                    && Regex.IsMatch(beforeTimer, @"(?:System\.Threading\.)?Interlocked\.Exchange\s*\(\s*ref\s+_progressTicket\s*,\s*ticket\s*\)")
                    && beforeTimer.IndexOf("FlushProgress()", StringComparison.Ordinal) >= 0
                    && beforeTimer.IndexOf("FlushProgress()", StringComparison.Ordinal) < beforeTimer.IndexOf("_progressLogTag = path", StringComparison.Ordinal);
                if (renewEachChange)
                    Pass("QueueProgressPart 每次有效变化先撤旧凭证再生成新对象票，并保留来源切换先同步交出");
                else
                    Fail("QueueProgressPart 未在每次有效变化时撤销旧凭证并生成新对象票，或来源切换顺序被改动");

                bool checkAtExecution = timerCallback != null
                    && Regex.IsMatch(timerCallback, @"if\s*\(\s*!\s*_running\s*\|\|\s*!\s*IsSlotOwner\s*\(\s*\)\s*\)\s*return\s*;")
                    && Regex.IsMatch(timerCallback, @"if\s*\(\s*!\s*ReferenceEquals\s*\(\s*(?:System\.Threading\.)?Interlocked\.CompareExchange\s*\(\s*ref\s+_progressTicket\s*,\s*null\s*,\s*ticket\s*\)\s*,\s*ticket\s*\)\s*\)\s*return\s*;")
                    && !Regex.IsMatch(timerBody!, @"(?:System\.Threading\.)?Interlocked\.Exchange\s*\(\s*ref\s+_progressTicket\s*,\s*null\s*\)")
                    && timerCallback.IndexOf("IsSlotOwner()", StringComparison.Ordinal) >= 0
                    && timerCallback.IndexOf("CompareExchange", StringComparison.Ordinal) >= 0
                    && timerCallback.IndexOf("FlushProgress()", StringComparison.Ordinal) >= 0
                    && timerCallback.IndexOf("IsSlotOwner()", StringComparison.Ordinal) < timerCallback.IndexOf("CompareExchange", StringComparison.Ordinal)
                    && timerCallback.IndexOf("CompareExchange", StringComparison.Ordinal) < timerCallback.IndexOf("FlushProgress()", StringComparison.Ordinal);
                if (checkAtExecution)
                    Pass("游戏线程真正执行时先核对运行与实例所有权，再用 CompareExchange 仅领取自己的凭证");
                else
                    Fail("游戏线程执行回调缺少运行/所有权/CompareExchange 凭证校验或校验顺序不正确");
            }
            else
            {
                Fail("找不到 QueueProgressPart 方法体，无法核对 R01 计时凭证");
            }

            if (flushProgressMasked != null
                && !flushProgressMasked.Contains("_progressTicket", StringComparison.Ordinal)
                && !flushProgressMasked.Contains("CompareExchange", StringComparison.Ordinal)
                && !flushProgressMasked.Contains("IsSlotOwner", StringComparison.Ordinal))
                Pass("FlushProgress 未被凭证或所有权校验包裹，切换来源仍可同步交出上一句");
            else
                Fail("FlushProgress 被计时凭证或所有权校验阻挡，可能误伤来源切换同步交出");
        }
        catch (Exception ex)
        {
            Fail("源码检查异常：" + ex.GetType().Name + ": " + ex.Message);
        }

        return results;
    }

    static string? BodyMaskedOrNull(string original, string signature)
    {
        var masked = MaskCSharp(original);
        var bounds = BodyBounds(masked, signature);
        return bounds == null ? null : masked.Substring(bounds.Value.Index, bounds.Value.Length);
    }

    static string? BodyCodeOrNull(string original, string signature)
    {
        var masked = MaskCSharp(original);
        var bounds = BodyBounds(masked, signature);
        if (bounds == null) return null;
        return StripComments(original.Substring(bounds.Value.Index, bounds.Value.Length));
    }

    static string? BodyMaskedOrNull(List<PopupSourceText> files, string signature)
    {
        var found = FindUniqueBody(files, signature);
        if (found == null) return null;
        var (file, bounds) = found.Value;
        return file.Masked.Substring(bounds.Index, bounds.Length);
    }

    static string? BodyCodeOrNull(List<PopupSourceText> files, string signature)
    {
        var found = FindUniqueBody(files, signature);
        if (found == null) return null;
        var (file, bounds) = found.Value;
        return file.Code.Substring(bounds.Index, bounds.Length);
    }

    static (PopupSourceText File, (int Index, int Length) Bounds)? FindUniqueBody(
        List<PopupSourceText> files, string signature)
    {
        var found = new List<(PopupSourceText File, (int Index, int Length) Bounds)>();
        foreach (var file in files)
        {
            var bounds = BodyBounds(file.Masked, signature);
            if (bounds != null) found.Add((file, bounds.Value));
        }
        if (found.Count > 1)
            throw new InvalidOperationException(
                $"源集合 {_sourceSet} 中方法签名重复命中 {found.Count} 次：{signature}");
        return found.Count == 0 ? null : found[0];
    }

    static (int Index, int Length)? BodyBounds(string masked, string signature)
    {
        int sig = masked.IndexOf(signature, StringComparison.Ordinal);
        if (sig < 0) return null;
        int open = masked.IndexOf('{', sig);
        if (open < 0) return null;
        int depth = 0;
        for (int i = open; i < masked.Length; i++)
        {
            if (masked[i] == '{') depth++;
            else if (masked[i] == '}')
            {
                depth--;
                if (depth == 0) return (open + 1, i - open - 1);
            }
        }
        return null;
    }

    /// <summary>把注释和字符串内容替换为空格（保持长度和新行），只用于结构检查。</summary>
    static string MaskCSharp(string source) => ProcessCSharp(source, maskStrings: true);

    /// <summary>只把注释替换为空格，保留字符串内容，用于核对代码里的中文文本和正则参数。</summary>
    static string StripComments(string source) => ProcessCSharp(source, maskStrings: false);

    static string ProcessCSharp(string source, bool maskStrings)
    {
        var chars = source.ToCharArray();
        int n = source.Length;
        int i = 0;
        while (i < n)
        {
            if (source[i] == '/' && i + 1 < n && source[i + 1] == '/')
            {
                while (i < n && source[i] != '\n') { chars[i] = ' '; i++; }
                continue;
            }
            if (source[i] == '/' && i + 1 < n && source[i + 1] == '*')
            {
                chars[i] = ' '; chars[i + 1] = ' '; i += 2;
                while (i < n)
                {
                    if (source[i] == '*' && i + 1 < n && source[i + 1] == '/')
                    {
                        chars[i] = ' '; chars[i + 1] = ' '; i += 2;
                        break;
                    }
                    if (source[i] != '\n') chars[i] = ' ';
                    i++;
                }
                continue;
            }
            if (source[i] == '"')
            {
                bool verbatim = i > 0 && source[i - 1] == '@';
                if (maskStrings) chars[i] = ' ';
                i++;
                while (i < n)
                {
                    if (verbatim)
                    {
                        if (source[i] == '"')
                        {
                            if (i + 1 < n && source[i + 1] == '"')
                            {
                                if (maskStrings) { chars[i] = ' '; chars[i + 1] = ' '; }
                                i += 2; continue;
                            }
                            if (maskStrings) chars[i] = ' ';
                            i++; break;
                        }
                    }
                    else
                    {
                        if (source[i] == '\\')
                        {
                            if (maskStrings) { chars[i] = ' '; if (i + 1 < n) chars[i + 1] = ' '; }
                            i += 2; continue;
                        }
                        if (source[i] == '"')
                        {
                            if (maskStrings) chars[i] = ' ';
                            i++; break;
                        }
                    }
                    if (maskStrings && source[i] != '\n') chars[i] = ' ';
                    i++;
                }
                continue;
            }
            if (source[i] == '\'')
            {
                if (maskStrings) chars[i] = ' ';
                i++;
                while (i < n)
                {
                    if (source[i] == '\\')
                    {
                        if (maskStrings) { chars[i] = ' '; if (i + 1 < n) chars[i + 1] = ' '; }
                        i += 2; continue;
                    }
                    if (source[i] == '\'')
                    {
                        if (maskStrings) chars[i] = ' ';
                        i++; break;
                    }
                    if (maskStrings && source[i] != '\n') chars[i] = ' ';
                    i++;
                }
                continue;
            }
            i++;
        }
        return new string(chars);
    }
}
