namespace WkAccess.TerrainHintCheck;

internal static class PolicyCases
{
    public const string OtherMap = "/Game/00Main/Maps/__wrong_map__";

    public static IEnumerable<TestCase> All()
    {
        for (int i = 0; i < 8; i++)
        {
            int idx = i;
            yield return new()
            {
                Id = "G" + (i + 1).ToString("00", CultureInfo.InvariantCulture),
                Title = "真实入口 " + (i + 1) + "：阈值/正向/停留/越过/离开再回/错图/错层",
                Run = c => Geometry(c, idx),
            };
        }
        yield return new() { Id = "P01", Title = "零向量、垂直向量、垂直擦边、入口重合、非有限数均不猜", Run = P01 };
        yield return new() { Id = "P02", Title = "原点玩家有效；真实入口远离原点不误报", Run = P02 };
        yield return new() { Id = "P03", Title = "部分失败：空/坏点跳过，读屏异常不拖停且仍去重", Run = P03 };
        yield return new() { Id = "P04", Title = "复位：显式重置/切图清账，留滞边缘不连读", Run = P04 };
    }

    static FVector At(RouteMarks.ManualPoint m, double dx = 0, double dy = 0, double dz = 0)
        => new((float)((double)m.X + dx), (float)((double)m.Y + dy), (float)((double)m.Z + dz));

    static FVector Add(FVector p, double dx, double dy, double dz)
        => new((float)((double)p.X + dx), (float)((double)p.Y + dy), (float)((double)p.Z + dz));

    static void Geometry(Checks c, int idx)
    {
        var e = Harness.Official("G" + (idx + 1).ToString("00", CultureInfo.InvariantCulture));
        var m = RouteMarks.ManualPoints[idx];
        var points = RouteMarks.ManualPoints;
        int CountNow() => Harness.Count(e, m.Note);

        // 正向：u 指入口、v 沿同方向指下一顶点；刚内/相等都应在 250cm 吐原文。
        TerrainHintPolicy.Reset();
        var p = At(m, -250d);
        TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        c.Equal("水平=250cm 相等可报原文一次", 1, CountNow());
        c.True("沿主语音且打断标志与旧标记一致", e.Result.Speech.Count == 1 && e.Result.Speech[0].Interrupt);
        TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        c.Equal("原地停留三轮仍只报一次", 1, CountNow());

        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m, -249.9d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        c.Equal("水平=249.9cm 刚内可报", 1, CountNow());

        // 还在入口附近抖动（251 在外、240 又回），同一靠近过程不得连读。
        p = At(m, -251d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        p = At(m, -240d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        p = At(m, +100d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points); // 已越过，u 反向
        c.Equal("阈外抖动及越过入口不连报", 1, CountNow());

        // 确实离开留滞圈（>500）后回来才重报。
        p = At(m, +600d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        p = At(m, -200d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        c.Equal("离开超过500cm再靠近可重报", 2, CountNow());

        // 每个维度分别以新过程测刚外/相等；不等时绝不冻结。
        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m, -250.05d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        c.Equal("水平=250.05cm 刚外不报", 0, CountNow());

        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m, -100d, 0, +180d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        c.Equal("高差=180cm 相等可报", 1, CountNow());
        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m, -100d, 0, +179.9d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        c.Equal("高差=179.9cm 刚内可报", 1, CountNow());
        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m, -100d, 0, +180.05d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        c.Equal("高差=180.05cm 刚外不报", 0, CountNow());

        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m, -100d, -120d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        c.Equal("横向=120cm 相等可报", 1, CountNow());
        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m, -100d, -119.9d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        c.Equal("横向=119.9cm 刚内可报", 1, CountNow());
        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m, -100d, -120.1d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        c.Equal("横向=120.1cm 刚外不报（平行路）", 0, CountNow());

        // 从入口另一侧背向走（u 在身后）或入口在前但方向朝后：都不能凭距离报。
        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m, +100d); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, points);
        c.Equal("已越过入口且背向不报", 0, CountNow());
        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m, -100d); TerrainHintPolicy.Observe(m.Map, p, Add(p, -1000, 0, 0), true, points);
        c.Equal("入口在前但下一顶点朝后不报", 0, CountNow());

        // 错图即便所有几何都满足也不报。
        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m, -100d); TerrainHintPolicy.Observe(OtherMap, p, Add(p, 1000, 0, 0), true, points);
        c.Equal("错图不报", 0, CountNow());
    }

