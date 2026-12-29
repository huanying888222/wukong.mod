using System;
using System.Linq;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.BM.Navigation;

namespace WkAccess.BossDistanceCheck;

internal static partial class Program
{
#if !BEFORE
    static void NavTests()
    {
        Case("N01", "真实 NavMenu.SpeakTarget（源文件原文截取）大型 Boss：正文和叮声均按中心80米/原方位", () =>
        {
            ResetNav(); SetPlayer(); NavProbeState.AzimuthDegrees = 40;
            var boss = NewBoss("巨灵", new FVector(8000, 0, 0), hpPercent: 80f); Near(boss.Mesh!, 275, 0, 0);
            var point = new NavMenu.NavPoint { Name = "巨灵", X = 8000, Y = 0, Z = 0, Actor = boss };
            var r = RunNavSpeak(boss, boss.Position, "巨灵", 40);
            Need("N01a", r.text == "巨灵，80%，右前方，80米" && r.tolkCount == 1, $"实际=[{r.text}] tolks={r.tolkCount}");
            Need("N01b", NavProbeState.BeepCalls == 1 && NavProbeState.LastBeepDistance == 80 && NavProbeState.LastBeepAzimuth == 40 && NavProbeState.LastBeepTarget == "(8000,0,0)", $"NearBeep calls={NavProbeState.BeepCalls} az={F(NavProbeState.LastBeepAzimuth)} dist={F(NavProbeState.LastBeepDistance)} pos={NavProbeState.LastBeepTarget}");
            Need("N01c", SpatialBeep.PlayRadarCalls == 1 && SpatialBeep.LastRadarDistance == 80 && SpatialBeep.LastRadarAzimuth == 40, $"PlayRadar calls={SpatialBeep.PlayRadarCalls} az={F(SpatialBeep.LastRadarAzimuth)} dist={F(SpatialBeep.LastRadarDistance)}");
            Need("N01d", boss.Mesh!.ContactCalls == 0 && boss.BoundsCalls == 0 && boss.LocationCalls == 1 && WkUtils.Calls == 1 && EnvironmentScanner.FormatCalls == 1, $"contact={boss.Mesh.ContactCalls} targetLoc={boss.LocationCalls}(只读一次中心) playerCalls={WkUtils.Calls} format={EnvironmentScanner.FormatCalls}");
            Need("N01e", boss.Position.X == 8000 && boss.Position.Y == 0 && boss.Position.Z == 0 && !boss.IsDestroyed && NavMenu.CurrentMode == NavMenu.Mode.Idle, "原位置/存活/锁定模式未改");
            // 用同一个输入对象再走一遍，核对调用没有改写 NavPoint 自己的坐标/Actor。
            ResetNav(); SetPlayer(); NavProbeState.AzimuthDegrees = 40;
            var p2 = new NavMenu.NavPoint { Name = "巨灵", X = 8000, Y = 0, Z = 0, Actor = boss };
            NavMenu.ProbeSpeak(p2);
            Sim.WaitFor(() => TolkCount() >= 1, 3000);
            Need("N01f", p2.X == 8000 && p2.Y == 0 && p2.Z == 0 && ReferenceEquals(p2.Actor, boss) && p2.Name == "巨灵", "NavPoint 坐标/Actor/Name 未写回");
        });

        Case("N02", "中心120米（原≥100不响）身体2.75米：不能因新数字多响近距叮；正文120米", () =>
        {
            ResetNav(); SetPlayer();
            var boss = NewBoss("巨灵", new FVector(12000, 0, 0), hpPercent: 80f); Near(boss.Mesh!, 275, 0, 0);
            var r = RunNavSpeak(boss, boss.Position, "巨灵", 40);
            Need("N02a", r.text == "巨灵，80%，右前方，120米", $"实际=[{r.text}]");
            Need("N02b", NavProbeState.BeepCalls == 0 && SpatialBeep.PlayRadarCalls == 0 && boss.Mesh!.ContactCalls == 0, $"beep={NavProbeState.BeepCalls} radar={SpatialBeep.PlayRadarCalls} contact={boss.Mesh.ContactCalls}；若用新距离判<100会误响");
        });

        Case("N03", "导航高差提示原样：水平120米 + 原中心正上方约50米；方位/血量/句序不变", () =>
        {
            ResetNav(); SetPlayer();
            var boss = NewBoss("巨灵", new FVector(12000, 0, 5000), hpPercent: 80f); Near(boss.Mesh!, 275, 0, 400);
            var r = RunNavSpeak(boss, boss.Position, "巨灵", 0);
            Need("N03", r.text == "巨灵，80%，前方，120米，目标在你正上方约50米" && NavProbeState.BeepCalls == 0, $"实际=[{r.text}] beeps={NavProbeState.BeepCalls}");
        });

        Case("N04", "导航普通体型 Boss / 普通小妖：原中心距离与近距提示都不动", () =>
        {
            ResetNav(); SetPlayer();
            var smallBoss = NewBoss("小头目", new FVector(8000, 0, 0), 180, 390, BtlShare.EBGUBloodBarType.EliteBar, 80f); Near(smallBoss.Mesh!, 275, 0, 0);
            var r1 = RunNavSpeak(smallBoss, smallBoss.Position, "小头目", 0);
            Need("N04a", r1.text == "小头目，80%，前方，80米" && NavProbeState.BeepCalls == 1 && NavProbeState.LastBeepDistance == 80 && smallBoss.Mesh!.ContactCalls == 0, $"普通体型Boss=[{r1.text}] beep={NavProbeState.BeepCalls}/{F(NavProbeState.LastBeepDistance)} contact={smallBoss.Mesh.ContactCalls}");
            ResetNav(); SetPlayer();
            var minion = Ordinary("小妖", new FVector(8000, 0, 0), 20000, 20000); Near(minion.Mesh!, 275, 0, 0);
            var r2 = RunNavSpeak(minion, minion.Position, "小妖", 0);
            Need("N04b", r2.text == "小妖，80%，前方，80米" && NavProbeState.BeepCalls == 1 && minion.Mesh!.ContactCalls == 0 && minion.BoundsCalls == 0, $"普通小妖=[{r2.text}] beep={NavProbeState.BeepCalls} contact={minion.Mesh.ContactCalls} bounds={minion.BoundsCalls}");
        });

        Case("N05", "导航不可确认时回原值：接触抛异常/查询中换主/销毁目标", () =>
        {
            ResetNav(); SetPlayer();
            var bad = NewBoss("异常巨灵", new FVector(8000, 0, 0), hpPercent: 80f); Near(bad.Mesh!, 275, 0, 0); bad.Mesh!.ThrowOnContact = true;
            var r = RunNavSpeak(bad, bad.Position, "异常巨灵", 0);
            Need("N05a", r.text == "异常巨灵，80%，前方，80米" && r.tolkCount == 1 && bad.Mesh.ContactCalls == 0 && NavProbeState.BeepCalls == 1 && NavProbeState.LastBeepDistance == 80, $"异常=[{r.text}] contact={bad.Mesh.ContactCalls} beep={NavProbeState.BeepCalls}/{F(NavProbeState.LastBeepDistance)}");

            ResetNav(); SetPlayer();
            var ch = NewBoss("换主巨灵", new FVector(8000, 0, 0), hpPercent: 80f); Near(ch.Mesh!, 275, 0, 0);
            var other = new AActor(); ch.Mesh!.AfterContact = () => ch.Mesh.Owner = other;
            var rc = RunNavSpeak(ch, ch.Position, "换主巨灵", 0);
            Need("N05b", rc.text == "换主巨灵，80%，前方，80米" && ch.Mesh.ContactCalls == 0 && NavProbeState.LastBeepDistance == 80, $"查询中换主=[{rc.text}]");

            ResetNav(); SetPlayer();
            var gone = NewBoss("已消失", new FVector(8000, 0, 0), hpPercent: 80f); Near(gone.Mesh!, 275, 0, 0); gone.IsDestroyed = true;
            var rg = RunNavSpeak(gone, gone.Position, "已消失", 0);
            Need("N05c", rg.text == "目标已消失" && rg.tolkCount == 1 && gone.Mesh!.ContactCalls == 0 && NavProbeState.BeepCalls == 0, $"销毁早退=[{rg.text}] contact={gone.Mesh.ContactCalls} beep={NavProbeState.BeepCalls}");
        });

        Case("N06", "静态坐标/建筑无 Actor：不走估距；原80米与近距提示照旧", () =>
        {
            ResetNav(); SetPlayer();
            var r = RunNavSpeak(null, new FVector(8000, 0, 0), "土地庙", 0);
            Need("N06a", r.text == "土地庙，前方，80米" && r.tolkCount == 1, $"实际=[{r.text}]");
            Need("N06b", NavProbeState.BeepCalls == 1 && NavProbeState.LastBeepDistance == 80 && NavProbeState.LastBeepTarget == "(8000,0,0)" && SpatialBeep.PlayRadarCalls == 1, $"原地标仍然走原近距提示：beep={NavProbeState.BeepCalls}/{F(NavProbeState.LastBeepDistance)} target={NavProbeState.LastBeepTarget}");
        });

        Case("N07", "同一 Nav 目标连续播报：身体变化时始终报80米", () =>
        {
            ResetNav(); SetPlayer();
            var boss = NewBoss("巨灵", new FVector(8000, 0, 0), hpPercent: 80f); Near(boss.Mesh!, 275, 0, 0);
            string a = RunNavSpeak(boss, boss.Position, "巨灵", 0).text;
            boss.Mesh!.ContactPoint = new FVector(525, 0, 0);
            string b = RunNavSpeak(boss, boss.Position, "巨灵", 0).text;
            boss.Mesh.ContactResult = false;
            string c = RunNavSpeak(boss, boss.Position, "巨灵", 0).text;
            Need("N07a", a == "巨灵，80%，前方，80米" && b == "巨灵，80%，前方，80米" && c == "巨灵，80%，前方，80米", $"连续三次=[{a}] → [{b}] → [{c}]");
            Need("N07b", boss.Mesh.ContactCalls == 0 && TolkCount() == 3 && NavProbeState.BeepCalls == 3, $"不估距，每句各一次朗读和近距提示：contact={boss.Mesh.ContactCalls} tolks={TolkCount()} beeps={NavProbeState.BeepCalls}");
        });

        Case("N08", "玩家位置取不到时沿用原早退句，不估距不朗读半句", () =>
        {
            ResetNav(); WkUtils.ControlledPawn = null;
            var boss = NewBoss("巨灵", new FVector(8000, 0, 0), hpPercent: 80f); Near(boss.Mesh!, 275, 0, 0);
            var r = RunNavSpeak(boss, boss.Position, "巨灵", 0);
            Need("N08", r.text == "无法获取玩家位置" && r.tolkCount == 1 && boss.Mesh!.ContactCalls == 0 && NavProbeState.BeepCalls == 0 && SpatialBeep.PlayRadarCalls == 0, $"实际=[{r.text}] contact={boss.Mesh!.ContactCalls} beep={NavProbeState.BeepCalls}");
        });
    }
#endif
}
