namespace WkAccess.A11yMod.NativeUI;

public readonly struct CharacterLine
{
    public readonly string Title;
    public readonly string Details;
    public CharacterLine(string? title, string? details = null) =>
        (Title, Details) = (FocusReader.Plain(title), FocusReader.Plain(details));
}

internal sealed class CharacterPageText
{
    private readonly IReadOnlyDictionary<string, string> _text;
    public CharacterPageText(IReadOnlyDictionary<string, string> text) => _text = text;
    private string Word(string key) => _text["character." + key];
    private string Amount(string key, int n) => string.Format(Word(key), n);

    public string Slot(int n) => n switch
    {
        >= 1 and <= 8 => Word("equip" + n),
        >= 9 and <= 13 => Amount("accessory", n - 8),
        >= 14 and <= 17 => Amount("shortcut", n - 13),
        _ => ""
    };

    public CharacterLine? Equipment(int slot, int? id, string? name, string? tier, bool worn, string? details)
    {
        var title = Slot(slot);
        if (title.Length == 0 || !(id >= 0)) return null;
        if (id == 0) return new CharacterLine(FocusReader.Join(title, Word("empty")));
        if (string.IsNullOrWhiteSpace(name)) return null;
        return new CharacterLine(FocusReader.Join(title, name, tier, slot >= 14 ? null : Word(worn ? "worn" : "preview")), details);
    }

    public string Suit(string? effect, int needed, bool active, bool preview) =>
        string.IsNullOrWhiteSpace(effect) || needed < 1 ? "" : FocusReader.Join(Amount("suit", needed),
            Word(active ? "active" : preview ? "willActivate" : "inactive"), effect);

    public string Comparison(string? name, string? current, string? candidate, int? arrow)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(current) ||
            string.IsNullOrWhiteSpace(candidate) || arrow is not (0 or 1 or -1)) return "";
        return FocusReader.Join(name, string.Format(Word("current"), current), string.Format(Word("candidate"), candidate),
            arrow == 1 ? Word("increase") : arrow == -1 ? Word("decrease") : null);
    }

    public string Requirement(string state, int required, int current, string? names)
    {
        if (required > current && current >= 0 && state is "NeedPreRank" or "NeedPlayerLevel")
            return string.Format(Word(state == "NeedPreRank" ? "rankCost" : "levelCost"), required, current);
        if (string.IsNullOrWhiteSpace(names)) return "";
        return state switch
        {
            "NeedPreTalent" => string.Format(Word("skillList"), names),
            "NeedSpell" => string.Format(Word("spellList"), names),
            "NeedMaterial" => string.Format(Word("itemList"), names),
            _ => ""
        };
    }

    public CharacterLine? Talent(string? name, int? level, string state, bool? canRemove, int? spent,
        int? cost, int? points, string? details, string? requirement = null)
    {
        if (string.IsNullOrWhiteSpace(name) || state == "Hidden") return null;
        string? gate = state switch
        {
            "NeedPreTalent" => Word("needTalent"),
            "NeedPreRank" => Word("needRank"),
            "NeedPlayerLevel" => Word("needLevel"),
            "NeedSpell" => Word("needSpell"),
            "NeedMaterial" => Word("needCost"),
            "ResNotEnough" => Word(points < cost ? "needPoints" : "needCost"),
            "LongPressLearn" or "PressLearn" => Word("learn"),
            "HasLearnTalent" => Word("learned"),
            _ => null
        };
        return new CharacterLine(FocusReader.Join(name, gate), FocusReader.Join(
            level >= 0 ? Amount("level", level.Value) : null,
            spent >= 0 ? Amount("spent", spent.Value) : null,
            cost >= 0 ? Amount("need", cost.Value) : null,
            points >= 0 ? Amount("left", points.Value) : null,
            level > 0 && canRemove.HasValue ? Word(canRemove.Value ? "refundable" : "cannotRefund") : null,
            details, level == 0 ? (string.IsNullOrWhiteSpace(requirement) ? gate : requirement) : null));
    }

    public CharacterLine? Spell(string? slot, string? name, bool equipped, bool? canReplace, string? details)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        return new CharacterLine(FocusReader.Join(slot, name, equipped ? Word("spellEquipped") :
            canReplace.HasValue ? Word(canReplace.Value ? "replace" : "restricted") : null), details);
    }

    public CharacterLine? Legacy(string? name, string? talent, string state, string? details)
    {
        if (state.EndsWith("_Hide", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(name)) return null;
        if (state.EndsWith("_Lock", StringComparison.Ordinal)) return new CharacterLine(FocusReader.Join(name, Word("locked")));
        if (string.IsNullOrWhiteSpace(talent)) return null;
        return new CharacterLine(FocusReader.Join(name, talent,
            Word(state.EndsWith("_Active", StringComparison.Ordinal) ? "active" : "inactive")), details);
    }

    public CharacterLine? Recall(int focused, int shown, bool unlocked, string? title, string? content,
        string? instructions, bool? playing)
    {
        if (focused <= 0 || focused != shown || !unlocked || string.IsNullOrWhiteSpace(title)) return null;
        return new CharacterLine(FocusReader.Join(title, playing.HasValue ?
            Word(playing.Value ? "playing" : "stopped") : null), FocusReader.Join(content, instructions));
    }
}
