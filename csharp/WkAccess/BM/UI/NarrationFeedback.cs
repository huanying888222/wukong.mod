using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WkAccess.A11y;
using CultureInfo = System.Globalization.CultureInfo;

namespace WkAccess.BM.UI;

/// <summary>
/// 第 40 项：玩家主动开启的本机口述测试记录。默认不授权；只保存协作版白名单内的
/// [Description] chapter 单行，实时写会话文件，导出时才转换为相对时间并封成 ZIP。
/// 没有邀请、调试标记、配置缺省自动加入、轮询、定时器或常驻任务。
/// <para>AudioDescriptionHandler.FeedbackLine 属另一组；本类不引用它。订阅桥只放在
/// 联合接线中，它观察 <see cref="SourceGateChanged"/>：只有明确开启且本轮已经就绪
/// 才接入，关闭/达到上限/出错/卸载即退订。Record 内再次核验授权、生命周期与配额。</para>
/// </summary>
internal static class NarrationFeedback
{
    private static readonly object Sync = new object();
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static bool _running, _selected, _armed, _sessionStarted;
    private static int _generation, _written, _exporting;
    private static string? _folder, _marker;
    private static StreamWriter? _writer;

    internal const string Unavailable = "无法开启口述影像测试记录，请检查本机的记录目录是否可写。";
    internal const string Ended = "本次运行的记录次数已用完或记录已停止，请重新进入游戏后再主动开启。";

    /// <summary>是否已由玩家明确开启、本轮存活并且还有可用配额。只读真值，供 F3 与测试观察。</summary>
    internal static bool Enabled
    {
        get { lock (Sync) return _running && _selected && _armed; }
    }

    internal static bool Running
    {
        get { lock (Sync) return _running; }
    }

    internal static bool ExportBusy => Volatile.Read(ref _exporting) != 0;

    /// <summary>生产默认把 ZIP 放本机桌面；离线回放只在这里注入副本内的模拟桌面，绝不访问真实桌面。</summary>
    internal static Func<string> DesktopResolver = () =>
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    /// <summary>
    /// 联合接线桥观察此事件：true = 只接入本轮、已有明确授权、尚有配额的源；
    /// false = 立刻退订。事件在状态锁内同步发出，订阅者只做 += / -=，不重入反馈逻辑。
    /// </summary>
    internal static event Action<bool>? SourceGateChanged;

    private static void Warn(string what, Exception? ex = null)
    {
        try
        {
            A11yLog.Warning("[NarrationFeedback] " + what + (ex == null ? "" : "（" + ex.GetType().Name + "）"));
        }
        catch { }
    }

    private static void NotifyGateLocked()
    {
        var handlers = SourceGateChanged;
        if (handlers == null) return;
        bool wanted = _running && _selected && _armed;
        foreach (Delegate raw in handlers.GetInvocationList())
        {
            try { ((Action<bool>)raw)(wanted); }
            catch (Exception ex) { Warn("反馈订阅桥异常", ex); }
        }
    }

    private static void CloseWriterLocked()
    {
        var writer = _writer;
        _writer = null;
        try { writer?.Dispose(); }
        catch (Exception ex) { Warn("关闭记录文件失败", ex); }
    }

    /// <summary>每次 F3 重建设置前恢复缺省关闭；随后配置层只在确有显式 true 时调用 ApplyFromConfig。</summary>
    internal static void ResetForConfigLoad()
    {
        lock (Sync)
        {
            CloseWriterLocked();
            _selected = _armed = _sessionStarted = false;
            _written = 0;
            NotifyGateLocked();
        }
    }

    /// <summary>ModMain.Init 在读完配置后调用；先关闭上一轮文件，换编号，再只按显式选择处理既有记录额度。</summary>
    internal static void Start(string modDir)
    {
        lock (Sync)
        {
            CloseWriterLocked();
            _generation++;
            _running = false;
            _armed = _sessionStarted = false;
            _written = 0;
            _folder = null;
            _marker = null;
            if (!string.IsNullOrWhiteSpace(modDir))
            {
                _folder = Path.Combine(modDir, "descriptions");
                _marker = Path.Combine(_folder, "chapters.series");
                _running = true;
                if (_selected)
                {
                    _armed = ArmMarkerLocked(createIfMissing: false);
                    if (!_armed) _selected = false;
                }
            }
            else _selected = false;
            NotifyGateLocked();
        }
    }

    /// <summary>关闭即退订并停止接受新记录；保持选择值与既有文件不变，文件名与配额也不花掉新的。</summary>
    private static void PauseLocked()
    {
        _selected = false;
        NotifyGateLocked();
    }

    internal static void PauseByPlayer()
    {
        lock (Sync) PauseLocked();
    }

