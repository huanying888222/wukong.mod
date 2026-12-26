using System.Globalization;
using WkAccess.A11y;
using WkAccess.BM;
using WkAccess.BM.Navigation;

/// <summary>
/// 开工/收尾同输入行为对照。只调用两版都存在的真实扫描/地图入口与默认选择；
/// 基线版由 BaselineProbe 链接开工原件，收尾版由主检查带 --behavior-snapshot 链接当前源码。
/// </summary>
internal static class BehaviorSnapshot
{
    static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    static void World()
    {
        Sim.Speech.Clear();
        A11yLog.ResetForTest();
        WkAccess.BM.Navigation.WaypointSonar.Spoken.Clear();
        WkAccess.BM.Battle.FollowLock.Scanned.Clear();
        WkUtils.ControlledPawn = new APawn { Name = "快照玩家", Location = new FVector(0, 0, 0) };
        WorldEntityScanner.ResetForTest();
        InteractTracker.Interactables = new();
        GSG.GSPageOP.InteractPage = null;
        BGUFunctionLibraryCS.EnemyTeamDefault = true;
        EnvironmentScanner.ScanAmbientCreatures = false;
        PathGuidance.Yaw = 0;
    }

    static BGUCharacterCS Enemy(string name, double m)
    {
        var a = new BGUCharacterCS { Name = name, Location = new FVector((float)(m * 100.0), 0, 0) };
        a.SetData(new BUC_UnitBarInfoData { BarType = BtlShare.EBGUBloodBarType.EnemyBar, BloodBarPercent = 0.75f });
        return a;
    }

    static AActor Interact(string name, double m)
    {
        var a = new AActor { Name = name, Location = new FVector((float)(m * 100.0), 0, 0) };
        a.SetData(new BUC_InteractData
        {
            InteractiveUnitCommDesc = new FUStInteractiveUnitCommDesc { Name = new FText(name), InteractType = EInteractType.StandardObj },
            InteractUnitStatePersistent = EBGUInteractUnitState.None,
        });
        return a;
    }

    static AActor Building(string name, double m, EInteractType type)
        => new AActor { Name = name, Location = new FVector((float)(m * 100.0), 0, 0) };

    static string Names(IEnumerable<ScanTarget> targets) => string.Join(",", targets.Select(t => t.Name));

    static void Map(int id, string mapName, double wCm, double hCm)
    {
        MapAssets.Areas.Clear();
        MapAssets.NameToId.Clear();
        MapAssets.AddArea(id, wCm, hCm);
        GameState.CurrentLevelId = id;
        GameState.CurrentMapName = mapName;
    }

    public static void Run()
    {
        Console.WriteLine("# BEFORE/CLOSE same-input behavior snapshot; only defaults, no forcing");
        World();
        WorldEntityScanner.FreshEnemies = new List<AActor> { Enemy("E59.5", 59.5), Enemy("E60", 60), Enemy("E60.5", 60.5), Enemy("E100", 100) };
        var en = EnvironmentScanner.ScanEnemies();
        Console.WriteLine("enemy.radiusM=" + F(EnvironmentScanner.EnemyScanRadius));
        Console.WriteLine("enemy.selected=" + Names(en));

        World();
        WorldEntityScanner.InteractableActors = new List<AActor> { Interact("I99.5", 99.5), Interact("I100", 100), Interact("I100.5", 100.5), Interact("I150", 150) };
        var it = EnvironmentScanner.ScanInteractables();
        Console.WriteLine("interact.radiusM=" + F(EnvironmentScanner.ScanRadius));
        Console.WriteLine("interact.selected=" + Names(it));

        World();
        Map(40, "常规图", 120000, 160000);
        Console.WriteLine("building.regular.autoM=" + F(EnvironmentScanner.BuildingScanRadius));
        InteractTracker.Interactables = new()
        {
            (Building("B139.5", 139.5, EInteractType.RebirthPoint), EInteractType.RebirthPoint),
            (Building("B140", 140, EInteractType.MeditationPoint), EInteractType.MeditationPoint),
            (Building("B140.5", 140.5, EInteractType.RebirthPoint), EInteractType.RebirthPoint),
        };
        WorldEntityScanner.LandmarkActors = new();
        Console.WriteLine("building.regular.selected=" + string.Join(",", EnvironmentScanner.ScanBuildings().Select(t => t.Actor!.Name)));

        Map(50, "大图", 480000, 640000);
        Console.WriteLine("building.large.autoM=" + F(EnvironmentScanner.BuildingScanRadius));

        // 同输入换到读不到的图：基线旧缓存不清会把上张400带过来；收尾应显式150。
        MapAssets.Areas.Clear();
        MapAssets.NameToId.Clear();
        GameState.CurrentLevelId = 60;
        GameState.CurrentMapName = "缺图";
        Console.WriteLine("building.afterMissingMap.autoM=" + F(EnvironmentScanner.BuildingScanRadius));

        // 同图判定：成功解析边界，3500米超过旧3km兜底但在4200米边界内；两版应同为True。
        World();
        Map(70, "边界图", 800000, 800000);
        bool inside = MapBoundsProvider.IsSameMap(new FVector(350000, 0, 0), "", false);
        bool outside = MapBoundsProvider.IsSameMap(new FVector(450000, 0, 0), "", false);
        Console.WriteLine("sameMap.inside3500m=" + inside);
        Console.WriteLine("sameMap.outside4500m=" + outside);
    }
}
