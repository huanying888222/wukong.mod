using static WkAccess.A11yMod.NativeUI.StartupWidgets;
using System.Collections;
using ResB1;
namespace WkAccess.A11yMod.NativeUI;

// Read the page the player opened. This adapter does not own input or start any media operation.
internal static class PresentationPages
{

    private static readonly PresentationText Words = new(Integration.Catalog.Labels);

    internal static string? Read(GSUIPage page, BUI_Button? focus, bool details) => (EnPageID)page.PageID switch
    {
        EnPageID.PastMemory when focus != null => Replay(page, focus, details),
        EnPageID.SoundtrackV2 when focus != null => Music(page, focus, details),
        EnPageID.TakePhoto when focus != null => Photo(page, focus, details),
        EnPageID.MusicExport => Export(page, focus, details),
        _ => null
    };

    private static string? Replay(GSUIPage page, BUI_Button focus, bool describe)
    {
        if (Field(page, "DataStore") is not DSPastMemory data || !DSPastMemory.IsOpen() ||
            Field(Field(page, "PastMemoryHelper"), "ItemMap") is not IDictionary rows) return null;
        foreach (var row in data.PastMemoryList.ValueList)
        {
            if (rows[row] is not VIPastMemoryItem view || !ReferenceEquals(view.GetBUIButton(), focus) ||
                !ReferenceEquals(Field(view, "DataStore"), row)) continue;
            int id = row.ItemId.Value;
            bool opened = GSShareArchiveDataMgr.SharedRoleData?.MvIdList.Contains(id) == true;
            return Words.Replay(id, data.FocusItemId.Value, opened,
                Text(view, "TxtChapterNum"), Text(view, "TxtDesc"), Text(view, "TxtName"));
        }
        return null;
    }

    private static string? Music(GSUIPage page, BUI_Button focus, bool describe)
    {
        if (Field(page, "DataStore") is not DSSoundtrackV2 data ||
            Field(page, "SoundItemViewList") is not IList rows ||
            Field(page, "MusicPlayerView") is not VIMusicPlayerV2 player) return null;
        int selected = data.CurrentPlayingIndex.Value;
        int count = data.SoundItemDSList.Count;
        int index = -1;
        for (int i = 0; i < rows.Count && i < count; i++)
        {
            if (rows[i] is not VISoundItem row || !ReferenceEquals(row.GetBUIButton(), focus)) continue;
            if (!ReferenceEquals(row.GetDataStore(), data.SoundItemDSList[i]) || data.SoundItemDSList[i].Index != i)
                return null;
            index = i;
            break;
        }
        string? control = null;
        if (index < 0)
        {
            string? key = ReferenceEquals(Field(player, "PreSoundButton"), focus) ? "Previous" :
                ReferenceEquals(Field(player, "NextSoundButton"), focus) ? "Next" :
                ReferenceEquals(Field(player, "BIProgressSlider"), focus) ? "Progress" :
                ReferenceEquals(Field(player, "BIVolumeSlider"), focus) ? "Volume" :
                Field(player, "PlayButton") is VIMusicPlayerPlayButton play && ReferenceEquals(play.GetRootUserWidget(), focus) ? "Toggle" :
                Field(player, "PlayModeButton") is VIMusicPlayerModeButton mode && ReferenceEquals(mode.GetRootUserWidget(), focus)
                    ? data.MusicPlayerDS.SoundPlayMode.Value.ToString() : null;
            control = Words.Control(key);
            if (control.Length == 0) return null;
            index = selected;
        }
        if (index < 0 || index >= count || data.GetSoundIDByIndex(index) <= 0) return null;
        string title = Words.Sound(index, count, data.GetSoundNameByIndex(index)?.ToString(),
            selected, data.CurrentPlayState.Value.ToString(), control);
        return title;
    }

    private static string? Export(GSUIPage page, BUI_Button? focus, bool describe)
    {
        if (Field(page, "DataStore") is not DSMusicExport data) return null;
        string? button = null;
        if (focus != null)
            foreach (string key in new[] { "BtnConfirmView", "BtnCancelView", "BtnSingleView", "BtnProcessView" })
                if (Field(page, key) is VIButtonBaseV2 row && ReferenceEquals(row.GetBUIButton(), focus))
                {
                    button = Text(row, "TxtName");
                    break;
                }
        // Export state transitions belong to NativeEvents. Focus owns only the button.
        if (!describe && focus != null) return string.IsNullOrWhiteSpace(button) ? null : button;
        var state = data.MusicExportState.Value;
        string label = Words.Export(state.ToString(), data.IsExporting.Value, button);
        string details = data.IsExporting.Value ? Text(page, "TxtExporting") :
            FocusReader.Join(Text(page, "TxtTips"), Text(page, "TxtSubTips"));
        return describe ? FocusReader.Join(label, details) : label;
    }

    private static string? Photo(GSUIPage page, BUI_Button focus, bool describe)
    {
        if (Field(page, "DataStore") is not DSTakePhoto data || Field(page, "IsFinishInit") is not true ||
            Field(page, "IsHideUI") is not false || !Visible(Field(page, "Canvas_CanHide")) ||
            data.ConfigTabDataStore is not { } tabs) return null;
        var selected = tabs.CurrentConfigTab.Value;
        if (Field(Field(page, "ConfigTabView"), "SecondBtnDSViewDict") is IDictionary buttons)
            foreach (var tab in tabs.AllConfigTab)
                if (ReferenceEquals(Field(buttons[tab], "MainButton"), focus))
                    return Words.Tab(tab.ToString());
        if (Field(page, "AdjustItemTable_ButtonType") is not IDictionary table || table[selected] is not IList rows ||
            Field(page, "AdjustItemList") is not IDictionary byType) return null;
        foreach (var row in rows)
        {
            if (row is not IWithBUIButton button || !ReferenceEquals(button.GetBUIButton(), focus) ||
                Field(row, "DataStore") is not DSAdjustItem item || !ReferenceEquals(row, byType[item.FuncType])) continue;
            bool available = focus.GSButtonStat is not (ButtonStat.Disable or ButtonStat.Lock or ButtonStat.NotUse);
            available &= item.FuncType switch
            {
                TakePhotoFuncType.FocusDistance or TakePhotoFuncType.Aperture => data.IsShowDofSubFunc.Value,
                TakePhotoFuncType.FilterStrength => data.IsShowFilterSubFunc.Value,
                TakePhotoFuncType.StickerPosX or TakePhotoFuncType.StickerPosY or TakePhotoFuncType.StickerRotate
                    or TakePhotoFuncType.StickerScale => data.IsShowStickerSubFunc.Value,
                _ => true
            };
            string value = item switch
            {
                DSAdjustSliderItem slider when ReferenceEquals(Field(Field(row, "Slider"), "DataStore"), slider.Slider)
                    => Text(Field(row, "Slider"), "TxtNum"),
                DSAdjustFixedItem fixedItem when fixedItem.CurSelectedItem.Value != null => Text(row, "TxtDesc"),
                _ => ""
            };
            return Words.Photo(selected.ToString(), true,
                Text(row, "TxtName"), value, available && item is DSAdjustBtnItem ? null : available);
        }
        return null;
    }

}