    /// <summary>
    /// F3 开关的 VetoSetBool：只有明确请求开启才进入这里。返回 null 表示已成功选择并接入；
    /// 返回文案表示保持关闭、不落盘、不创建会话。Veto 是现有设置表唯一能在写配置前
    /// 拦截失败并读出提示的口；真正写文件仍是下面按授权逐次核验，不在这里预写记录。
    /// </summary>
    internal static string? TryEnableByPlayer()
    {
        lock (Sync)
        {
            if (!_running || _folder == null || _marker == null) return Unavailable;
            if (_selected && _armed) return null;
            if (_writer != null)
            {
                // 同一轮暂停后恢复：继续原会话文件和已有计数，不再消费一次会话额度。
                _selected = _armed = true;
                NotifyGateLocked();
                return null;
            }
            if (_sessionStarted) return Ended;
            if (!ArmMarkerLocked(createIfMissing: true)) return Unavailable;
            _selected = _armed = true;
            NotifyGateLocked();
            return null;
        }
    }

    /// <summary>启动回贴显式 true：只认玩家以前主动开启后留下的额度文件，绝不从缺省/旧邀请重建。</summary>
    internal static void ApplyFromConfig(bool wanted)
    {
        lock (Sync)
        {
            if (!wanted) { PauseLocked(); return; }
            _selected = true;
            // ModMain 的顺序是 SettingsRegistry.Init → Start；这里先记下明确选择，Start 再验既有额度。
            if (!_running) return;
            if (_writer != null) { _armed = true; NotifyGateLocked(); return; }
            if (_sessionStarted) { _selected = false; NotifyGateLocked(); return; }
            _armed = ArmMarkerLocked(createIfMissing: false);
            if (!_armed) _selected = false;
            NotifyGateLocked();
        }
    }

    /// <summary>ModMain.DeInit：旧轮编号立即作废、关闭文件、退订。已在途的导出只完成文件工作，不能再报成功。</summary>
    internal static void Stop()
    {
        lock (Sync)
        {
            _generation++;
            _running = false;
            CloseWriterLocked();
            _selected = _armed = _sessionStarted = false;
            _written = 0;
            _folder = null;
            _marker = null;
            NotifyGateLocked();
        }
    }

    private static bool SafeExistingFolder(string? folder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathRooted(folder)) return false;
            var dir = new DirectoryInfo(folder!);
            if (!dir.Exists) return false;
            for (DirectoryInfo? p = dir; p != null; p = p.Parent)
                if (!p.Exists || (p.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            return true;
        }
        catch { return false; }
    }

    private static bool EnsureFolderForExplicitEnable(string folder)
    {
        try
        {
            if (!Path.IsPathRooted(folder) || File.Exists(folder)) return false;
            var full = Path.GetFullPath(folder);
            // 创建前逐级核对已存在祖先不是链接；创建后再核对最终目录，后续读写也不跟随重解析点。
            for (var p = new DirectoryInfo(full); p != null; p = p.Parent)
                if (p.Exists && (p.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            Directory.CreateDirectory(full);
            return SafeExistingFolder(full);
        }
        catch (Exception ex) { Warn("无法准备记录目录", ex); return false; }
    }

    private static bool ReadCounterLocked(string path, out int length)
    {
        length = 0;
        try
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                long count = stream.Length;
                if (count < 0 || count > NarrationFeedbackArchive.MaxSessions) return false;
                for (int i = 1; i <= count; i++) if (stream.ReadByte() != i) return false;
                length = (int)count;
                return true;
            }
        }
        catch (Exception ex) { Warn("读取记录额度失败", ex); return false; }
    }

