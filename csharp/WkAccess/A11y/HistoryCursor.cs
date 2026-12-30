using WkAccess.Core.Review;

namespace WkAccess.A11y;

internal enum HistoryAction
{
    Read, Older, Newer, PageOlder, PageNewer, Oldest, Newest, PreviousCategory, NextCategory
}

internal sealed class HistoryCursor
{
    readonly Func<string, string> _label;
    int _index = -1;
    internal ReviewCategory Category { get; private set; }

    internal HistoryCursor(Func<string, string> label) => _label = label;

    internal void Reset()
    {
        Category = ReviewCategory.All;
        _index = -1;
    }

    internal string? Move(ReviewLog history, HistoryAction action)
    {
        if (!history.Active) return null;
        bool changing = action is HistoryAction.PreviousCategory or HistoryAction.NextCategory;
        if (changing)
        {
            int step = action == HistoryAction.PreviousCategory ? -1 : 1;
            Category = (ReviewCategory)(((int)Category + step + ReviewLog.CategoryCount) % ReviewLog.CategoryCount);
            _index = -1;
        }

        int count = history.Count(Category);
        string Name() => _label("review." + Category.ToString().ToLowerInvariant());
        if (count == 0)
            return Category == ReviewCategory.All && !changing ? "暂无朗读历史。" :
                string.Format(_label("review.empty"), Name());
        int last = count - 1;
        int current = _index < 0 ? last : _index;
        int delta = action switch
        {
            HistoryAction.Older => -1,
            HistoryAction.Newer => 1,
            HistoryAction.PageOlder => -20,
            HistoryAction.PageNewer => 20,
            _ => 0
        };
        _index = action switch
        {
            HistoryAction.Oldest => 0,
            HistoryAction.Newest => last,
            _ => (int)Math.Max(0, Math.Min(last, (long)current + delta))
        };
        if (delta != 0 && _index == current)
            return delta < 0 ? "已经是最旧一条。" : "已经是最新一条。";
        string? text = history.ReadAt(Category, _index);
        if (text == null) return null;
        if (Category is ReviewCategory.Obtained or ReviewCategory.Consumed)
        {
            string prefix = Name();
            if (text.Length > prefix.Length && text.StartsWith(prefix, StringComparison.Ordinal))
                text = text.Substring(prefix.Length).TrimStart(' ', '；', '，');
        }
        return changing ? string.Format(_label("review.category"), Name(), text) : text;
    }
}
