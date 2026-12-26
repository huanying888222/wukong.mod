namespace WkAccess.BM.UI;

// 仅接线镜像使用的同签名替身，不是本组交付生产代码。正式联合时删去本文件，
// 由学生 2 的 BM/UI/AudioDescriptionHandler 提供同名 internal static event Action<string>? FeedbackLine。
internal static partial class AudioDescriptionHandler
{
    internal static event Action<string>? FeedbackLine;

    internal static void MirrorOnlyPublishFeedback(string line)
    {
        var handlers = FeedbackLine;
        if (handlers != null) handlers(line);
    }
}
