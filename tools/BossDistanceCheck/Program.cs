using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;
using WkAccess.BM;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;

namespace WkAccess.BossDistanceCheck;

internal static partial class Program
{
    static readonly List<string> Passed = new();
    static readonly List<string> Failed = new();
    static readonly List<string> CaseDetails = new();
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static readonly string[] Probes =
    {
        "csharp/WkAccess/BM/Battle/BossDistance.cs",
        "csharp/WkAccess/A11yMod/EnvironmentScanSpeaker.cs",
        "csharp/WkAccess/BM/Battle/CombatTracker.cs",
        "csharp/WkAccess/BM/Navigation/NavMenu.cs",
    };

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string? outArg = null;
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--out") outArg = args[i + 1];
        string report = outArg ?? Path.Combine("reports", "report.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report))!);
        var sb = new StringBuilder();
        sb.AppendLine($"BossDistanceCheck phase={SourceInfo.Phase}");
        sb.AppendLine("离线替身：不加载游戏 DLL、不读真实设备、不启动游戏、不部署。");
        try
        {
#if BEFORE
            sb.AppendLine("模式：Before（工具内保存的开工原件快照；只跑同一组行为对照，不给改动后的断言背书）");
            foreach (var row in ComparisonRows()) sb.AppendLine(row);
            sb.AppendLine("BEFORE_ROWS=" + ComparisonRows().Count.ToString(Inv));
#else
            sb.AppendLine("模式：After（链接本副本正式生产源码；含几何算法、三个真实播报入口、无副作用、生命周期、来源与对照断言）");
            SourceChecks(sb);
            GeometryTests();
            ScanTests();
            CombatTests();
            NavTests();
            sb.AppendLine();
            sb.AppendLine("===== 同输入行为对照（After 行；Before 行见 before-behavior.txt，run.ps1 合并） =====");
            foreach (var row in ComparisonRows()) sb.AppendLine(row);
            sb.AppendLine();
            sb.AppendLine("===== 断言明细 =====");
            foreach (var d in CaseDetails) sb.AppendLine(d);
            sb.AppendLine();
            sb.AppendLine($"RESULT pass={Passed.Count} fail={Failed.Count}");
            foreach (var p in Passed) sb.AppendLine("PASS " + p);
            foreach (var f in Failed) sb.AppendLine("FAIL " + f);
#endif
        }
        catch (Exception ex)
        {
            Failed.Add("PROGRAM-CRASH " + ex.GetType().Name + ": " + ex.Message);
            sb.AppendLine("PROGRAM-CRASH " + ex);
        }
        string full = Path.GetFullPath(report);
        sb.AppendLine("REPORT=" + full);
        File.WriteAllText(full, sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"phase={SourceInfo.Phase} pass={Passed.Count} fail={Failed.Count} report={full}");
        foreach (var f in Failed) Console.WriteLine("FAIL " + f);
#if BEFORE
        return 0;
#else
        return Failed.Count == 0 && Passed.Count > 0 ? 0 : 1;
#endif
    }

    static void Need(string id, bool ok, string detail)
    {
        string line = id + " " + detail;
        if (ok) Passed.Add(line); else Failed.Add(line);
        CaseDetails.Add((ok ? "PASS " : "FAIL ") + line);
    }

    static void Info(string text)
    {
        CaseDetails.Add("INFO " + text);
    }

    static void Case(string id, string title, Action body)
    {
        try
        {
            body();
            CaseDetails.Add("DONE " + id + " " + title);
        }
        catch (Exception ex)
        {
            Failed.Add(id + " EXCEPTION " + ex.GetType().Name + ": " + ex.Message);
            CaseDetails.Add("FAIL " + id + " EXCEPTION " + ex);
        }
    }

    static string F(double n) => n.ToString("R", Inv);

    static string TextOf(Ev e) => e.Text.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");

