namespace WkAccess.A11y;

/// <summary>复查快照的一条。ID 由本次游戏进程内只增不减的序号给出，不随数组下标移动。</summary>
internal sealed class HistoryEntry
{
    public long Id { get; }
    public string Text { get; }
    public HistoryEntry(long id, string text) { Id = id; Text = text; }
}

/// <summary>
/// 在“新到旧”的不可变快照上按稳定 ID 翻阅：上/左为旧，下/右为新。
/// 不持有消息可变引用；每次动作都用最新快照重新定位 ID，所以新增记录不会让当前条漂移，
/// 当前条被 200 条上限挤出时会明确提示并落到剩余最旧一条，不会用失效下标取值。
/// </summary>
internal sealed class HistoryCursor
{
    long? _id;

    public void Reset() => _id = null;

    public void Latest(HistoryEntry[] entries) => _id = entries.Length == 0 ? (long?)null : entries[0].Id;

    public string Read(HistoryEntry[] entries) => Select(entries, 0, null);

    public string Older(HistoryEntry[] entries, int count = 1) => Select(entries, count, null);

    public string Newer(HistoryEntry[] entries, int count = 1) => Select(entries, -count, null);

    public string Oldest(HistoryEntry[] entries) => Select(entries, 0, entries.Length - 1);

    public string Newest(HistoryEntry[] entries) => Select(entries, 0, 0);

    string Select(HistoryEntry[] entries, int delta, int? edge)
    {
        if (entries.Length == 0) { _id = null; return "暂无朗读历史。"; }
        int index = _id.HasValue ? Array.FindIndex(entries, x => x.Id == _id.Value) : 0;
        bool removed = _id.HasValue && index < 0;
        if (removed) index = entries.Length - 1;
        int target = edge ?? (removed ? index : Math.Max(0, Math.Min(entries.Length - 1, index + delta)));
        _id = entries[target].Id;
        if (removed) return "原消息已自动移除。" + entries[target].Text;
        if (!edge.HasValue && delta != 0 && target == index)
            return delta > 0 ? "已经是最旧一条。" : "已经是最新一条。";
        return entries[target].Text;
    }
}
