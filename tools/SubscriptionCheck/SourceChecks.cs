using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using WkAccess;

internal static class SourceChecks
{
    sealed record Group(string Name, string Field, string EventName);

    static readonly Group[] Groups =
    {
        new("PageHint", "", "PageHintDetector.OnPageEnter"),
        new("BagTab", "", "BagTabAnnouncer.OnTabEnter"),
        new("LearnTalentDetail", "_onLearnTalentDetail", "LearnTalentAnnouncer.OnDetailReady"),
        new("EditionAward", "_onEditionItemChanged", "EditionAwardSpeaker.OnItemChanged"),
        new("SliderPage", "_onSliderEnter", "SliderPageDetector.OnSliderEnter"),
        new("Shop", "_onShopAnnounce", "ShopAnnouncer.OnAnnounce"),
        new("SoulCollect", "_onSoulCollectAnnounce", "SoulCollectAnnouncer.OnAnnounce"),
        new("WeaponBuild", "_onWeaponBuildAnnounce", "WeaponBuildAnnouncer.OnAnnounce"),
        new("EquipBuild", "_onEquipBuildAnnounce", "EquipBuildAnnouncer.OnAnnounce"),
        new("Farm", "_onFarmAnnounce", "FarmAnnouncer.OnAnnounce"),
        new("SoulSkillStrength", "_onSoulSkillStrengthAnnounce", "SoulSkillStrengthAnnouncer.OnAnnounce"),
        new("Alchemy", "_onAlchemyAnnounce", "AlchemyAnnouncer.OnAnnounce"),
        new("LearnLegacyTalent", "_onLearnLegacyAnnounce", "LearnLegacyTalentAnnouncer.OnAnnounce"),
        new("BagSubTab", "_onBagSubTabAnnounce", "BagSubTabAnnouncer.OnAnnounce")
    };

