using System.Text;
using System.Text.RegularExpressions;

namespace WkAccess.A11yMod.Features.Page;

/// <summary>
/// AD659 功能 15（变身法术详情的读屏停顿）。
///
/// <para>只在一个**招式标题**开始、且前面已经有正文时，在标题前插入一个中文省略号停顿
/// <c>……</c>。标题沿用协作参考 <c>MenuFocus.SpellText</c> 的口径：<c>轻击</c>/<c>重击</c>
/// 后面（允许空白与富文本标签）紧跟中文左引号、书名号、双引号、冒号或英文冒号。
/// 所以正文里的“再接续重击”“连续轻击、重击”等没有标题分隔符的句子不会命中。</para>
///
/// <para>这里只插入标点，<b>不删除、不改写、不重排</b>原文；换行、空白、引号、原标点、富文本
/// 标签与已有分段全部原样保留。已有省略号的分段不再插入，因此同一文本反复处理结果一致。
/// 不发声、不订阅、不延时；N/Y 仍通过原来的单次详情出口一次朗读。</para>
/// </summary>
internal static class TransformDetail
{
    // 与 reference/A11yMod/MenuFocus.cs 的招式标题判据一致；额外允许标题词与分隔符之间的富文本标签。
    const string MovePattern = @"(?:轻击|重击)(?:<[^<>]*>|\s)*[“「『《"":：]";

    static readonly Regex Continuation = new(@"(?:接续|接着|接上|衔接|接入|再接|按下|长按|施展|使出|使用|发动|释放|连续)(?:<[^<>]*>|\s)*\z", RegexOptions.CultureInvariant);
    static readonly Regex MoveHeading = new(MovePattern, RegexOptions.CultureInvariant);

    /// <summary>在后续招式标题前插入一次可听停顿；无标题的原样返回，null 仍为 null。</summary>
    public static string? InsertMovePauses(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        MatchCollection matches;
        try { matches = MoveHeading.Matches(text!); }
        catch { return text; }
        if (matches.Count == 0) return text;

        StringBuilder? output = null;
        int copied = 0;
        foreach (Match match in matches)
        {
            if (match.Index <= copied) continue;
            // 标签属性不是可朗读正文。连招中的“接续重击‘招式名’”也不是下一个标题。
            if (text!.LastIndexOf('<', match.Index) > text.LastIndexOf('>', match.Index)) continue;
            if (Continuation.IsMatch(text.Substring(0, match.Index))) continue;
            if (!HasContentBefore(text!, match.Index) || EndsWithPause(text!, match.Index)) continue;
            output ??= new StringBuilder(text!.Length + 8);
            output.Append(text, copied, match.Index - copied);
            output.Append("……");
            copied = match.Index;
        }
        if (output == null) return text;
        output.Append(text!, copied, text!.Length - copied);
        return output.ToString();
    }

    // 标题前只有空白/富文本标签不算“已经有正文”，开头或仅有格式标签时不加停顿。
    static bool HasContentBefore(string text, int index)
    {
        int i = index - 1;
        while (i >= 0)
        {
            if (char.IsWhiteSpace(text[i])) { i--; continue; }
            if (i > 0 && text[i] == '>')
            {
                int lt = text.LastIndexOf('<', i - 1);
                if (lt >= 0) { i = lt - 1; continue; }
            }
            return true;
        }
        return false;
    }

    // 跳过空白与紧贴标题的富文本标签，看前一个真正可见的字符是不是省略号。
    // 是则视为已有停顿（包括上一次调用插入的标记），保证重复处理不叠加。
    static bool EndsWithPause(string text, int index)
    {
        int i = index - 1;
        while (i >= 0)
        {
            if (char.IsWhiteSpace(text[i])) { i--; continue; }
            if (i > 0 && text[i] == '>')
            {
                int lt = text.LastIndexOf('<', i - 1);
                if (lt >= 0) { i = lt - 1; continue; }
            }
            return text[i] == '…' || (i >= 2 && text[i] == '.' && text[i-1] == '.' && text[i-2] == '.');
        }
        return false;
    }
}
