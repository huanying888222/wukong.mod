using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.A11y;
using WkAccess.BM;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;

namespace WkAccess.BossDistanceCheck;

internal static partial class Program
{
#if !BEFORE
    static void CombatTests()
    {
        Case("C01", "真实 CombatTracker.Poll Boss 分支：整句改为身体三维3米，其余不变", () =>
        {
            ResetCombat(); SetPlayer();
            var boss = NewBoss("巨灵", new FVector(12000, 0, 0), hpPercent: 50f); Near(boss.Mesh!, 275, 0, 0);
            WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
            var r = RunCombatPoll();
            Need("C01a", r.text == "巨灵，50%，前方，3米" && r.announced.Count == 1, $"实际=[{r.text}] announcements={r.announced.Count}");
            Need("C01b", boss.Mesh!.ContactCalls == 1 && boss.BoundsCalls == 1 && boss.Parts!.GetAllCalls == 0, $"contact={boss.Mesh.ContactCalls} bounds={boss.BoundsCalls} parts={boss.Parts.GetAllCalls}");
            Need("C01c", !Sim.Snapshot().Any(e => e.Kind == "log" && e.Result == "Warning"), "不应靠顶层 catch 吞错；无 Warning 日志");
        });

        Case("C02", "CombatTracker 高差与方位照旧：三维身体5米+原中心上方约50米，顺序不变", () =>
        {
            ResetCombat(); SetPlayer();
            var boss = NewBoss("巨灵", new FVector(12000, 0, 5000), hpPercent: 50f); Near(boss.Mesh!, 275, 0, 400);
            WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
            string text = RunCombatPoll().text;
            Need("C02", text == "巨灵，50%，前方，5米，目标在你正上方约50米", $"实际=[{text}]");
        });

        Case("C03", "CombatTracker 普通体型 Boss 不估距，整句与几何副作用计数不变", () =>
        {
            ResetCombat(); SetPlayer();
            var boss = NewBoss("小头目", new FVector(12000, 0, 0), 180, 390, BtlShare.EBGUBloodBarType.EliteBar, 50f); Near(boss.Mesh!, 275, 0, 0);
            WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
            string text = RunCombatPoll().text;
            Need("C03", text == "小头目，50%，前方，120米" && boss.Mesh!.ContactCalls == 0 && boss.BoundsCalls == 1, $"实际=[{text}] contact={boss.Mesh!.ContactCalls} bounds={boss.BoundsCalls}（读一次尺寸确认不够大，不查网格）");
        });

        Case("C04", "普通小妖仍不能进 Boss 播报：巨型且近点无效，不发声不查几何", () =>
        {
            ResetCombat(); SetPlayer();
            var minion = Ordinary("小妖", new FVector(3000, 0, 0), 20000, 20000); Near(minion.Mesh!, 50, 0, 0);
            WorldEntityScanner.CachedEnemies = new List<AActor> { minion };
            var r = RunCombatPoll();
            Need("C04", r.announced.Count == 0 && minion.Mesh!.ContactCalls == 0 && minion.BoundsCalls == 0, $"announcements={r.announced.Count} contact={minion.Mesh!.ContactCalls} bounds={minion.BoundsCalls}");
        });

        Case("C05", "正在打的普通小妖与场上大型 Boss 不同：绝不借 Boss 身体、不改普通小妖", () =>
        {
            ResetCombat(); SetPlayer();
            var boss = NewBoss("巨灵", new FVector(12000, 0, 0), hpPercent: 50f); Near(boss.Mesh!, 100, 0, 0);
            var minion = Ordinary("小妖", new FVector(3000, 0, 0), 600, 600); Near(minion.Mesh!, 50, 0, 0);
            WorldEntityScanner.CachedEnemies = new List<AActor> { boss, minion };
            var r = RunCombatPoll(true, minion);
            Need("C05a", r.text == "小妖，80%，前方，30米" && r.announced.Count == 1, $"实际=[{r.text}]");
            Need("C05b", minion.Mesh!.ContactCalls == 0 && minion.BoundsCalls == 0 && boss.Mesh!.ContactCalls == 0 && boss.BoundsCalls == 0, $"minion contact={minion.Mesh.ContactCalls}/bounds={minion.BoundsCalls}; boss contact={boss.Mesh.ContactCalls}/bounds={boss.BoundsCalls}");
        });

        Case("C06", "正在打的大型 Boss 与追踪 Boss 不同：用命中者自己的身体，不借上一只", () =>
        {
            ResetCombat(); SetPlayer();
            var tracked = NewBoss("主妖王", new FVector(20000, 0, 0), hpPercent: 70f); Near(tracked.Mesh!, 500, 0, 0);
            var hitBoss = NewBoss("副妖王", new FVector(3000, 0, 0), hpPercent: 40f); Near(hitBoss.Mesh!, 380, 0, 0);
            WorldEntityScanner.CachedEnemies = new List<AActor> { tracked };
            var r = RunCombatPoll(true, hitBoss);
            Need("C06a", r.text == "副妖王，40%，前方，4米" && r.announced.Count == 1, $"实际=[{r.text}]");
            Need("C06b", hitBoss.Mesh!.ContactCalls == 1 && hitBoss.BoundsCalls == 1 && tracked.Mesh!.ContactCalls == 0 && tracked.BoundsCalls == 0, $"hit contact={hitBoss.Mesh.ContactCalls}; tracked contact={tracked.Mesh.ContactCalls}");
        });

        Case("C07", "只在真要开口时估算：忙音让路时完全不碰几何；空闲下来的下一跳才算", () =>
        {
            ResetCombat(); SetPlayer();
            var boss = NewBoss("巨灵", new FVector(12000, 0, 0), hpPercent: 50f); Near(boss.Mesh!, 275, 0, 0);
            WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
            PassiveSpeech.IsSpeaking = true;
            var quiet = RunCombatPoll();
            Need("C07a", quiet.announced.Count == 0 && boss.Mesh!.ContactCalls == 0 && boss.BoundsCalls == 0, $"让路时 announcements={quiet.announced.Count} contact={boss.Mesh!.ContactCalls} bounds={boss.BoundsCalls}");
            PassiveSpeech.IsSpeaking = false;
            var spoken = RunCombatPoll();
            Need("C07b", spoken.text == "巨灵，50%，前方，3米" && boss.Mesh.ContactCalls == 1 && boss.BoundsCalls == 1, $"空闲后=[{spoken.text}] contact={boss.Mesh.ContactCalls}");
        });

        Case("C08", "菜单/输入页让路时不估距，也不新增朗读", () =>
        {
            ResetCombat(); SetPlayer();
            var boss = NewBoss("巨灵", new FVector(12000, 0, 0), hpPercent: 50f); Near(boss.Mesh!, 275, 0, 0);
            WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
            GameState.VisiblePages = new HashSet<int> { 33 };
            var blocked = RunCombatPoll();
            Need("C08a", blocked.announced.Count == 0 && boss.Mesh!.ContactCalls == 0 && boss.BoundsCalls == 0, $"菜单时 announcements={blocked.announced.Count} contact={boss.Mesh!.ContactCalls} bounds={boss.BoundsCalls}");
            GameState.VisiblePages.Clear();
            var spoken = RunCombatPoll();
            Need("C08b", spoken.text == "巨灵，50%，前方，3米" && boss.Mesh.ContactCalls == 1, $"关页后=[{spoken.text}] contact={boss.Mesh.ContactCalls}");
        });

        Case("C09", "几何失败/抛异常：CombatTracker 仍发原句一次，无 Warning、无额外朗读", () =>
        {
            ResetCombat(); SetPlayer();
            var boss = NewBoss("异常巨灵", new FVector(12000, 0, 0), hpPercent: 50f); boss.Mesh = null;
            WorldEntityScanner.CachedEnemies = new List<AActor> { boss };
            var r1 = RunCombatPoll();
            Need("C09a", r1.text == "异常巨灵，50%，前方，120米" && r1.announced.Count == 1, $"无网格=[{r1.text}] announcements={r1.announced.Count}");
            ResetCombat(); SetPlayer();
            var boss2 = NewBoss("抛错巨灵", new FVector(12000, 0, 0), hpPercent: 50f); Near(boss2.Mesh!, 275, 0, 0); boss2.Mesh!.ThrowOnContact = true;
            WorldEntityScanner.CachedEnemies = new List<AActor> { boss2 };
            var r2 = RunCombatPoll();
            Need("C09b", r2.text == "抛错巨灵，50%，前方，120米" && r2.announced.Count == 1 && boss2.Mesh.ContactCalls == 1, $"异常=[{r2.text}] announcements={r2.announced.Count} contact={boss2.Mesh.ContactCalls}");
            Need("C09c", !Sim.Snapshot().Any(e => e.Kind == "log" && e.Result == "Warning"), "异常在 BossDistance 内处理，不应出现 CombatTracker 顶层轮询异常日志");
        });

        Case("C10", "连续 Poll 不缓存旧距离：3→12→几何缺失回120；同名换目标用新身体", () =>
        {
            ResetCombat(); SetPlayer();
            var a = NewBoss("巨灵", new FVector(12000, 0, 0), hpPercent: 50f); Near(a.Mesh!, 275, 0, 0);
            WorldEntityScanner.CachedEnemies = new List<AActor> { a };
            string t1 = RunCombatPoll().text;
            a.Mesh!.ContactPoint = new FVector(1175, 0, 0);
            string t2 = RunCombatPoll().text;
            a.Mesh.ContactResult = false;
            string t3 = RunCombatPoll().text;
            Need("C10a", t1 == "巨灵，50%，前方，3米" && t2 == "巨灵，50%，前方，12米" && t3 == "巨灵，50%，前方，120米", $"连续三跳=[{t1}] → [{t2}] → [{t3}]");
            Need("C10b", a.Mesh.ContactCalls == 3, $"每跳现算 contact={a.Mesh.ContactCalls}");

            ResetCombat(); SetPlayer();
            var sameA = NewBoss("同名巨灵", new FVector(12000, 0, 0), hpPercent: 50f); Near(sameA.Mesh!, 275, 0, 0);
            var sameB = NewBoss("同名巨灵", new FVector(13000, 0, 0), hpPercent: 50f); Near(sameB.Mesh!, 1175, 0, 0);
            WorldEntityScanner.CachedEnemies = new List<AActor> { sameA };
            string s1 = RunCombatPoll().text;
            WorldEntityScanner.CachedEnemies = new List<AActor> { sameB };
            string s2 = RunCombatPoll().text;
            Need("C10c", s1 == "同名巨灵，50%，前方，3米" && s2 == "同名巨灵，50%，前方，12米", $"同名切目标=[{s1}] → [{s2}]");
            Need("C10d", sameA.Mesh!.ContactCalls == 1 && sameB.Mesh!.ContactCalls == 1, $"各查自己一次 A={sameA.Mesh.ContactCalls} B={sameB.Mesh.ContactCalls}");
        });

        Case("C11", "卸载/停用再重启：停用后不估距不播；旧目标销毁不能复活它的身体；新目标重新算", () =>
        {
            ResetCombat(); SetPlayer();
            var old = NewBoss("同名巨灵", new FVector(12000, 0, 0), hpPercent: 50f); Near(old.Mesh!, 275, 0, 0);
            WorldEntityScanner.CachedEnemies = new List<AActor> { old };
            string first = RunCombatPoll().text;
            CombatTracker.Stop();
            string stopped = RunCombatPoll().text;
            Need("C11a", first == "同名巨灵，50%，前方，3米" && stopped.StartsWith("<announce-count=0") && old.Mesh!.ContactCalls == 1, $"停前=[{first}] 停后={stopped} contact={old.Mesh.ContactCalls}");
            CombatTracker.SetEnabled(true);
            old.IsDestroyed = true;
            string oldGone = RunCombatPoll().text;
            Need("C11b", oldGone.StartsWith("<announce-count=0") && old.Mesh.ContactCalls == 1, $"旧对象已销毁不再播/不再信旧身体: {oldGone}");
            var fresh = NewBoss("同名巨灵", new FVector(12000, 0, 0), hpPercent: 50f); Near(fresh.Mesh!, 800, 0, 0);
            WorldEntityScanner.CachedEnemies = new List<AActor> { fresh };
            string restarted = RunCombatPoll().text;
            Need("C11c", restarted == "同名巨灵，50%，前方，8米" && fresh.Mesh!.ContactCalls == 1 && old.Mesh.ContactCalls == 1, $"重启新目标=[{restarted}] freshContact={fresh.Mesh.ContactCalls}");
        });
    }
#endif
}
