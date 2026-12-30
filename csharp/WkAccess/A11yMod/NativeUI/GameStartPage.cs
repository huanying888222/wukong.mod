using static WkAccess.A11yMod.NativeUI.StartupWidgets;
using System.Reflection;
namespace WkAccess.A11yMod.NativeUI;

/// <summary>Only reads live widgets. The game owns archive access, confirmation, focus and scrolling.</summary>
internal static class GameStartPage
{
    private static class Fields
    {
        private static FieldInfo? Field(string owner, string name) =>
            typeof(DSStartGame).Assembly.GetType("B1UI.GSUI." + owner)?.GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic);

        public static readonly FieldInfo? State = Field("UIStartGame", "UIState");
        public static readonly FieldInfo? Start = Field("UIStartGame", "DataStore");
        public static readonly FieldInfo? Regular = Field("UIStartGame", "StartGameBtnList");
        public static readonly FieldInfo? First = Field("UIStartGame", "FirstStartGameBtnList");
        public static readonly FieldInfo? ButtonData = Field("VIButtonBaseV2", "DataStore");
        public static readonly FieldInfo? Region = Field("UIStartGame", "RegionNameCon");
        public static readonly FieldInfo? MainName = Field("UIStartGame", "TxtMainName");
        public static readonly FieldInfo? SubName = Field("UIStartGame", "TxtSubName");
        public static readonly FieldInfo? Archives = Field("UIArchives", "DataStore");
        public static readonly FieldInfo? Rows = Field("UIArchives", "ArchiveBtnList");
        public static readonly FieldInfo? Warning = Field("UIArchives", "RecordDetail");
        public static readonly FieldInfo? Place = Field("VIArchivesBtnV2", "_txtName");
        public static readonly FieldInfo? Level = Field("VIArchivesBtnV2", "_txtLv");
        public static readonly FieldInfo? Cycle = Field("VIArchivesBtnV2", "_txtNewGame");
        public static readonly FieldInfo? Duration = Field("VIArchivesBtnV2", "_txtPlayTime");
        public static readonly FieldInfo? Date = Field("VIArchivesBtnV2", "_txtDate");
        public static readonly FieldInfo? Time = Field("VIArchivesBtnV2", "_txtTime");
    }

    internal static string? Read(GSUIPage page, bool details = false)
    {
        var labels = Integration.Catalog.Labels;
        if (page.PageID == (int)EnPageID.StartGame)
            return Start(page, labels)?.Label;
        if (page.PageID != (int)EnPageID.Archives) return null;
        var entry = Archive(page, labels, details);
        return entry?.Details.Length > 0 ? entry.Details : entry?.Label;
    }

    private static bool Disabled(BUI_Button button) =>
        button.GSButtonStat is ButtonStat.Disable or ButtonStat.Lock or ButtonStat.NotUse;

    private static StartPageText? Start(GSUIPage page, IReadOnlyDictionary<string, string> text)
    {
        string? state = Fields.State?.GetValue(page)?.ToString();
        if (state != "AnyKeyHideComplete" || Fields.Start?.GetValue(page) is not DSStartGame data) return null;
        var focus = page.GetFocusWidgetBtn();
        if (!Visible(focus) || focus.GSButtonStat == ButtonStat.Hide) return null;
        var list = data.IsEnterStart.Value ? Fields.Regular : Fields.First;
        if (list?.GetValue(page) is not List<VIButtonBaseV2> buttons) return null;
        foreach (var button in buttons)
        {
            if (!ReferenceEquals(button.GetBUIButton(), focus)) continue;
            bool resume = Fields.ButtonData?.GetValue(button) is DSButtonBase entry &&
                entry.Id.Value == (int)DSStartGame.StartGameBtnType.Continue;
            bool region = resume && Visible(Fields.Region?.GetValue(page));
            return StartPageText.Menu(text, Text(button.FindChildWidget("TxtName")), Disabled(focus), resume,
                region, region ? Text(Fields.MainName?.GetValue(page)) : "",
                region ? Text(Fields.SubName?.GetValue(page)) : "");
        }
        return null;
    }

    private static StartPageText? Archive(GSUIPage page, IReadOnlyDictionary<string, string> text, bool details)
    {
        var focus = page.GetFocusWidgetBtn();
        if (!Visible(focus) || focus.GSButtonStat == ButtonStat.Hide ||
            Fields.Archives?.GetValue(page) is not DSArchives data ||
            Fields.Rows?.GetValue(page) is not List<VIArchivesBtnV2> rows) return null;
        foreach (var button in rows)
        {
            if (!ReferenceEquals(button.GetBUIButton(), focus)) continue;
            int id = button.GetArchivesId();
            bool overwrite = data.IsOverwriteArchive.Value;
            return StartPageText.Archive(text, data.CurSelectedArchivesId.Value, id, Disabled(focus), overwrite,
                overwrite ? Text(Fields.Warning?.GetValue(page)) : "", Text(Fields.Place?.GetValue(button)),
                Text(Fields.Level?.GetValue(button)), details ? Text(Fields.Cycle?.GetValue(button)) : "",
                details ? Text(Fields.Duration?.GetValue(button)) : "", details ? Text(Fields.Date?.GetValue(button)) : "",
                details ? Text(Fields.Time?.GetValue(button)) : "");
        }
        return null;
    }

}
