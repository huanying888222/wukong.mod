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
            var routerPath = Path.Combine(root, "A11y", "SpeechRouter.cs");
            var modPath = Path.Combine(root, "ModMain.cs");
            var guidePath = Path.Combine(root, "BM", "UI", "GuidePopboxSpeaker.cs");
            var settingsPath = Path.Combine(root, "A11yMod", "SettingsMenu.cs");
            var popupFiles = LoadPopupSources(root);
            var router = File.ReadAllText(routerPath);
            var mod = File.ReadAllText(modPath);
            var guide = File.ReadAllText(guidePath);
            var settings = File.ReadAllText(settingsPath);
            var pm = string.Join("\n", popupFiles.Select(file => file.Masked));
            var rm = MaskCSharp(router);
            var mm = MaskCSharp(mod);
            var gm = MaskCSharp(guide);

            // ── SpeechRouter ──
            if (Regex.IsMatch(rm, @"enum\s+SpeechSource\s*\{[^}]*\bItemDrop\b", RegexOptions.Singleline))
                Pass("SpeechRouter.SpeechSource 已登记 ItemDrop");
            else
                Fail("SpeechRouter.SpeechSource 缺少 ItemDrop");

            var select = BodyOrNull(rm, "public static SpeechDelivery? SelectDelivery(SpeechSource source)");
            if (select == null) Fail("找不到 SpeechRouter.SelectDelivery 方法体");
            else
            {
                bool itemPassive = Regex.IsMatch(select,
                    @"case\s+SpeechSource\.ItemDrop\s*:\s*(?:case\s+[^:]+:\s*)*return\s+SpeechDelivery\.Passive\s*;");
                bool guidePassive = Regex.IsMatch(select,
                    @"case\s+SpeechSource\.GuidePopbox\s*:\s*(?:case\s+[^:]+:\s*)*return\s+SpeechDelivery\.Passive\s*;");
                if (itemPassive && guidePassive) Pass("SelectDelivery 将 ItemDrop 和 GuidePopbox 都明确映射为 Passive");
                else Fail("SelectDelivery 的 ItemDrop/GuidePopbox 映射不完整");
            }
            if (Regex.Matches(rm, @"PassiveSpeech\.Announce\s*\(").Count == 1)
                Pass("SpeechRouter 只保留一个 PassiveSpeech.Announce 出口");
            else
                Fail("SpeechRouter 的 PassiveSpeech.Announce 出口数量异常");
            if (!rm.Contains("NvdaDirect", StringComparison.Ordinal)
                && !rm.Contains("A11yTolk.Speak", StringComparison.Ordinal)
                && !rm.Contains("Suppressed", StringComparison.Ordinal)
                && !rm.Contains("Timer", StringComparison.Ordinal)
                && !rm.Contains("Thread", StringComparison.Ordinal)
                && !rm.Contains("HashSet", StringComparison.Ordinal))
                Pass("SpeechRouter 没有第二套读屏选择、静音判断、计时器、去重或队列");
            else
                Fail("SpeechRouter 出现读屏选择、静音、计时器、去重或队列实现");

            // ── PopupSpeaker ──
            if (Regex.IsMatch(pm, @"public\s+static\s+event\s+Action<string>\?\s+OnDropAnnounce\s*;"))
                Pass("PopupSpeaker 声明 OnDropAnnounce 为 Action<string> 静态事件");
            else
                Fail("PopupSpeaker 缺少 OnDropAnnounce 静态事件声明");

            var flushDrop = BodyOrNull(popupFiles, "static void FlushPendingDropSpeech(bool force = false)");
            if (flushDrop == null) Fail("找不到 FlushPendingDropSpeech 方法体");
            else
            {
                int invoke = Regex.Matches(flushDrop, @"OnDropAnnounce\s*\?\s*\.Invoke\s*\(\s*text\s*\)").Count;
                if (invoke == 1 && !flushDrop.Contains("PassiveSpeech.Announce", StringComparison.Ordinal))
                    Pass("FlushPendingDropSpeech 只调用一次 OnDropAnnounce?.Invoke(text)，没有直接播报兜底");
                else
                    Fail($"FlushPendingDropSpeech 的发布次数为 {invoke}，或仍直接调用 PassiveSpeech.Announce");
                if (flushDrop.Contains("SpeechHistory.Add(text)", StringComparison.Ordinal)
                    && flushDrop.Contains("A11yLog.Info", StringComparison.Ordinal)
                    && flushDrop.Contains("_pendingDropSpeech.Clear()", StringComparison.Ordinal)
                    && flushDrop.Contains("IsBannerShowing()", StringComparison.Ordinal))
                    Pass("FlushPendingDropSpeech 保留日志、复查记录、清队列和横幅检查");
                else
                    Fail("FlushPendingDropSpeech 丢失日志、复查记录、清队列或横幅检查");
            }

            int allDropEventNames = Regex.Matches(pm, @"\bOnDropAnnounce\b").Count;
            if (allDropEventNames == 2)
                Pass("整个 PopupSpeaker 只有事件声明和 FlushPendingDropSpeech 内一次发布，没有第二次发布点");
            else
                Fail($"PopupSpeaker 的 OnDropAnnounce 标识出现 {allDropEventNames} 次，预期仅为声明加一次发布");

            var tryAnnounce = BodyOrNull(popupFiles, "static bool TryAnnounce()");
            int popupDirectPassive = Regex.Matches(pm, @"PassiveSpeech\.Announce\s*\(").Count;
            if (popupDirectPassive == 0)
                Pass("PopupSpeaker 的直接 PassiveSpeech.Announce 数为 0");
            else
                Fail($"PopupSpeaker 的直接 PassiveSpeech.Announce 数量为 {popupDirectPassive}，预期 0");

            var flushProgress = BodyOrNull(popupFiles, "static void FlushProgress()");
            if (flushProgress == null)
            {
                Fail("找不到 FlushProgress 方法体");
            }
            else
            {
                var history = Regex.Match(flushProgress, @"\bSpeechHistory\s*\.\s*Add\s*\(\s*text\s*\)");
                var publish = Regex.Match(flushProgress, @"\bOnProgressAnnounce\s*\?\s*\.Invoke\s*\(\s*text\s*\)");
                int adds = Regex.Matches(flushProgress, @"\bSpeechHistory\s*\.\s*Add\s*\(").Count;
                int publications = Regex.Matches(flushProgress, @"\bOnProgressAnnounce\b").Count;
                bool bypass = Regex.IsMatch(flushProgress, @"\b(PassiveSpeech|SpeechRouter|A11yTolk|NvdaDirect|OnDropAnnounce)\b");
                if (publications != 1)
                    Fail($"FlushProgress 的 OnProgressAnnounce 引用次数为 {publications}，预期 1");
                else if (adds == 1 && history.Success && publish.Success && !bypass
                    && history.Index < publish.Index)
                    Pass("FlushProgress 保留一次 SpeechHistory.Add，之后恰好发布一次 OnProgressAnnounce，不直接选通道、不走掉落事件");
                else
                    Fail("FlushProgress 的复查、OnProgressAnnounce 发布或通道选择不符合本批结构");
            }
            if (tryAnnounce != null
                && Regex.Matches(tryAnnounce, @"OnPopupAnnounce\s*\?\s*\.Invoke\s*\(\s*text\s*\)").Count == 1
                && !tryAnnounce.Contains("OnDropAnnounce", StringComparison.Ordinal)
                && !tryAnnounce.Contains("OnProgressAnnounce", StringComparison.Ordinal)
                && !tryAnnounce.Contains("SpeechRouter", StringComparison.Ordinal)
                && !tryAnnounce.Contains("PassiveSpeech", StringComparison.Ordinal))
                Pass("TryAnnounce 只发布一次 OnPopupAnnounce，未混入掉落、进度或直接路由");
            else
                Fail("TryAnnounce 的 OnPopupAnnounce 发布或通道边界被改动");

            if (Regex.IsMatch(pm, @"if\s*\(\s*\(EnPageID\)page\.PageID\s*==\s*EnPageID\.MDropMain\s*\)\s*return\s+false\s*;"))
                Pass("通用弹窗 TryAnnounce 仍保留 MDropMain 早退");
            else
                Fail("通用弹窗的 MDropMain 早退丢失");

            var dropKnock = BodyOrNull(popupFiles, "static bool DropKnock()");
            var collect = BodyOrNull(popupFiles, "static void CollectDropGains(GSUIPage page)");
            if (dropKnock != null && collect != null
                && !dropKnock.Contains("OnDropAnnounce", StringComparison.Ordinal)
                && !dropKnock.Contains("SpeechRouter", StringComparison.Ordinal)
                && !collect.Contains("OnDropAnnounce", StringComparison.Ordinal)
                && !collect.Contains("SpeechRouter", StringComparison.Ordinal))
                Pass("DropKnock/CollectDropGains 只负责抓取、防重和攒稿，没有绕过整批发布");
            else
                Fail("DropKnock/CollectDropGains 被加入播报通道或未能读取");

            // ── ModMain 接线 ──
            if (Regex.IsMatch(mm, @"static\s+Action<string>\?\s+_onDropAnnounce\s*;"))
                Pass("ModMain 声明可复用的 _onDropAnnounce 处理函数字段");
            else
                Fail("ModMain 缺少 _onDropAnnounce 字段");

            var init = BodyOrNull(mm, "public void Init()");
            var deinit = BodyOrNull(mm, "public void DeInit()");
            if (init == null || deinit == null)
            {
                Fail("找不到 ModMain.Init/DeInit 方法体");
            }
            else
            {
                bool handlerSaved = Regex.IsMatch(init,
                    @"var\s+dropAnnounce\s*=\s*_onDropAnnounce\s*\?\?=\s*\(?\s*text\s*\)?\s*=>\s*SpeechRouter\.Submit\(\s*SpeechSource\.ItemDrop\s*,\s*text\s*\)\s*;");
                bool minus = Regex.IsMatch(init, @"PopupSpeaker\.OnDropAnnounce\s*-=\s*dropAnnounce\s*;");
                bool plus = Regex.IsMatch(init, @"PopupSpeaker\.OnDropAnnounce\s*\+=\s*dropAnnounce\s*;");
                var mMinus = Regex.Match(init, @"PopupSpeaker\.OnDropAnnounce\s*-=\s*dropAnnounce\s*;");
                var mPlus = Regex.Match(init, @"PopupSpeaker\.OnDropAnnounce\s*\+=\s*dropAnnounce\s*;");
                int sceneStart = init.IndexOf("SceneMonitor.Start()", StringComparison.Ordinal);
                if (handlerSaved && minus && plus && mMinus.Index < mPlus.Index && sceneStart > mPlus.Index)
                    Pass("ModMain.Init 用同一保存的处理函数先 -= 再 +=，来源为 ItemDrop，且位于 SceneMonitor.Start 之前");
                else
                    Fail("ModMain.Init 的掉落处理函数、ItemDrop 来源、先摘再订或 Start 前顺序不正确");

                int itemSourceCount = Regex.Matches(mm, @"SpeechSource\.ItemDrop").Count;
                if (itemSourceCount == 1)
                    Pass("ModMain 只在保存的掉落处理函数中使用一次 SpeechSource.ItemDrop");
                else
                    Fail($"SpeechSource.ItemDrop 在 ModMain 出现 {itemSourceCount} 次，预期一次");

                if (!Regex.IsMatch(mm, @"PopupSpeaker\s*\.\s*(Start|Stop)\s*\("))
                    Pass("ModMain 没有再启动或停止 PopupSpeaker（仍由 SceneMonitor 负责）");
                else
                    Fail("ModMain 擅自启动或停止 PopupSpeaker");

                if (!Regex.IsMatch(mm, @"PopupSpeaker\.OnDropAnnounce\s*=\s*null") && !mm.Contains("PopupSpeaker.Stop()", StringComparison.Ordinal))
                    Pass("ModMain 没有清空 OnDropAnnounce 的其他订阅者");
                else
                    Fail("ModMain 可能清空 OnDropAnnounce 的其他订阅者");

                var beginStop = deinit.IndexOf("PassiveSpeech.BeginStop()", StringComparison.Ordinal);
                var dropUnsub = deinit.IndexOf("PopupSpeaker.OnDropAnnounce -= dropAnnounce", StringComparison.Ordinal);
                var sceneStop = deinit.IndexOf("SceneMonitor.Stop()", StringComparison.Ordinal);
                var passiveStop = deinit.IndexOf("PassiveSpeech.Stop()", StringComparison.Ordinal);
                bool saved = Regex.IsMatch(deinit, @"var\s+dropAnnounce\s*=\s*_onDropAnnounce\s*;");
                bool clear = Regex.IsMatch(deinit, @"_onDropAnnounce\s*=\s*null\s*;");
                bool firstStatement = deinit.TrimStart().StartsWith("PassiveSpeech.BeginStop();", StringComparison.Ordinal);
                if (firstStatement && beginStop >= 0 && dropUnsub > beginStop && dropUnsub < sceneStop
                    && passiveStop > sceneStop && saved && clear)
                    Pass("DeInit 第一条为 PassiveSpeech.BeginStop；掉落退订在 SceneMonitor.Stop 之前并清引用，后续保留 PassiveSpeech.Stop");
                else
                    Fail("DeInit 的提前停收、退订时机、清引用或后续 PassiveSpeech.Stop 不正确");

                int initUses = Regex.Matches(init, @"PopupSpeaker\.OnDropAnnounce\s*[-+]=").Count;
                int deinitUses = Regex.Matches(deinit, @"PopupSpeaker\.OnDropAnnounce\s*-=").Count;
                if (initUses == 2 && deinitUses == 1)
                    Pass("ModMain 正式接线：Init 订阅/退订各一次，DeInit 退订一次，无额外重复接线");
                else
                    Fail($"ModMain 的掉落事件接线次数异常：Init {initUses}，DeInit {deinitUses}");
            }

            // ── 原有引导与其他场景未被顺手迁移 ──
            if (gm.Contains("OnAnnounce?.Invoke(text)", StringComparison.Ordinal)
                && !Regex.IsMatch(gm, @"A11yTolk\.Speak\s*\("))
                Pass("GuidePopbox 仍只发布原有 OnAnnounce，没有回退直连");
            else
                Fail("GuidePopbox 统一入口接线被改动");

            if (Regex.IsMatch(mm, @"SpeechRouter\.Submit\(\s*SpeechSource\.GuidePopbox\s*,\s*text\s*\)")
                && Regex.IsMatch(mm, @"SpeechRouter\.Submit\(\s*SpeechSource\.ItemDrop\s*,\s*text\s*\)"))
                Pass("ModMain 保留引导的 GuidePopbox 来源，并新增掉落的 ItemDrop 来源，未把两者合并");
            else
                Fail("ModMain 的引导或掉落来源接线缺失");

            if (settings.Contains("A11yTolk.Speak(text, interrupt: true, bypassSuppress: true)", StringComparison.Ordinal))
                Pass("SettingsMenu.Speak 仍保持 interrupt=true、bypassSuppress=true，没有额外绕过横幅");
            else
                Fail("SettingsMenu.Speak 的主动通道参数被改动");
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

    static string? BodyOrNull(List<PopupSourceText> files, string signature)
    {
        var bodies = new List<string>();
        foreach (var file in files)
        {
            string? body = BodyOrNull(file.Masked, signature);
            if (body != null) bodies.Add(body);
        }
        if (bodies.Count > 1)
            throw new InvalidOperationException(
                $"源集合 {_sourceSet} 中方法签名重复命中 {bodies.Count} 次：{signature}");
        return bodies.Count == 0 ? null : bodies[0];
    }

    /// <summary>
    /// 为避免注释、字符串中的字样造成误判，保持长度不变地把注释和字符串内容替换为空格。
    /// 只用于本工具的源码结构检查，不修改正式文件。
    /// </summary>
    static string MaskCSharp(string source) => ProcessCSharp(source, maskStrings: true);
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
