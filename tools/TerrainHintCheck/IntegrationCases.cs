namespace WkAccess.TerrainHintCheck;

internal static class IntegrationCases
{
    static readonly int[] PathIndex = { 49, 74, 165, 202, 205, 119, 145, 263 };
    static readonly double[] MidProgress = { 10506.6, 9070.9, 44019.0, 18632.3, 12594.2, 44667.4, 5775.8, 62700.6 };

    public static IEnumerable<TestCase> All()
    {
        for (int i = 3; i < 8; ++i)
        {
            int idx = i;
            yield return new() { Id = "R0" + (i - 2), Title = "按实际出口折线从下游反向靠近入口 " + (idx + 1), Run = c => ReverseApproach(c, idx) };
        }
        yield return new() { Id = "I01", Title = "真实导航 HFS01 石缝：接近→停留→留滞内→离开→回来", Run = I01 };
        yield return new() { Id = "I02", Title = "真实导航 HFM02 石缝（目的地在入口）：到达前原文一次、结束后不重报", Run = c => Terminal(c, 1) };
        yield return new() { Id = "I03", Title = "真实导航 BYS 石缝（终点即入口）：到达前原文一次、结束后不重报", Run = c => Terminal(c, 2) };
        yield return new() { Id = "I04", Title = "真实导航 PSD01 单向网滑1：接近/停留/离开再回", Run = c => Interior(c, 3) };
        yield return new() { Id = "I05", Title = "真实导航 PSD01 单向网滑2：接近/停留/离开再回", Run = c => Interior(c, 4) };
        yield return new() { Id = "I06", Title = "真实导航 LYS 单向雪坡：接近/停留/离开再回", Run = c => Interior(c, 5) };
        yield return new() { Id = "I07", Title = "真实导航 LYS 单向滑坡：接近/停留/离开再回", Run = c => Interior(c, 6) };
        yield return new() { Id = "I08", Title = "真实导航 HYS01 剧情断崖：接近/停留/离开再回", Run = c => Interior(c, 7) };
        yield return new() { Id = "I09", Title = "真实导航：双向石缝从另一侧反向接近也报；越过不重报", Run = I09 };
        yield return new() { Id = "I10", Title = "真实导航：错图不报；切图清账，回原图的新过程可报", Run = I10 };
        yield return new() { Id = "I11", Title = "真实导航：同平面错层181cm不报；回同层才报", Run = I11 };
        yield return new() { Id = "I12", Title = "真实导航：玩家缺失不猜不报、不清已报账；恢复后不连读", Run = I12 };
        yield return new() { Id = "I13", Title = "旧声呐锚点指入口也不能越过本轮路线方向；无额外信标/自动转向调用", Run = I13 };
        yield return new() { Id = "I14", Title = "关停/重启：清账可再报；旧帧回调在停止后不响应、活性任务归零", Run = I14 };
        yield return new() { Id = "I15", Title = "切换目标：必须使用新目标本轮重算方向，不能借旧路线误报", Run = I15 };
        yield return new() { Id = "I16", Title = "玩家主动重询重算：新路径背离入口则本轮不报；旧方向不沿用", Run = I16 };
        yield return new() { Id = "I17", Title = "剧情暂停/恢复：暂停静默；恢复重询用本轮方向且不重复已报点", Run = I17 };
        yield return new() { Id = "I18", Title = "换目标：前进中的旧账在启动新目标时复位，新目标方向有效可再报一次", Run = I18 };
    }

    sealed class RoutePath
    {
        public string Map = "";
        public float[] X = Array.Empty<float>();
        public float[] Y = Array.Empty<float>();
        public float[] Z = Array.Empty<float>();
        public float[] Cum = Array.Empty<float>();
        public float FromX, FromY, FromZ, ToX, ToY, ToZ;
        public float Total => Cum[^1];

        public FVector At(double progress)
        {
            if (progress <= 0) return new FVector(X[0], Y[0], Z[0]);
            if (progress >= Total) return new FVector(X[^1], Y[^1], Z[^1]);
            for (int i = 1; i < Cum.Length; i++)
            {
                if (Cum[i] >= progress)
                {
                    float d = Cum[i] - Cum[i - 1];
                    float t = d <= 0 ? 0 : (float)((progress - Cum[i - 1]) / d);
                    return new FVector(X[i - 1] + (X[i] - X[i - 1]) * t, Y[i - 1] + (Y[i] - Y[i - 1]) * t, Z[i - 1] + (Z[i] - Z[i - 1]) * t);
                }
            }
            return new FVector(X[^1], Y[^1], Z[^1]);
        }
    }

