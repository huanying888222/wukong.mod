using static WkAccess.A11yMod.NativeUI.StartupWidgets;
using System.Collections;
using ResB1;

namespace WkAccess.A11yMod.NativeUI;

internal sealed partial class CharacterPages
{
    private CharacterLine? Talent(GSUIPage page, BUI_Button focus)
    {
        if (Field(page, "DataStore") is not DSLearnTalent data ||
            Field(page, "SpellDetailData") is not DSSpellDetail detail ||
            Field(page, "SpellDetail") is not { } view ||
            !ReferenceEquals(Field(view, "DataStore"), detail) ||
            Field(page, "SpellTypePanelDic") is not IDictionary panels) return null;
        VISpellTypePanel? panel = null;
        foreach (DictionaryEntry entry in panels)
            if (Convert.ToInt32(entry.Key) == data.WorkingSpellTab.Value) panel = entry.Value as VISpellTypePanel;
        if (panel == null) return null;
        string name = Text(view, "TxtName");
        if (name.Length == 0) return null;
        if (detail.ShowType.Value == DSSpellDetail.EShowType.Spell && detail.CurSelectedSpell.Value is { } spell)
        {
            _id = spell.SpellId.Value;
            if (_id <= 0 || _id != data.CurSelectedSpellId.Value || !ReferenceEquals(panel.GetSpellItemButton(_id), focus))
                return null;
            return _words.Spell(Text(view, "TxtSpellType"), name, spell.IsWear.Value, null, _details
                ? FocusReader.Join(Text(view, "TxtSpellDesc"), Text(view, "TxtCost"), Text(view, "TxtCd"),
                    Text(view, "TxtTransSpellBrief"), Text(view, "TxtTransSpellDesc"), Text(view, "TxtInputTipsSpell"),
                    Text(view, "TxtInputTipsTrans")) : null);
        }
        if (detail.ShowType.Value != DSSpellDetail.EShowType.Talent || detail.CurSelectedTalent.Value is not { } talent)
            return null;
        _id = talent.TalentId;
        if (_id <= 0 || _id != data.CurSelectedTalentId.Value ||
            !panel.GetTalentItemDic().TryGetValue(_id, out var active) ||
            !ReferenceEquals(Field(active, "MainButton"), focus) || !ReferenceEquals(Field(active, "DataStore"), talent))
            return null;
        var desc = GameDBRuntime.GetTalentSDesc(_id);
        if (desc == null || (int)desc.IsHide != 0) return null;
        string state = detail.BtmStat.Value.ToString();
        if (state == "ResNotEnough")
            foreach (var required in detail.DSItemCost)
                if (required.RealCostNum.Value > 0 && !required.IsEnough.Value) { state = "NeedMaterial"; break; }
        if (state == "Min" && GSG.GamePlayer?.ActorHelper is { } actor)
            foreach (var spellId in desc.RequireSpellId)
                if (!actor.IsSpellExist(spellId)) { state = "NeedSpell"; break; }
        if (state is "LongPressLearn" or "PressLearn" &&
            ((int)desc.Type != 0 || !detail.CanLearn.Value || !talent.IsCanLearn.Value)) state = "";
        if (!_details && state != "ResNotEnough") return _words.Talent(name, null, state, null, null, null, null, null);
        int? learned = null, spent = null, cost = null, left = null;
        if (GSG.GamePlayer?.RoleData?.RoleCs?.Actor?.Progress is { } progress)
        {
            left = progress.TalenPoint;
            int level = 0;
            foreach (var entry in progress.TalenList)
                if (entry.Id == _id) { level = entry.Level; break; }
            if (level >= 0 && level <= desc.MaxLevel)
            {
                learned = level;
                spent = 0;
                for (int i = 1; i <= level; i++) spent += GameDBRuntime.GetTalentLevelUpCfg(desc, i)?.CostTalentPoint;
                if (level < desc.MaxLevel) cost = GameDBRuntime.GetTalentLevelUpCfg(desc, level + 1)?.CostTalentPoint;
            }
        }
        string effect = FocusReader.Join(Text(view, "TxtSpellDesc"), Text(view, "TxtSpellNextTitle"),
            Text(view, "TxtSpellNextDesc"), Text(view, "TxtInputTipsSpell"), Text(view, "TxtSPCostTips"),
            Text(active, "TxtPlayerLevelLimit"));
        bool? removable = data.ShowType == TalentShowType.ResetTalent ? data.CurSelectedCanRemove.Value : null;
        return _words.Talent(name, learned, state, removable, spent, cost, left, effect,
            learned == 0 && (int)desc.Type == 0 ? Requirement(desc, state) : null);
    }

