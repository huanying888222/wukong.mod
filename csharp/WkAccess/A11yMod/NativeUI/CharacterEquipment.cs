using static WkAccess.A11yMod.NativeUI.StartupWidgets;
using System.Collections;
using System.Reflection;
using ArchiveB1;
using ResB1;
namespace WkAccess.A11yMod.NativeUI;

internal sealed partial class CharacterPages
{
    private static readonly MethodInfo? GetPosition = typeof(DSEquipMain).GetMethod("GetEquipTypeBySlotType", new[] { typeof(EEquipSlotType) });
    private static (int id, ulong uid)? Equipped(int index)
    {
        if (GSG.GamePlayer?.RoleData?.RoleCs?.Actor?.Wear is not { } wear) return null;
        switch (index)
        {
            case 7:
                return wear.WearSoulSkill is { } spirit ? (spirit.SoulSkillId, spirit.Uid) : null;
            case >= 9 and <= 13:
                if (wear.WearAccessory?.Accessorylist is not { } list) return null;
                foreach (var trinket in list)
                    if (trinket.Pos == index - 9) return (trinket.Id, trinket.Uid);
                // UIEquipMain.GetAccessoryIdByPos returns zero for a vacant visible slot.
                return (0, 0);
            case >= 14 and <= 17:
                foreach (var slot in wear.ShortcutsList)
                    if (slot.Position == index - 14) return (slot.ItemId, 0);
                return (0, 0);
            default:
                var position = GetPosition?.Invoke(null, new object[] { (EEquipSlotType)index });
                if (position == null) return null;
                foreach (var slot in wear.EquipList)
                    if (position.Equals(Value(slot, "Position"))) return (slot.Id, slot.Uid);
                return null;
        }
    }

    private CharacterLine? Equipment(GSUIPage page, BUI_Button focus)
    {
        if (Field(page, "DataStore") is not DSEquipMain data) return null;
        int index = data.EquipSlotIdx.Value;
        bool slot = data.EquipPageType.Value == EEquipPageType.EquipSlot;
        if (!slot && data.EquipPageType.Value == EEquipPageType.EquipItemJewelry)
            index = 9 + data.CurSelectedAccessorySlotId.Value;
        if (index is < 1 or > 17 || Equipped(index) is not { } current) return null;
        int id = current.id;
        ulong uid = current.uid;
        DSDetailBase? detail = null;
        if (slot)
        {
            bool match = Field(page, "BIEquipSlot") is Array slots && index < slots.Length &&
                ReferenceEquals(slots.GetValue(index), focus);
            if (!match && index >= 14 && Field(page, "SecTabListShortcut") is VITabList<DSBagItem, CommB1.DSShortcutItem> tabs)
                match = ReferenceEquals(tabs.GetTabByIdx(index - 14)?.GetBUIButton(), focus);
            if (!match || !focus.IsInAiming()) return null;
        }
        else
        {
            if (data.ItemPanelDS.InnerActiveItem.Value is not { } active ||
                Field(Field(page, "ItemPanel"), "ItemEntryDic") is not Dictionary<int, IItemEntry<DSBagItem, DSEquipSlot>> rows ||
                !rows.TryGetValue(focus.GetHashCode(), out var entry) || !ReferenceEquals(entry.GetBUIButton(), focus) ||
                !ReferenceEquals(entry.GetDataStore(), active)) return null;
            if (active.IsEquip && active.EquipSlot is { } equip)
                (id, uid) = (equip.EquipId, equip.Uid);
            else if (active.IsSoulSkill && active.SoulSkillSlot is { } spirit)
                (id, uid) = (spirit.SoulSkillId, spirit.Uid);
            else return null;
            detail = index switch
            {
                6 => data.TreasureDetail,
                7 => data.RZDDetail,
                8 => data.GourdDetail,
                >= 9 and <= 13 => data.AccessoryDetail,
                _ => data.EquipDetailCompare.SelectEquipDetail
            };
            if (uid == 0 || detail.Uid.Value != uid || !detail.CanVisable.Value || !detail.Visable.Value) return null;

        }
        _id = id;
        if (id == 0 && uid == 0) return _words.Equipment(index, 0, null, null, false, null);
        if (id <= 0 || index < 14 && uid == 0 || GameDBRuntime.GetItemDesc(id) is not { } item) return null;
        var tier = OwnedGameText.UiWord((EUIWordID)(505 + (int)item.Quality));
        string? explanation = null;
        if (_details)
        {
            string? gear = null;
            if (detail is DSEquipDetail candidate && data.EquipDetailCompare.CanVisable.Value)
                gear = Compare(page, data, candidate, current.uid);
            explanation = FocusReader.Join(Word(item.EffectDesc), gear, RoleStats(page, data));
        }
        var line = _words.Equipment(index, id, Word(item.Name), tier, slot || current.uid == uid, explanation);
        if (!slot && line is { } row && current.uid != uid && index is >= 1 and <= 5)
        {
            string delta = Preview = SuitDelta(current.uid, id);
            if (delta.Length > 0)
                return new CharacterLine(FocusReader.Join(row.Title, delta), row.Details);
        }
        return line;
    }