    static RoutePath LoadPath(int index)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Harness.WkAccessDir, "bundled-paths.json")));
        var p = doc.RootElement[index];
        var r = new RoutePath { Map = p.GetProperty("map").GetString()! };
        var from = p.GetProperty("from"); var to = p.GetProperty("to");
        r.FromX = (float)from.GetProperty("x").GetDouble(); r.FromY = (float)from.GetProperty("y").GetDouble(); r.FromZ = (float)from.GetProperty("z").GetDouble();
        r.ToX = (float)to.GetProperty("x").GetDouble(); r.ToY = (float)to.GetProperty("y").GetDouble(); r.ToZ = (float)to.GetProperty("z").GetDouble();
        var pts = p.GetProperty("points").EnumerateArray().ToList();
        r.X = pts.Select(q => (float)q.GetProperty("x").GetDouble()).ToArray();
        r.Y = pts.Select(q => (float)q.GetProperty("y").GetDouble()).ToArray();
        r.Z = pts.Select(q => (float)q.GetProperty("z").GetDouble()).ToArray();
        r.Cum = new float[pts.Count];
        for (int i = 1; i < pts.Count; i++)
        {
            double dx = r.X[i] - r.X[i - 1], dy = r.Y[i] - r.Y[i - 1];
            r.Cum[i] = r.Cum[i - 1] + (float)Math.Sqrt(dx * dx + dy * dy);
        }
        return r;
    }

    static void SetPlayer(ReplayEngine e, FVector p) => e.SetPlayer(p.X, p.Y, p.Z);

    static double Flat(FVector a, RouteMarks.ManualPoint m)
    {
        double dx = (double)m.X - a.X, dy = (double)m.Y - a.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    static (ReplayEngine e, long clock) BeginOfficial(Checks c, string id, int markIndex, bool reverse = false)
    {
        var p = LoadPath(PathIndex[markIndex]);
        var e = Harness.Official(id);
        var owner = e.NewOwner("T", "TerrainHint");
        e.SetMap(p.Map);
        e.SetYaw(0);
        e.SetPawnMissing(false, false);
        e.SetTime(10000);
        if (reverse)
        {
            e.SetPlayer(p.ToX, p.ToY, p.ToZ);
            e.StartFollowTo("地形入口反向" + (markIndex + 1), new FVector(p.FromX, p.FromY, p.FromZ), owner);
        }
        else
        {
            e.SetPlayer(p.FromX, p.FromY, p.FromZ);
            e.StartFollowTo("地形入口" + (markIndex + 1), new FVector(p.ToX, p.ToY, p.ToZ), owner);
        }
        c.True("正式导航经实际内置路线启动", RouteFollower.IsFollowing);
        c.True("本场景确实走当前生产 RouteFollower 的路线库", e.Result.Logs.Any(l => l.Message.Contains("用内置路线", StringComparison.Ordinal)));
        Harness.Clear(e);
        return (e, 10000);
    }

    static void TickAt(ReplayEngine e, ref long clock) { clock += 200; e.SetTime(clock); e.Tick(); }

    static double FarProgress(RoutePath p, RouteMarks.ManualPoint m, double mid)
    {
        double far = mid;
        while (far < p.Total - 1 && Flat(p.At(far), m) <= 500.5) far += 5;
        return far;
    }

    static void WalkAlong(ReplayEngine e, RoutePath p, ref long clock, double from, double to)
    {
        double sign = to >= from ? 1 : -1;
        double at = from;
        while (Math.Abs(to - at) > 0.001)
        {
            at += sign * Math.Min(200d, Math.Abs(to - at));
            SetPlayer(e, p.At(at)); TickAt(e, ref clock);
        }
    }

    static void ReverseApproach(Checks c, int idx)
    {
        var e = Harness.Official("R0" + (idx - 2));
        var p = LoadPath(PathIndex[idx]);
        var m = RouteMarks.ManualPoints[idx];
        int at = Enumerable.Range(0, p.X.Length).OrderBy(i => Flat(p.At(p.Cum[i]), m)).First();
        c.True("找到原路线上对应的入口", at > 0 && at + 1 < p.X.Length && Flat(p.At(p.Cum[at]), m) < 2);
        e.SetMap(p.Map);
        var entrance = p.At(p.Cum[at]);
        foreach (int side in new[] { 1, -1 })
        {
            TerrainHint.Reset();
            var start = p.At(p.Cum[at + side]);
            float length = Math.Abs(p.Cum[at + side] - p.Cum[at]);
            float step = Math.Min(70f, length * .7f);
            var here = p.At(p.Cum[at] + side * step);
            here = new FVector(here.X, here.Y, m.Z);
            SetPlayer(e, here);
            TerrainHint.AfterNavigationUpdate(here, new[] { start, entrance }, new[] { 0f, length }, length - step);
            c.Equal(side > 0 ? "从出口侧反向靠近不报" : "由入口侧正常接近仍报", side > 0 ? 0 : 1, Harness.Count(e, m.Note));
        }
        e.Stop();
        e.Finish();
    }

    static void Interior(Checks c, int idx)
    {
        var (e, clock) = BeginOfficial(c, "I" + (idx + 1).ToString("00", CultureInfo.InvariantCulture), idx);
        var m = RouteMarks.ManualPoints[idx];
        var p = LoadPath(PathIndex[idx]);
        double mid = MidProgress[idx];

        SetPlayer(e, p.At(mid)); TickAt(e, ref clock);
        c.Equal("实际 FollowStep 首次接近即播原文一次", 1, Harness.Count(e, m.Note));
        c.Equal("未附加“前方标记”等前缀", 0, Harness.Count(e, "前方标记：" + m.Note));
        c.True("原文走主语音中断式", e.Result.Speech.Any(s => s.Text == m.Note && s.Interrupt));
        for (int i = 0; i < 3; i++) TickAt(e, ref clock);
        c.Equal("实际导航原地停留不连播", 1, Harness.Count(e, m.Note));

        double far = FarProgress(p, m, mid);
        c.True("沿真实路线确实走到离入口超过500cm", far < p.Total - 1 && Flat(p.At(far), m) > 500d);
        // 按真实步行节奏分段走（每拍沿线≤200cm，高差单拍不会触发既有换层重算），
        // 避免把“跨层跳变整拍停止”误当作留滞不能清账。
        WalkAlong(e, p, ref clock, mid, far);
        c.Equal("沿路离开留滞圈不再次播", 1, Harness.Count(e, m.Note));
        WalkAlong(e, p, ref clock, far, mid);
        c.Equal("离开后同路回来再播一次", 2, Harness.Count(e, m.Note));
        e.Stop();
        e.Finish();
        c.Equal("关停无工具错误", 0, e.Result.ToolErrors.Count);
    }

    static void Terminal(Checks c, int idx)
    {
        var (e, clock) = BeginOfficial(c, "I" + (idx + 1).ToString("00", CultureInfo.InvariantCulture), idx);
        var m = RouteMarks.ManualPoints[idx];
        var p = LoadPath(PathIndex[idx]);
        double mid = MidProgress[idx];
        c.True("接近点确在250cm内", Flat(p.At(mid), m) <= 250d, Flat(p.At(mid), m).ToString("F2"));
        SetPlayer(e, p.At(mid)); TickAt(e, ref clock);
        c.Equal("目的地在入口时到达前仍先播原文一次", 1, Harness.Count(e, m.Note));
        c.True("原文走主语音中断式", e.Result.Speech.Any(s => s.Text == m.Note && s.Interrupt));
        c.True("既有到达播报仍保留", e.Result.Speech.Any(s => s.Text.StartsWith("已到达地形入口", StringComparison.Ordinal)));
        c.True("导航按既有规则到达收尾", !RouteFollower.IsFollowing);
        for (int i = 0; i < 3; i++) TickAt(e, ref clock);
        c.Equal("结束后重复驱动不重报", 1, Harness.Count(e, m.Note));
        e.Finish();
        c.Equal("无工具错误", 0, e.Result.ToolErrors.Count);
    }

    static void I01(Checks c)
    {
        var (e, clock) = BeginOfficial(c, "I01", 0);
        var m = RouteMarks.ManualPoints[0];
        var p = LoadPath(PathIndex[0]);
        double mid = MidProgress[0];

        SetPlayer(e, p.At(mid)); TickAt(e, ref clock);
        c.Equal("实际 FollowStep 首次接近即播原文一次", 1, Harness.Count(e, m.Note));
        c.Equal("未附加“前方标记”等前缀", 0, Harness.Count(e, "前方标记：" + m.Note));
        c.True("原文走主语音中断式", e.Result.Speech.Any(s => s.Text == m.Note && s.Interrupt));
        for (int i = 0; i < 3; i++) TickAt(e, ref clock);
        c.Equal("实际导航原地停留不连播", 1, Harness.Count(e, m.Note));

        // 10506.6→11106.6 沿线600cm只离入口约475cm，仍在留滞圈；再走远才清账。
        SetPlayer(e, p.At(mid + 600)); TickAt(e, ref clock);
        c.Equal("离入口约475cm仍在留滞圈，不重报也不清账", 1, Harness.Count(e, m.Note));
        SetPlayer(e, p.At(mid + 700)); TickAt(e, ref clock);
        c.Equal("沿路离开留滞圈不再次播", 1, Harness.Count(e, m.Note));
        SetPlayer(e, p.At(mid)); TickAt(e, ref clock);
        c.Equal("离开后同路回来再播一次", 2, Harness.Count(e, m.Note));
        e.Stop(); e.Finish();
        c.Equal("关停无工具错误", 0, e.Result.ToolErrors.Count);
    }

    static void I09(Checks c)
    {
        var (e, clock) = BeginOfficial(c, "I09", 0, reverse: true);
        var m = RouteMarks.ManualPoints[0];
        var p = LoadPath(PathIndex[0]);
        double otherSide = 10751.6;
        c.True("反向采样点在入口250cm内", Flat(p.At(otherSide), m) <= 250d);
        SetPlayer(e, p.At(otherSide)); TickAt(e, ref clock);
        c.Equal("双向石缝从另一侧接近也报原文一次", 1, Harness.Count(e, m.Note));
        for (int i = 0; i < 2; i++) TickAt(e, ref clock);
        c.Equal("反向接近停留不连播", 1, Harness.Count(e, m.Note));
        SetPlayer(e, p.At(10506.6)); TickAt(e, ref clock);
        c.Equal("反向越过入口后不重报", 1, Harness.Count(e, m.Note));
        e.Stop(); e.Finish();
        c.Equal("关停无工具错误", 0, e.Result.ToolErrors.Count);
    }

    static void I10(Checks c)
    {
        var (e, clock) = BeginOfficial(c, "I10", 0);
        var m = RouteMarks.ManualPoints[0]; var p = LoadPath(PathIndex[0]); double mid = MidProgress[0];
        e.SetMap(PolicyCases.OtherMap);
        SetPlayer(e, p.At(mid)); TickAt(e, ref clock);
        c.Equal("错图即使同一坐标同路线也不报", 0, Harness.Count(e, m.Note));
        e.SetMap(m.Map); TickAt(e, ref clock);
        c.Equal("同图同位置首次报一次", 1, Harness.Count(e, m.Note));
        e.SetMap(PolicyCases.OtherMap); TickAt(e, ref clock);
        c.Equal("切到错图清账且不报", 1, Harness.Count(e, m.Note));
        e.SetMap(m.Map); TickAt(e, ref clock);
        c.Equal("回原图的新图过程可再报（不沿用切图前账）", 2, Harness.Count(e, m.Note));
        e.Stop(); e.Finish();
        c.Equal("关停无工具错误", 0, e.Result.ToolErrors.Count);
    }

    static void I11(Checks c)
    {
        var (e, clock) = BeginOfficial(c, "I11", 0);
        var m = RouteMarks.ManualPoints[0]; var p = LoadPath(PathIndex[0]); double mid = MidProgress[0];
        var q = p.At(mid);
        SetPlayer(e, new FVector(q.X, q.Y, q.Z + 181f)); TickAt(e, ref clock);
        c.Equal("同平面但高差181cm（下层路线）不报", 0, Harness.Count(e, m.Note));
        SetPlayer(e, q); TickAt(e, ref clock);
        c.Equal("回到同层后报一次", 1, Harness.Count(e, m.Note));
        SetPlayer(e, new FVector(q.X, q.Y, q.Z + 361f)); TickAt(e, ref clock);
        c.Equal("高差361cm离开留滞圈清账", 1, Harness.Count(e, m.Note));
        SetPlayer(e, q); TickAt(e, ref clock);
        c.Equal("从另一层回来再报一次", 2, Harness.Count(e, m.Note));
        e.Stop(); e.Finish();
        c.Equal("关停无工具错误", 0, e.Result.ToolErrors.Count);
    }

    static void I12(Checks c)
    {
        var (e, clock) = BeginOfficial(c, "I12", 0);
        var m = RouteMarks.ManualPoints[0]; var p = LoadPath(PathIndex[0]); double mid = MidProgress[0];
        e.SetPawnMissing(true, false);
        SetPlayer(e, p.At(mid)); TickAt(e, ref clock);
        c.Equal("玩家缺失时接近不猜不报", 0, Harness.Count(e, m.Note));
        e.SetPawnMissing(false, false); TickAt(e, ref clock);
        c.Equal("玩家恢复后同轮有效位置报一次", 1, Harness.Count(e, m.Note));
        e.SetPawnMissing(true, true); TickAt(e, ref clock);
        c.Equal("玩家再次缺失不清已报账、不重报", 1, Harness.Count(e, m.Note));
        e.SetPawnMissing(false, false); TickAt(e, ref clock);
        c.Equal("恢复后同一靠近过程仍不连读", 1, Harness.Count(e, m.Note));
        e.Stop(); e.Finish();
        c.Equal("关停无工具错误", 0, e.Result.ToolErrors.Count);
    }

    static void I13(Checks c)
    {
        var (e, clock) = BeginOfficial(c, "I13", 0);
        var m = RouteMarks.ManualPoints[0]; var p = LoadPath(PathIndex[0]); double mid = MidProgress[0];
        // 越过入口后仍在其平圈内，但本轮下一路线顶点在前方：旧锚点反指入口必须被忽略。
        double after = 10751.6;
        SetPlayer(e, p.At(after));
        e.SetAnchor(new FVector(m.X, m.Y, m.Z), 0, false);
        e.Result.BeaconCalls.Clear(); e.Result.AutoPathCalls.Clear();
        TickAt(e, ref clock);
        c.Equal("旧声呐锚点指入口但本轮路线背离入口：不报", 0, Harness.Count(e, m.Note));
        c.Equal("新提示 TerrainHint 自身不读声呐锚点", 0,
            e.Result.BeaconCalls.Count(b => b.Method == "TryGetAnchor" && b.Data.TryGetValue("caller", out var who) && (who as string ?? "").Contains("TerrainHint", StringComparison.Ordinal)));
        c.Equal("每轮仍只有原有的一次 NavigationBeacon.Update", 1, e.Result.BeaconCalls.Count(b => b.Method == "Update"));
        c.Equal("新提示不调用自动转向", 0, e.Result.AutoPathCalls.Count);
        e.ClearAnchor();
        SetPlayer(e, p.At(mid)); TickAt(e, ref clock);
        c.Equal("回入口前且新轮路线朝向入口才报一次", 1, Harness.Count(e, m.Note));
        c.Equal("第二拍仍只有一次原有 Update", 2, e.Result.BeaconCalls.Count(b => b.Method == "Update"));
        c.Equal("第二拍仍无自动转向调用", 0, e.Result.AutoPathCalls.Count);
        e.Stop(); e.Finish();
        c.Equal("关停无工具错误", 0, e.Result.ToolErrors.Count);
    }

    static void I14(Checks c)
    {
        var (e, clock) = BeginOfficial(c, "I14", 0);
        var m = RouteMarks.ManualPoints[0]; var p = LoadPath(PathIndex[0]); double mid = MidProgress[0];
        SetPlayer(e, p.At(mid)); TickAt(e, ref clock);
        c.Equal("首次导航报一次", 1, Harness.Count(e, m.Note));
        var oldEntries = e.RegisteredEntries.ToList();
        c.Equal("桥接到既有节拍：只有一个200ms登记", 1, oldEntries.Count);
        var oldCallback = oldEntries.Count == 1 ? oldEntries[0].Callback : null;
        e.Stop();
        c.Equal("关停后无活性节拍", 0, GameFrameTick.ActiveCount);
        TickAt(e, ref clock);
        c.Equal("关停后不再播也不清成未报假象", 1, Harness.Count(e, m.Note));
        if (oldCallback != null) oldCallback();
        c.Equal("停止后的旧帧回调返回不播", 1, Harness.Count(e, m.Note));
        c.Equal("旧帧回调未登记任何新任务", 0, GameFrameTick.ActiveCount);
        c.Equal("旧帧回调未抛未处理异常", 0, e.Result.Exceptions.Count);

        // 同一引擎重开一次全新导航：清账后同一位置可再报一次，旧回调没有订阅/事件可残留。
        e.SetPlayer(p.FromX, p.FromY, p.FromZ); e.SetTime(clock += 200);
        e.StartFollowTo("地形入口1重开", new FVector(p.ToX, p.ToY, p.ToZ), e.NewOwner("T2", "TerrainHint2"));
        Harness.Clear(e);
        SetPlayer(e, p.At(mid)); TickAt(e, ref clock);
        c.Equal("关停重开后新导航可再报", 1, Harness.Count(e, m.Note));
        e.Stop(); e.Finish();
        c.Equal("关停无工具错误", 0, e.Result.ToolErrors.Count);
    }

    static void I15(Checks c)
    {
        var (e, clock) = BeginOfficial(c, "I15", 0);
        var m = RouteMarks.ManualPoints[0]; var p = LoadPath(PathIndex[0]); double mid = MidProgress[0];
        var at = p.At(mid);
        SetPlayer(e, at);
        // 尚未 Tick（旧官方路线本会在下一拍提示）。现在同帧切目标，下一拍必须先重算成新方向。
        var goal = new FVector(at.X, at.Y - 1000f, at.Z);
        e.ExpectPath("切换目标后的新路径", at, goal, at, new FVector(at.X, at.Y - 500f, at.Z), goal);
        e.SetTime(clock += 10);
        e.StartFollowTo("切换后的背向目标", goal, e.NewOwner("T2", "TerrainHint-switch"));
        TickAt(e, ref clock);
        c.Equal("切目标后使用新轮重算方向；旧路线不再借来提示", 0, Harness.Count(e, m.Note));
        c.True("确实发生了切换目标重算", e.Result.Routes.Any(r => r.Reason == "切换目标"));
        c.Equal("切目标未造成新点重复订阅/节拍", 1, GameFrameTick.ActiveCount);
        e.Stop(); e.Finish();
        c.Equal("关停无工具错误", 0, e.Result.ToolErrors.Count);
    }

    // 仅保留正式 bundled-marks.json，不带官方路线表：用实际 RouteFollower 精确验证“重算后的新方向”。
    static (ReplayEngine e, RouteMarks.ManualPoint m, FVector start, FVector goal, FVector mid, long clock)
        BeginSynthetic(Checks c, string id)
    {
        var e = Harness.MarksOnly(id);
        var m = RouteMarks.ManualPoints[0];
        var start = new FVector(m.X - 600f, m.Y, m.Z);
        var goal = new FVector(m.X + 2000f, m.Y, m.Z);
        var mid = new FVector(m.X - 125f, m.Y, m.Z);
        e.SetMap(m.Map); e.SetPlayer(start.X, start.Y, start.Z); e.SetYaw(0);
        e.SetPawnMissing(false, false); e.SetTime(10000);
        e.ExpectPath("合成初始朝向入口", start, goal, start, goal);
        e.StartFollowTo("合成地形入口", goal, e.NewOwner("S", "TerrainHint-synthetic"));
        c.True("合成导航经实际 RouteFollower 起步并登记一拍", RouteFollower.IsFollowing && GameFrameTick.ActiveCount == 1);
        c.Equal("合成起步只消耗一条本轮路线", 1, e.Result.Routes.Count);
        Harness.Clear(e);
        return (e, m, start, goal, mid, 10000);
    }

    static void I16(Checks c)
    {
        var (e, m, start, goal, at, clock) = BeginSynthetic(c, "I16");
        // 重询前旧路线由玩家→入口方向直行；若拿旧路径，本拍必然误报。
        var away = new List<FVector> { at, new FVector(at.X - 500f, at.Y, at.Z) };
        e.ExpectPath("玩家主动重询改背离入口", at, goal, away);
        SetPlayer(e, at);
        e.SetTime(clock += 10); e.RequestRepath();
        TickAt(e, ref clock);
        c.Equal("主动重询重算为背离入口的新路径后本轮不报", 0, Harness.Count(e, m.Note));
        c.True("确实走玩家主动重询重算", e.Result.Logs.Any(l => l.Message.Contains("玩家主动重询", StringComparison.Ordinal)));
        c.Equal("重询的脚本路径被正式寻路消费", 1, e.Result.Routes.Count(r => r.Reason.StartsWith("玩家主动重询", StringComparison.Ordinal)));
        c.Equal("重询未造成新点重复订阅/节拍", 1, GameFrameTick.ActiveCount);
        e.Stop(); e.Finish();
        c.Equal("关停无工具错误 [" + string.Join(";", e.Result.ToolErrors) + "]", 0, e.Result.ToolErrors.Count);
    }

    static void I17(Checks c)
    {
        var (e, m, start, goal, at, clock) = BeginSynthetic(c, "I17");

        // 第一段：CG 前还没报，暂停中即使几何满足也必须静默。
        SetPlayer(e, at);
        e.SetCg(true); TickAt(e, ref clock);
        c.Equal("剧情暂停整拍静默", 0, Harness.Count(e, m.Note));
        c.Equal("暂停不产生新节拍", 1, GameFrameTick.ActiveCount);
        // 恢复触发既有静默重询；新路径背向入口 -> 恢复拍也不得拿旧路径误报。
        e.ExpectPath("CG恢复静默重询", at, goal, at, new FVector(at.X - 500f, at.Y, at.Z));
        e.SetCg(false); TickAt(e, ref clock);
        c.Equal("CG恢复重询用本轮新方向，旧路线不误报", 0, Harness.Count(e, m.Note));
        c.True("CG恢复确实触发静默重询并消费本轮路径", e.Result.Logs.Any(l => l.Message.Contains("剧情CG结束", StringComparison.Ordinal)) && e.Result.Routes.Count(r => r.Reason == "CG恢复自动重询") == 1);

        // 第二段另起一程：先正常报，再进 CG；恢复后同一靠近过程仍不得重复。
        e.Stop();
        SetPlayer(e, start); e.SetTime(clock += 200);
        e.ExpectPath("重开初始朝向入口", start, goal, start, goal);
        e.StartFollowTo("合成地形入口暂停对照", goal, e.NewOwner("S2", "TerrainHint-synthetic-cg2"));
        Harness.Clear(e); clock = VirtualEnvironment.CurrentMs;
        SetPlayer(e, at); TickAt(e, ref clock);
        c.Equal("暂停对照的正常首拍可报一次", 1, Harness.Count(e, m.Note));
        e.SetCg(true); TickAt(e, ref clock);
        c.Equal("已报后进 CG 不增不减", 1, Harness.Count(e, m.Note));
        e.ExpectPath("CG恢复静默重询2", at, goal, at, goal);
        e.SetCg(false); TickAt(e, ref clock);
        c.True("恢复重询确实采用新的正向路线", e.Result.Routes.Count(r => r.Reason == "CG恢复自动重询") == 2);
        c.Equal("恢复后原靠近账仍在，不因重锚/重询重复", 1, Harness.Count(e, m.Note));
        c.Equal("恢复未新增第二拍", 1, GameFrameTick.ActiveCount);
        e.Stop(); e.Finish();
        c.Equal("关停无工具错误 [" + string.Join(";", e.Result.ToolErrors) + "]", 0, e.Result.ToolErrors.Count);
    }

    static void I18(Checks c)
    {
        var (e, m, start, goal, at, clock) = BeginSynthetic(c, "I18");
        SetPlayer(e, at); TickAt(e, ref clock);
        c.Equal("换目标前旧目标先报一次", 1, Harness.Count(e, m.Note));

        // 仍在入口前不动，直接切到一个同样朝入口的新目标：新目标即新的一次靠近过程。
        e.ExpectPath("换目标后的正向新路径", at, goal, at, goal);
        e.SetTime(clock += 10);
        e.StartFollowTo("换目标后的新导航", goal, e.NewOwner("S2", "TerrainHint-switch2"));
        TickAt(e, ref clock);
        c.True("确实走切换目标重算", e.Result.Routes.Count(r => r.Reason == "切换目标") == 1);
        c.Equal("换目标复位旧账，新目标本轮方向有效可再报一次", 2, Harness.Count(e, m.Note));
        c.Equal("换目标未新增第二拍", 1, GameFrameTick.ActiveCount);
        e.Stop(); e.Finish();
        c.Equal("关停无工具错误 [" + string.Join(";", e.Result.ToolErrors) + "]", 0, e.Result.ToolErrors.Count);
    }
}
