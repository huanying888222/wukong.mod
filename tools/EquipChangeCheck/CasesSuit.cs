namespace EquipChangeCheck;

internal static partial class Program
{
    static void RegisterSuitCases()
    {
        Add("A01", "1→2 触发两件套", "齐天套装 1 件；成功穿戴第 2 件", p =>
        {
            DefineA();
            var player = Begin(P(101));
            p.Eq("启动基线不播", "静默", Lab.Shown());
            Lab.Worn(player, P(101), P(102));
            Lab.Wear(1102);
            p.Eq("整句", "触发齐天套装2件套效果", Lab.Shown());
            p.Eq("次数", "1", Lab.Speaks.Count.ToString());
            p.True("不念效果正文", !Lab.Speaks.Any(s => s.Contains("效果正文")));
        });

        Add("A02", "2→3 不新增档位", "齐天套装 2 件→3 件，两件套仍生效", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102));
            Lab.Worn(player, P(101), P(102), P(103));
            Lab.Wear(1103);
            p.Eq("整句", "静默", Lab.Shown());
        });

        Add("A03", "3→4 触发四件套", "齐天套装 3 件→4 件", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103));
            Lab.Worn(player, P(101), P(102), P(103), P(104));
            Lab.Wear(1104);
            p.Eq("整句", "触发齐天套装4件套效果", Lab.Shown());
            p.Eq("次数", "1", Lab.Speaks.Count.ToString());
        });

        Add("A04", "4→3 只失去四件套", "齐天套装 4 件→3 件；两件套仍生效", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103), P(104));
            Lab.Worn(player, P(101), P(102), P(103));
            Lab.UnWear(1104);
            p.Eq("整句", "失去齐天套装4件套效果", Lab.Shown());
            p.True("不重报两件套", !Lab.Shown().Contains("2件套"));
        });

        Add("A05", "2→1 失去两件套", "齐天套装 2 件→1 件", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102));
            Lab.Worn(player, P(101));
            Lab.UnWear(1102);
            p.Eq("整句", "失去齐天套装2件套效果", Lab.Shown());
        });

        Add("A06", "套装档位由配置读取", "异档套装配置 2/6 件套；5→6 件", p =>
        {
            DefineA();
            var player = Begin(P(301), P(302), P(303), P(304), P(305));
            Lab.Worn(player, P(301), P(302), P(303), P(304), P(305), P(306));
            Lab.Wear(1306);
            p.Eq("整句", "触发异档套装6件套效果", Lab.Shown());
            p.True("不硬推四件套", !Lab.Shown().Contains("4件套"));
        });

        Add("A07", "一次成功同时新增与失去", "齐天4件+行者1件；换成齐天3件+行者2件", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103), P(104), P(201));
            Lab.Worn(player, P(101), P(102), P(103), P(201), P(202));
            Lab.Wear(1202);
            p.Eq("完整候选", "触发行者套装2件套效果；失去齐天套装4件套效果", Lab.Shown());
            p.Eq("一次发声", "1", Lab.Speaks.Count.ToString());
        });

        Add("A08", "同套换一件，四件仍是四件", "齐天4件换成同套另一件（计数不变）", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103), P(104));
            Lab.Worn(player, P(101), P(102), P(103), P(105));
            Lab.Wear(1105);
            p.Eq("整句", "静默", Lab.Shown());
        });

        Add("A09", "四件甲换四件乙：暂定候选完整集合", "策略层直接比较齐天4件与行者4件的实际生效档位集合", p =>
        {
            var before = new[] { new EquipSuitTier(10, 2, "齐天套装"), new EquipSuitTier(10, 4, "齐天套装") };
            var after = new[] { new EquipSuitTier(20, 2, "行者套装"), new EquipSuitTier(20, 4, "行者套装") };
            var notice = EquipChangePolicy.DiffSuitTiers(before, after);
            var text = EquipChangePolicy.ComposeSuitNotice(notice);
            p.Eq("完整新增集合", "行者套装2;行者套装4", string.Join(";", notice.Added.Select(t => t.SuitName + t.Required)));
            p.Eq("完整失去集合", "齐天套装2;齐天套装4", string.Join(";", notice.Lost.Select(t => t.SuitName + t.Required)));
            p.Eq("暂定顺序整句", "触发行者套装2件套效果；触发行者套装4件套效果；失去齐天套装2件套效果；失去齐天套装4件套效果", text);
        });

        Add("A10", "无套装装备不报", "无套装属性装备从 1 件到 2 件", p =>
        {
            DefineA();
            var player = Begin(P(501));
            Lab.Worn(player, P(501), P(502));
            Lab.Wear(1502);
            p.Eq("整句", "静默", Lab.Shown());
        });

        Add("A11", "只有三件套档位的套装", "三阶套装配置仅 3 件套；2→3 件", p =>
        {
            DefineA();
            var player = Begin(P(401), P(402));
            Lab.Worn(player, P(401), P(402), P(403));
            Lab.Wear(1403);
            p.Eq("整句", "触发三阶套装3件套效果", Lab.Shown());
        });

        Add("A12", "4→3→2 不重报仍生效的两件套", "连续两次成功卸下：先齐天4→3，再3→2", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103), P(104));
            Lab.Worn(player, P(101), P(102), P(103));
            Lab.UnWear(1104);
            Lab.Worn(player, P(101), P(102));
            Lab.UnWear(1103);
            p.Eq("两句? 后一次静默只留一句", "失去齐天套装4件套效果", Lab.Shown());
            p.Eq("次数", "1", Lab.Speaks.Count.ToString());
        });

        Add("A13", "全套卸空：失去所有仍生效档位", "齐天4件→空；仍保留完整变化集合候选", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103), P(104));
            Lab.Worn(player);
            Lab.UnWear(1104);
            p.Eq("完整候选", "失去齐天套装2件套效果；失去齐天套装4件套效果", Lab.Shown());
            p.Eq("一次发声", "1", Lab.Speaks.Count.ToString());
        });

        Add("A14", "配置重复同档只算一个档位", "重档套装 SuitInfo 重复两个 4 件档；3→4 件", p =>
        {
            Lab.Suit(50, "重档套装", 4, 4);
            for (int id = 5101; id <= 5105; id++) Lab.Equip(id, 50);
            var player = Begin(Lab.Piece(5101, 6101), Lab.Piece(5102, 6102), Lab.Piece(5103, 6103));
            Lab.Worn(player, Lab.Piece(5101, 6101), Lab.Piece(5102, 6102), Lab.Piece(5103, 6103), Lab.Piece(5104, 6104));
            Lab.Wear(6104);
            p.Eq("去重后整句", "触发重档套装4件套效果", Lab.Shown());
        });
    }
}
