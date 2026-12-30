using WkAccess.A11y;
using WkAccess.BM.UI;
using static WkAccess.A11yMod.NativeUI.StartupWidgets;

namespace WkAccess.A11yMod;

/// <summary>
/// 订阅 UIBenchMark.RefreshReportPage 使用的 CurrentData。开始跑测试时屏幕存在 24 帧设计值，
/// 结果写入前不读取。等页面切换动画后核对实际可见文本，再通过现有通道发布一次。
/// </summary>
internal sealed class BenchMarkAnnouncer
{
    public static event Action<string>? OnAnnounce;
    static volatile BenchMarkAnnouncer? _current;
    GSUIBiProp<BenchMarkHistory>? _bound;
    int _pending = 1; // 热重载可能已经停在结果页，不会再收到激活通知。
    long _reported;
    const int MaxChecks = 4;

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
        if (listener != null)
        {
            BenchMarkPage.Changed -= listener.OnPage;
            listener.Unbind();
        }
        PerformanceResult.Clear();
    }

    void Unbind()
    {
        if (_bound != null) _bound.OnValueChanged -= OnChanged;
        _bound = null;
        _pending = 0;
    }

    void OnChanged(ChangeReason reason, BenchMarkHistory oldValue, BenchMarkHistory value)
    {
        if (_current == this)
            _pending = reason == ChangeReason.UiClick ? 0 : MaxChecks;
    }

    void OnPage(BenchMarkPage.Change change)
    {
        if (_current != this) return;
        try
        {
            if (change == BenchMarkPage.Change.Left) { Unbind(); return; }
            if (change == BenchMarkPage.Change.Activated) _pending = MaxChecks;
            if (_pending <= 0) return;
            --_pending;
            var page = BenchMarkPage.Top();
            if (page == null || Field(page, "DataStore") is not DSBenchMark data || data.CurrentData == null) return;
            if (!ReferenceEquals(_bound, data.CurrentData))
            {
                Unbind();
                _bound = data.CurrentData;
                _bound.OnValueChanged += OnChanged;
                _pending = MaxChecks;
            }

            // 订阅期间无需逐帧查值。测试结束后原生事件会单独触发一轮检查。
            if (data.BenchMarking || data.HistoryPanelOpend) { _pending = 0; return; }
            if (!page.IsLateShowFinish() || !Visible(Field(page, "Canvas_full"))) return;

            var result = data.CurrentData.Value;
            if (result.Records is not { Count: > 0 } records || _reported == result.TimeStamp ||
                !data.Record.TryGetValue(data.RecordIndex - data.Record.Count, out var first) ||
                !data.Record.TryGetValue(data.RecordIndex - 1, out var last) ||
                !PerformanceResult.Current(data.BenchMarking, data.HistoryPanelOpend, result.TimeStamp,
                    data.Record.Count, records.Count, first.TimeStamp, last.TimeStamp, records[0].TimeStamp,
                    records[records.Count - 1].TimeStamp))
            {
                _pending = 0;
                return;
            }

            var text = PerformanceResult.Format(Text(page, "Txt_timeStamp"), new[]
            {
                ("average", Text(page, "Txt_FPSAbs"), result.FPSAvg),
                ("high", Text(page, "Txt_FPSMax"), result.FPSMax),
                ("low", Text(page, "Txt_FPSMin"), result.FPSMin),
                ("fps95", Text(page, "Txt_FPS95"), result.FPS95),
                ("cpu", Text(page, "Txt_CPUAbs"), result.CPUAvg),
                ("gpu", Text(page, "Txt_GPUAbs"), result.GPUAvg)
            }, Text(page, "Txt_VideoMem"), result.VideoMem,
                Visible(Field(page, "GPULowTips")) ? Text(page.FindChildWidget("Txt_GPULowTips")) : "",
                BenchMarkPage.Info(data));

            if (text == null || _current != this || !ReferenceEquals(_bound, data.CurrentData)) return;
            _pending = 0;
            _reported = result.TimeStamp;
            PerformanceResult.Remember(text);
            OnAnnounce?.Invoke(text);
        }
        catch (Exception ex) { A11yLog.Warning($"[BenchMark] {ex.GetType().Name}: {ex.Message}"); }
    }
}
