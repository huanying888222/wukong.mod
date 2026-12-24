namespace WkAccess.LifecycleCheck;

public static class ScenarioCatalog
{
    public static readonly IReadOnlyList<ScenarioSpec> All = new[]
    {
        new ScenarioSpec
        {
            Id = "H01",
            JobKey = "H01",
            Title = "两个模组共用一个目标并各留独立目标，执行正式 DeInit 卸载",
        },
        new ScenarioSpec
        {
            Id = "H02",
            JobKey = "H02",
            Title = "按 A 的 Harmony ID 清理的对照场景",
        },
        new ScenarioSpec
        {
            Id = "T01",
            JobKey = "T01",
            Title = "正常帧驱动、重复 StartDriver、取消登记与静默观察",
        },
        new ScenarioSpec
        {
            Id = "T02",
            JobKey = "T02",
            Title = "挂钩但全程无帧，预期静默期后正常降级到备用线程",
        },
        new ScenarioSpec
        {
            Id = "T03",
            JobKey = "T03",
            Title = "启动后立即停止，观察静默期后是否又有旧任务回调",
        },
        new ScenarioSpec
        {
            Id = "T04",
            JobKey = "T04",
            Title = "同一进程停止、Reset 后重新启动并逐帧核对",
        },
        new ScenarioSpec
        {
            Id = "T05",
            JobKey = "T05",
            Title = "备用线程接管后游戏帧恢复，普通任务与慢任务安全交接",
        },
    };

    public static readonly IReadOnlyList<ChildJob> Jobs = All
        .Select(s => new ChildJob { Key = s.JobKey, Scenarios = new List<string> { s.Id } })
        .ToList();

    public static ScenarioSpec? Find(string id)
    {
        return All.FirstOrDefault(s => s.Id == id);
    }
}
