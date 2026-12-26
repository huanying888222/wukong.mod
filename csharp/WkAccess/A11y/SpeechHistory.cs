namespace WkAccess.A11y;

/// <summary>
/// 本次游戏进程内的最近 200 条语音复查记录（AD659 第 21 项）。
///
/// <para><b>只在内存里。</b>不读取、不创建、不追加、不截断、不迁移、不删除
/// <c>复查记录.txt</c>；<see cref="FILE_NAME"/> 只保留旧文件名供说明，不参与任何 I/O。
/// 退出游戏后随进程消失。</para>
///
/// <para><b>同一游戏进程内热重载仍可查看。</b>共享容器只放 BCL 的
/// <c>List&lt;Tuple&lt;long, string, long&gt;&gt;</c>（ID、清洗后的原文、写入时刻），
/// 以规范化模组目录为键存入 <see cref="AppDomain"/> 的数据槽。新程序集只声明这个 BCL
/// 类型，绝不能把旧程序集自定义的对象、游标、计时器或回调放进共享槽。</para>
///
/// <para><b>旧程序集失效。</b>槽里另存一个纯字符串所有者令牌；本程序集每次 Init 换新令牌。
/// Add / Snapshot / Count / GetAt 在共享容器的锁内核对当前令牌，因此同域新程序集接管后，
/// 旧程序集残留回调拿旧令牌不能写、不能读、Stop 也不能清掉新所有者的会话。
/// 同实例重复 Init 是当前所有者续用，不当作跨程序集热重载。</para>
///
/// <para><b>并发。</b>所有写入、淘汰与快照都在共享列表自身的锁内完成；调用方拿到的
/// <see cref="HistoryEntry"/> 快照不随后续写入变化，游标按稳定 ID 而非旧下标定位。</para>
///
/// <para><b>保留的旧口径。</b>换行压成空格并 Trim；空文本忽略；只有紧邻上一条同文且
/// 写入后 5 秒内才去重。上限 200，满了先淘汰最早的一条。不再提供清空 API。</para>
/// </summary>
public static class SpeechHistory
{
    /// <summary>旧版落盘文件名，仅作文档标记；本类没有任何文件路径字段或文件调用。</summary>
    public const string FILE_NAME = "复查记录.txt";

    /// <summary>本次游戏进程内最多保留的条数。</summary>
    public const int MaxEntries = 200;

    const int DedupMs = 5000;
    const string SlotPrefix = "WkAccess.SpeechHistory.Session.v2:";
    const string OwnerSuffix = ".Owner";

    // 以下静态字段都只属于当前程序集。共享数据与所有者令牌存放在 AppDomain 的 BCL 字符串/元组列表槽。
    static volatile bool _alive;
    static volatile List<Tuple<long, string, long>>? _items;
    static string? _owner;
    static string? _slot;

    static string? SlotFor(string? dir)
    {
        if (string.IsNullOrEmpty(dir)) return null;
        try { return SlotPrefix + Path.GetFullPath(dir!).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToUpperInvariant(); }
        catch { return null; }
    }

    static string OwnerSlot(string slot) => slot + OwnerSuffix;

    static bool OwnerMatches(string? owner)
    {
        var slot = _slot;
        if (owner == null || slot == null) return false;
        try
        {
            return string.Equals(AppDomain.CurrentDomain.GetData(OwnerSlot(slot)) as string,
                                 owner, StringComparison.Ordinal);
        }
        catch { return false; }
    }

    /// <summary>
    /// 初始化/热重载：同一模组目录复用本进程已有内存会话，不清空、不落盘；首次则新建空会话。
    /// 新实例取得所有者令牌后，同域旧程序集的回调失效。dir 只用于定位会话槽，不访问其中任何文件。
    /// </summary>
    public static void Init(string dir)
    {
        string? slot = SlotFor(dir);
        if (slot == null) { Stop(); return; }

        List<Tuple<long, string, long>> items;
        string owner = Guid.NewGuid().ToString("N");
        lock (AppDomain.CurrentDomain)
        {
            items = AppDomain.CurrentDomain.GetData(slot) as List<Tuple<long, string, long>>
                    ?? new List<Tuple<long, string, long>>();
            lock (items)
            {
                if (items.Count > MaxEntries) items.RemoveRange(0, items.Count - MaxEntries);
                AppDomain.CurrentDomain.SetData(slot, items);
                AppDomain.CurrentDomain.SetData(OwnerSlot(slot), owner);
                _items = items;
                _owner = owner;
                _slot = slot;
                _alive = true;
            }
        }
        A11yLog.Info($"[History] 本次游戏朗读历史，共{Count}条，最多{MaxEntries}条（不落盘，旧文件不接触）");
    }