    static void P01(Checks c)
    {
        var e = Harness.Official("P01");
        var m = RouteMarks.ManualPoints[0];
        var pts = RouteMarks.ManualPoints;
        int CountNow() => Harness.Count(e, m.Note);
        var p = At(m, -100d);

        TerrainHintPolicy.Reset(); Harness.Clear(e);
        TerrainHintPolicy.Observe(m.Map, p, Add(p, 0, 0, 500), true, pts);
        c.Equal("水平分量为零（纯垂直 v）不报", 0, CountNow());
        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m, -200d);
        TerrainHintPolicy.Observe(m.Map, p, Add(p, 0, 1000, 0), true, pts);
        c.Equal("u 与 v 垂直、dot=0 不报", 0, CountNow());
        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, pts);
        c.Equal("玩家恰在入口 u=0 不报", 0, CountNow());
        TerrainHintPolicy.Reset(); Harness.Clear(e);
        p = At(m, -100d); TerrainHintPolicy.Observe(m.Map, p, p, true, pts);
        c.Equal("v=0 零向量不报", 0, CountNow());
        TerrainHintPolicy.Reset(); Harness.Clear(e);
        TerrainHintPolicy.Observe(m.Map, p, default, true, pts);
        c.Equal("下一顶点是世界原点不是哨兵；几何满足仍正常报", 1, CountNow());

        foreach (var (name, player, next) in new[]
        {
            ("玩家 X=NaN", new FVector(float.NaN, p.Y, p.Z), Add(p, 1000, 0, 0)),
            ("玩家 Y=+Inf", new FVector(p.X, float.PositiveInfinity, p.Z), Add(p, 1000, 0, 0)),
            ("下一顶点 X=NaN", p, new FVector(float.NaN, p.Y, p.Z)),
            ("下一顶点 Y=-Inf", p, new FVector(p.X, float.NegativeInfinity, p.Z)),
            ("下一顶点 Z=NaN", p, new FVector(p.X, p.Y, float.NaN)),
        })
        {
            TerrainHintPolicy.Reset(); Harness.Clear(e);
            TerrainHintPolicy.Observe(m.Map, player, next, true, pts);
            c.Equal(name + " 不报", 0, CountNow());
        }

        TerrainHintPolicy.Reset(); Harness.Clear(e);
        TerrainHintPolicy.Observe(null, p, Add(p, 1000, 0, 0), false, pts);
        c.Equal("hasNext=false（旧方向不可用）不报", 0, CountNow());
    }

    static void P02(Checks c)
    {
        var e = Harness.Official("P02");
        var synthetic = new List<RouteMarks.ManualPoint> { new("M_ORIGIN", 100, 0, 0, "原点旁原文", "synthetic-origin") };
        TerrainHintPolicy.Reset();
        TerrainHintPolicy.Observe("M_ORIGIN", new FVector(0, 0, 0), new FVector(1000, 0, 0), true, synthetic);
        c.Equal("玩家真实站在原点时正常可报", 1, Harness.Count(e, "原点旁原文"));
        c.True("原点命中仍中断式主语音", e.Result.Speech.Count == 1 && e.Result.Speech[0].Interrupt);

        TerrainHintPolicy.Reset(); Harness.Clear(e);
        TerrainHintPolicy.Observe("M_ORIGIN", new FVector(0, 0, 0), new FVector(0, 0, 1000), true, synthetic);
        c.Equal("原点且零水平方向不报", 0, Harness.Count(e, "原点旁原文"));

        TerrainHintPolicy.Reset(); Harness.Clear(e);
        TerrainHintPolicy.Observe(RouteMarks.ManualPoints[0].Map, new FVector(0, 0, 0), new FVector(1000, 0, 0), true, RouteMarks.ManualPoints);
        c.Equal("原点对真实八点集合不误报", 0, e.Result.Speech.Count);
    }

    static void P03(Checks c)
    {
        var e = Harness.Official("P03");
        var m = RouteMarks.ManualPoints[0];
        var valid = At(m, -100d);
        var badList = new List<RouteMarks.ManualPoint>
        {
            null!,
            new(m.Map, float.NaN, m.Y, m.Z, "bad-nan", "bad"),
            new(m.Map, m.X, m.Y, m.Z, "", "empty-note"),
            m,
        };
        TerrainHintPolicy.Reset(); Harness.Clear(e);
        TerrainHintPolicy.Observe(m.Map, valid, Add(valid, 1000, 0, 0), true, badList);
        c.Equal("坏点/空文案跳过，后面有效点照常只报一次", 1, Harness.Count(e, m.Note));
        c.Equal("其它坏点文案没有被读", 0, Harness.Count(e, "bad-nan") + Harness.Count(e, "empty-note"));

        TerrainHintPolicy.Reset(); Harness.Clear(e);
        e.ThrowOnSpeechText = m.Note;
        bool threw = false;
        try { TerrainHintPolicy.Observe(m.Map, valid, Add(valid, 1000, 0, 0), true, RouteMarks.ManualPoints); }
        catch { threw = true; }
        e.ThrowOnSpeechText = null;
        c.True("朗读抛异常被吸收，不外泄给导航", !threw);
        c.Equal("朗读异常被记录一次", 1, e.Result.Exceptions.Count);
        c.Equal("朗读异常有稳定警告", 1, e.Result.Logs.Count(l => l.Message.StartsWith("[地形提示] 朗读异常:", StringComparison.Ordinal)));
        TerrainHintPolicy.Observe(m.Map, valid, Add(valid, 1000, 0, 0), true, RouteMarks.ManualPoints);
        c.Equal("异常后本轮仍已去重，不连抛", 0, Harness.Count(e, m.Note));
        var far = At(m, -600d);
        TerrainHintPolicy.Observe(m.Map, far, Add(far, 1000, 0, 0), true, RouteMarks.ManualPoints);
        TerrainHintPolicy.Observe(m.Map, valid, Add(valid, 1000, 0, 0), true, RouteMarks.ManualPoints);
        c.Equal("异常版离开再回可正常重报", 1, Harness.Count(e, m.Note));
    }

    static void P04(Checks c)
    {
        var e = Harness.Official("P04");
        var m = RouteMarks.ManualPoints[0];
        var pts = RouteMarks.ManualPoints;
        int CountNow() => Harness.Count(e, m.Note);
        FVector P(double dx, double dz = 0) => At(m, dx, 0, dz);
        void Step(double dx, double dz = 0) { var p = P(dx, dz); TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, pts); }

        TerrainHintPolicy.Reset(); Harness.Clear(e);
        Step(-100);
        Step(-300); Step(-251); Step(-240); Step(-100);
        c.Equal("报后阈外抖动/回到圈内都不连报", 1, CountNow());
        Step(+400); Step(+499.9); Step(-100);
        c.Equal("未超过500cm留滞，即使越过又折返仍同一过程", 1, CountNow());
        Step(+500.1); Step(-100);
        c.Equal("水平超过500.1cm清账后回来重报", 2, CountNow());

        TerrainHintPolicy.Reset(); Harness.Clear(e);
        Step(-100); Step(-100, +300); Step(-100);
        c.Equal("高差300cm仍在留滞内，不因触发阈外抖动重报", 1, CountNow());
        Step(-100, +360.1); Step(-100);
        c.Equal("高差超过360.1cm清账回来重报", 2, CountNow());

        TerrainHintPolicy.Reset(); Harness.Clear(e);
        Step(-100); TerrainHintPolicy.Reset(); Step(-100);
        c.Equal("显式Reset（关停重开）即新过程", 2, CountNow());

        TerrainHintPolicy.Reset(); Harness.Clear(e);
        Step(-100);
        var p = P(-100); TerrainHintPolicy.Observe(OtherMap, p, Add(p, 1000, 0, 0), true, pts);
        c.Equal("切到错图不重报", 1, CountNow());
        TerrainHintPolicy.Observe(m.Map, p, Add(p, 1000, 0, 0), true, pts);
        c.Equal("换图清旧账，回原图的新导航过程可再报", 2, CountNow());
    }
}
