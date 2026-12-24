using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using WkAccess.A11y;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;
using BtlShare;

namespace WkAccess.A11y;

public static partial class Program
{
    const string StdText = "灵虚子，50%，前方，12米";

    static void ResetFightAndEnter(bool inGame = true, bool gate = true, bool cg = false)
    {
        CombatTracker.Stop();
        CombatTracker.SetCgMuted(false);
        GameState.IsInGame = inGame;
        CombatGate.IsActive = gate;
        CombatTracker.SetEnabled(true);
        if (cg) CombatTracker.SetCgMuted(true);
    }

    static TestBoss StandardBoss(float x = 1200, float y = 0, float z = 0, float hp = 50f, string name = "灵虚子")
        => Boss(name, x, y, z, EBGUBloodBarType.BossBar, hp, flag: true);

    static void Case301()
    {
        UseTolk(); AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        var boss = StandardBoss();
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
        Input("依次验证未启用、剧情CG、未进游戏、战斗闸关闭、玩家无效、无Boss、目标销毁、脱战再进。");
        CombatTracker.SetEnabled(false); FirePoll();
        Need(WorldEntityScanner.CachedCalls == 0 && Scans == 0, "未启用时根本不应扫描");
        ResetFightAndEnter(cg: true); FirePoll();
        Need(WorldEntityScanner.CachedCalls == 0 && Scans == 0, "剧情CG静默时不应扫描");
        ResetFightAndEnter(inGame: false); FirePoll();
        Need(WorldEntityScanner.CachedCalls == 0 && !InFight, "未进游戏不应扫描并应清场");
        ResetFightAndEnter(gate: false); FirePoll();
        Need(WorldEntityScanner.CachedCalls == 0 && !InFight, "战斗闸关闭不应扫描");
        ResetFightAndEnter(); WkUtils.ControlledPawn = null; FirePoll();
        Need(WorldEntityScanner.CachedCalls == 0, "玩家为空不应扫描");
        ResetFightAndEnter(); var deadPawn = SetPlayer(); deadPawn.IsDestroyed = true; FirePoll();
        Need(WorldEntityScanner.CachedCalls == 0, "玩家销毁不应扫描");

        ResetFightAndEnter(); SetPlayer(); WorldEntityScanner.CachedEnemies = new List<AActor>(); WorldEntityScanner.FreshEnemies = new List<AActor>();
        FirePoll();
        Need(Scans == 1 && Spoken == 0 && InFight, "无有效Boss应扫描但不念");
        var deadBoss = StandardBoss(); deadBoss.IsDestroyed = true;
        WorldEntityScanner.CachedEnemies = new List<AActor> { deadBoss };
        FirePoll();
        Need(Scans == 2 && Spoken == 0, "目标销毁后不得播报");
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
        FirePoll();
        Need(Scans == 3 && Spoken == 1, "有效Boss应扫描并播报一次");
        CombatGate.IsActive = false; FirePoll();
        Need(!InFight && Scans == 0 && Spoken == 0, "脱战应清场并重置计数");
        CombatGate.IsActive = true; FirePoll();
        Expect("无效闸门阶段不扫描；无Boss/目标销毁会扫描但不说；脱战清场，再进重新扫描播报。");
        NeedDeliveries(StdText, StdText);
        NeedTolkReceives(StdText, StdText);
        NeedRouteDetails(("CombatTracker", StdText), ("CombatTracker", StdText));
        Need(Scans == 1 && Spoken == 1 && InFight, "重新进战后计数应重新起算");
    }

