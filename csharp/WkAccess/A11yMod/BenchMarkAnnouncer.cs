using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

/// <summary>
/// 性能测试结果页（<c>EnPageID.BenchMark</c>=74，页面类 <c>UIBenchMark</c>／控件 <c>BUI_BenchMark_V2_C</c>）朗读。
///
/// 2026-12-07 立项：用户在设置页按右摇杆跑游戏自带 benchmark，跑完停在结果页，模组一声不吭。
/// 实机日志 <c>07:25:30.051 未知页面激活: BenchMark (ID=74) ← 新弹窗候选</c> 定性：
/// 它和连战/教学窗口一样是**页栈里的普通页**，只是没接朗读器。
///
/// <para><b>2026-12-07 首轮实机（07:37/07:39 两次激活）记下的两条播报依据</b>：</para>
/// <list type="number">
/// <item>页 74 <b>会激活两次</b>：① 开跑前（07:37:26，控件里全是设计占位值
///   <c>Txt_FPSAbs=24</c>、<c>Txt_timeStamp=2024/08/20 08:20</c>、标题 <c>UGSScaleText="Text Block"</c>）；
///   ② 跑完（07:39:52，真数据）。头一版"进页就读一次"把占位值念了出来 ⇒ 现在按
///   <see cref="LooksUnfilled"/> 闸住，填完才念。</item>
/// <item>CPU／GPU 两行的标题游戏<b>自己就不填</b>（<c>TxtTitle_ACL</c>／<c>TxtTitle_AGL</c> 恒为
///   "Text Block"）⇒ 这两个标题用本类的兜底中文名，别照抄控件文本。</item>
/// </list>
/// 沿用 SceneMonitor 原有节拍。500ms 只是最早读取时间，关页后不补查。
/// </summary>
internal sealed class BenchMarkAnnouncer
{
    public static event Action<string>? OnAnnounce;
    static volatile BenchMarkAnnouncer? _current;

    // 同轮重复接线保留已读状态。重启创建新监听对象，旧事件快照不能改变本轮。
    internal static void Start()
    {
        var listener = _current ??= new BenchMarkAnnouncer();
        BenchMarkPage.Changed -= listener.OnPage;
        BenchMarkPage.Changed += listener.OnPage;
    }

    internal static void Stop()
    {
        var listener = _current;
        _current = null;
        if (listener != null) BenchMarkPage.Changed -= listener.OnPage;
    }

    bool _active, _read, _warnedUnfilled, _warnedRead;
    int _startTick, _lastTryTick;
    const int SettleMs = 500;
    const int RetryMs = 300;
    const int GiveUpMs = 20000; // 超时只降频，不放行占位页
    const string Placeholder = "Text Block";

    void OnPage(BenchMarkPage.Change change)
    {
        if (_current != this) return;
        try
        {
            if (change == BenchMarkPage.Change.Left)
            {
                _active = false;
                return;
            }

            var top = BenchMarkPage.Top();
            if (top == null)
            {
                if (change == BenchMarkPage.Change.Check) _active = false;
                return;
            }
            if (!_active)
            {
                _active = true;
                _read = _warnedUnfilled = false;
                _startTick = Environment.TickCount;
                _lastTryTick = _startTick; // TickCount 可能为负，不能以 0 作为上次探测时刻
                A11yLog.Info($"[BenchMark] 性能测试结果页监听启动: 页面={top.Name}");
                return;
            }
            if (change != BenchMarkPage.Change.Check || _read) return;

            int now = Environment.TickCount;
            if (now - _startTick < SettleMs) return;
            // 20 秒还填不上就降频到 1 秒一探（页 74 开跑前会先激活一次，那时本来就没数据，
            // 可能要挂在那里好几分钟；300ms 探一次太浪费，但也绝不能把占位值念出来）
            bool waited = now - _startTick >= GiveUpMs;
            if (waited && !_warnedUnfilled)
            {
                _warnedUnfilled = true;
                A11yLog.Info("[BenchMark] 结果区 20 秒仍是占位值：暂不念，等它填（开跑前那次激活本来就空）");
            }
            if (now - _lastTryTick < (waited ? 1000 : RetryMs)) return;
            _lastTryTick = now;

            var fields = top.GetFields();
            if (fields == null || LooksUnfilled(fields) || _current != this || !_active) return;
            _read = true;
            fields.DumpOnce();
            Read(fields);
        }
        catch (Exception ex)
        {
            if (_warnedRead) return;
            _warnedRead = true;
            A11yLog.Warning($"[BenchMark] 读取页面异常: {ex.GetType().Name}: {ex.Message}");
        }
    }

