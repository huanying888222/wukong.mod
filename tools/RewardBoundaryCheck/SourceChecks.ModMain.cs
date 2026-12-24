using System.Text.RegularExpressions;

namespace WkAccess.A11y;

public static partial class Program
{
    static void CheckModMainSources(string root, List<string> results)
    {
        var mod = File.ReadAllText(Path.Combine(root, "ModMain.cs"));
        var mm = MaskCSharp(mod);

        if (Regex.IsMatch(mm, @"static\s+Action<string>\?\s+_onPopupAnnounce\s*;"))
            Pass(results, "ModMain 声明可复用的 _onPopupAnnounce 处理函数字段");
        else
            Fail(results, "ModMain 缺少 _onPopupAnnounce 字段");

        var initMasked = BodyMaskedOrNull(mod, "public void Init()");
        var deinitMasked = BodyMaskedOrNull(mod, "public void DeInit()");
        if (initMasked == null || deinitMasked == null)
        {
            Fail(results, "找不到 ModMain.Init/DeInit 方法体");
            return;
        }

        var handlerMatch = Regex.Match(initMasked,
            @"var\s+popupAnnounce\s*=\s*_onPopupAnnounce\s*\?\?=\s*\(\s*text\s*\)\s*=>\s*SpeechRouter\.Submit\(\s*SpeechSource\.(\w+)\s*,\s*text\s*\)\s*;");
        if (!handlerMatch.Success)
        {
            var assignment = Regex.Match(initMasked,
                @"var\s+popupAnnounce\s*=\s*_onPopupAnnounce\s*\?\?=\s*[^;]*;",
                RegexOptions.Singleline).Value;
            if (assignment.Contains("PassiveSpeech.Announce", StringComparison.Ordinal))
                Fail(results, "ModMain.Init 的通用弹窗处理函数改回直接 PassiveSpeech.Announce，预期 SpeechRouter.Submit(SpeechSource.GeneralPopup, text)");
            else
            {
                var src = Regex.Match(assignment, @"SpeechSource\.(\w+)");
                if (src.Success)
                    Fail(results, $"ModMain.Init 的通用弹窗来源是 SpeechSource.{src.Groups[1].Value}，预期 SpeechSource.GeneralPopup");
                else
                    Fail(results, "ModMain.Init 的通用弹窗处理函数或来源未按本批接线");
            }
        }
        else if (handlerMatch.Groups[1].Value != "GeneralPopup")
        {
            Fail(results, $"ModMain.Init 的通用弹窗来源是 SpeechSource.{handlerMatch.Groups[1].Value}，预期 SpeechSource.GeneralPopup");
        }
        else
        {
            Pass(results, "ModMain.Init 保存 _onPopupAnnounce 并以 SpeechSource.GeneralPopup 提交");
        }

        int initMinus = Regex.Matches(initMasked, @"PopupSpeaker\.OnPopupAnnounce\s*-=\s*popupAnnounce\s*;").Count;
        int initPlus = Regex.Matches(initMasked, @"PopupSpeaker\.OnPopupAnnounce\s*\+=\s*popupAnnounce\s*;").Count;
        if (initMinus == 1) Pass(results, "ModMain.Init 保留一次通用弹窗先退订（-=）");
        else Fail(results, $"ModMain.Init 缺少或重复通用弹窗先退订（-=）：实际 {initMinus} 次，预期 1");
        if (initPlus == 1) Pass(results, "ModMain.Init 只有一次通用弹窗正式订阅（+=）");
        else Fail(results, $"ModMain.Init 的通用弹窗正式订阅（+=）次数为 {initPlus}，预期 1");

        int progressPlus = initMasked.IndexOf("PopupSpeaker.OnProgressAnnounce += progressAnnounce;", StringComparison.Ordinal);
        int popupWire = initMasked.IndexOf("var popupAnnounce = _onPopupAnnounce", StringComparison.Ordinal);
        int popupMinusPos = initMasked.IndexOf("PopupSpeaker.OnPopupAnnounce -= popupAnnounce;", StringComparison.Ordinal);
        int popupPlusPos = initMasked.IndexOf("PopupSpeaker.OnPopupAnnounce += popupAnnounce;", StringComparison.Ordinal);
        int sceneStart = initMasked.IndexOf("SceneMonitor.Start()", StringComparison.Ordinal);
        if (progressPlus >= 0 && popupWire > progressPlus && popupMinusPos > popupWire
            && popupPlusPos > popupMinusPos && sceneStart > popupPlusPos)
            Pass(results, "ModMain.Init 的通用弹窗接线位于进度接线之后、SceneMonitor.Start 之前，先摘再订");
        else
            Fail(results, "ModMain.Init 的通用弹窗接线位置或先摘再订顺序不正确");

        if (!Regex.IsMatch(mm, @"PopupSpeaker\s*\.\s*(Start|Stop)\s*\("))
            Pass(results, "ModMain 没有再启动或停止 PopupSpeaker（仍由 SceneMonitor 负责）");
        else
            Fail(results, "ModMain 擅自启动或停止 PopupSpeaker");

        if (!Regex.IsMatch(mm, @"PopupSpeaker\.OnPopupAnnounce\s*=\s*null")
            && !Regex.IsMatch(mm, @"PopupSpeaker\.OnPopupAnnounce\s*=\s*[^=]"))
            Pass(results, "ModMain 没有直接重置 OnPopupAnnounce，其他订阅者保留");
        else
            Fail(results, "ModMain 直接重置了 OnPopupAnnounce，可能误删其他订阅者");

        int deinitMinus = Regex.Matches(deinitMasked, @"PopupSpeaker\.OnPopupAnnounce\s*-=\s*popupAnnounce\s*;").Count;
        var deinitSaved = Regex.Match(deinitMasked, @"var\s+popupAnnounce\s*=\s*_onPopupAnnounce\s*;");
        var deinitGuard = Regex.Match(deinitMasked, @"if\s*\(\s*popupAnnounce\s*!=\s*null\s*\)\s*PopupSpeaker\.OnPopupAnnounce\s*-=\s*popupAnnounce\s*;");
        var deinitClear = Regex.Match(deinitMasked, @"_onPopupAnnounce\s*=\s*null\s*;");
        if (deinitMinus == 0)
        {
            Fail(results, "DeInit 的通用弹窗卸载退订（-=）次数为 0，预期 1");
        }
        else if (deinitMinus == 1 && deinitSaved.Success && deinitGuard.Success && deinitClear.Success
                 && deinitSaved.Index < deinitGuard.Index && deinitGuard.Index < deinitClear.Index)
        {
            Pass(results, "DeInit 先取出通用弹窗处理函数，再判空退订，最后清空 _onPopupAnnounce");
        }
        else
        {
            Fail(results, "DeInit 必须先取出通用弹窗处理函数，再判空退订，最后清空 _onPopupAnnounce");
        }

        int progressClear = deinitMasked.IndexOf("_onProgressAnnounce = null;", StringComparison.Ordinal);
        int popupSavedPos = deinitMasked.IndexOf("var popupAnnounce = _onPopupAnnounce;", StringComparison.Ordinal);
        int popupGuardPos = deinitMasked.IndexOf("if (popupAnnounce != null) PopupSpeaker.OnPopupAnnounce -= popupAnnounce;", StringComparison.Ordinal);
        int popupClearPos = deinitMasked.IndexOf("_onPopupAnnounce = null;", StringComparison.Ordinal);
        int sceneStop = deinitMasked.IndexOf("SceneMonitor.Stop()", StringComparison.Ordinal);
        if (progressClear >= 0 && popupSavedPos > progressClear && popupGuardPos > popupSavedPos
            && popupClearPos > popupGuardPos && sceneStop > popupClearPos)
            Pass(results, "DeInit 通用弹窗退订位于进度退订之后、SceneMonitor.Stop 之前");
        else
            Fail(results, "DeInit 通用弹窗退订应位于进度退订之后、SceneMonitor.Stop 之前");

        int allPlus = Regex.Matches(mm, @"PopupSpeaker\.OnPopupAnnounce\s*\+=").Count;
        int allMinus = Regex.Matches(mm, @"PopupSpeaker\.OnPopupAnnounce\s*-=").Count;
        if (allPlus == 1 && allMinus == 2)
            Pass(results, "ModMain 全程一个通用弹窗订阅点、一个卸载退订点和 Init 内一次先退订");
        else
            Fail(results, $"ModMain 的通用弹窗事件接线次数异常：全部 += {allPlus}，全部 -= {allMinus}");

        int generalSourceCount = Regex.Matches(mm, @"SpeechSource\.GeneralPopup").Count;
        if (generalSourceCount == 1)
            Pass(results, "ModMain 只在保存的通用弹窗处理函数中使用一次 SpeechSource.GeneralPopup");
        else
            Fail(results, $"SpeechSource.GeneralPopup 在 ModMain 出现 {generalSourceCount} 次，预期一次");

        int beginStop = deinitMasked.IndexOf("PassiveSpeech.BeginStop()", StringComparison.Ordinal);
        int bannerStop = deinitMasked.IndexOf("BannerHold.Stop()", StringComparison.Ordinal);
        int passiveStop = deinitMasked.IndexOf("PassiveSpeech.Stop()", StringComparison.Ordinal);
        bool firstStop = deinitMasked.TrimStart().StartsWith("PassiveSpeech.BeginStop();", StringComparison.Ordinal);
        if (firstStop && beginStop >= 0 && bannerStop > popupClearPos && sceneStop > bannerStop && passiveStop > sceneStop)
            Pass(results, "DeInit 保留首条 BeginStop，并在通用退订之后保持 BannerHold.Stop→SceneMonitor.Stop→PassiveSpeech.Stop 顺序");
        else
            Fail(results, "DeInit 的 BeginStop/BannerHold.Stop/SceneMonitor.Stop/PassiveSpeech.Stop 顺序不正确");

        if (Regex.IsMatch(mm, @"SpeechRouter\.Submit\(\s*SpeechSource\.GuidePopbox\s*,\s*text\s*\)")
            && Regex.IsMatch(mm, @"SpeechRouter\.Submit\(\s*SpeechSource\.ItemDrop\s*,\s*text\s*\)")
            && Regex.IsMatch(mm, @"SpeechRouter\.Submit\(\s*SpeechSource\.BenchMarkResult\s*,\s*text\s*\)")
            && Regex.IsMatch(mm, @"SpeechRouter\.Submit\(\s*SpeechSource\.ProgressReward\s*,\s*text\s*\)"))
            Pass(results, "ModMain 保留引导、掉落、性能结果和进度奖励四批既有接线");
        else
            Fail(results, "ModMain 的引导、掉落、性能结果或进度奖励接线缺失");
    }
}