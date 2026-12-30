namespace WkAccess.A11yMod.NativeUI;

/// <summary>Current native service selection. It has no action delegate and cannot create a transaction.</summary>
internal sealed class ServiceText
{
    private readonly IReadOnlyDictionary<string, string> _text;
    private readonly List<string> _details = new();
    public string Label { get; private set; } = "";
    public string Details => FocusReader.Join(Label, string.Join("\n", _details));

    public ServiceText(IReadOnlyDictionary<string, string> text) => _text = text;
    public string SpiritName => _text["result.spirit"];
    public string Format(string key, params object[] args) => string.Format(_text["service." + key], args);

    public void Heading(string key, string? name = null) => Label = FocusReader.Join(Format(key), name);

    public void Detail(string? line)
    {
        string clean = FocusReader.Plain(line);
        if (clean.Length > 0 && !_details.Contains(clean) && clean != Label) _details.Add(clean);
    }

    public void Shop(string name, bool sell, bool confirm, int? unit, int? stock, int? count, int? quoted)
    {
        var mode = Format(sell ? "sell" : "buy");
        if (confirm) mode = Format("confirm", mode);
        Label = FocusReader.Join(mode, name, confirm && count > 0 ? Format("amount", count.Value) : null,
            confirm && quoted >= 0 ? Format("total", quoted.Value) : null);
        if (unit >= 0) Detail(Format("price", unit.Value));
        if (stock >= 0) Detail(Format(sell ? "owned" : "stock", stock.Value));
    }

    public void Material(string name, int? required, int? owned)
    {
        if (string.IsNullOrWhiteSpace(name) || required <= 0) return;
        Detail(FocusReader.Join(required.HasValue ? Format("need", name, required.Value) : name,
            owned >= 0 ? Format("owned", owned.Value) : null,
            owned >= 0 && required > owned ? Format("short", required.Value - owned.Value) : null));
    }

    public void Level(int level, int maximum)
    {
        if (level > 0 && level <= maximum) Detail(Format("level", level));
        if (maximum > 0) Detail(Format("maxLevel", maximum));
    }

    public void Medicine(string name, bool prescription, bool confirm, int? maximum, int? quantity)
    {
        Label = FocusReader.Join(Format(confirm ? "cookConfirm" : prescription ? "recipe" : "cook"), name,
            confirm && quantity > 0 ? Format("amount", quantity.Value) : null,
            maximum >= 0 ? Format("limit", maximum.Value) : null);
    }

    public void Crop(string name, int? owned, int? output, int? limit)
    {
        bool known = output >= 0 && limit > 0 && output <= limit;
        Label = FocusReader.Join(Format("crop"), name, known ? Format("yield", output!.Value) : null,
            known ? Format(output > 0 ? "available" : "unavailable") : null);
        if (owned >= 0) Detail(Format("owned", owned.Value));
        if (limit > 0) Detail(Format("capacity", limit.Value));
    }

    public void Slot(int position, string? name, bool focused)
    {
        if (position <= 0 || name == null) return;
        string line = FocusReader.Join(Format("slot", position), name.Length == 0 ? Format("empty") : name);
        if (focused) Label = line;
        else Detail(line);
    }
}

/// <summary>Only a changed descriptor of an existing unique object is an upgrade.</summary>
internal sealed class ServiceUpgrades
{
    private readonly Dictionary<ulong, int> _previous = new();
    public void Before(ulong uid, int id)
    {
        if (uid == 0 || id <= 0) return;
        // Ambiguous objects cannot prove a change.
        _previous[uid] = _previous.ContainsKey(uid) ? 0 : id;
    }

    public string? After(ulong uid, int id, string operation, Func<int, string> name,
        IReadOnlyDictionary<string, string> text)
    {
        if (id <= 0 || !_previous.TryGetValue(uid, out int old) || old <= 0 || old == id) return null;
        _previous.Remove(uid);
        string prior = name(old), current = name(id);
        if (string.IsNullOrWhiteSpace(current) || string.IsNullOrWhiteSpace(prior)) return null;
        return string.Format(text[prior == current ? "service.enhanced" : "service.upgraded"],
            text["service." + operation], prior, current);
    }
}