    static void Case302()
    {
        UseTolk(); AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        var bossFar = StandardBoss(1500, 0, 0, 60f, "金池长老");
        var bossNear = Boss("灵虚子", 1000, 1000, 0, EBGUBloodBarType.BossBar, 50f, flag: true);
        var eliteNear = Boss("幽魂", 200, 0, 0, EBGUBloodBarType.EliteBar, 90f, flag: true);
        var ambient = Boss("空单位", 50, 0, 0, EBGUBloodBarType.EliteBar, 100f, flag: true, resId: 1000);
        var deadBoss = StandardBoss(100, 0, 0, 0f, "尸体");
        var playerBar = Boss("玩家条", 100, 0, 0, EBGUBloodBarType.PlayerBar, 100f, flag: true);
        var enemyBar = Boss("小妖", 100, 0, 0, EBGUBloodBarType.EnemyBar, 100f, flag: true, resId: 1001);
        WorldEntityScanner.CachedEnemies = new List<AActor> { bossFar, bossNear, eliteNear, ambient, deadBoss, playerBar, enemyBar };
        Input("同档取最近；BossBar压EliteBar；暗条有旗才收；环境/玩家条/小妖/尸体/未交战头目跳过。");
        FirePoll();
        Need(BossName == "灵虚子" && Spoken == 1, "应选同档更近的BossBar");

        ResetFightAndEnter(); SetPlayer();
        var eliteNoBattle = Boss("未交战头目", 500, 0, 0, EBGUBloodBarType.EliteBar, 80f, flag: false, inBattle: false);
        var eliteInBattle = Boss("交战头目", 600, 0, 0, EBGUBloodBarType.EliteBar, 80f, flag: false, inBattle: true);
        var unlitNoFlag = Boss("未亮无旗", 100, 0, 0, EBGUBloodBarType.None, 0f, flag: false, inBattle: true);
        WorldEntityScanner.CachedEnemies = new List<AActor> { eliteNear, eliteNoBattle, unlitNoFlag, deadBoss, playerBar };
        FirePoll();
        Need(BossName == "幽魂", "应选带旗的EliteBar最近者");

        ResetFightAndEnter(); SetPlayer();
        WorldEntityScanner.CachedEnemies = new List<AActor> { unlitNoFlag, deadBoss, playerBar, eliteNoBattle };
        FirePoll();
        Need(Scans == 1 && Spoken == 0 && BossName == "", "暗条无旗、尸体、玩家条、未交战头目均应跳过");

        ResetFightAndEnter(); SetPlayer();
        var unlitWithFlag = Boss("未亮有旗", 100, 0, 0, EBGUBloodBarType.None, 0f, flag: true, inBattle: false);
        WorldEntityScanner.CachedEnemies = new List<AActor> { unlitWithFlag };
        FirePoll();
        ResetFightAndEnter(); SetPlayer();
        WorldEntityScanner.CachedEnemies = new List<AActor> { eliteNoBattle, eliteInBattle };
        FirePoll();
        Expect("同档最近、BossBar优先、暗条有旗收、无旗/环境/小妖/玩家条/尸体/未交战均跳过。");
        NeedDeliveries("灵虚子，50%，右前方，14米", "幽魂，90%，前方，2米", "未亮有旗，前方，1米", "交战头目，80%，前方，6米");
    }

    static void Case303()
    {
        UseTolk(); AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        var boss = StandardBoss(2000, 0, 0, 50f);
        var small = Boss("小妖", 100, 0, 0, EBGUBloodBarType.EnemyBar, 80f, flag: true, resId: 1001);
        WorldEntityScanner.CachedEnemies = new List<AActor> { small };
        CombatTracker.NotePlayerHit(small, 10f);
        Input("无Boss前提时小妖受击不得绕过；有Boss后按近期命中；覆盖1200ms多目标与4500ms保持/过期。");
        FirePoll();
        Need(Spoken == 0 && HitTicks == 0, "普通小怪受击不能绕过Boss前提");

        ResetFightAndEnter(); SetPlayer();
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss, small };
        CombatTracker.NotePlayerHit(small, 10f);
        FirePoll();
        Need(Spoken == 1 && HitTicks == 1 && BossName == "灵虚子", "有Boss前提时近期命中应优先");