    /// <summary>记一条（在决定念什么之后调用，任何线程都可能调）。空文本忽略。</summary>
    public static void Add(string? text)
    {
        var items = _items;
        var owner = _owner;
        if (!_alive || items == null || owner == null || string.IsNullOrWhiteSpace(text)) return;

        string clean = text!.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (clean.Length == 0) return;

        bool added = false;
        lock (items)
        {
            // Stop 或同域新程序集可能在等锁时接管；拿到锁后必须重新核对，不能借旧局部引用写新会话。
            if (!_alive || !ReferenceEquals(items, _items) || !OwnerMatches(owner)) return;
            long now = MonotonicClock.SharedNow;
            var last = items.Count == 0 ? null : items[items.Count - 1];
            if (last != null && last.Item2 == clean && now >= last.Item3 && now - last.Item3 < DedupMs) return;

            long id = last == null ? 1 : last.Item1 + 1;
            items.Add(Tuple.Create(id, clean, now));
            if (items.Count > MaxEntries) items.RemoveRange(0, items.Count - MaxEntries);
            added = true;
        }
        if (added) A11yLog.Debug("[History] 已加入本次游戏的复查记录");
    }

    /// <summary>当前程序集是否仍是该会话的有效所有者；旧程序集的复查门据此静默。</summary>
    internal static bool IsCurrentSession
    {
        get
        {
            var items = _items;
            var owner = _owner;
            if (!_alive || items == null || owner == null) return false;
            lock (items)
                return _alive && ReferenceEquals(items, _items) && OwnerMatches(owner);
        }
    }

    public static int Count
    {
        get
        {
            var items = _items;
            var owner = _owner;
            if (items == null || owner == null) return 0;
            lock (items)
            {
                if (!_alive || !ReferenceEquals(items, _items) || !OwnerMatches(owner)) return 0;
                return items.Count;
            }
        }
    }

    /// <summary>按索引取条目（0 = 最旧，Count-1 = 最新）。越界或旧程序集返回 null。</summary>
    public static string? GetAt(int index)
    {
        var items = _items;
        var owner = _owner;
        if (items == null || owner == null) return null;
        lock (items)
        {
            if (!_alive || !ReferenceEquals(items, _items) || !OwnerMatches(owner)) return null;
            if (index < 0 || index >= items.Count) return null;
            return items[index].Item2;
        }
    }

    /// <summary>快照按新到旧排列，附带稳定 ID；有效所有者之外返回空数组。</summary>
    internal static HistoryEntry[] Snapshot()
    {
        var items = _items;
        var owner = _owner;
        if (items == null || owner == null) return Array.Empty<HistoryEntry>();
        lock (items)
        {
            if (!_alive || !ReferenceEquals(items, _items) || !OwnerMatches(owner)) return Array.Empty<HistoryEntry>();
            var result = new HistoryEntry[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[items.Count - 1 - i];
                result[i] = new HistoryEntry(item.Item1, item.Item2);
            }
            return result;
        }
    }

    /// <summary>
    /// 热重载/卸载：只让本程序集失效并释放自己的引用，不清共享列表、不接触文件。
    /// 若所有者已是别的新程序集，本程序集的 Stop 不得改动它的令牌或数据。
    /// </summary>
    public static void Stop()
    {
        // 与 Init 串行交接，不能在新一轮发布引用后再把它们置空。
        lock (AppDomain.CurrentDomain)
        {
            _alive = false;
            var items = _items;
            var owner = _owner;
            var slot = _slot;
            _items = null;
            _owner = null;
            _slot = null;
            if (items == null || owner == null || slot == null) return;
            lock (items)
            {
                if (string.Equals(AppDomain.CurrentDomain.GetData(OwnerSlot(slot)) as string,
                                  owner, StringComparison.Ordinal))
                    AppDomain.CurrentDomain.SetData(OwnerSlot(slot), null);
            }
        }
    }
}