    static void ResetCommon()
    {
        Sim.ResetAll();
        A11yTolk.ResetForTest();
        FThreading.ResetForTest();
        PassiveSpeech.IsSpeaking = false;
        PassiveSpeech.IsStopped = false;
        WkUtils.ThrowOnGetControlledPawn = false;
        WkUtils.ControlledPawn = null;
        WkUtils.Calls = 0;
        GameState.IsInGame = true;
        GameState.IsTutorialMap = false;
        GameState.VisiblePages = new HashSet<int>();
    }

    static APawn SetPlayer(double x = 0, double y = 0, double z = 0)
    {
        var p = new APawn { Position = new FVector((float)x, (float)y, (float)z), DebugName = "玩家" };
        WkUtils.ControlledPawn = p;
        return p;
    }

    static void ResetScan()
    {
        ResetCommon();
        EnvironmentScanSpeaker.Stop();
        EnvironmentScanSpeaker.SetAlive();
        EnvironmentScanner.ResetForTest();
        SpatialBeep.ResetForTest();
        GameFrameTick.ResetForTest();
    }

    static void ResetCombat()
    {
        ResetCommon();
        CombatTracker.Stop();
        CombatTracker.SetCgMuted(false);
        CombatTracker.SetEnabled(true);
        WorldEntityScanner.ResetForTest();
        GameState.IsInGame = true;
        CombatGate.IsActive = true;
    }

    static void ResetNav()
    {
        ResetCommon();
        EnvironmentScanner.ResetForTest();
        SpatialBeep.ResetForTest();
        GameFrameTick.ResetForTest();
        NavProbeState.Reset();
        NavMenu.CurrentMode = NavMenu.Mode.Idle;
    }

    static BGUCharacterCS NewBoss(string name, FVector centre, float extentXY = 20000f, float extentZ = 20000f,
        BtlShare.EBGUBloodBarType bar = BtlShare.EBGUBloodBarType.BossBar, float hpPercent = 50f, bool dead = false,
        string? partKey = null)
    {
        var b = new BGUCharacterCS
        {
            DebugName = name,
            Position = centre,
            BoundsOrigin = centre,
            BoundsExtent = new FVector(extentXY, extentXY, extentZ),
            ResId = 7001,
            DebugInBattle = true,
        };
        b.DebugBar = new BUC_UnitBarInfoData
        {
            BarType = bar,
            BloodBarPercent = hpPercent / 100f,
            PlayerInBossBattle = bar == BtlShare.EBGUBloodBarType.None || bar == BtlShare.EBGUBloodBarType.BossBar,
            IsInBattle = true,
            IsDead = dead,
        };
        b.Mesh = new USkeletalMeshComponent { Owner = b };
        b.Parts = new BUC_PartMgrData();
        return b;
    }

    static BGUCharacterCS Ordinary(string name, FVector centre, float extentXY = 80f, float extentZ = 180f)
    {
        var b = NewBoss(name, centre, extentXY, extentZ, BtlShare.EBGUBloodBarType.EnemyBar, 80f);
        b.DebugBar!.PlayerInBossBattle = false;
        b.ResId = 1001;
        return b;
    }

    static void Near(USkeletalMeshComponent mesh, float x, float y, float z, string bone = "body", float reportedCm = 0f)
    {
        mesh.ContactResult = true;
        mesh.ContactPoint = new FVector(x, y, z);
        mesh.ContactBone = new FName(bone);
        mesh.ContactReportedDistance = reportedCm;
    }

    static ScanKind KindOf(string k) => k switch { "Enemy" => ScanKind.Enemy, "Building" => ScanKind.Building, _ => ScanKind.Interact };