    static bool LooksUnfilled(BenchMarkPage.Fields fields)
    {
        var title = fields.AverageTitle;
        return string.IsNullOrWhiteSpace(title)
            || title!.IndexOf(Placeholder, StringComparison.OrdinalIgnoreCase) >= 0
            || string.IsNullOrWhiteSpace(fields.AverageValue);
    }

    void Read(BenchMarkPage.Fields fields)
    {
        try
        {
            var parts = new List<string>();

            // ① 结果区：逐项按"标题 + 数值 + 单位"拼（标题缺就用兜底中文名）
            var res = ReadResults(fields);
            if (res.Count > 0) parts.Add(string.Join("，", res));

            // ② 画质信息（16 条：每项画质设置的名字 + 本次用的值）
            var gi = ReadInfoRows(fields.Graphics);
            if (gi.Count > 0) parts.Add("画质信息。" + string.Join("，", gi));

            // ③ 系统信息（7 条：CPU/显卡/内存/驱动之类）
            var si = ReadInfoRows(fields.SystemInfo);
            if (si.Count > 0) parts.Add("系统信息。" + string.Join("，", si));

            if (parts.Count == 0)
            {
                A11yLog.Warning("[BenchMark] 结果页一个可念字段都没读到（对照上面的控件树转储找断点）");
                return;
            }

            var text = string.Join("。", parts) + "。";
            A11yLog.Info($"[BenchMark] 结果页朗读: {text}");
            if (_current == this && _active) OnAnnounce?.Invoke(text);
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[BenchMark] 读结果异常: {ex.GetType().Name}: {ex.Message}");
        }
    }

    static List<string> ReadResults(BenchMarkPage.Fields fields)
    {
        var outp = new List<string>();
        var head = Label(fields.Title, "性能测试结果");
        var stamp = fields.Timestamp;
        if (!string.IsNullOrWhiteSpace(stamp) && stamp!.IndexOf(Placeholder, StringComparison.OrdinalIgnoreCase) < 0)
            head += "，" + stamp;
        outp.Add(head);

        AddKV(outp, fields.Average, "平均帧率");
        AddKV(outp, fields.Maximum, "最高帧率");
        AddKV(outp, fields.Minimum, "最低帧率");
        AddKV(outp, fields.Percentile95, "95% 帧率高于");
        AddKV(outp, fields.Cpu, "CPU 占用");
        AddKV(outp, fields.Gpu, "GPU 占用");
        AddKV(outp, fields.VideoMemory, "显存占用");
        // 显卡占用偏低时的提示语（有真文本才念）
        var tip = fields.LowGpuTip;
        if (!string.IsNullOrWhiteSpace(tip) && tip!.IndexOf(Placeholder, StringComparison.OrdinalIgnoreCase) < 0)
            outp.Add(tip);

        // 除首行标题外，数值一个都没读到 → 退回首版"整块按树序收"的路子
        if (outp.Count <= 1)
        {
            var fallback = fields.ResultsText;
            if (fallback.Count > 0) return new List<string> { Join(fallback) };
        }
        return outp;
    }

    static void AddKV(List<string> outp, BenchMarkPage.Metric metric, string fallbackLabel)
    {
        var v = metric.Value;
        if (string.IsNullOrWhiteSpace(v)) return;
        if (v!.IndexOf(Placeholder, StringComparison.OrdinalIgnoreCase) >= 0) return;

        var label = Label(metric.Title, fallbackLabel);
        var unit = metric.Unit;
        var line = label + " " + v;
        if (!string.IsNullOrWhiteSpace(unit) && unit!.IndexOf(Placeholder, StringComparison.OrdinalIgnoreCase) < 0)
            line += " " + unit;
        outp.Add(line);
    }

    static string Label(string? t, string fallback)
    {
        if (string.IsNullOrWhiteSpace(t)) return fallback;
        if (t!.IndexOf(Placeholder, StringComparison.OrdinalIgnoreCase) >= 0) return fallback;
        return t!.Trim();
    }

    static List<string> ReadInfoRows(IEnumerable<(string? Title, string? Content)> rows)
    {
        var outp = new List<string>();
        foreach (var (title, content) in rows)
        {
            if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(content)) continue;

            var line = ((title ?? "").Trim() + " " + (content ?? "").Trim()).Trim();
            if (line.Length == 0) continue;
            if (line.IndexOf(Placeholder, StringComparison.OrdinalIgnoreCase) >= 0) continue;
            outp.Add(line);
        }
        return outp;
    }

    static string Join(List<string> texts)
    {
        var sb = new System.Text.StringBuilder();
        string last = "";
        foreach (var t in texts)
        {
            var s = t.Trim();
            if (s.Length == 0 || s == last) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(s);
            last = s;
        }
        return sb.ToString();
    }
}
