namespace WkAccess.A11yMod.NativeUI;

internal enum CharacterChange { None, Talent, Refund, Spell, Legacy, ResetLegacy }

// Only compare snapshots on opposite sides of the same successful server merge.
// A page visit, a skill cost preview and a change to a read marker are never inputs.
internal sealed class CharacterChanges
{
    private readonly CharacterChange _kind;
    private readonly Dictionary<int, int> _before;

    public CharacterChanges(CharacterChange kind, Dictionary<int, int> before) => (_kind, _before) = (kind, before);

    public void Append(Dictionary<int, int> after, Func<int, int, string?> name, List<string> result)
    {
        bool lowered = _kind is CharacterChange.Refund or CharacterChange.ResetLegacy;
        foreach (int id in (lowered ? _before : after).Keys)
        {
            _before.TryGetValue(id, out int old);
            after.TryGetValue(id, out int value);
            if (id <= 0 || old < 0 || value < 0 || (lowered ? value >= old : value <= old)) continue;
            string? key = _kind switch
            {
                CharacterChange.Talent => "gainTalent",
                CharacterChange.Refund => value > 0 ? "returnTalent" : "removedTalent",
                CharacterChange.Spell when old == 0 => "gainSpell",
                CharacterChange.Legacy when old == 0 => "gainLegacy",
                CharacterChange.ResetLegacy when value == 0 => "returnLegacy",
                _ => null
            };
            if (key == null) continue;
            var title = name(id, Math.Max(1, value == 0 ? old : value));
            if (string.IsNullOrWhiteSpace(title)) continue;
            result.Add(string.Format(Integration.Catalog.Labels["character." + key], title, value));
        }
    }
}
