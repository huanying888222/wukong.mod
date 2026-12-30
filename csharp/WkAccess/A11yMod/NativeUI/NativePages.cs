using System.Collections;
using WkAccess.A11y;
using static WkAccess.A11yMod.NativeUI.StartupWidgets;

namespace WkAccess.A11yMod.NativeUI;

/// <summary>
/// Event-only enrichment of the existing button focus and N/Y detail paths.
/// Every read reacquires the visible top page. No retained UI references and no input bridge.
/// </summary>
internal static class NativePages
{
    internal static GSUIPage? Current()
    {
        if (!FThreading.IsInGameThread() || GSG.Context == null || GSG.Context.IsDestroyed ||
            !b1.Plugins.GSInput.UGSE_InputFuncLib.IsAppActive()) return null;
        var page = GSG.UIMgr?.GetStackTopUIPage();
        return page != null && page.IsShowing.Value && page.IsActiveShowing() &&
            Visible(page.GetRootBUIWidget()) ? page : null;
    }

    // Return text to the existing focus buffer. Never speak from this handler.
    internal static string? Focus(BUI_Button button, string? original)
    {
        if (!BM.GameState.IsInGame && !BM.GameState.AtTitle) return original;
        try
        {
            var page = Current();
            if (page == null || !ReferenceEquals(page.GetFocusWidgetBtn(), button) ||
                button.GSButtonStat == ButtonStat.Hide || !Visible(button)) return original;
            if (page is UIBossReChallengeMain or UIBossIterationsMain)
                return ChallengeSummary.History(page, button, false) ?? original;
            switch ((EnPageID)page.PageID)
            {
                case EnPageID.StartGame:
                case EnPageID.Archives:
                    return GameStartPage.Read(page) ?? original;
                case EnPageID.ShrineMain when page is UIShrineMain shrine:
                    return GameShrineFocus.Read(shrine, button, false) ?? original;
                case EnPageID.EquipMain:
                    var state = new CharacterPages(false);
                    var gear = state.Read(page, button);
                    if (string.IsNullOrEmpty(original)) return gear?.Title;
                    return state.Preview.Length != 0 ? FocusReader.Join(original, state.Preview) : original;
                case EnPageID.GuideMain:
                case EnPageID.RoleMeditationPointMain:
                case EnPageID.TravelNotesMain:
                    return new CharacterPages(false).Read(page, button)?.Title ?? original;
                case EnPageID.PastMemory:
                case EnPageID.SoundtrackV2:
                case EnPageID.MusicExport:
                case EnPageID.TakePhoto:
                    return PresentationPages.Read(page, button, false) ?? original;
                default:
                    return original;
            }
        }
        catch (Exception ex)
        {
            A11yLog.Warning("[UI.Focus] " + ex.GetType().Name);
            return original;
        }
    }

    // Existing specialized handlers stay in charge when this page has no additional verified detail.
    internal static bool TryDescribe()
    {
        try
        {
            if (Current() is not { } page) return false;
            if (page.PageID is (int)EnPageID.Confirm or (int)EnPageID.ConfirmThree
                or (int)EnPageID.ShaderCompilingConfirm or (int)EnPageID.GMConfirm) return true;
            var focus = page.GetFocusWidgetBtn();
            if (!Visible(focus) || focus.GSButtonStat == ButtonStat.Hide) focus = null;
            string? text = Details(page, focus);
            if (string.IsNullOrWhiteSpace(text)) return false;
            A11yTolk.Speak(text!, interrupt: true);
            return true;
        }
        catch (Exception ex)
        {
            A11yLog.Warning("[UI.Detail] " + ex.GetType().Name);
            return false;
        }
    }

    private static string? Details(GSUIPage page, BUI_Button? focus)
    {
        if (page is UIBossReChallengeMain or UIBossIterationsMain)
            return ChallengeSummary.History(page, focus, true);
        if (page is UIBossRushSettlement result) return ChallengeSummary.Settlement(result);
        if (page.PageID == (int)EnPageID.ChapterAward) return Painting(page);
        if (page.PageID == (int)EnPageID.MusicExport) return PresentationPages.Read(page, focus, true);
        if (focus == null) return null;
        switch ((EnPageID)page.PageID)
        {
            case EnPageID.Archives:
                return GameStartPage.Read(page, true);
            case EnPageID.BagMain:
                return GamePageFocus.Details(page, focus);
            case EnPageID.ShrineMain when page is UIShrineMain shrine:
                return GameShrineFocus.Read(shrine, focus, true);
            case EnPageID.PastMemory:
            case EnPageID.SoundtrackV2:
            case EnPageID.TakePhoto:
                return PresentationPages.Read(page, focus, true);
            case EnPageID.EquipMain:
            case EnPageID.TalentMain:
            case EnPageID.LearnTalent:
            case EnPageID.LearnLegacyTalent:
            case EnPageID.GuideMain:
            case EnPageID.RoleMeditationPointMain:
                var line = new CharacterPages(true).Read(page, focus);
                if (line == null || line.Value.Details.Length == 0) return null;
                return FocusReader.Join(line.Value.Title, line.Value.Details);
        }
        return ServicePages.Handles(page.PageID) ? ServicePages.Details(page) : null;
    }

    private static string? Painting(GSUIPage page)
    {
        if (Field(page, "DataStore") is not DSChapterAward award || award.Page.Value != 4 ||
            !award.StartInput.Value || award.ShowChapterId.Value is not (10 or 20 or 30 or 40 or 50) ||
            !page.CanInput.Value || !page.IsCanInputUnderToping()) return null;
        var labels = Integration.Catalog.Labels;
        string Label(string key) => labels["native." + key];
        int chapter = award.ShowChapterId.Value;
        var points = GameDBRuntime.GetSurpriseListByChapter(chapter);
        var bound = new HashSet<int>();
        if (Field(page, "InteractIconList") is IEnumerable icons)
            foreach (var icon in icons)
                if (Field(icon, "SurpriseID") is int id && id > 0) bound.Add(id);
        int selected = 0;
        string? selectedStatus = null;
        var rows = new List<string>();
        if (points != null)
        foreach (var point in points)
        {
            if (point.ChapterId != chapter || !bound.Remove(point.Id)) continue;
            var state = GSG.BattleLogicSvc?.GetSurpriseIntUIState(point.Id)?.Value;
            string? status = state switch
            {
                EInteractUIState.Interactable => Label("canInspect"),
                EInteractUIState.Focus => Label("near"),
                _ => null
            };
            string title = labels.TryGetValue("painting.point." + point.Id, out string? name) && name.Length != 0 ?
                name : string.Format(Label("point"), rows.Count + 1);
            string line = FocusReader.JoinFields("；", title, status);
            rows.Add(line);
            if (status == null || selected > 0 && state != EInteractUIState.Interactable) continue;
            selected = state == EInteractUIState.Interactable ? point.Id : -point.Id;
            selectedStatus = line;
        }
        string titleLine = FocusReader.JoinFields("；", Text(Field(page, "TxtPreChapterName")),
            Text(Field(page, "TxtChapterName")), string.Format(Label("painting"), rows.Count));
        var lines = new List<string> { titleLine };
        if (selectedStatus != null) lines.Add(selectedStatus);
        if (labels.TryGetValue("painting.chapter." + chapter, out string? body))
            lines.AddRange(body.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
        if (rows.Count > 0)
        {
            lines.Add(Label("nativePoints"));
            lines.AddRange(rows.Where(row => row != selectedStatus));
        }
        return string.Join("\n", lines);
    }
}
