using WkAccess.BM.Features.Reward;

namespace WkAccess.A11yMod.Features.Reward;

/// <summary>
/// 喝葫芦回复的纯文案规则（第三步整理）：
/// 只报差值大于 1 的生命/气力，最后总报剩余次数，整句用中文逗号连接。
/// <para>葫芦属性订阅、200ms 一次性延时、静音/横幅等待与主动打断输出仍由
/// <c>BM.UI.PopupSpeaker</c> 持有；本类型只决定念出来的字。</para>
/// </summary>
internal sealed class GourdReplyPolicy : IGourdReplyPolicy
{
    public string Compose(float hpDiff, float mpDiff, int drinkLeft)
    {
        var parts = new System.Collections.Generic.List<string>(3);
        if (hpDiff > 1f) parts.Add($"回复生命{hpDiff:0}");
        if (mpDiff > 1f) parts.Add($"回复气力{mpDiff:0}");
        parts.Add($"剩余{drinkLeft}次");
        return string.Join("，", parts);
    }
}
