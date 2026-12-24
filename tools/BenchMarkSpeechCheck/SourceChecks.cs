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
            var benchmarkPath = Path.Combine(root, "A11yMod", "BenchMarkAnnouncer.cs");
            var page = MaskCSharp(File.ReadAllText(Path.Combine(root, "BM", "UI", "BenchMarkPage.cs")));
            var scene = MaskCSharp(File.ReadAllText(Path.Combine(root, "BM", "SceneMonitor.cs")));
            var polling = MaskCSharp(File.ReadAllText(Path.Combine(root, "BM", "SceneMonitor.Polling.cs")));
            var routerPath = Path.Combine(root, "A11y", "SpeechRouter.cs");
            var modPath = Path.Combine(root, "ModMain.cs");
            var settingsPath = Path.Combine(root, "A11yMod", "SettingsMenu.cs");
            var benchmark = File.ReadAllText(benchmarkPath);
            var router = File.ReadAllText(routerPath);
            var mod = File.ReadAllText(modPath);
            var settings = File.ReadAllText(settingsPath);
            var bm = MaskCSharp(benchmark);
            var rm = MaskCSharp(router);
            var mm = MaskCSharp(mod);

            // ── SpeechRouter：来源、映射和出口 ──
            var names = Enum.GetNames(typeof(SpeechSource));
            var expectedNames = new[] { "GuidePopbox", "ItemDrop", "BenchMarkResult", "ProgressReward", "GeneralPopup", "ChapterAward", "EndCredits", "CombatTracker", "BossRushSettlement" };
            if (names.SequenceEqual(expectedNames, StringComparer.Ordinal))
            {
                var values = expectedNames
                    .Select(n => Convert.ToInt32(Enum.Parse(typeof(SpeechSource), n)))
                    .ToArray();
                if (values.SequenceEqual(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }))
                    Pass("SpeechSource 名称、顺序和数值保持 GuidePopbox=0、ItemDrop=1、BenchMarkResult=2、ProgressReward=3、GeneralPopup=4、ChapterAward=5、EndCredits=6，并在末尾追加 CombatTracker=7、BossRushSettlement=8");
                else
                    Fail($"SpeechSource 数值顺序异常：{string.Join(",", values)}");
            }
            else
            {
                Fail($"SpeechSource 名称/顺序异常：实际 {string.Join(",", names)}，预期 GuidePopbox,ItemDrop,BenchMarkResult,ProgressReward,GeneralPopup,ChapterAward,EndCredits,CombatTracker,BossRushSettlement");
            }

            var select = BodyOrNull(rm, "public static SpeechDelivery? SelectDelivery(SpeechSource source)");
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
                    Pass("SelectDelivery 将 GuidePopbox、ItemDrop、BenchMarkResult、ProgressReward、GeneralPopup、ChapterAward、EndCredits、CombatTracker、BossRushSettlement 明确共同映射为 Passive，默认分支仍返回 null");
                else
                    Fail("SelectDelivery 未把 GuidePopbox、ItemDrop、BenchMarkResult、ProgressReward、GeneralPopup、ChapterAward、EndCredits、CombatTracker、BossRushSettlement 明确共同映射为 Passive，或默认分支被改动");
            }

            if (Regex.Matches(rm, @"PassiveSpeech\.Announce\s*\(").Count == 1)
                Pass("SpeechRouter.Submit 仍只保留一个 PassiveSpeech.Announce 出口");
            else
                Fail("SpeechRouter 的 PassiveSpeech.Announce 出口数量异常");

            if (rm.Contains("string.IsNullOrEmpty(text)", StringComparison.Ordinal)
                && rm.Contains("SelectDelivery(source)", StringComparison.Ordinal)
                && Regex.IsMatch(rm, @"if\s*\(\s*delivery\s*==\s*null\s*\)\s*\{[^}]*A11yLog\.Warning[^}]*return\s*;"))
                Pass("SpeechRouter 仍保留空文本忽略、未知来源留痕并忽略");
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

            // ── ModMain：字段、Init 和 DeInit ──
            if (Regex.IsMatch(mm, @"static\s+Action<string>\?\s+_onBenchMarkAnnounce\s*;"))
                Pass("ModMain 复用字段 _onBenchMarkAnnounce");
            else
                Fail("ModMain 缺少或改动 _onBenchMarkAnnounce 字段");

            var init = BodyOrNull(mm, "public void Init()");
            var deinit = BodyOrNull(mm, "public void DeInit()");
            if (init == null || deinit == null)
            {
                Fail("找不到 ModMain.Init/DeInit 方法体");
            }
            else
            {
                bool handlerSaved = Regex.IsMatch(init,
                    @"var\s+benchMarkAnnounce\s*=\s*_onBenchMarkAnnounce\s*\?\?=\s*\(\s*text\s*\)\s*=>\s*SpeechRouter\.Submit\(\s*SpeechSource\.BenchMarkResult\s*,\s*text\s*\)\s*;");
                int initMinus = Regex.Matches(init, @"BenchMarkAnnouncer\.OnAnnounce\s*-=\s*benchMarkAnnounce\s*;").Count;
                int initPlus = Regex.Matches(init, @"BenchMarkAnnouncer\.OnAnnounce\s*\+=\s*benchMarkAnnounce\s*;").Count;
                int benchSourceCount = Regex.Matches(mm, @"SpeechSource\.BenchMarkResult").Count;

                if (!handlerSaved || benchSourceCount != 1)
                {
                    var assignment = Regex.Match(init,
                        @"var\s+benchMarkAnnounce\s*=\s*_onBenchMarkAnnounce\s*\?\?=\s*[^;]*;",
                        RegexOptions.Singleline).Value;
                    if (assignment.Contains("PassiveSpeech.Announce", StringComparison.Ordinal))
                    {
                        Fail("ModMain.Init 的 BenchMark 处理函数改回直接 PassiveSpeech.Announce，预期 SpeechRouter.Submit(SpeechSource.BenchMarkResult, text)");
                    }
                    else
                    {
                        var sourceMatch = Regex.Match(assignment, @"SpeechSource\.(\w+)");
                        var actualSource = sourceMatch.Success ? "SpeechSource." + sourceMatch.Groups[1].Value : "未找到";
                        Fail($"ModMain.Init 的 BenchMark 来源是 {actualSource}，预期 SpeechSource.BenchMarkResult");
                    }
                }
                else
                    Pass("ModMain.Init 保存 _onBenchMarkAnnounce 并以 SpeechSource.BenchMarkResult 提交");

                if (initMinus == 1)
                    Pass("ModMain.Init 保留一次先退订（-=）");
                else
                    Fail($"ModMain.Init 缺少或重复 BenchMark 先退订（-=）：实际 {initMinus} 次，预期 1");

                if (initPlus == 1)
                    Pass("ModMain.Init 只有一次正式订阅（+=）");
                else
                    Fail($"ModMain.Init 的 BenchMark 正式订阅（+=）次数为 {initPlus}，预期 1");

                int dropPlus = init.LastIndexOf("PopupSpeaker.OnDropAnnounce += dropAnnounce;", StringComparison.Ordinal);
                int benchWire = init.IndexOf("var benchMarkAnnounce = _onBenchMarkAnnounce", StringComparison.Ordinal);
                int benchMinusPos = init.IndexOf("BenchMarkAnnouncer.OnAnnounce -= benchMarkAnnounce;", StringComparison.Ordinal);
                int benchPlusPos = init.IndexOf("BenchMarkAnnouncer.OnAnnounce += benchMarkAnnounce;", StringComparison.Ordinal);
                int sceneStart = init.IndexOf("SceneMonitor.Start()", StringComparison.Ordinal);
                if (dropPlus >= 0 && benchWire > dropPlus && benchMinusPos > benchWire && benchPlusPos > benchMinusPos
                    && sceneStart > benchPlusPos)
                    Pass("ModMain.Init 的 BenchMark 接线位于掉落订阅之后、SceneMonitor.Start 之前，先摘再订");
                else
                    Fail("ModMain.Init 的 BenchMark 接线位置或先摘再订顺序不正确");

                if (!Regex.IsMatch(init, @"_onBenchMarkAnnounce\s*=\s*\(\s*text\s*\)\s*=>\s*PassiveSpeech\.Announce")
                    && !Regex.IsMatch(init, @"BenchMarkAnnouncer\.OnAnnounce\s*\+=\s*_onBenchMarkAnnounce"))
                    Pass("ModMain.Init 已移走旧的直接 PassiveSpeech 接线，原处没有第二份订阅");
                else
                    Fail("ModMain.Init 仍保留旧的 BenchMark 直接 PassiveSpeech 接线或第二份订阅");

                var deinitSaved = Regex.Match(deinit, @"var\s+benchMarkAnnounce\s*=\s*_onBenchMarkAnnounce\s*;");
                var deinitNullGuard = Regex.Match(deinit,
                    @"if\s*\(\s*benchMarkAnnounce\s*!=\s*null\s*\)\s*BenchMarkAnnouncer\.OnAnnounce\s*-=\s*benchMarkAnnounce\s*;");
                var deinitClear = Regex.Matches(deinit, @"_onBenchMarkAnnounce\s*=\s*null\s*;");
                int deinitMinus = Regex.Matches(deinit, @"BenchMarkAnnouncer\.OnAnnounce\s*-=\s*benchMarkAnnounce\s*;").Count;
                if (deinitSaved.Success && deinitNullGuard.Success && deinitMinus == 1 && deinitClear.Count == 1
                    && deinitSaved.Index < deinitNullGuard.Index && deinitNullGuard.Index < deinitClear[0].Index)
                    Pass("DeInit 用同一保存的处理函数退订（-=）并清空 _onBenchMarkAnnounce");
                else if (deinitMinus != 1)
                    Fail($"DeInit 的 BenchMark 卸载退订（-=）次数为 {deinitMinus}，预期 1");
                else
                    Fail("DeInit 必须先取出 BenchMark 处理函数，再判空退订，最后清空引用一次");

                int allPlus = Regex.Matches(mm, @"BenchMarkAnnouncer\.OnAnnounce\s*\+=").Count;
                int allMinus = Regex.Matches(mm, @"BenchMarkAnnouncer\.OnAnnounce\s*-=").Count;
                if (allPlus == 1 && allMinus == 2)
                    Pass("ModMain 全程只有一个 BenchMark 订阅点和一个卸载退订点，另有 Init 内的先退订");
                else
                    Fail($"ModMain 的 BenchMark 事件接线次数异常：全部 += {allPlus}，全部 -= {allMinus}");

                bool firstStop = deinit.TrimStart().StartsWith("PassiveSpeech.BeginStop();", StringComparison.Ordinal);
                int beginStop = deinit.IndexOf("PassiveSpeech.BeginStop()", StringComparison.Ordinal);
                int benchUnsub = deinit.IndexOf("if (benchMarkAnnounce != null) BenchMarkAnnouncer.OnAnnounce -= benchMarkAnnounce;", StringComparison.Ordinal);
                int sceneStop = deinit.IndexOf("SceneMonitor.Stop()", StringComparison.Ordinal);
                int benchStop = deinit.IndexOf("BenchMarkAnnouncer.Stop()", StringComparison.Ordinal);
                int passiveStop = deinit.IndexOf("PassiveSpeech.Stop()", StringComparison.Ordinal);
                if (firstStop && beginStop >= 0 && benchUnsub > beginStop && benchUnsub < sceneStop
                    && sceneStop >= 0 && benchStop > sceneStop && passiveStop > benchStop)
                    Pass("DeInit 首条仍为 PassiveSpeech.BeginStop；BenchMark 在 SceneMonitor.Stop 前退订，SceneMonitor.Stop、BenchMarkAnnouncer.Stop、PassiveSpeech.Stop 顺序保留");
                else
                    Fail("DeInit 的首条停收、退订时机或 SceneMonitor.Stop/BenchMarkAnnouncer.Stop/PassiveSpeech.Stop 顺序不正确");

                if (Regex.Matches(deinit, @"BenchMarkAnnouncer\.Stop\(\)").Count == 1
                    && Regex.Matches(deinit, @"SceneMonitor\.Stop\(\)").Count == 1
                    && Regex.Matches(deinit, @"PassiveSpeech\.Stop\(\)").Count == 1)
                    Pass("SceneMonitor.Stop、BenchMarkAnnouncer.Stop、PassiveSpeech.Stop 各保留一次");
                else
                    Fail("SceneMonitor.Stop、BenchMarkAnnouncer.Stop 或 PassiveSpeech.Stop 的次数不唯一");

                int listener = init.IndexOf("BenchMarkAnnouncer.Start()", StringComparison.Ordinal);
                if (Regex.Matches(mm, @"BenchMarkAnnouncer\.Start\s*\(").Count == 1
                    && listener > benchPlusPos && listener < sceneStart)
                    Pass("先订阅结果再接收页面通知，早于 SceneMonitor.Start");
                else Fail("结果页监听启用缺失、重复或顺序不对");
                int resume = init.IndexOf("PassiveSpeech.Start()", StringComparison.Ordinal);
                if (Regex.Matches(mm, @"PassiveSpeech\.Start\s*\(").Count == 1 && resume >= 0
                    && resume < init.IndexOf("SpeechRouter.Submit", StringComparison.Ordinal))
                    Pass("被动播报先于来源接线启用");
                else Fail("缺少提前启用被动播报");
                if (!Regex.IsMatch(page, @"\b(A11yMod|SpeechRouter|OnAnnounce|A11yTolk|PassiveSpeech|SettleMs|Timer|GameFrameTick)\b")
                    && !Regex.IsMatch(bm, @"\b(Timer|GameFrameTick|GSG|UWidget|GSUIPage|GSUIUtil|A11yTolk|NvdaDirect)\b"))
                    Pass("数据与策略分开，未加独立定时器");
                else Fail("数据或策略越层");
                if (Regex.Matches(scene, @"BenchMarkPage\.NotifyPageActivated\(\(EnPageID\)pageId\)").Count == 1
                    && Regex.Matches(scene, @"BenchMarkPage\.NotifyPageClosed\(\(EnPageID\)pageId\)").Count == 1
                    && Regex.Matches(polling, @"BenchMarkPage\.Poll\(\)").Count == 1
                    && polling.Contains("}, null, 5000, 2000);") && polling.Contains("if (run != _fallbackRun) return;")
                    && scene.Contains("_fallbackRun = null;"))
                    Pass("激活、关页、原有 5 秒首查和 2 秒间隔保留，卸载作废旧检查");
                else Fail("页面通知、原检查节拍或作废保护缺失");
                if (Regex.IsMatch(mm, @"BenchMarkAnnouncer\.OnAnnounce\s*=\s*null")
                    || Regex.IsMatch(mm, @"BenchMarkAnnouncer\.OnAnnounce\s*=\s*[^=]"))
                    Fail("ModMain 直接重置了 BenchMarkAnnouncer.OnAnnounce，可能误删其他订阅者");
                else
                    Pass("ModMain 没有重置 BenchMarkAnnouncer.OnAnnounce，其他订阅者保留");

                if (Regex.IsMatch(mm, @"SpeechRouter\.Submit\(\s*SpeechSource\.GuidePopbox\s*,\s*text\s*\)")
                    && Regex.IsMatch(mm, @"SpeechRouter\.Submit\(\s*SpeechSource\.ItemDrop\s*,\s*text\s*\)"))
                    Pass("ModMain 保留引导 GuidePopbox 与掉落 ItemDrop 的统一入口接线");
                else
                    Fail("ModMain 的引导或掉落统一入口接线缺失");

                if (Regex.IsMatch(mm, @"_onChapterAwardAnnounce[\s\S]{0,200}SpeechRouter\.Submit\(\s*SpeechSource\.ChapterAward\s*,\s*text\s*\)")
                    && Regex.IsMatch(mm, @"_onBossRushSettleAnnounce[\s\S]{0,200}SpeechRouter\.Submit\(\s*SpeechSource\.BossRushSettlement\s*,\s*text\s*\)")
                    && Regex.IsMatch(mm, @"_onChapterAwardItemChanged[\s\S]{0,200}A11yTolk\.Speak\(\s*text\s*,\s*true\s*\)"))
                    Pass("通关结算摘要与Boss结算均已走统一入口；章节奖励格即时反馈仍保持原通道");
                else
                    Fail("通关结算、Boss 结算或章节奖励格即时反馈的接线与预期不符");

                if (Regex.IsMatch(mm, @"PassiveSpeech\.OnIdle\s*\+=")
                    && mm.Contains("ChapterAwardAnnouncer.NotifySpeechIdle()", StringComparison.Ordinal)
                    && mm.Contains("BossRushSettlementAnnouncer.NotifySpeechIdle()", StringComparison.Ordinal))
                    Pass("PassiveSpeech.OnIdle 及两个结算页的空闲通知保留");
                else
                    Fail("PassiveSpeech.OnIdle 或结算页空闲通知被改动");
            }

            if (Regex.IsMatch(bm, @"public\s+static\s+event\s+Action<string>\?\s+OnAnnounce\s*;")
                && Regex.Matches(bm, @"\bOnAnnounce\b").Count == 2
                && bm.Contains("OnAnnounce?.Invoke(text)", StringComparison.Ordinal))
                Pass("BenchMarkAnnouncer 仍只有原有 OnAnnounce 声明和一次整段发布");
            else
                Fail("BenchMarkAnnouncer 的事件声明或整段发布被改动");

            if (!bm.Contains("SpeechRouter", StringComparison.Ordinal)
                && !bm.Contains("SpeechSource", StringComparison.Ordinal)
                && !Regex.IsMatch(bm, @"PassiveSpeech\.Announce\s*\("))
                Pass("BenchMarkAnnouncer 没有绕过事件直接选通道或发声");
            else
                Fail("BenchMarkAnnouncer 出现 SpeechRouter、SpeechSource 或 PassiveSpeech.Announce");

            if (Regex.IsMatch(MaskCSharp(settings),
                @"\bstatic\s+void\s+Speak\s*\(\s*string\s+text\s*\)\s*=>\s*A11yTolk\.Speak\s*\(\s*text\s*,\s*interrupt\s*:\s*true\s*,\s*bypassSuppress\s*:\s*true\s*\)\s*;"))
                Pass("SettingsMenu.Speak 保持 interrupt=true、bypassSuppress=true，没有额外绕过横幅");
            else
                Fail("SettingsMenu.Speak 的主动通道参数被改动或额外绕过了横幅");
        }
        catch (Exception ex)
        {
            Fail("源码检查异常：" + ex.GetType().Name + ": " + ex.Message);
        }

        return results;
    }

    static string? BodyOrNull(string masked, string signature)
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
                if (depth == 0) return masked.Substring(open + 1, i - open - 1);
            }
        }
        return null;
    }

    /// <summary>
    /// 为避免注释、字符串中的字样造成误判，保持长度不变地把注释和字符串内容替换为空格。
    /// 只用于本工具的源码结构检查，不修改正式文件。
    /// </summary>
    static string MaskCSharp(string source)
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
                chars[i] = ' ';
                i++;
                while (i < n)
                {
                    if (verbatim)
                    {
                        if (source[i] == '"')
                        {
                            if (i + 1 < n && source[i + 1] == '"') { chars[i] = ' '; chars[i + 1] = ' '; i += 2; continue; }
                            chars[i] = ' '; i++; break;
                        }
                    }
                    else
                    {
                        if (source[i] == '\\') { chars[i] = ' '; if (i + 1 < n) chars[i + 1] = ' '; i += 2; continue; }
                        if (source[i] == '"') { chars[i] = ' '; i++; break; }
                    }
                    if (source[i] != '\n') chars[i] = ' ';
                    i++;
                }
                continue;
            }
            if (source[i] == '\'')
            {
                chars[i] = ' ';
                i++;
                while (i < n)
                {
                    if (source[i] == '\\') { chars[i] = ' '; if (i + 1 < n) chars[i + 1] = ' '; i += 2; continue; }
                    if (source[i] == '\'') { chars[i] = ' '; i++; break; }
                    if (source[i] != '\n') chars[i] = ' ';
                    i++;
                }
                continue;
            }
            i++;
        }
        return new string(chars);
    }
}
