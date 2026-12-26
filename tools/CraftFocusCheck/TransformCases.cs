using WkAccess.A11yMod.Features.Page;
using WkAccess.BM.UI;

namespace CraftFocusCheck;

internal static class TransformCases
{
    const string P = "……";
    static string? Apply(string? text) => TransformDetail.InsertMovePauses(text);

    static void Direct(CheckList c, string title, string? input, string? expected)
    {
        var actual = Apply(input);
        c.Input = input ?? "<null>";
        c.Expected = expected ?? "<null>";
        c.Actual = actual ?? "<null>";
        c.Same(title, expected, actual);
    }

    public static IEnumerable<TestCase> Create()
    {
        yield return new TestCase
        {
            Id = "T01", Group = "15 变身法术详情", Title = "轻击、重击并存：只在后续招式标题前停顿",
            Body = (c, _) => Direct(c, "整句", "轻击：横扫千军，再接续轻击。重击：力劈华山。",
                $"轻击：横扫千军，再接续轻击。{P}重击：力劈华山。"),
        };
        yield return new TestCase
        {
            Id = "T02", Group = "15 变身法术详情", Title = "只有一类招式且在开头：原样不无端停顿",
            Body = (c, _) =>
            {
                Direct(c, "仅轻击", "轻击：“赤焰斩”命中后灼烧。", "轻击：“赤焰斩”命中后灼烧。");
                c.Same("仅重击", "重击：「崩山」击退敌人。", Apply("重击：「崩山」击退敌人。"));
            },
        };
        yield return new TestCase
        {
            Id = "T03", Group = "15 变身法术详情", Title = "正文“再接续重击”等词不拆句",
            Body = (c, _) =>
            {
                Direct(c, "再接续重击", "横扫之后，再接续重击可追加伤害。", "横扫之后，再接续重击可追加伤害。");
                c.Same("并列词", "连招包含轻击、重击和法术。", Apply("连招包含轻击、重击和法术。"));
                c.Same("两次出现", "重击与重击都是正文词语。", Apply("重击与重击都是正文词语。"));
            },
        };
        yield return new TestCase
        {
            Id = "T04", Group = "15 变身法术详情", Title = "中英文冒号、引号、书名号作为标题分隔符",
            Body = (c, _) =>
            {
                const string input = "起势，轻击:\"破风\"。重击:「裂石」。";
                Direct(c, "中英文标点", input, $"起势，{P}轻击:\"破风\"。{P}重击:「裂石」。");
                string[] delimiters = { "“", "「", "『", "《", "\"" };
                foreach (var d in delimiters)
                {
                    string s = "起势轻击" + d + "甲" + (d == "\"" ? "\"" : "") + "重击" + d + "乙";
                    string expected = "起势" + P + "轻击" + d + "甲" + (d == "\"" ? "\"" : "") + P + "重击" + d + "乙";
                    c.Same("标题分隔符 " + d, expected, Apply(s));
                }
            },
        };
        yield return new TestCase
        {
            Id = "T05", Group = "15 变身法术详情", Title = "已有省略号不重复叠加，后一个标题仍只加一次",
            Body = (c, _) => Direct(c, "已有停顿", "起势……重击：劈下。 轻击：横扫",
                $"起势……重击：劈下。 {P}轻击：横扫"),
        };
        yield return new TestCase
        {
            Id = "T06", Group = "15 变身法术详情", Title = "null、空文、纯空白原样返回",
            Body = (c, _) =>
            {
                c.Input = "null / \"\" / 空白";
                c.Expected = "null / \"\" / 原空白";
                c.Same("null", null, Apply(null));
                c.Same("空文", "", Apply(""));
                c.Same("空白", " \r\n\t ", Apply(" \r\n\t "));
                c.Actual = "null / \"\" / 原空白";
            },
        };
        yield return new TestCase
        {
            Id = "T07", Group = "15 变身法术详情", Title = "普通说明没有招式标题不插停顿",
            Body = (c, _) => Direct(c, "无标题", "此处只讲身法，不涉及招式标题。轻重缓急。", "此处只讲身法，不涉及招式标题。轻重缓急。"),
        };
        yield return new TestCase
        {
            Id = "T08", Group = "15 变身法术详情", Title = "同一文本处理两次结果一致且只增加省略号",
            Body = (c, _) =>
            {
                const string input = "起势，轻击：“甲”\r\n重击:\"乙\"，再接续重击。 轻击：《丙》。";
                var once = Apply(input)!;
                var twice = Apply(once);
                c.Input = input;
                c.Expected = "once == twice；删去插入的 …… 后逐字符等于原文";
                c.Same("二次一致", once, twice);
                c.Same("完整原文", input, once.Replace(P, ""));
                c.True("已插入", once.Contains(P));
                c.Actual = once;
            },
        };
        yield return new TestCase
        {
            Id = "T09", Group = "15 变身法术详情", Title = "原换行、缩进、标点全部保留",
            Body = (c, _) =>
            {
                const string input = "起势\r\n重击：第一式\r\n  轻击：“第二式”\r\n";
                Direct(c, "多行", input, $"起势\r\n{P}重击：第一式\r\n  {P}轻击：“第二式”\r\n");
                c.Same("原文无丢失", input, Apply(input)!.Replace(P, ""));
            },
        };
        yield return new TestCase
        {
            Id = "T10", Group = "15 变身法术详情", Title = "富文本标签原样保留，标签夹着标题也能识别",
            Body = (c, _) =>
            {
                const string input = "<color=#fff>起势</color><b>重击</b>：劈下<color=#red>烈焰</color> <i>轻击</i>：横扫";
                string expected = $"<color=#fff>起势</color><b>{P}重击</b>：劈下<color=#red>烈焰</color> <i>{P}轻击</i>：横扫";
                Direct(c, "富文本", input, expected);
                c.Same("完整原文", input, Apply(input)!.Replace(P, ""));
            },
        };
        yield return new TestCase
        {
            Id = "T11", Group = "15 变身法术详情", Title = "已经用省略号分段的原文保持不变",
            Body = (c, _) => Direct(c, "已有分段", $"起势{P}重击：甲\n{P}轻击：乙", $"起势{P}重击：甲\n{P}轻击：乙"),
        };
        yield return new TestCase
        {
            Id = "T12", Group = "15 变身法术详情", Title = "已有逗号/引号的句子只在下一个标题前停顿",
            Body = (c, _) => Direct(c, "引号标点", "轻击：“先手”，重击：“后手”", $"轻击：“先手”，{P}重击：“后手”"),
        };
        yield return new TestCase
        {
            Id = "T13", Group = "15 变身法术详情", Title = "正式变身详情：轻/重击并存仍返回一次完整正文",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = w.Spell(59001, FakeSpellType.BianShen, "赤浪", "赤浪三分，灼灼逼人",
                    "轻击：横扫千军，再接续轻击。重击：力劈华山。", energy: 30f);
                var actual = s.ReadDetail();
                string expected = $"赤浪。主动。神力消耗30。赤浪三分，灼灼逼人。{P}轻击：横扫千军，再接续轻击。{P}重击：力劈华山。";
                c.Input = "UITalentMain / 变身 59001 / 轻击与重击均存在";
                c.Expected = expected;
                c.Actual = actual ?? "<null>";
                c.Same("正式详情整句", expected, actual);
                c.Same("N/Y同一详情重复读取一致", actual, s.ReadDetail());
                c.True("无新增播报出口", w.EquipSaid.Count == 0 && w.WeaponSaid.Count == 0);
            },
        };
        yield return new TestCase
        {
            Id = "T14", Group = "15 变身法术详情", Title = "普通法术含同样文字也不插停顿",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = w.Spell(5930, FakeSpellType.QiShu, "定身法", null,
                    "轻击：这只是普通法术描述。重击：不改。");
                var actual = s.ReadDetail();
                string expected = "定身法。主动。轻击：这只是普通法术描述。重击：不改。";
                c.Input = "UITalentMain / 奇术 5930";
                c.Expected = expected;
                c.Actual = actual ?? "<null>";
                c.Same("普通法术原文", expected, actual);
                c.True("没有省略号", actual != null && !actual.Contains(P));
            },
        };
        yield return new TestCase
        {
            Id = "T15", Group = "15 变身法术详情", Title = "变身简介为空时控件/输入提示回退也只加停顿不丢原文",
            Body = (c, _) =>
            {
                using var w = new TestWorld();
                var s = w.Spell(59002, FakeSpellType.BianShen, "妖法", null, null,
                    inputDesc: "起势，轻击：“甲”重击：“乙”", energy: 20f);
                var actual = s.ReadDetail();
                string expected = $"妖法。主动。神力消耗20。起势，{P}轻击：“甲”{P}重击：“乙”";
                c.Input = "Desc/BriefDesc 为空，InputDesc 含两段标题";
                c.Expected = expected;
                c.Actual = actual ?? "<null>";
                c.Same("回退文本完整", expected, actual);
                c.Same("去掉停顿后是原正文", "起势，轻击：“甲”重击：“乙”", actual?.Split('。').Last().Replace(P, ""));
                c.Same("重复读取一致", actual, s.ReadDetail());
            },
        };
    }
}