    public static bool Run(out List<string> results)
    {
        results = new List<string>();
        bool ok = true;
        string path = SubscriptionSnippet.ModMainPath;
        string text = File.ReadAllText(path);
        string actual = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        Check(results, ref ok, actual == SubscriptionSnippet.ModMainSha256,
            $"ModMain 源码哈希与编译时一致（{actual[..12]}）");
        string masked = Mask(text);
        var init = MethodBounds(masked, "public void Init()");
        var deinit = MethodBounds(masked, "public void DeInit()");
        string initText = text.Substring(init.Start, init.Length);
        string initMasked = masked.Substring(init.Start, init.Length);
        string deinitText = text.Substring(deinit.Start, deinit.Length);
        string deinitMasked = masked.Substring(deinit.Start, deinit.Length);

        Check(results, ref ok, initMasked.Contains("var lifecycleVersion = BeginLifecycle();", StringComparison.Ordinal),
            "Init 在接线前认领本轮编号");
        Check(results, ref ok, deinitMasked.Contains("EndLifecycle();", StringComparison.Ordinal),
            "DeInit 在拆线前作废本轮编号");
        Check(results, ref ok, Pos(initMasked, "PassiveSpeech.Start();") >= 0
            && Pos(initMasked, "ShopAnnouncer.OnAnnounce += _onShopAnnounce;") > Pos(initMasked, "PassiveSpeech.Start();"),
            "共享被动通道先启用，再接来源");
        Check(results, ref ok, Pos(deinitMasked, "PassiveSpeech.BeginStop();") == 0
            || (Pos(deinitMasked, "PassiveSpeech.BeginStop();") >= 0
                && Pos(deinitMasked, "PassiveSpeech.BeginStop();") < Pos(deinitMasked, "PageHintDetector.OnPageEnter -=")),
            "DeInit 先 PassiveSpeech.BeginStop，再拆事件线");
        Check(results, ref ok, Pos(deinitMasked, "BannerHold.Stop();") < Pos(deinitMasked, "PassiveSpeech.Stop();"),
            "BannerHold.Stop 在 PassiveSpeech.Stop 之前");

        foreach (var g in Groups)
        {
            string add = Regex.Escape(g.EventName) + @"\s*\+=";
            string remove = Regex.Escape(g.EventName) + @"\s*-=";
            int addCount = Count(initMasked, add);
            int removeCount = Count(initMasked, remove);
            int deinitRemove = Count(deinitMasked, remove);
            Check(results, ref ok, addCount == 1, $"{g.Name} Init += 恰好一次（{addCount}）");
            Check(results, ref ok, removeCount == 1, $"{g.Name} Init -= 恰好一次（{removeCount}）");
            Check(results, ref ok, deinitRemove == 1, $"{g.Name} DeInit -= 恰好一次（{deinitRemove}）");
            int removePos = FirstIndex(initMasked, remove);
            int addPos = FirstIndex(initMasked, add);
            Check(results, ref ok, removePos >= 0 && addPos > removePos,
                $"{g.Name} 先退旧订阅再接一次");
            if (g.Field.Length > 0)
            {
                string field = Regex.Escape(g.Field) + @"\s*=(?!=)";
                int assignPos = FirstIndex(initMasked, field);
                Check(results, ref ok, assignPos > removePos,
                    $"{g.Name} 不先覆盖旧委托引用再退订");
                Check(results, ref ok, Count(deinitMasked, Regex.Escape(g.Field) + @"\s*=\s*null;") == 1,
                    $"{g.Name} 退订后清空保存的委托");
            }
        }

        string guide = File.ReadAllText(Path.Combine(Path.GetDirectoryName(path)!, "BM", "UI", "GuidePopboxSpeaker.cs"));
        string guideMasked = Mask(guide);
        Check(results, ref ok, !Regex.IsMatch(guideMasked, @"OnAnnounce\s*=\s*null\s*;"),
            "GuidePopboxSpeaker.Stop 不再清空整个 OnAnnounce，旁听保留");
        Check(results, ref ok,
            Pos(initMasked, "GuidePopboxSpeaker.Start();")
                < Pos(initMasked, "GuidePopboxSpeaker.OnAnnounce += guidePopboxAnnounce;"),
            "GuidePopbox Start 不发布首条，沿用原先后顺序");

        string keyUp = "KeyboardPoller.OnAnyKeyUp";
        string release = keyUp + " -= SettingsRowSpeaker.OnKeyUp;";
        string bind = keyUp + " += SettingsRowSpeaker.OnKeyUp;";
        Check(results, ref ok, Count(initMasked, Regex.Escape(release)) == 1 &&
            Count(initMasked, Regex.Escape(bind)) == 1 && Pos(initMasked, release) < Pos(initMasked, bind)
            && Count(deinitMasked, Regex.Escape(release)) == 1 &&
            Pos(deinitMasked, release) < Pos(deinitMasked, "SettingsRowSpeaker.Stop();"),
            "设置滑条松手只接一次，停止前摘下");
        string learn = ExtractMethod(masked, "static void OnLearnTalentDetail(string detail, int lifecycleVersion)");
        Check(results, ref ok, Count(learn, @"IsLifecycleCurrent\(lifecycleVersion\)") >= 3,
            "详情延时在任务入口、投递前、执行前分别核验本轮身份");
        Check(results, ref ok, learn.Contains("await Task.Delay(500);", StringComparison.Ordinal),
            "详情延时仍为 500ms");
        Check(results, ref ok, learn.Contains("A11yTolk.Speak(detail, interrupt: true);", StringComparison.Ordinal),
            "详情仍保留主动播报方式");

        string begin = ExtractMethod(masked, "static int BeginLifecycle()");
        string end = ExtractMethod(masked, "static void EndLifecycle()");
        Check(results, ref ok, Pos(begin, "Interlocked.Increment(ref _lifecycleVersion)") < Pos(begin, "_alive = true;"),
            "BeginLifecycle 先换编号再置存活");
        Check(results, ref ok, Pos(end, "_alive = false;") < Pos(end, "Interlocked.Increment(ref _lifecycleVersion)"),
            "EndLifecycle 先关存活再换编号");

        foreach (var stop in new[]
                 {
                     "PageHintDetector.Stop();", "LearnTalentAnnouncer.Stop();",
                     "BagTabAnnouncer.Unbind();", "BagSubTabAnnouncer.Unbind();",
                     "CloudMoveGate.Stop();", "DaShengMode.Stop();"
                 })
            Check(results, ref ok, deinitMasked.Contains(stop, StringComparison.Ordinal),
                $"DeInit 释放模块订阅/延时：{stop}");
        Check(results, ref ok, initMasked.Contains("LoginNoticeAnnouncer.Start();", StringComparison.Ordinal),
            "Init 解除登录公告上一轮的停止闸");

        string uiRoot = Path.GetDirectoryName(path)!;
        string login = Mask(File.ReadAllText(Path.Combine(uiRoot, "BM", "UI", "LoginNoticeAnnouncer.cs")));
        Check(results, ref ok, ExtractMethod(login, "public static void Start()").Contains("_stopped = false;", StringComparison.Ordinal),
            "LoginNoticeAnnouncer 提供可重复调用的 Start 且不清理待判定延时");
        string timerScope = Mask(File.ReadAllText(Path.Combine(uiRoot, "BM", "Battle", "AttackAlertMonitor.cs")));
        Check(results, ref ok,
            timerScope.Contains("ReferenceEquals(_battleEvents, col)", StringComparison.Ordinal)
            && timerScope.Contains("previous.Evt_BGS_UnitInBattle -= handler", StringComparison.Ordinal),
            "AttackAlert 换图时按事件集对象退旧订新");
        string combat = Mask(File.ReadAllText(Path.Combine(uiRoot, "BM", "Battle", "CombatGate.cs")));
        string reset = ExtractMethod(combat, "public static void Reset()");
        Check(results, ref ok,
            Pos(reset, "UnsubscribeBossBarList();") < Pos(reset, "_bossBarData = null;")
            && Pos(reset, "UnsubscribeBarActiveEvents();") < Pos(reset, "_barEvents = null;")
            && Pos(reset, "UnsubscribeUnitSignals();") < Pos(reset, "_unitEvents = null;"),
            "CombatGate.Reset 先退订旧事件集再清引用");
        string preload = Mask(File.ReadAllText(Path.Combine(uiRoot, "BM", "Navigation", "TeleportPreloader.cs")));
        Check(results, ref ok,
            Regex.IsMatch(preload, @"public static void Abort\(string why\)[\s\S]*?_gen\+\+;"),
            "TeleportPreloader.Abort 递增轮次，旧等待不再补播");
        Check(results, ref ok, preload.Contains("if (!superseded && gen == _gen) Speak", StringComparison.Ordinal),
            "TeleportPreloader 最终播报前再次核对轮次");
        string cloud = Mask(File.ReadAllText(Path.Combine(uiRoot, "A11yMod", "Patches", "CloudMoveGate.cs")));
        Check(results, ref ok,
            Regex.IsMatch(cloud, @"public static void Stop\(\)[\s\S]*?Interlocked\.Increment\(ref _watchSeq\)")
            && cloud.Contains("if (seq != _watchSeq) return;", StringComparison.Ordinal),
            "CloudMoveGate.Stop 作废旧看门任务且执行前复核");
        string dasheng = Mask(File.ReadAllText(Path.Combine(uiRoot, "BM", "Battle", "DaShengMode.cs")));
        Check(results, ref ok,
            dasheng.Contains("public static void Stop()", StringComparison.Ordinal)
            && dasheng.Contains("verifyVersion != _verifyVersion", StringComparison.Ordinal),
            "DaShengMode.Stop 作废旧校验任务且每个投递阶段复核");

        string learnTalentUi = Mask(File.ReadAllText(Path.Combine(uiRoot, "BM", "UI", "LearnTalentAnnouncer.cs")));
        Check(results, ref ok,
            ExtractMethod(learnTalentUi, "static void Unsubscribe()").Contains("Interlocked.Increment(ref _lifecycleVersion)", StringComparison.Ordinal)
            && Count(learnTalentUi, @"version != PageVersion") >= 2
            && Count(learn, @"LearnTalentAnnouncer\.PageVersion != pageVersion") == 2,
            "LearnTalentAnnouncer 的内部 500ms 复查也按轮次失效");
        string extractors = Mask(File.ReadAllText(Path.Combine(uiRoot, "BM", "UI", "B1WidgetExtractors.cs")));
        Check(results, ref ok,
            extractors.Contains("public static void Stop()", StringComparison.Ordinal)
            && Regex.Matches(extractors, @"version != _lifecycleVersion").Count >= 4,
            "B1WidgetExtractors 两个 150ms 补播任务在延时后和游戏线程执行前复核轮次");
        string spellLayout = Mask(File.ReadAllText(Path.Combine(uiRoot, "A11yMod", "TalentSpellLayout.cs")));
        Check(results, ref ok,
            spellLayout.Contains("public static void Stop()", StringComparison.Ordinal)
            && Regex.Matches(spellLayout, @"version != _lifecycleVersion").Count >= 4,
            "TalentSpellLayout 两个 150ms 任务在执行前复核轮次");
        string scan = Mask(File.ReadAllText(Path.Combine(uiRoot, "A11yMod", "EnvironmentScanSpeaker.cs")));
        Check(results, ref ok,
            Regex.IsMatch(scan, @"SetAlive\(\)[\s\S]*?SpeechGen\+\+")
            && Regex.IsMatch(scan, @"public static void Stop\(\)[\s\S]*?SpeechGen\+\+"),
            "EnvironmentScanSpeaker 启停都换播报代次");
        string overview = Mask(File.ReadAllText(Path.Combine(uiRoot, "BM", "UI", "TalentOverviewSpeaker.cs")));
        Check(results, ref ok,
            overview.Contains("version != _lifecycleVersion", StringComparison.Ordinal)
            && Regex.IsMatch(overview, @"SetAlive\(\)[\s\S]*?_lifecycleVersion\+\+"),
            "TalentOverviewSpeaker 800ms 修正任务按轮次失效");
        string nav = Mask(File.ReadAllText(Path.Combine(uiRoot, "BM", "Navigation", "NavMenu.cs")));
        Check(results, ref ok,
            Regex.IsMatch(nav, @"public static void Stop\(\)[\s\S]*?EnvironmentScanSpeaker\.SpeechGen\+\+"),
            "NavMenu.Stop 作废 300ms 延迟播报");
        Check(results, ref ok,
            deinitMasked.Contains("B1WidgetExtractors.Stop();", StringComparison.Ordinal)
            && deinitMasked.Contains("TalentSpellLayout.Stop();", StringComparison.Ordinal),
            "DeInit 释放两个 150ms 任务的轮次");
        return ok;
    }