    private static readonly MethodInfo? SuitDesc = typeof(BGW_GameDB).GetMethod("GetSuitDesc", new[] { typeof(int) });
    private string SuitDelta(ulong oldUid, int candidate)
    {
        var labels = Integration.Catalog.Labels;
        if (oldUid == 0 ||
            GSG.GamePlayer?.RoleData?.RoleCs?.Actor?.Wear?.EquipList is not { } worn) return "";
        var ids = new List<int>();
        int slot = -1;
        foreach (var piece in worn)
        {
            if (piece.Uid == oldUid) slot = ids.Count;
            ids.Add(piece.Id);
        }
        if (slot < 0 || ids[slot] == candidate) return "";
        var before = RoleAttrHelper.CalcEquipSuitList(ids);
        var previousRed = RoleAttrHelper.CalRedSuitIdList(before, ids);
        ids[slot] = candidate;
        var after = RoleAttrHelper.CalcEquipSuitList(ids);
        var nextRed = RoleAttrHelper.CalRedSuitIdList(after, ids);
        var all = new HashSet<int>(before.Keys);
        all.UnionWith(after.Keys);
        var lines = new List<string>();
        foreach (int id in all)
        {
            before.TryGetValue(id, out int was);
            after.TryGetValue(id, out int now);
            bool red = previousRed.Contains(id) != nextRed.Contains(id);
            if (was == now && !red || SuitDesc?.Invoke(null, new object[] { id }) is not { } suit ||
                Value(suit, "SuitInfo") is not IEnumerable bonuses) continue;
            string name = Word(Value(suit, "SuitName") as string);
            foreach (var bonus in bonuses)
            {
                if (Value(bonus, "TriggerNum") is not int threshold) continue;
                int delta = SetEffect(was, now, threshold);
                if (delta != 0) lines.Add(string.Format(labels[delta > 0 ? "native.gain" : "native.loss"], name, threshold));
            }
            if (red && Value(suit, "RedQualityInfo") is { } extra &&
                (Value(extra, "AttrEffectID") is int effect && effect > 0 ||
                 Value(extra, "TalentID") is int talent && talent > 0))
                lines.Add(string.Format(labels[nextRed.Contains(id) ? "native.gainRed" : "native.lossRed"], name));
        }
        return string.Join("\n", lines);
    }

    internal static int SetEffect(int previous, int next, int required) =>
        required <= 0 || previous < 0 || next < 0 || (previous < required) == (next < required)
            ? 0 : next >= required ? 1 : -1;

    private static string RoleStats(GSUIPage page, DSEquipMain data)
    {
        if (!data.RoleAttr.Visable.Value || !Visible(Field(page, "BIRoleAttr"))) return "";
        var view = Field(page, "RoleAttr");
        var stats = new List<string>();
        foreach (string key in new[] { "RoleAttrDic", "RoleAttrComplexDic" })
        {
            if (Field(view, key) is not IDictionary rows) continue;
            foreach (DictionaryEntry row in rows)
            {
                if (row.Key is not DSAttr a || (key == "RoleAttrDic" ? a.IsFold.Value : a.IsComplexFold.Value)) continue;
                string name = Text(row.Value, "TxtOtherName"), number = Text(row.Value, "TxtOtherNum");
                if (name.Length != 0 && number.Length != 0)
                    stats.Add(FocusReader.Join(name, number, Text(row.Value, "TxtOtherChange")));
            }
        }
        return string.Join("\n", stats);
    }

    private static IEnumerable<(DSEquipAttr stat, string name, string amount)> GearStats(object? view)
    {
        if (Field(view, "AttrList") is not IList rows || !Visible(Field(view, "AttrCon"))) yield break;
        foreach (var row in rows)
        {
            if (Field(row, "DataStore") is not DSEquipAttr stat || !stat.Visable.Value || !stat.HasValue.Value) continue;
            string name = Text(row, "TxtAttrTitle"), amount = Text(row, "TxtAttrNum");
            if (name.Length != 0 && amount.Length != 0) yield return (stat, name, amount);
        }
    }

    private string Compare(GSUIPage page, DSEquipMain data, DSEquipDetail candidate, ulong wornUid)
    {
        var panel = Field(page, "EquipDetailCompare");
        var view = Field(panel, "EquipDetail");
        if (!ReferenceEquals(Field(view, "DataStore"), candidate)) return "";
        var lines = new List<string> { Text(view, "TxtLegendDesc") };
        var current = data.EquipDetailCompare.CompareEquipDetail;
        var oldView = Field(panel, "EquipCompare");
        var baseline = new Dictionary<object, string>();
        if (wornUid > 0 && current.Uid.Value == wornUid && current.CanVisable.Value && current.Visable.Value &&
            ReferenceEquals(Field(oldView, "DataStore"), current))
            foreach (var row in GearStats(oldView))
                if (Value(Field(row.stat, "EffectAttrType"), "Value") is { } key) baseline[key] = row.amount;
        foreach (var row in GearStats(view))
        {
            var reading = row.stat.HasCompareValue.Value && Value(Field(row.stat, "EffectAttrType"), "Value") is { } key && baseline.TryGetValue(key, out var old)
                ? _words.Comparison(row.name, old, row.amount, row.stat.ArrowStat.Value) : "";
            lines.Add(reading.Length == 0 ? FocusReader.Join(row.name, row.amount) : reading);
        }
        if (Visible(Field(view, "SuitCon")) && candidate.SuitDetail?.SuitItemList?.ValueList is { } pieces)
        {
            lines.Add(Text(view, "TxtSuitTitle"));
            foreach (var piece in pieces)
            {
                if (!piece.Visable.Value) continue;
                var info = Value(Field(piece, "SuitInfo"), "Value");
                if (Value(info, "TriggerNum") is not int needed) continue;
                var state = piece.SuitState.Value;
                lines.Add(_words.Suit(Word(Value(info, "SuitEffectDesc") as string), needed,
                    state == ESuitState.Active, state == ESuitState.Incre));
            }
        }
        return FocusReader.Join(lines.ToArray());
    }
}