    private static bool ArmMarkerLocked(bool createIfMissing)
    {
        if (_folder == null || _marker == null) return false;
        try
        {
            if (createIfMissing)
            {
                if (!EnsureFolderForExplicitEnable(_folder)) return false;
            }
            else if (!SafeExistingFolder(_folder)) return false;

            if (Directory.Exists(_marker)) return false;
            var file = new FileInfo(_marker);
            if (file.Exists)
            {
                if ((file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) return false;
                return ReadCounterLocked(_marker, out int length) && length < NarrationFeedbackArchive.MaxSessions;
            }
            if (!createIfMissing) return false;
            // 只有玩家明确开启且此前没有额度文件时才新建空计数器；打开失败不覆盖任何已有文件。
            using (var marker = new FileStream(_marker, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { }
            return ReadCounterLocked(_marker, out int created) && created < NarrationFeedbackArchive.MaxSessions;
        }
        catch (Exception ex) { Warn("准备记录额度失败", ex); return false; }
    }

    private static bool StartSessionLocked()
    {
        if (_folder == null || _marker == null || _sessionStarted) return false;
        try
        {
            if (!SafeExistingFolder(_folder) || !ReadCounterLocked(_marker, out int length) ||
                length >= NarrationFeedbackArchive.MaxSessions) return false;
            int ordinal = length + 1;
            using (var counter = new FileStream(_marker, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
            {
                if (counter.Length != length) return false;
                for (int i = 1; i < ordinal; i++) if (counter.ReadByte() != i) return false;
                // 永不截断、复位或重建已有额度文件：每开一个会话只在尾部追加下一个字节。
                counter.WriteByte((byte)ordinal);
                counter.Flush();
            }
            // 额度字节花掉后即使创建文件失败，本轮也不再另起会话。
            _sessionStarted = true;
            string file = Path.Combine(_folder,
                "chapters-" + ordinal.ToString("00", Invariant) + "-" + Guid.NewGuid().ToString("N") + ".log");
            var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
            _written = 0;
            return true;
        }
        catch (Exception ex) { Warn("启动会话文件失败", ex); return false; }
    }

    private static void DeactivateLocked(string what, Exception? ex = null)
    {
        Warn(what, ex);
        CloseWriterLocked();
        _selected = _armed = false;
        _sessionStarted = true;
        _written = 0;
        NotifyGateLocked();
    }

    /// <summary>
    /// 协作版 FeedbackLine 的唯一日志入口。无授权/旧轮/已停用时直接返回，不创建任何文件；
    /// 任何校验或 I/O 失败都被内部吞下并退回关闭，异常绝不向口述播放调用方传播。
    /// 成功路径不分配测试文案，只写入发布方已经给出的这一条经白名单核验的单行。
    /// </summary>
    internal static void Record(string line)
    {
        try
        {
            lock (Sync)
            {
                if (!_running || !_selected || !_armed) return;
                if (!NarrationFeedbackArchive.IsAllowedRecord(line))
                {
                    DeactivateLocked("拒绝不在白名单内的记录");
                    return;
                }
                if (_writer == null && !StartSessionLocked())
                {
                    DeactivateLocked("记录会话未能启动");
                    return;
                }
                if (_written >= NarrationFeedbackArchive.MaxEvents || _marker == null ||
                    !File.Exists(_marker) || Directory.Exists(_marker))
                {
                    DeactivateLocked("记录文件或额度已失效");
                    return;
                }
                try
                {
                    string stamp = DateTime.Now.ToString("HH:mm:ss.fff", Invariant);
                    _writer!.WriteLine(stamp + " " + line);
                    _written++;
                }
                catch (Exception ex)
                {
                    DeactivateLocked("写入记录失败", ex);
                    return;
                }
                if (_written >= NarrationFeedbackArchive.MaxEvents)
                {
                    CloseWriterLocked();
                    _selected = _armed = false;
                    _written = 0;
                    NotifyGateLocked();
                }
            }
        }
        catch (Exception ex) { Warn("记录入口异常", ex); }
    }

    private static bool IsCurrent(int generation)
    {
        lock (Sync) return _running && _generation == generation;
    }

    internal static string ExportMessage(string status, int scenes)
    {
        switch (status)
        {
            case "ok": return string.Format(Invariant, "口述测试记录已导出，共 {0} 段过场，压缩包保存在桌面。", scenes);
            case "unchanged": return "没有新增的口述测试记录，已有压缩包未改动。";
            case "empty": return "没有可导出的口述测试记录。";
            default: return "口述测试记录导出失败，原记录未改动。";
        }
    }

    /// <summary>F3 的动作与默认 F8 最终调用同一个函数；只在玩家主动调用时解析本机桌面。</summary>
    internal static void ExportFromUserAction()
    {
        _ = RequestExport(DesktopResolver);
    }

    /// <summary>
    /// 一次主动导出只排一个短期线程池工作；没有循环/定时器。结果投回游戏线程前与真正开口前
    /// 都核对发起轮次；旧实例、已卸载或重启后的迟到回调绝不报告成功。失败不触碰口述状态。
    /// </summary>
    internal static Task RequestExport(Func<string> desktop)
    {
        int generation;
        string? folder;
        lock (Sync)
        {
            if (!_running || _folder == null || desktop == null) return Task.CompletedTask;
            generation = _generation;
            folder = _folder;
        }
        if (Interlocked.CompareExchange(ref _exporting, 1, 0) != 0) return Task.CompletedTask;
        return Task.Run(() =>
        {
            (string Status, int Scenes, string FileName) result = ("failed", 0, "");
            try
            {
                if (!IsCurrent(generation)) return;
                string location = desktop() ?? "";
                if (!IsCurrent(generation)) return;
                result = NarrationFeedbackArchive.Run(folder, location);
            }
            catch (Exception ex) { Warn("导出工作异常", ex); }
            finally { Interlocked.Exchange(ref _exporting, 0); }
            PostResult(generation, result);
        });
    }

    private static void PostResult(int generation, (string Status, int Scenes, string FileName) result)
    {
        if (!IsCurrent(generation)) return;
        try
        {
            FThreading.RunOnGameThread(() =>
            {
                if (!IsCurrent(generation)) return;
                try
                {
                    // 复用现有读屏出口，只排在这句话之后；不抢断、不改全局规则、不带入任何文件内容。
                    A11yTolk.Speak(ExportMessage(result.Status, result.Scenes),
                        interrupt: false, bypassSuppress: true, bypassBannerHold: true);
                }
                catch (Exception ex) { Warn("导出完成提示失败", ex); }
            });
        }
        catch (Exception ex) { Warn("投递导出完成提示失败", ex); }
    }
}
