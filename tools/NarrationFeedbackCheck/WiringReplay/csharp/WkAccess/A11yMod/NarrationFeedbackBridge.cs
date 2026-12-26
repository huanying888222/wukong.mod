using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

// 仅联合接线镜像/交老师的桥接增量。只在 NarrationFeedback 发出“本轮已明确授权且可用”时
// 订阅学生 2 的 FeedbackLine；关闭、用尽、异常、卸载立即退订。测试镜像中的发布者为同签名替身。
internal static class NarrationFeedbackBridge
{
    private static readonly Action<bool> GateChanged = OnGateChanged;

    internal static void Start()
    {
        NarrationFeedback.SourceGateChanged -= GateChanged;
        NarrationFeedback.SourceGateChanged += GateChanged;
        if (NarrationFeedback.Enabled) Attach();
        else Detach();
    }

    internal static void Stop()
    {
        NarrationFeedback.SourceGateChanged -= GateChanged;
        Detach();
    }

    private static void OnGateChanged(bool allowed)
    {
        if (allowed) Attach();
        else Detach();
    }

    private static void Attach()
    {
        AudioDescriptionHandler.FeedbackLine -= NarrationFeedback.Record;
        AudioDescriptionHandler.FeedbackLine += NarrationFeedback.Record;
    }

    private static void Detach()
    {
        AudioDescriptionHandler.FeedbackLine -= NarrationFeedback.Record;
    }
}