    static void Check(List<string> results, ref bool ok, bool condition, string name)
    {
        results.Add((condition ? "PASS" : "FAIL") + " " + name);
        if (!condition) ok = false;
    }

    static int Pos(string text, string value) => text.IndexOf(value, StringComparison.Ordinal);

    static int FirstIndex(string text, string pattern)
    {
        var match = Regex.Match(text, pattern, RegexOptions.CultureInvariant);
        return match.Success ? match.Index : -1;
    }

    static int Count(string text, string pattern)
        => Regex.Matches(text, pattern, RegexOptions.CultureInvariant).Count;

    static string ExtractMethod(string masked, string signature)
    {
        int sig = masked.IndexOf(signature, StringComparison.Ordinal);
        if (sig < 0) throw new InvalidOperationException("找不到方法：" + signature);
        int open = masked.IndexOf('{', sig);
        int depth = 0;
        for (int i = open; i < masked.Length; i++)
        {
            if (masked[i] == '{') depth++;
            else if (masked[i] == '}')
            {
                depth--;
                if (depth == 0) return masked.Substring(sig, i - sig + 1);
            }
        }
        throw new InvalidOperationException("方法括号不配对：" + signature);
    }

    static (int Start, int Length) MethodBounds(string masked, string signature)
    {
        int sig = masked.IndexOf(signature, StringComparison.Ordinal);
        if (sig < 0) throw new InvalidOperationException("找不到方法：" + signature);
        int open = masked.IndexOf('{', sig);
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
        throw new InvalidOperationException("方法括号不配对：" + signature);
    }

