using WkAccess.BM.Features.Reward;

namespace WkAccess.A11yMod.Features.Reward;

/// <summary>
/// 普通弹窗的占位文本规则（第三步整理）：UMG 设计器默认占位不朗读。
/// <para>弹窗的读取顺序、卡片增量、防重、触发窗口、复查与发布仍由
/// <c>BM.UI.PopupSpeaker</c> 主文件负责；本类型只收拢「什么算占位」这一条纯判断。</para>
/// </summary>
internal sealed class PopupTextPolicy : IPopupTextPolicy
{
    /// <summary>UMG 设计器默认占位（标题/引导文本本本本/Text Block/None）不念。</summary>
    public bool IsPlaceholder(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        return text!.Contains("引导文本") || text.Contains("Text Block")
               || text.Contains("None") || text.Trim() == "标题";
    }

    /// <summary>设计器占位文本部件（不朗读）：物品名占位「名字名字」、类型占位「类型」、富文本测试「注音测试」等。</summary>
    public bool IsPlaceholderPiece(string? piece)
    {
        if (string.IsNullOrEmpty(piece)) return false;
        var c = piece!;
        return c == "名字名字" || c == "类型" || c.Contains("注音测试")
               || c == "标题" || c == "引导文本";
    }
}
