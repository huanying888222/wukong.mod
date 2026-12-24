namespace WkAccess.BM.Features.Reward;

/// <summary>教学提示组的一条原始节点事实（未解析本地化 key、未清洗）。</summary>
internal sealed class GuideTipNodeFact
{
    public GuideTipNodeFact(int nodeId, int? sortId, string? title, string? desc)
    {
        NodeId = nodeId;
        SortId = sortId;
        Title = title;
        Desc = desc;
    }

    public int NodeId { get; }
    public int? SortId { get; }
    public string? Title { get; }
    public string? Desc { get; }
}

/// <summary>教学提示组原始事实：组类型字符串 + 已按游戏顺序排好的节点。</summary>
internal sealed class GuideTipGroupFact
{
    public GuideTipGroupFact(string groupType, System.Collections.Generic.List<GuideTipNodeFact> nodes)
    {
        GroupType = groupType;
        Nodes = nodes;
    }

    public string GroupType { get; }
    public System.Collections.Generic.List<GuideTipNodeFact> Nodes { get; }
}

/// <summary>
/// BM 数据读取（第一步整理）：按组 ID 从游戏引导表读取组类型与节点原始文字，
/// 并沿用游戏 <c>UpdateGroupContent</c> 的 SortId 排序（缺节点描述时退回节点 ID 差）。
/// <para>只读事实：不过滤组类型、不解析本地化 key、不拼句子、不决定播报。</para>
/// </summary>
internal static class GuideTipGroupReader
{
    public static GuideTipGroupFact? Read(int groupId, Func<string, bool> accepts)
    {
        var g = GameDBRuntime.GetGuideGroupDesc(groupId);
        if (g == null) return null;

        var type = g.GuideGroupType.ToString();
        if (!accepts(type)) return null;
        var ids = g.GuideId;
        var nodes = new System.Collections.Generic.List<GuideTipNodeFact>();
        if (ids != null)
        {
            // 与游戏 UpdateGroupContent 同款排序（SortId），保证念的顺序跟屏幕上从上到下的顺序一致
            var list = ids.ToList();
            list.Sort((X, Y) =>
            {
                var a = GameDBRuntime.GetGuideNodeDesc(X);
                var b = GameDBRuntime.GetGuideNodeDesc(Y);
                return (a != null && b != null) ? (a.SortId - b.SortId) : (X - Y);
            });
            foreach (int id in list)
            {
                var d = GameDBRuntime.GetGuideNodeDesc(id);
                if (d == null) continue;
                nodes.Add(new GuideTipNodeFact(id, d.SortId, d.GuideTitle, d.GuideDesc));
            }
        }

        return new GuideTipGroupFact(type, nodes);
    }
}