    // 与正式检查工具一致：保持长度和换行，只遮掉注释/字符串内容。
    static string Mask(string source)
    {
        char[] chars = source.ToCharArray();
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
                        chars[i] = ' '; chars[i + 1] = ' '; i += 2; break;
                    }
                    if (source[i] != '\n') chars[i] = ' ';
                    i++;
                }
                continue;
            }
            if (source[i] == '"')
            {
                bool verbatim = i > 0 && source[i - 1] == '@';
                chars[i] = ' '; i++;
                while (i < n)
                {
                    if (verbatim)
                    {
                        if (source[i] == '"')
                        {
                            if (i + 1 < n && source[i + 1] == '"')
                            {
                                chars[i] = ' '; chars[i + 1] = ' '; i += 2; continue;
                            }
                            chars[i] = ' '; i++; break;
                        }
                    }
                    else
                    {
                        if (source[i] == '\\')
                        {
                            chars[i] = ' ';
                            if (i + 1 < n) chars[i + 1] = ' ';
                            i += 2; continue;
                        }
                        if (source[i] == '"') { chars[i] = ' '; i++; break; }
                    }
                    if (source[i] != '\n') chars[i] = ' ';
                    i++;
                }
                continue;
            }
            if (source[i] == '\'')
            {
                chars[i] = ' '; i++;
                while (i < n)
                {
                    if (source[i] == '\\')
                    {
                        chars[i] = ' ';
                        if (i + 1 < n) chars[i + 1] = ' ';
                        i += 2; continue;
                    }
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