    private string Requirement(TalentSDesc desc, string state)
    {
        if (GSG.GamePlayer?.ActorHelper is not { } actor) return "";
        int required = 0, current = 0;
        var names = new List<string>();
        switch (state)
        {
            case "NeedPreRank":
                actor.IsTalentRankUnlocked(desc, out required, out current);
                break;
            case "NeedPlayerLevel":
                required = desc.RequirePlayerLevel;
                current = GSG.GamePlayer.RoleData?.RoleCs?.Base?.Level ?? -1;
                break;
            case "NeedPreTalent":
                foreach (int id in desc.RequireTalentId)
                    if (!actor.IsTalentActive(id) && GameDBRuntime.GetTalentSDesc(id) is { } previous &&
                        (int)previous.IsHide == 0 && Word(previous.Name) is { Length: > 0 } name) names.Add(name);
                break;
            case "NeedSpell":
                foreach (int id in desc.RequireSpellId)
                    if (!actor.IsSpellExist(id) && Word(GameDBRuntime.GetSpellDesc(id)?.Name) is { Length: > 0 } spell)
                        names.Add(spell);
                break;
            case "NeedMaterial":
                if (GameDBRuntime.GetTalentLevelUpCfg(desc, 1) is not { } cfg ||
                    GSG.GamePlayer.BagHelper is not { } bag) return "";
                foreach (var item in GameDBRuntime.GetTalentUnlockNeedItem(cfg))
                    if (item.Num > 0 && bag.GetBagItemNum(item.Id) < item.Num &&
                        Word(GameDBRuntime.GetItemDesc(item.Id)?.Name) is { Length: > 0 } title)
                        names.Add(title + " × " + item.Num);
                break;
        }
        return _words.Requirement(state, required, current, string.Join("、", names));
    }

    private CharacterLine? Legacy(GSUIPage page, BUI_Button focus)
    {
        if (Field(page, "LegacyDataStore") is not DSLegacyTalentV2 data ||
            Field(page, "LegacyDetailView") is not { } view || !Visible(Field(page, "DetailCon"))) return null;
        int index = data.SelectedLegacyItemIdx.Value;
        if (index == 6 && !data.IsShowSixthLegacyTalent || !data.LegacyItemDSList.TryGetValue(index, out var item) ||
            data.GetLegacyItemIsNotHave(index) || !ReferenceEquals(Field(view, "LegacyItemDataStore"), item)) return null;
        string name = Text(view, "LegacyNameTxt");
        if (Field(page, "LegacyButtonMap") is IDictionary buttons && ReferenceEquals(buttons[index], focus))
            return new CharacterLine(name, _details ? FocusReader.Join(Text(view, "LegacyPassiveTxt"), Text(view, "LegacyTalentPointTxt")) : null);
        if (Field(view, "LegacyTalentDescViewList") is not IList rows) return null;
        foreach (var row in rows)
        {
            if (!ReferenceEquals(Field(row, "MainButton"), focus) || Field(row, "DataStore") is not DSLegacyTalentDesc talent ||
                talent.LegacyID.Value != item.LegacyID) continue;
            _id = talent.LegacyTalentID.Value;
            return _words.Legacy(name, Text(row, "TalentNameTxt"), talent.LegacyTalentDescState.Value.ToString(),
                _details ? Text(row, "TalentDescTxt") : null);
        }
        return null;
    }

    private CharacterLine? Loadout(GSUIPage page, BUI_Button focus)
    {
        if (Field(page, "DataStore") is not DSLearnTalent data || Field(page, "CurFocusType") is not { } type ||
            Convert.ToInt32(type) == 0) return null;
        bool configuring = data.ShowType == TalentShowType.SpellConfig;
        foreach (bool pad in new[] { true, false })
        {
            var items = Field(page, pad ? "GPItemDic" : "KBItemDic") as IDictionary;
            var extra = Field(page, pad ? "GPItemExDic" : "KBItemExDic") as IDictionary;
            bool main = ReferenceEquals(Field(items?[type], "MainButton"), focus) ||
                ReferenceEquals(Field(extra?[type], "MainButton"), focus);
            var layouts = Field(page, pad ? "GamepadLayoutDic" : "KeyboardLayoutDic") as IDictionary;
            string slot = Text(page, configuring ? "TxtSCSkillTypeTitle" : "TxtSkillTypeTitle");
            if (layouts?[type] is VISpellLayout layout)
            {
                VISpellChild? choice = main ? layout.GetSettingSpellChild() : null;
                if (!main)
                    foreach (var child in layout.GetShowSpellChild())
                        if (ReferenceEquals(child.GetBUIButton(), focus)) { choice = child; break; }
                if (choice != null && Field(choice, "SpellID") is int id && id > 0 &&
                    GSG.GamePlayer?.RoleData?.RoleCs?.Actor?.Progress?.SpellList.Contains(id) == true)
                {
                    _id = id;
                    bool? canReplace = null;
                    if (!main && configuring)
                        canReplace = focus.GSButtonStat is not (ButtonStat.Disable or ButtonStat.Lock or ButtonStat.NotUse);
                    var item = GameDBRuntime.GetItemDesc(id);
                    string name = Word(item?.Name);
                    if (name.Length == 0) name = Word(GameDBRuntime.GetSpellDesc(id)?.Name);
                    return _words.Spell(slot, name, choice.GetIsSetting(), canReplace,
                        _details ? FocusReader.Join(Word(item?.Desc), Text(page, "TxtSkillTypeDesc")) : null);
                }
            }
            if (!main) continue;
            if (slot.Length == 0) slot = Text(page, "TxtAbilityTypeTitle");
            return new CharacterLine(slot, _details ? FocusReader.Join(Text(page, "TxtSkillTypeDesc"),
                Text(page, "TxtAbilityTypeDesc"), Text(page, "TxtSP")) : null);
        }
        return null;
    }
}