    // 走真实 EnvironmentScanSpeaker.OnEnemyScanKey/... → ScanOnce → SpeakTarget → FormatAliveTarget/Tolk。
    static string RunScan(string kindName, ScanTarget target, FVector? playerPos = null, bool fireFollow = true, Action? beforeTrigger = null)
    {
        ResetScan();
        SetPlayer(playerPos?.X ?? 0, playerPos?.Y ?? 0, playerPos?.Z ?? 0);
        beforeTrigger?.Invoke();
        var kind = KindOf(kindName);
        if (kind == ScanKind.Enemy) { EnvironmentScanner.EnemyResult = new() { target }; EnvironmentScanner.NextEnemy = target; EnvironmentScanSpeaker.OnEnemyScanKey(true); }
        else if (kind == ScanKind.Building) { EnvironmentScanner.BuildingResult = new() { target }; EnvironmentScanner.NextBuilding = target; EnvironmentScanSpeaker.OnBuildingScanKey(true); }
        else { EnvironmentScanner.InteractResult = new() { target }; EnvironmentScanner.NextInteract = target; EnvironmentScanSpeaker.OnInteractScanKey(true); }
        if (fireFollow && GameFrameTick.Windows.Count > 0) GameFrameTick.FireAll();
        if (!Sim.WaitFor(() => Sim.Snapshot().Any(e => e.Kind == "tolk-receive"), 3000))
            throw new TimeoutException("扫描播报等待超时（300ms 延时 + 游戏线程泵）");
        var all = Sim.Snapshot().Where(e => e.Kind == "tolk-receive").ToList();
        return all.Count == 1 ? all[0].Text : "<tolk-count=" + all.Count + ">";
    }

    static ScanTarget TargetFor(BGUCharacterCS actor, double distance, double az = 0, float hp = 80f, string? name = null)
        => new ScanTarget { Name = name ?? actor.DebugName, Azimuth = az, Distance = distance, Position = actor.Position, HealthPercent = hp, Actor = actor };

    static (string text, List<string> announced, Exception? pollError) RunCombatPoll(bool noteHitFirst = false, AActor? hitTarget = null, float hitDamage = 10f)
    {
        var announced = new List<string>();
        Action<string> handler = t => announced.Add(t);
        CombatTracker.OnAnnounce += handler;
        try
        {
            if (noteHitFirst && hitTarget != null) CombatTracker.NotePlayerHit(hitTarget, hitDamage);
            CombatTracker.Poll();
        }
        finally { CombatTracker.OnAnnounce -= handler; }
        return (announced.Count == 1 ? announced[0] : "<announce-count=" + announced.Count + ">", announced, null);
    }

    static (string text, int tolkCount, Exception? error) RunNavSpeak(AActor? actor, FVector coords, string name = "巨灵", double azimuth = 0)
    {
        NavProbeState.AzimuthDegrees = azimuth;
        var p = new NavMenu.NavPoint { Name = name, X = coords.X, Y = coords.Y, Z = coords.Z, Actor = actor };
        int before = TolkCount();
        try { NavMenu.ProbeSpeak(p); }
        catch (Exception ex) { return ("<exception:" + ex.GetType().Name + ">", 0, ex); }
        // 同步出口可以是“目标已消失/无法获取玩家位置”；普通路径是 300ms 延时 + 游戏线程泵。
        if (TolkCount() == before && !Sim.WaitFor(() => TolkCount() > before, 3000))
            return ("<timeout>", 0, null);
        var all = Sim.Snapshot().Where(e => e.Kind == "tolk-receive").ToList();
        return (all.Count == before + 1 ? all[all.Count - 1].Text : "<tolk-count=" + all.Count + ">", all.Count - before, null);
    }

    static int TolkCount() => Sim.Snapshot().Count(e => e.Kind == "tolk-receive");
    static int BeepCount() => Sim.Snapshot().Count(e => e.Kind == "nav-beep");

