using System.Text.RegularExpressions;

namespace WkAccess.A11y;

public static partial class Program
{
    static void CheckOtherModuleSources(string root, List<string> results)
    {
        var guide = File.ReadAllText(Path.Combine(root, "BM", "UI", "GuidePopboxSpeaker.cs"));
        var gm = MaskCSharp(guide);
        var init = BodyMaskedOrNull(File.ReadAllText(Path.Combine(root, "ModMain.cs")), "public void Init()") ?? "";
        const string connect = "global::WkAccess.A11yMod.Features.Page.PageGuidePopboxPresenter.Connect();";
        int pos = init.IndexOf(connect, StringComparison.Ordinal);
        if (pos < 0 || pos != init.LastIndexOf(connect, StringComparison.Ordinal) ||
            pos >= init.IndexOf("KeyTable.Init()", StringComparison.Ordinal))
            Fail(results, "第 67 页引导呈现器必须在首次装配前连接一次");
        else Pass(results, "第 67 页引导呈现器接线唯一");
        if (gm.Contains("OnAnnounce?.Invoke(text)", StringComparison.Ordinal)
            && !Regex.IsMatch(gm, @"A11yTolk\.Speak\s*\("))
            Pass(results, "GuidePopboxSpeaker 仍只发布原有 OnAnnounce");
        else
            Fail(results, "GuidePopboxSpeaker 的统一入口接线被改动");

        var commPath = Path.Combine(root, "BM", "UI", "CommTipsSpeaker.cs");
        if (File.Exists(commPath))
        {
            var comm = File.ReadAllText(commPath);
            var cm = MaskCSharp(comm);
            bool direct = cm.Contains("A11yTolk.Speak(text!, interrupt: false)", StringComparison.Ordinal);
            bool dedup = Regex.IsMatch(cm, @"WasJustAnnounced\s*\(\s*string\?\s*text\s*,\s*int\s+windowMs\s*=\s*2500\s*\)");
            bool notMigrated = !Regex.IsMatch(cm, @"\b(SpeechRouter|SpeechSource)\b")
                               && !cm.Contains("PassiveSpeech.Announce", StringComparison.Ordinal);
            if (direct && dedup && notMigrated)
                Pass(results, "CommTipsSpeaker 保留直接 Tolk 提示通道与2500ms查询窗口，未改成被动播报");
            else
                Fail(results, "CommTipsSpeaker 的直接提示通道、查询窗口或被动路线被改动");
        }
        else
        {
            Fail(results, "找不到 CommTipsSpeaker.cs，无法核对普通提示直接通道未改动");
        }

        var settings = File.ReadAllText(Path.Combine(root, "A11yMod", "SettingsMenu.cs"));
        var sm = MaskCSharp(settings);
        if (sm.Contains("A11yTolk.Speak(text, interrupt: true, bypassSuppress: true)", StringComparison.Ordinal))
            Pass(results, "SettingsMenu.Speak 保持 interrupt=true、bypassSuppress=true，没有额外绕过横幅");
        else
            Fail(results, "SettingsMenu.Speak 的主动通道参数被改动");
    }
}