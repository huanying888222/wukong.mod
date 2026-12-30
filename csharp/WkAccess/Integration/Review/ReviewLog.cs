using System;
using System.Collections.Generic;

namespace WkAccess.Core.Review;

// 热重载会替换程序集。共享槽中只保存框架类型，不保留旧模组对象、回调或游标。
using SessionData = (
    List<(int Category, string Text, long Timestamp)> Rows,
    List<int>[] Categories,
    HashSet<(string Save, string Operation, string Detail, int Category)> Seen,
    object?[] Owner);

internal enum ReviewCategory
{
    All, Obtained, Consumed, Growth, Results, Exploration, Guidance, Dialogue, Target
}

/// <summary>每个模组目录一份进程内复查记录，退出游戏自然释放，不读取或写入文件。</summary>
internal sealed class ReviewLog
{
    const string Key = "WkAccess.SpeechHistory.Session.v3:";
    internal const int CategoryCount = (int)ReviewCategory.Target + 1;
    readonly SessionData _data;
    readonly object _token = new();

    private ReviewLog(SessionData data)
    {
        _data = data;
        lock (data.Rows) data.Owner[0] = _token;
    }

    internal static ReviewLog ForSession(string directory)
    {
        var slot = Key + System.IO.Path.GetFullPath(directory)
            .TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar)
            .ToUpperInvariant();
        var domain = AppDomain.CurrentDomain;
        lock (domain)
        {
            if (domain.GetData(slot) is SessionData saved) return new ReviewLog(saved);
            var indices = new List<int>[CategoryCount];
            for (int i = 0; i < indices.Length; i++) indices[i] = new();
            SessionData data = (new(), indices, new(), new object?[1]);
            domain.SetData(slot, data);
            return new ReviewLog(data);
        }
    }

    bool OwnsSession => ReferenceEquals(_data.Owner[0], _token);

    internal bool Active
    {
        get { lock (_data.Rows) return OwnsSession; }
    }

    internal void Stop()
    {
        lock (_data.Rows)
            if (OwnsSession) _data.Owner[0] = null;
    }

    internal bool Append(ReviewCategory category, string? text, long now,
        string? saveId = null, string? operationId = null, string? detailId = null)
    {
        if (category == ReviewCategory.All || (uint)category >= CategoryCount ||
            string.IsNullOrWhiteSpace(text)) return false;
        string clean = text!.Replace('\r', ' ').Replace('\n', ' ').Trim();
        var rows = _data.Rows;
        lock (rows)
        {
            if (!OwnsSession) return false;
            if (!string.IsNullOrWhiteSpace(saveId) && !string.IsNullOrWhiteSpace(operationId) &&
                !string.IsNullOrWhiteSpace(detailId))
            {
                if (!_data.Seen.Add((saveId!, operationId!, detailId!, (int)category))) return false;
            }
            // 获得和消耗由原生槽位/库存事件确认。连续两次同名同量也可能是两笔真实操作。
            else if (rows.Count > 0 && category is not (ReviewCategory.Obtained or ReviewCategory.Consumed))
            {
                var previous = rows[rows.Count - 1];
                if (previous.Category == (int)category && previous.Text == clean &&
                    now >= previous.Timestamp && now - previous.Timestamp < 5000) return false;
            }

            _data.Categories[(int)category].Add(rows.Count);
            rows.Add(((int)category, clean, now));
            return true;
        }
    }

    int Size(ReviewCategory category) =>
        category == ReviewCategory.All ? _data.Rows.Count :
        (uint)category < CategoryCount ? _data.Categories[(int)category].Count : 0;

    internal int Count(ReviewCategory category = ReviewCategory.All)
    {
        lock (_data.Rows) return OwnsSession ? Size(category) : 0;
    }

    // 始终从最早一条开始编号。追加记录不会改变已有下标，无需每次按键复制整份历史。
    internal string? ReadAt(ReviewCategory category, int index)
    {
        lock (_data.Rows)
        {
            if (!OwnsSession || (uint)index >= (uint)Size(category)) return null;
            int row = category == ReviewCategory.All ? index : _data.Categories[(int)category][index];
            return _data.Rows[row].Text;
        }
    }
}