    // 供 Before 和 After 两个独立可执行文件跑完全相同的输入；输出只描述可观察行为，不参与算法。
    static List<string> ComparisonRows()
    {
        var rows = new List<string>();
        void Row(string id, string label, string observation) => rows.Add("COMPARE|" + id + "|" + SourceInfo.Phase + "|" + label + "|" + observation);

        // S1：大型 Boss，中心 120m、物理资产最近点 2.75m；还检查音频参数是否仍用原 t.Distance。
        var s1 = NewBoss("巨灵", new FVector(12000, 0, 0), 20000, 20000, BtlShare.EBGUBloodBarType.BossBar, 80f);
        Near(s1.Mesh!, 275, 0, 0);
        var s1t = TargetFor(s1, 120, 0, 80);
        string s1text = RunScan("Enemy", s1t);
        Row("S01", "scan-large-boss-center120-body2.75", $"text=[{s1text}];scan=[{SpatialBeep.LastScanKind},{F(SpatialBeep.LastScanAzimuth)},{F(SpatialBeep.LastScanDistance)}];follow=[{F(SpatialBeep.LastUpdateDistance)}];formatDist={EnvironmentScanner.FormatDistances.LastOrDefault()};contactCalls={s1.Mesh.ContactCalls};t.Distance={F(s1t.Distance)};t.Pos={s1t.Position}");

        // S2：同样“巨”和近点，但明确是普通小妖 EnemyBar，必须两版都不改。
        var s2 = Ordinary("小妖", new FVector(12000, 0, 0), 3000, 5000);
        Near(s2.Mesh!, 275, 0, 0);
        var s2t = TargetFor(s2, 120, 0, 80);
        string s2text = RunScan("Enemy", s2t);
        Row("S02", "scan-ordinary-huge-enemy", $"text=[{s2text}];formatDist={EnvironmentScanner.FormatDistances.LastOrDefault()};contactCalls={s2.Mesh.ContactCalls}");

        // C2：自动战斗追踪 Boss 分支（同一组 120m 中心 / 2.75m 身体）。
        ResetCombat(); SetPlayer();
        var c1 = NewBoss("巨灵", new FVector(12000, 0, 0), 20000, 20000, BtlShare.EBGUBloodBarType.BossBar, 50f);
        Near(c1.Mesh!, 275, 0, 0);
        WorldEntityScanner.CachedEnemies = new List<AActor> { c1 };
        string c1text = RunCombatPoll().text;
        Row("C01", "combat-large-boss-center120-body2.75", $"text=[{c1text}];contactCalls={c1.Mesh!.ContactCalls};boundsCalls={c1.BoundsCalls}");

        // C3：正在打普通小妖，而场上有另一个大型 Boss；不能把 Boss 身体借给小妖。
        ResetCombat(); SetPlayer();
        var cBoss = NewBoss("巨灵", new FVector(12000, 0, 0), 20000, 20000, BtlShare.EBGUBloodBarType.BossBar, 50f);
        Near(cBoss.Mesh!, 100, 0, 0);
        var cMinion = Ordinary("小妖", new FVector(3000, 0, 0), 600, 600);
        Near(cMinion.Mesh!, 50, 0, 0);
        WorldEntityScanner.CachedEnemies = new List<AActor> { cBoss, cMinion };
        string c2text = RunCombatPoll(true, cMinion).text;
        Row("C02", "combat-hit-normal-while-large-boss-exists", $"text=[{c2text}];minionContact={cMinion.Mesh!.ContactCalls};bossContact={cBoss.Mesh.ContactCalls}");

        // C4：普通体型 Boss（extent<400）必须原 120m。
        ResetCombat(); SetPlayer();
        var cSmall = NewBoss("小体型头目", new FVector(12000, 0, 0), 180, 390, BtlShare.EBGUBloodBarType.EliteBar, 50f);
        Near(cSmall.Mesh!, 275, 0, 0);
        WorldEntityScanner.CachedEnemies = new List<AActor> { cSmall };
        string c3text = RunCombatPoll().text;
        Row("C03", "combat-normal-size-boss", $"text=[{c3text}];contactCalls={cSmall.Mesh!.ContactCalls}");

        // C5：高差原文和方位不变；几何数字用三维接触距离。
        ResetCombat(); SetPlayer();
        var cHigh = NewBoss("巨灵", new FVector(12000, 0, 5000), 20000, 20000, BtlShare.EBGUBloodBarType.BossBar, 50f);
        Near(cHigh.Mesh!, 275, 0, 400);
        WorldEntityScanner.CachedEnemies = new List<AActor> { cHigh };
        string cHighText = RunCombatPoll().text;
        Row("C04", "combat-high-difference", $"text=[{cHighText}];contactCalls={cHigh.Mesh!.ContactCalls}");

        // N1：导航键报活体大型 Boss；原中心 80m（<100 会响近距雷达），身体 2.75m。叮声必须原参数、正文才换。
        ResetNav(); SetPlayer(); NavProbeState.Reset(); NavProbeState.AzimuthDegrees = 40;
        var n1 = NewBoss("巨灵", new FVector(8000, 0, 0), 20000, 20000, BtlShare.EBGUBloodBarType.BossBar, 80f);
        Near(n1.Mesh!, 275, 0, 0);
        var navPoint1 = new NavMenu.NavPoint { Name = n1.DebugName, X = 8000, Y = 0, Z = 0, Actor = n1 };
        NavMenu.ProbeSpeak(navPoint1);
        Sim.WaitFor(() => Sim.Snapshot().Any(e => e.Kind == "tolk-receive"), 3000);
        string n1text = Sim.Snapshot().LastOrDefault(e => e.Kind == "tolk-receive")?.Text ?? "<none>";
        Row("N01", "nav-large-boss-center80-body2.75-beep", $"text=[{n1text}];beep=[{NavProbeState.BeepCalls},{F(NavProbeState.LastBeepAzimuth)},{F(NavProbeState.LastBeepDistance)},{NavProbeState.LastBeepTarget}];radar=[{SpatialBeep.LastRadarDistance}];contactCalls={n1.Mesh.ContactCalls}");

        // N2：中心 120m、身体 2.75m。原中心 >=100 不响；不能因为改成身体距离就突然多一声。
        ResetNav(); SetPlayer(); NavProbeState.Reset(); NavProbeState.AzimuthDegrees = 40;
        var n2 = NewBoss("巨灵", new FVector(12000, 0, 0), 20000, 20000, BtlShare.EBGUBloodBarType.BossBar, 80f);
        Near(n2.Mesh!, 275, 0, 0);
        string n2text = RunNavSpeak(n2, n2.Position, n2.DebugName, 40).text;
        Row("N02", "nav-large-boss-center120-body2.75-no-beep", $"text=[{n2text}];beep=[{NavProbeState.BeepCalls},{SpatialBeep.PlayRadarCalls}];contactCalls={n2.Mesh.ContactCalls}");

        // N3：高差句仍由原中心 tz 算，改的只有距离数字。
        ResetNav(); SetPlayer(); NavProbeState.Reset(); NavProbeState.AzimuthDegrees = 0;
        var nHigh = NewBoss("巨灵", new FVector(12000, 0, 5000), 20000, 20000, BtlShare.EBGUBloodBarType.BossBar, 80f);
        Near(nHigh.Mesh!, 275, 0, 400);
        string nHighText = RunNavSpeak(nHigh, nHigh.Position, nHigh.DebugName, 0).text;
        Row("N03", "nav-high-difference", $"text=[{nHighText}];beep=[{NavProbeState.BeepCalls}];contactCalls={nHigh.Mesh!.ContactCalls}");

        // N4：普通体型 Boss，导航原样。
        ResetNav(); SetPlayer(); NavProbeState.Reset();
        var nSmall = NewBoss("普通体型", new FVector(8000, 0, 0), 180, 390, BtlShare.EBGUBloodBarType.EliteBar, 80f);
        Near(nSmall.Mesh!, 275, 0, 0);
        string nSmallText = RunNavSpeak(nSmall, nSmall.Position, nSmall.DebugName).text;
        Row("N04", "nav-normal-size-boss", $"text=[{nSmallText}];beep=[{NavProbeState.BeepCalls},{F(NavProbeState.LastBeepDistance)}];contactCalls={nSmall.Mesh!.ContactCalls}");

        // N5：无 Actor 的静态坐标（建筑/站点兜底路线）不走估距。
        ResetNav(); SetPlayer(); NavProbeState.Reset();
        string nStatic = RunNavSpeak(null, new FVector(8000, 0, 0), "土地庙").text;
        Row("N05", "nav-static-point-no-actor", $"text=[{nStatic}];beep=[{NavProbeState.BeepCalls},{F(NavProbeState.LastBeepDistance)}]");
        return rows;
    }

}
