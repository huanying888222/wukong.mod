using System;
using System.Linq;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;
using WkAccess.BM.Navigation;

namespace WkAccess.BossDistanceCheck;

internal static partial class Program
{
#if !BEFORE
    static void ScanTests()
    {
        Case("S01", "真实 OnEnemyScanKey：整句/顺序/原字段/PlayScan/UpdateAzimuth 同看", () =>
        {
            ResetScan(); var player = SetPlayer();
            var b = NewBoss("巨灵", new FVector(12000, 0, 0)); Near(b.Mesh!, 275, 0, 0);
            var t = TargetFor(b, 120, 0, 80);
            var originalPos = t.Position; var originalActor = t.Actor;
            string text = RunScan("Enemy", t);
            Need("S01a", text == "巨灵，80%，前方，3米", $"实际整句=[{text}]");
            Need("S01b", TolkCount() == 1 && EnvironmentScanner.FormatCalls == 1 && EnvironmentScanner.AzimuthWordCalls == 1, $"tolk={TolkCount()} format={EnvironmentScanner.FormatCalls} dir={EnvironmentScanner.AzimuthWordCalls}");
            Need("S01c", SpatialBeep.PlayScanCalls == 1 && SpatialBeep.LastScanKind == ScanKind.Enemy && SpatialBeep.LastScanAzimuth == 0 && SpatialBeep.LastScanDistance == 120, $"PlayScan calls={SpatialBeep.PlayScanCalls} kind={SpatialBeep.LastScanKind} az={F(SpatialBeep.LastScanAzimuth)} dist={F(SpatialBeep.LastScanDistance)}");
            Need("S01d", SpatialBeep.UpdateAzimuthCalls == 1 && SpatialBeep.LastUpdateDistance == 120 && GameFrameTick.RegisterCalls == 1, $"Update calls={SpatialBeep.UpdateAzimuthCalls} dist={F(SpatialBeep.LastUpdateDistance)} register={GameFrameTick.RegisterCalls}");
            Need("S01e", t.Distance == 120 && t.Azimuth == 0 && t.HealthPercent == 80 && ReferenceEquals(t.Actor, originalActor) && t.Position.X == originalPos.X && t.Position.Y == originalPos.Y && t.Position.Z == originalPos.Z, "ScanTarget 只读：Distance/Azimuth/Health/Position/Actor 全未写回");
            Need("S01f", b.Mesh!.ContactCalls == 1 && b.LocationCalls == 1 && WkUtils.Calls == 2, $"根骨未遍历、估距只读一次目标；另一次是原有跟随窗方位重算：contact={b.Mesh.ContactCalls} targetLoc={b.LocationCalls} playerCalls={WkUtils.Calls}");
            Need("S01g", EnvironmentScanner.FormatDistances.LastOrDefault() == "2.75", $"实际传 Format 的米数={EnvironmentScanner.FormatDistances.LastOrDefault()}");
        });

        Case("S02", "扫描普通小妖：即使外观巨大且有近距离点，也不查几何不改整句", () =>
        {
            ResetScan(); SetPlayer();
            var b = Ordinary("小妖", new FVector(12000, 0, 0), 20000, 20000); Near(b.Mesh!, 275, 0, 0);
            var t = TargetFor(b, 120, 0, 80);
            string text = RunScan("Enemy", t);
            Need("S02a", text == "小妖，80%，前方，120米", $"实际=[{text}]");
            Need("S02b", b.Mesh!.ContactCalls == 0 && b.BoundsCalls == 0 && EnvironmentScanner.FormatDistances.LastOrDefault() == "120" && SpatialBeep.LastUpdateDistance == 120, $"contact={b.Mesh.ContactCalls} bounds={b.BoundsCalls} fmt={EnvironmentScanner.FormatDistances.LastOrDefault()}");
        });

        Case("S03", "扫描普通体型 Boss：extent 390 不够大，整句保持 120 米", () =>
        {
            ResetScan(); SetPlayer();
            var b = NewBoss("小头目", new FVector(12000, 0, 0), 180, 390, BtlShare.EBGUBloodBarType.EliteBar, 80f); Near(b.Mesh!, 275, 0, 0);
            string text = RunScan("Enemy", TargetFor(b, 120, 0, 80));
            Need("S03", text == "小头目，80%，前方，120米" && b.Mesh!.ContactCalls == 0, $"实际=[{text}] contact={b.Mesh!.ContactCalls}");
        });

        Case("S04", "建筑/交互物扫描即使错误挂着 Boss Actor 也不估距", () =>
        {
            foreach (var kind in new[] { "Interact", "Building" })
            {
                ResetScan(); SetPlayer();
                var b = NewBoss("巨灵", new FVector(12000, 0, 0)); Near(b.Mesh!, 275, 0, 0);
                string text = RunScan(kind, TargetFor(b, 120, 0, 80));
                Need("S04-" + kind, text.EndsWith("120米") && b.Mesh!.ContactCalls == 0 && b.BoundsCalls == 0, $"kind={kind} text=[{text}] contact={b.Mesh!.ContactCalls} bounds={b.BoundsCalls}");
            }
        });

        Case("S05", "扫描几何缺失/异常/玩家读取异常：回原距离，仍只出一句", () =>
        {
            ResetScan(); SetPlayer();
            var noMesh = NewBoss("无网格巨灵", new FVector(12000, 0, 0)); noMesh.Mesh = null;
            string a = RunScan("Enemy", TargetFor(noMesh, 120, 0, 80));
            Need("S05a", a == "无网格巨灵，80%，前方，120米" && TolkCount() == 1, $"实际=[{a}] tolk={TolkCount()}");

            ResetScan(); SetPlayer();
            var bad = NewBoss("异常巨灵", new FVector(12000, 0, 0)); Near(bad.Mesh!, 275, 0, 0); bad.Mesh!.ThrowOnContact = true;
            string b = RunScan("Enemy", TargetFor(bad, 120, 0, 80));
            Need("S05b", b == "异常巨灵，80%，前方，120米" && TolkCount() == 1 && bad.Mesh.ContactCalls == 1, $"实际=[{b}] contact={bad.Mesh.ContactCalls}");

            ResetScan();
            var badGiant = NewBoss("坏玩家巨灵", new FVector(12000, 0, 0)); Near(badGiant.Mesh!, 275, 0, 0);
            var t = TargetFor(badGiant, 120, 0, 80);
            string c = RunScan("Enemy", t, fireFollow: false, beforeTrigger: () => WkUtils.ThrowOnGetControlledPawn = true);
            Need("S05c", c == "坏玩家巨灵，80%，前方，120米" && TolkCount() == 1 && badGiant.Mesh.ContactCalls == 0 && t.Distance == 120, $"实际=[{c}] contact={badGiant.Mesh.ContactCalls}");
        });

        Case("S06", "PlayScan 不响时不登记跟随窗，但文字仍按需估算一次；不新增朗读", () =>
        {
            ResetScan(); SetPlayer();
            var b = NewBoss("巨灵", new FVector(12000, 0, 0)); Near(b.Mesh!, 275, 0, 0);
            var t = TargetFor(b, 120, 0, 80);
            string text = RunScan("Enemy", t, beforeTrigger: () => SpatialBeep.PlayScanResult = false);
            Need("S06a", text == "巨灵，80%，前方，3米" && TolkCount() == 1, $"实际=[{text}] tolk={TolkCount()}");
            Need("S06b", SpatialBeep.PlayScanCalls == 1 && SpatialBeep.UpdateAzimuthCalls == 0 && GameFrameTick.RegisterCalls == 0, $"play={SpatialBeep.PlayScanCalls} update={SpatialBeep.UpdateAzimuthCalls} register={GameFrameTick.RegisterCalls}");
            Need("S06c", badMeshCalls(b) && t.Distance == 120, $"contact={b.Mesh!.ContactCalls} t.Distance={F(t.Distance)}");
        });

        Case("S07", "扫描连续多轮：上一只的身体/最近值不带进下一只；Stop 后旧延时不出声", () =>
        {
            ResetScan(); SetPlayer();
            var a = NewBoss("同名", new FVector(12000, 0, 0)); Near(a.Mesh!, 275, 0, 0);
            var b = Ordinary("小妖", new FVector(3000, 0, 0));
            var c = NewBoss("同名", new FVector(12000, 0, 0)); Near(c.Mesh!, 800, 0, 0);
            void Trigger(ScanTarget t)
            {
                EnvironmentScanner.EnemyResult = new() { t }; EnvironmentScanner.NextEnemy = t;
                EnvironmentScanSpeaker.OnEnemyScanKey(true);
            }
            Trigger(TargetFor(a, 120, 0, 80));
            Sim.WaitFor(() => TolkCount() >= 1, 3000);
            Trigger(TargetFor(b, 30, 0, 80));
            Sim.WaitFor(() => TolkCount() >= 2, 3000);
            Trigger(TargetFor(c, 120, 0, 80));
            Sim.WaitFor(() => TolkCount() >= 3, 3000);
            var texts = Sim.Snapshot().Where(e => e.Kind == "tolk-receive").Select(e => e.Text).ToList();
            Need("S07a", texts.Count == 3 && texts[0] == "同名，80%，前方，3米" && texts[1] == "小妖，80%，前方，30米" && texts[2] == "同名，80%，前方，8米", "三轮整句=" + string.Join(" / ", texts));
            Need("S07b", a.Mesh!.ContactCalls == 1 && b.Mesh!.ContactCalls == 0 && c.Mesh!.ContactCalls == 1 && GameFrameTick.RegisterCalls == 3 && SpatialBeep.PlayScanCalls == 3, $"a={a.Mesh.ContactCalls} b={b.Mesh.ContactCalls} c={c.Mesh.ContactCalls} register={GameFrameTick.RegisterCalls}");

            // 新一次扫描已排 300ms 任务；立即 Stop 作废旧代际，不得再出声。
            Trigger(TargetFor(a, 120, 0, 80));
            EnvironmentScanSpeaker.Stop();
            bool late = Sim.WaitFor(() => TolkCount() >= 4, 500);
            Need("S07c", !late && TolkCount() == 3, $"Stop 后旧延时不应朗读，实际 tolks={TolkCount()}");
            EnvironmentScanSpeaker.SetAlive();
            Need("S07d", EnvironmentScanner.ScanEnemyCalls == 4 && EnvironmentScanner.NextEnemyCalls == 4, $"真实扫描入口次数 scan={EnvironmentScanner.ScanEnemyCalls} next={EnvironmentScanner.NextEnemyCalls}");
        });
    }

    static bool badMeshCalls(BGUCharacterCS b) => b.Mesh!.ContactCalls == 1;
#endif
}
