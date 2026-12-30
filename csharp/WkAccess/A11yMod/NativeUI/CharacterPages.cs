using static WkAccess.A11yMod.NativeUI.StartupWidgets;
using System.Collections;
namespace WkAccess.A11yMod.NativeUI;

internal sealed partial class CharacterPages
{

    private readonly CharacterPageText _words = new(Integration.Catalog.Labels);
    private readonly bool _details;
    private int _id;
    internal string Preview { get; private set; } = "";

    internal CharacterPages(bool details) => _details = details;

    internal CharacterLine? Read(GSUIPage page, BUI_Button focus) => (EnPageID)page.PageID switch
    {
        EnPageID.EquipMain => Equipment(page, focus),
        EnPageID.TalentMain => Loadout(page, focus),
        EnPageID.LearnTalent => Talent(page, focus),
        EnPageID.LearnLegacyTalent => Legacy(page, focus),
        EnPageID.TravelNotesMain => Travel(page, focus),
        EnPageID.GuideMain or EnPageID.RoleMeditationPointMain => Recall(page, focus),
        _ => null
    };

    private static CharacterLine? Travel(GSUIPage page, BUI_Button focus)
    {
        if (Field(page, "TabBtns") is IList tabs)
            foreach (var item in tabs)
                if (item is VITravelNotesTab tab && ReferenceEquals(tab.GetBUIButton(), focus) &&
                    tab.GetDataStore()?.IsDisable.Value == false) return new CharacterLine(Text(tab, "TxtTab"));
        if (Field(page, "ListBarBtns") is IList bars)
            foreach (var item in bars)
                if (item is VITravelNotesListBar bar && ReferenceEquals(bar.GetBUIButton(), focus) &&
                    bar.GetEntryDS()?.IsVisable.Value == true)
                    return new CharacterLine(FocusReader.Join(Text(page, "TxtTab"), Text(bar, "TxtCount")));
        return null;
    }

    private static CharacterLine? Category<T>(AccordionHelper<DSAccordionBtn, T> view, BUI_Button focus)
        where T : DSAccordionBtn
    {
        var categories = view.GetFirClassItemList();
        if (categories != null)
            foreach (var entry in categories)
                if (ReferenceEquals(entry.GetBUIButton(), focus) && entry.GetEntryDS()?.IsDisable.Value == false)
                    return new CharacterLine(entry.GetDataStore()?.Name.Value?.ToString());
        return null;
    }

    private CharacterLine? Recall(GSUIPage page, BUI_Button focus)
    {
        if (Field(page, "AccordionHelper") is not AccordionHelper<DSAccordionBtn, DSAccordionBtn> view) return null;
        if (Category(view, focus) is { } category) return category;
        if (view.GetSecContentItemList() is not { } list) return null;
        foreach (var entry in list)
        {
            if (!ReferenceEquals(entry.GetBUIButton(), focus) || entry.GetDataStore() is not { } selected ||
                entry.GetEntryDS()?.IsDisable.Value != false) continue;
            _id = selected.Id.Value;
            if (_id <= 0) return null;
            var store = Field(page, "DataStore");
            // Both menus build their second-level rows from the player's unlocked entries.
            if (store is DSGuideMain guide && guide.FocusItemId.Value == _id)
            {
                string title = Text(page, "TxtName");
                if (title.Length == 0 || title != FocusReader.Plain(selected.Name.Value?.ToString())) return null;
                return _words.Recall(_id, guide.FocusItemId.Value, true, title,
                    _details ? Text(page, "TxtGuide") : null, _details ? Text(page, "TxtInputGuide") : null, null);
            }
            if (store is DSMeditationPointMain meditation && meditation.FocusItemId.Value == _id &&
                meditation.ShowImgId.Value == _id && GSG.GamePlayer?.ActorHelper?.IsMeditationPointUnlock(_id) == true)
            {
                var playing = meditation.PlayingData.Value;
                string title = FocusReader.Plain(selected.Name.Value?.ToString());
                if (title != Text(page, "TxtName")) return null;
                return _words.Recall(_id, meditation.FocusItemId.Value, true, title,
                    _details ? Text(page, "TxtStory") : null, _details ? Text(page, "TxtSubTitle") : null,
                    playing != null && playing.PlayingId > 0 && ReferenceEquals(playing.PlayingItem, focus));
            }
        }
        return null;
    }

}
