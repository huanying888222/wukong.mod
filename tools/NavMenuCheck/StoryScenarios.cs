namespace WkAccess.NavMenuCheck;

/// <summary>
/// AD659 F2 剧情站点浏览位置记忆专项：A/B/C/D/E/F 共 52 个行为场景，
/// 另加一整段同一进程连续回放 R01。所有场景都只从正式菜单入口驱动。
/// </summary>
internal static partial class StoryScenarioCatalog
{
    public static readonly ScenarioSpec[] Cases = BuildAll();

    static ScenarioSpec[] BuildAll()
    {
        var list = new List<ScenarioSpec>();
        AddA(list);
        AddB(list);
        AddC(list);
        AddD(list);
        AddE(list);
        AddF(list);
        list.Add(Replay());
        return list.ToArray();
    }

    static StoryCaseBuilder Case(string id, string title)
        => new(id, title, StoryFixture.TakePendingChapter());
}