        var a = Boss("阴阳鱼甲", 300, 0, 0, EBGUBloodBarType.EliteBar, 70f, flag: true);
        var b = Boss("阴阳鱼乙", 400, 0, 0, EBGUBloodBarType.EliteBar, 60f, flag: true);
        ResetFightAndEnter(); SetPlayer();
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss, a, b };
        CombatTracker.NotePlayerHit(a, 5f);
        CombatTracker.NotePlayerHit(a, 7f);
        Need(Math.Abs(HitDamage(a) - 12f) < 0.001f && HitTable().Count == 1, "1200ms内同目标伤害应累加");
        CombatTracker.NotePlayerHit(b, 100f);
        long now = Environment.TickCount;
        SetHitTime(a, now - 1100);
        SetHitTime(b, now - 1300);
        FirePoll();
        Need(HitName == "阴阳鱼甲", "1200ms窗口内目标应优先于窗口外高伤害目标");
        now = Environment.TickCount;
        SetHitTime(a, now - 1100);
        SetHitTime(b, now - 1100);
        FirePoll();
        Need(HitName == "阴阳鱼乙", "同一1200ms窗口内应取伤害更高者");

        ResetFightAndEnter(); SetPlayer();
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss, a };
        CombatTracker.NotePlayerHit(a, 10f);
        SetHitTime(a, Environment.TickCount - 4400);
        FirePoll();
        Need(HitName == "阴阳鱼甲", "4500ms内近期命中应保持");
        SetHitTime(a, Environment.TickCount - 4600);
        FirePoll();
        Need(HitName == "" && BossName == "灵虚子", "超过4500ms应清掉命中并回归Boss");

        ResetFightAndEnter(); SetPlayer();
        a.IsDestroyed = true;
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss, a };
        CombatTracker.NotePlayerHit(a, 10f);
        FirePoll();
        Need(HitTable().Count == 0 && HitName == "" && BossName == "灵虚子", "销毁的命目标应跳过并回Boss");
        Expect("小妖受击在无Boss前提时不念；有Boss时命中优先；伤害累加、1200/4500边界与过期回Boss符合原比较符。");
        Need(Of("tolk-receive").Count == 6, "应共有六次成功播报");
    }

    static void Case304()
    {
        UseTolk(); AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        var boss = StandardBoss(1200, 0, 299, 50f, "高度测试");
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
        Input("高差分别略低于/等于/高于3米，厘米换米；低于不提示，达到提示正上方/正下方。");
        FirePoll();
        ResetFightAndEnter(); SetPlayer(); boss.Position = new FVector(1200, 0, 300); FirePoll();
        ResetFightAndEnter(); SetPlayer(); boss.Position = new FVector(1200, 0, -301); FirePoll();
        ResetFightAndEnter(); SetPlayer(); boss.Position = new FVector(1200, 0, -299); FirePoll();
        Expect("2.99米无垂直提示；3.00米正上方约3米；-3.01米正下方约3米；-2.99米无提示。");
        NeedDeliveries(
            "高度测试，50%，前方，12米",
            "高度测试，50%，前方，12米，目标在你正上方约3米",
            "高度测试，50%，前方，12米，目标在你正下方约3米",
            "高度测试，50%，前方，12米");
    }

    static void Case305()
    {
        UseTolk(); AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        var boss = StandardBoss(1200, 0, 0, 50f);
        WorldEntityScanner.CachedEnemies = new List<AActor>();
        WorldEntityScanner.FreshEnemies = new List<AActor> { boss };
        SetField("_lastFreshScanMs", (long)Environment.TickCount - 1900);
        Snapshot($"补扫冷却边界：距上次补扫约1900ms（未满2000），距上次补扫约2100ms（已满2000）；精确比较符由源码检查核对。");
        Input("模拟3秒定时投递；缓存无Boss时补扫间隔2000ms边界；固定Boss血量/水平距离/方位与计数。");
        FirePoll();
        Need(FreshCalls == 0 && Spoken == 0 && Scans == 1, "未满2000ms不得补全量枚举");
        SetField("_lastFreshScanMs", (long)Environment.TickCount - 2100);
        FirePoll();
        Need(FreshCalls == 1 && Spoken == 1 && Scans == 2 && CachedCalls == 2, "满2000ms补扫后应找到并播报");
        WorldEntityScanner.CachedEnemies.Add(boss);
        boss.Position = new FVector(0, 1200, 0);
        boss.DebugBar!.BloodBarPercent = 0.75f;
        FirePoll();
        Expect("两次模拟投递均经FThreading游戏线程队列；2000ms边界正确；输出名称、血量、水平距离、方位与计数正确。");
        NeedDeliveries("灵虚子，50%，前方，12米", "灵虚子，75%，右方，12米");
        NeedTolkReceives("灵虚子，50%，前方，12米", "灵虚子，75%，右方，12米");
        NeedRouteDetails(("CombatTracker", "灵虚子，50%，前方，12米"), ("CombatTracker", "灵虚子，75%，右方，12米"));
        Need(Scans == 3 && Spoken == 2 && InFight, "扫描/播报计数不符");
        Need(Of("game-queued").Count >= 3 && Of("game-executed").Count >= 3, "模拟定时投递应经过游戏线程队列");
    }

    static void Case306()
    {
        UseTolk(); AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        var boss = StandardBoss(1200, 0, 0, 50f);
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
        Input("六种忙/闸原因依次跳过一拍：导航菜单、输入页、静音、读屏忙、估计忙、被动忙；每拍换位置，放行后只报当前位置。");
        FirePoll();
        int expectedSpoken = 1;
        var expected = new List<string> { StdText };

        void Step(string label, Action setBlocked, Action clearBlocked, float nextX, float nextHp)
        {
            setBlocked();
            boss.Position = new FVector(nextX, 0, 0);
            boss.DebugBar!.BloodBarPercent = nextHp / 100f;
            int beforeDeliver = DeliveryTexts().Length;
            int beforeRoutes = Of("combat-route").Count;
            FirePoll();
            Need(DeliveryTexts().Length == beforeDeliver && Spoken == expectedSpoken
                 && Of("combat-route").Count == beforeRoutes, label + " 该拍不得提交/播报");
            clearBlocked();
            FirePoll();
            expectedSpoken++;
            expected.Add($"灵虚子，{nextHp:F0}%，前方，{nextX / 100:F0}米");
            Need(Spoken == expectedSpoken, label + " 放行后应只播新位置一次");
        }

        Step("导航菜单", () => NavMenu.CurrentMode = NavMenu.Mode.Selecting, () => NavMenu.CurrentMode = NavMenu.Mode.Idle, 1300, 51f);
        Step("输入页", () => EnvironmentScanSpeaker.IsInputBlocked = true, () => EnvironmentScanSpeaker.IsInputBlocked = false, 1400, 52f);
        Step("设置静音", () => A11yTolk.Suppressed = true, () => A11yTolk.Suppressed = false, 1500, 53f);
        Step("读屏忙", () => A11yTolk.TolkSpeaking = true, () => A11yTolk.TolkSpeaking = false, 1600, 54f);
        Step("估计忙", () => A11yTolk.IsLikelySpeaking = true, () => A11yTolk.IsLikelySpeaking = false, 1700, 55f);
        Step("被动忙", () => SetPassiveBusy(true), () => SetPassiveBusy(false), 1800, 56f);

        Expect("六种拦截各零提交且不延迟重放；每次放行后只播当前位置一句，共七次。");
        NeedDeliveries(expected.ToArray());
        NeedTolkReceives(expected.ToArray());
        NeedRouteDetails(expected.Select(s => ("CombatTracker", s)).ToArray());
        Need(Spoken == 7, "最终播报计数应为7");
    }

    static void Case307()
    {
        UseTolk(); AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        var boss = StandardBoss();
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
        Input("提交之后才遇击败横幅：战斗追踪该拍照常提交，但被动出口被横幅占用，页面24收起后按原顺序补播。");
        BannerHold.SpeakBanner("已击败Boss");
        FirePoll();
        Need(Spoken == 1, "横幅占用不改变战斗追踪的提交与计数");
        Need(!Of("tolk-receive").Any(e => e.Text == StdText), "横幅占用期间战斗追踪不得提前出声");
        Need(Of("tolk-held").Any(e => e.Text == StdText), "战斗追踪文本应被横幅闸暂存");
        BannerHold.NotifyPageActive(EnPageID.Defeated, true);
        BannerHold.NotifyPageActive(EnPageID.Defeated, false);
        WaitFor(() => Of("tolk-receive").Count >= 2, 3500, "横幅放闸后补播战斗追踪");
        FThreading.PumpAll();
        Expect("提交计数不变；横幅先开口，放闸后战斗追踪原句按原通道补一次。");
        NeedTolkReceives("已击败Boss", StdText);
        NeedRouteDetails(("CombatTracker", StdText));
        Need(Of("tolk-hold-end").Count == 1, "应正常放闸一次");
    }

    static void Case308()
    {
        UseTolk(); AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        var boss = StandardBoss();
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
        Input("正式定时器回调先投递Poll再Stop：旧任务不得输出；重启后新一拍只播一次；设置关再开后旧投递作废、新一拍正常。");
        CombatTracker.TryInit();
        var token = TimerToken();
        Need(TimerObject() != null, "TryInit 应建立正式定时器");
        FireTimer(token);
        Need(FThreading.PendingCount == 1, "正式定时器回调应投递一份游戏线程任务");
        CombatTracker.Stop();
        FThreading.PumpAll();
        Need(Scans == 0 && Spoken == 0 && DeliveryTexts().Length == 0, "Stop后旧投递Poll不得执行扫描或播报");
        GameState.IsInGame = true; CombatGate.IsActive = true; CombatTracker.SetEnabled(true);
        CombatTracker.TryInit();
        var token2 = TimerToken();
        FireTimer(token2);
        Need(FThreading.PendingCount == 1, "重启后新表应投递一份任务");
        FThreading.PumpAll();
        Need(Scans == 1 && Spoken == 1, "重启后新一拍应正常扫描播报一次");
        FireTimer(token2);
        Need(FThreading.PendingCount == 1, "关闭前应有新一拍任务等待游戏线程");
        CombatTracker.SetEnabled(false); CombatTracker.SetEnabled(true);
        FThreading.PumpAll();
        Need(DeliveryTexts().Length == 1 && Scans == 0 && Spoken == 0,
            "关设置再开后，关闭前已投递的任务不得补报且本场记账应清零");
        FireTimer(token2);
        FThreading.PumpAll();
        Expect("正式定时器投递后Stop，旧任务静默；重启新表只播一次；设置关再开使关闭前投递作废，新一拍重新起算并正常。");
        NeedDeliveries(StdText, StdText);
        NeedRouteDetails(("CombatTracker", StdText), ("CombatTracker", StdText));
        Need(Scans == 1 && Spoken == 1, "重新启用后新场计数应为1");
    }

    static void Case309()
    {
        UseTolk(); AttachCombatObservers(withBystander: true);
        WireAll(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        var boss = StandardBoss();
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
        Input("迁移后Init执行两遍：事件/路由/送达只一次且旁听保留；DeInit两遍后旧事件仍发布但无模块处理；重接恢复。");
        FirePoll();
        NeedRouteDetails(("CombatTracker", StdText));
        NeedCombatEvents(StdText); NeedBystanderEvents(StdText);
        NeedDeliveries(StdText);
        UnwireAll(); UnwireAll();
        boss.Position = new FVector(1300, 0, 0);
        FirePoll();
        Need(Of("combat-event").Count == 2 && Of("combat-bystander").Count == 2, "退订后模块事件与旁听仍应收到");
        NeedRouteDetails(("CombatTracker", StdText));
        NeedDeliveries(StdText);
        WireAll();
        FirePoll();
        Expect("重复Init不叠加；DeInit两遍不抛错且先断模块输出；重接后下一拍恢复单次路由与送达。");
        NeedRouteDetails(("CombatTracker", StdText), ("CombatTracker", "灵虚子，50%，前方，13米"));
        NeedCombatEvents(StdText, "灵虚子，50%，前方，13米", "灵虚子，50%，前方，13米");
        NeedBystanderEvents(StdText, "灵虚子，50%，前方，13米", "灵虚子，50%，前方，13米");
        NeedDeliveries(StdText, "灵虚子，50%，前方，13米");
    }

    static void Case310()
    {
        UseTolk(); AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        var oldBoss = StandardBoss(1200, 0, 0, 50f, "灵虚子");
        WorldEntityScanner.CachedEnemies = new List<AActor> { oldBoss };
        Input("正式定时器先投递成功→Stop→重建新表并恢复开关→放行旧任务；旧任务须零扫描零播报，新表不同目标一次扫描一次提交。");
        CombatTracker.TryInit();
        var oldToken = TimerToken();
        FireTimer(oldToken);
        Need(FThreading.PendingCount == 1, "旧表应先投递一份游戏线程任务");
        CombatTracker.Stop();
        GameState.IsInGame = true; CombatGate.IsActive = true; CombatTracker.SetEnabled(true);
        CombatTracker.TryInit();
        var newBoss = StandardBoss(1000, 0, 0, 60f, "金池长老");
        WorldEntityScanner.CachedEnemies = new List<AActor> { newBoss };
        var newToken = TimerToken();
        int cachedBeforeOld = CachedCalls;
        FThreading.PumpAll();
        Need(Scans == 0 && Spoken == 0 && DeliveryTexts().Length == 0,
            "旧表已投递的任务在新表启用后仍须零扫描零播报");
        Need(CachedCalls == cachedBeforeOld && BossName == "", "旧任务不得扫描或改动新场缓存");

        FireTimer(newToken);
        Need(FThreading.PendingCount == 1, "新表应投递一份任务");
        FThreading.PumpAll();
        Expect("旧任务跨Stop/重建后彻底失效，零扫描零提交；新表只扫一次、提交一次并播报新目标。");
        Need(Scans == 1 && Spoken == 1, "新表应一次扫描一次提交");
        NeedDeliveries("金池长老，60%，前方，10米");
        NeedTolkReceives("金池长老，60%，前方，10米");
        NeedRouteDetails(("CombatTracker", "金池长老，60%，前方，10米"));
        NeedCombatEvents("金池长老，60%，前方，10米");
    }

    static void Case311()
    {
        UseTolk(); AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        WorldEntityScanner.CachedEnemies = new List<AActor>();
        Input("核对扫描/播报/命中计数；NotifyUnitKilled清Boss；死亡换目标；脱战清零。");
        FirePoll();
        Need(Scans == 1 && Spoken == 0 && HitTicks == 0 && InFight && BossName == "", "无Boss时只增扫描计数");
        var a = StandardBoss();
        WorldEntityScanner.CachedEnemies = new List<AActor> { a };
        FirePoll();
        Need(Scans == 2 && Spoken == 1 && BossName == "灵虚子", "找到Boss后播报计数+1");
        CombatTracker.NotePlayerHit(a, 10f);
        FirePoll();
        Need(Spoken == 2 && HitTicks == 1, "命中目标播报应同时增加spoken与hitTicks");
        CombatTracker.NotifyUnitKilled(a);
        Need(BossName == "", "NotifyUnitKilled应清当前Boss");
        a.IsDestroyed = true;
        var b = Boss("金池长老", 1000, 0, 0, EBGUBloodBarType.BossBar, 60f, flag: true);
        WorldEntityScanner.CachedEnemies = new List<AActor> { a, b };
        FirePoll();
        Need(BossName == "金池长老" && Spoken == 3 && HitTicks == 1, "换目标后应解析新名字，命中计数不增加");
        CombatGate.IsActive = false;
        FirePoll();
        Need(!InFight && Scans == 0 && Spoken == 0 && HitTicks == 0 && BossName == "" && HitTable().Count == 0, "脱战应清空本场计数与命中表");
        CombatGate.IsActive = true;
        FirePoll();
        Expect("统计点保留；击杀/换目标/脱战清零与重新进入均按原逻辑工作。");
        NeedDeliveries("灵虚子，50%，前方，12米", "灵虚子，50%，前方，12米", "金池长老，60%，前方，10米", "金池长老，60%，前方，10米");
        Need(Scans == 1 && Spoken == 1 && InFight, "重新进战计数应重新起算");
    }

    static void Case312()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        WorldEntityScanner.CachedEnemies = new List<AActor> { StandardBoss() };
        Input("直连可用：战斗追踪经SpeechRouter固定来源CombatTracker，PassiveSpeech直连Marked一次，Tolk零。");
        FirePoll();
        WaitPassiveIdle();
        Expect($"直连Marked一次且来源固定：{StdText}");
        NeedDeliveries(StdText);
        NeedDirectMarked(StdText);
        NeedTolkReceives();
        NeedRouteDetails(("CombatTracker", StdText));
        NeedCombatEvents(StdText);
        Need(Spoken == 1 && HitTicks == 0, "计数应为1且未命中");
    }

    static void Case313()
    {
        UseDirect();
        var gate = new ManualResetEventSlim(false);
        SetDirectHandler(t =>
        {
            if (t == StdText)
            {
                gate.Wait();
                return new DirectReply { Result = NvdaDirect.SpeakResult.NoMark };
            }
            if (t == "灵虚子，50%，前方，13米")
                return new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717 };
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        });
        AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        var boss = StandardBoss();
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
        Input("直连占用中玩家按键打断，当前句NoMark不强补；下一拍直连1717则当前句改Tolk补播。");
        FirePoll();
        WaitFor(() => Of("direct-enter").Any(e => e.Text == StdText), 3500, "首句直连开口");
        A11yTolk.Speak("玩家按键", interrupt: true);
        gate.Set(); WaitPassiveIdle();
        NeedDirectMarked();
        Need(Of("direct-result").Any(e => e.Text == StdText && e.Result == "NoMark"), "首句应以NoMark结束");
        boss.Position = new FVector(1300, 0, 0);
        FirePoll();
        WaitFor(() => Of("tolk-receive").Any(e => e.Text == "灵虚子，50%，前方，13米"), 3500, "1717后第二句Tolk补播");
        Expect("主动打断的旧句不强补；下一拍1717当前句由Tolk补播，不丢不乱序。");
        NeedTolkReceives("玩家按键", "灵虚子，50%，前方，13米");
        Need(Of("direct-result").Any(e => e.Text == "灵虚子，50%，前方，13米" && e.Result == "Failed" && e.Detail == "1717"), "第二句应记录1717失败");
        NeedRouteDetails(("CombatTracker", StdText), ("CombatTracker", "灵虚子，50%，前方，13米"));
        Need(Spoken == 2, "两次Poll均应计入播报提交");
    }

    static void Case314()
    {
        UseTolk(); AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        WorldEntityScanner.CachedEnemies = new List<AActor> { StandardBoss() };
        Input("310补充：捕获旧定时器回调入口→Stop→新表启动→才运行旧回调；旧回调零投递，新回调正常；重复TryInit不叠表。");
        CombatTracker.TryInit();
        var timer1 = TimerObject();
        CombatTracker.TryInit();
        CombatTracker.TryInit();
        Need(timer1 != null && ReferenceEquals(timer1, TimerObject()), "重复TryInit不得新建或叠加定时器");
        var oldToken = TimerToken();
        CombatTracker.Stop();
        CombatTracker.TryInit();
        CombatTracker.SetEnabled(true);
        var newToken = TimerToken();
        Need(!ReferenceEquals(oldToken, newToken), "新表应建立独立启动身份");

        FireTimer(oldToken);
        Need(FThreading.PendingCount == 0, "旧定时器回调即使在新表建立后运行也不得投递任务");
        Need(Scans == 0 && Spoken == 0 && DeliveryTexts().Length == 0, "旧定时器回调不得扫描或播报");
        FireTimer(newToken);
        Need(FThreading.PendingCount == 1, "新定时器回调应正常投递一份");
        FThreading.PumpAll();
        Expect("旧表回调只认旧启动身份，新表建立后运行也零投递；新表正常；重复TryInit仍只有同一张表。");
        NeedDeliveries(StdText);
        NeedTolkReceives(StdText);
        NeedRouteDetails(("CombatTracker", StdText));
        Need(Scans == 1 && Spoken == 1, "新表正常时应扫描提交各一次");
    }

    static void Case315()
    {
        UseTolk(); AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        var boss = StandardBoss(1200, 0, 0, 50f);
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
        Input("310补充：不停表只关设置再开，关闭前投递的任务失效；多次切换、重复TryInit与停止重建均不叠加，新一拍照常。");
        CombatTracker.TryInit();
        var token = TimerToken();
        FireTimer(token);
        Need(FThreading.PendingCount == 1, "关闭前应有一份已投递任务");
        CombatTracker.SetEnabled(false);
        CombatTracker.SetEnabled(true);
        FThreading.PumpAll();
        Need(Scans == 0 && Spoken == 0 && DeliveryTexts().Length == 0,
            "只关设置再开时，关闭前已投递任务不得执行扫描或播报");
        FireTimer(token);
        Need(FThreading.PendingCount == 1, "重新打开后的新一拍应照常投递");
        FThreading.PumpAll();
        Need(Scans == 1 && Spoken == 1, "重新打开后的新一拍应正常扫描提交");

        boss.Position = new FVector(1300, 0, 0);
        boss.DebugBar!.BloodBarPercent = 0.55f;
        var secondText = "灵虚子，55%，前方，13米";
        FireTimer(token);
        CombatTracker.SetEnabled(false);
        CombatTracker.SetEnabled(true);
        FThreading.PumpAll();
        Need(Scans == 0 && Spoken == 0, "再次切换后刚投递的旧任务仍须失效");
        FireTimer(token);
        FThreading.PumpAll();
        Need(Scans == 1 && Spoken == 1, "再次切换后的新一拍应正常");

        CombatTracker.Stop();
        CombatTracker.TryInit();
        CombatTracker.SetEnabled(true);
        FireTimer(token);
        Need(FThreading.PendingCount == 0, "停止重建后旧表身份不得再投递");
        boss.Position = new FVector(1400, 0, 0);
        boss.DebugBar!.BloodBarPercent = 0.60f;
        var newToken = TimerToken();
        FireTimer(newToken);
        FThreading.PumpAll();
        Expect("开关轮次使关闭前已投递任务失效；重新打开后的同一张表下一拍正常；重复切换、重复TryInit和停止重建均不叠加。");
        NeedDeliveries(StdText, secondText, "灵虚子，60%，前方，14米");
        NeedTolkReceives(StdText, secondText, "灵虚子，60%，前方，14米");
        NeedRouteDetails(("CombatTracker", StdText), ("CombatTracker", secondText), ("CombatTracker", "灵虚子，60%，前方，14米"));
        Need(Scans == 1 && Spoken == 1, "最终重建后的新一拍只应计数一次");
    }

    static void Case316()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachCombatObservers(); WireAll();
        ResetFightAndEnter(); SetPlayer();
        var boss = StandardBoss();
        var hitTarget = Boss("阴阳鱼甲", 300, 0, 0, EBGUBloodBarType.EliteBar, 70f, flag: true);
        WorldEntityScanner.CachedEnemies = new List<AActor> { boss, hitTarget };
        Input("310补充：游戏线程执行前撤销旧身份、投递前撤销旧身份；新表正常直连一次，核对扫描/提交/命中计数、事件、来源与Tolk零。");
        CombatTracker.TryInit();
        var tokenA = TimerToken();
        FireTimer(tokenA);
        Need(FThreading.PendingCount == 1, "执行前应有待执行任务");
        CombatTracker.Stop();
        FThreading.PumpAll();
        Need(Scans == 0 && Spoken == 0 && DeliveryTexts().Length == 0, "游戏线程执行前撤销身份后不得扫描或播报");

        CombatTracker.TryInit();
        CombatTracker.SetEnabled(true);
        var tokenB = TimerToken();
        FireTimer(tokenA);
        Need(FThreading.PendingCount == 0, "投递前旧身份失效后不得新增游戏线程任务");
        CombatTracker.NotePlayerHit(hitTarget, 10f);
        FireTimer(tokenB);
        Need(FThreading.PendingCount == 1, "新表应正常投递一份");
        FThreading.PumpAll();
        WaitPassiveIdle();
        var expected = "阴阳鱼甲，70%，前方，3米";
        Expect("投递前和执行前分别撤销旧身份均零扫描；新表只提交一次，直连 Marked 一次、Tolk 零，扫描/播报/命中计数各一，来源固定。");
        Need(Scans == 1 && Spoken == 1 && HitTicks == 1, "扫描/播报/命中计数应各为1");
        NeedDeliveries(expected);
        NeedDirectMarked(expected);
        NeedTolkReceives();
        NeedRouteDetails(("CombatTracker", expected));
        NeedCombatEvents(expected);
    }
}
