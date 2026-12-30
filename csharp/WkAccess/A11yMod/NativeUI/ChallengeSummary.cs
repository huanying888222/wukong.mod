using System.Collections;
using static WkAccess.A11yMod.NativeUI.StartupWidgets;

namespace WkAccess.A11yMod.NativeUI;

internal static class ChallengeSummary
{
    internal static bool HasAward(GSUIPage page)
    {
        if (Field(page, "DataStore") is not DSChapterAward data || data.ShowChapterId.Value <= 0 ||
            data.ShowChapterId.Value != data.CurChapterId.Value) return false;
        if (data.ChapterAwarded) return true;
        if (GSG.GamePlayer?.Chapter?.ChapterList?.ValueList is { } chapters)
            foreach (var row in chapters)
                if (row.Id == data.ShowChapterId.Value && (int)row.Stage >= 2) return true;
        return false;
    }

    private static string HistoryRow(object? row) =>
        FocusReader.JoinFields("，", Text(row, "TxtDifficulty"), Text(row, "TxtDuring"), Text(row, "TxtTime"));

    internal static string? History(GSUIPage page, BUI_Button? focus, bool details)
    {
        var lines = new List<string>();
        if (details)
        {
            bool chain = page is UIBossIterationsMain;
            bool practice = chain && Field(page, "CrossData") is DSCrossLevelData cross &&
                cross.BossIterationsState.Value == EBossRushUIState.Practice;
            lines.Add(Integration.Catalog.Labels[practice ? "challenge.practice" : chain ? "challenge.chain" : "challenge.rematch"]);
            string best = HistoryRow(Field(page, "BestHistory"));
            if (best.Length > 0) lines.Add(FocusReader.JoinFields("，", Text(page, "TxtBestHistory"), best));
        }
        if (Field(Field(page, "HistoryList"), "HistoryBtnList") is IList history)
            foreach (var item in history)
            {
                string record = HistoryRow(item);
                if (record.Length == 0) continue;
                if (focus != null && ReferenceEquals(focus, Field(item, "MainButton"))) return record;
                if (details) lines.Add(record);
            }
        return lines.Count > 1 ? string.Join("\n", lines) : null;
    }

    internal static string? Settlement(UIBossRushSettlement page)
    {
        if (Field(page, "DataStore") is not DSBossRushSettlement data || data.IsStateSwitching ||
            !data.SettlementInitInfo.Value.InitFlag ||
            data.CurrentDisplayPageState.Value != DSBossRushSettlement.EDisplayPageState.BattleInfo) return null;
        var lines = new List<string>();
        var panel = Field(page, "BossRushBattleInfoList");
        if (Field(panel, "BattleInfoList") is IList stats)
            foreach (var row in stats)
            {
                var title = Text(row, "TitleWidget");
                var value = Text(row, "ValueWidget");
                if (title.Length > 0 && value.Length > 0)
                    lines.Add(FocusReader.JoinFields("，", title, value, Text(row, "PercentWidget")));
            }
        if (Field(panel, "BattleSkillInfoList") is IList skills)
            foreach (var row in skills)
            {
                if (Field(row, "DataStore") is not DSBossRushBattleSkillInfo skill ||
                    !Visible(Field(row, "IconWidget")) || skill.DisplayItemID.Value <= 0) continue;
                var name = Word(GameDBRuntime.GetItemDesc(skill.DisplayItemID.Value)?.Name);
                var count = Text(row, "CountWidget");
                if (name.Length > 0 && count.Length > 0)
                    lines.Add(string.Format(Integration.Catalog.Labels["challenge.uses"], name, count));
            }
        return lines.Count > 0 ? string.Join("\n", lines) : null;
    }
}
