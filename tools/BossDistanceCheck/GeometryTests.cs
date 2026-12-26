using System;
using System.Collections.Generic;
using WkAccess.BM.Battle;

namespace WkAccess.BossDistanceCheck;

internal static partial class Program
{
#if !BEFORE
    static bool Approx(double a, double b, double eps = 0.0001) => Math.Abs(a - b) <= eps;

    static void GeometryTests()
    {
        Case("G01", "大型 Boss：中心 120m、身体接触点 2.75m；三维厘米→米", () =>
        {
            var p = SetPlayer(); var b = NewBoss("巨灵", new FVector(12000, 0, 0));
            Near(b.Mesh!, 275, 0, 0, "body", 275);
            var r = BossDistance.Evaluate(p, b, 120.0);
            Need("G01a", r.UsedContact && !r.UsedPartRoot && r.Reason == "contact", $"source={r.Reason}");
            Need("G01b", Approx(r.RawDistanceCm, 275) && Approx(r.Meters, 2.75), $"raw={F(r.RawDistanceCm)} m={F(r.Meters)}");
            Need("G01c", b.Mesh.ContactCalls == 1 && b.Parts!.GetAllCalls == 0, $"contact={b.Mesh.ContactCalls} parts={b.Parts.GetAllCalls}");
        });

        Case("G02", "大型门槛 400cm：等于入选、399.9 不入选；取最大半轴", () =>
        {
            var p = SetPlayer();
            var at = NewBoss("门槛等于", new FVector(1000, 0, 0), 100, 400);
            Near(at.Mesh!, 950, 0, 0);
            var r = BossDistance.Evaluate(p, at, 120);
            Need("G02a", r.UsedContact && Approx(r.Meters, 9.5), $"reason={r.Reason} m={F(r.Meters)}");
            var below = NewBoss("门槛以下", new FVector(1000, 0, 0), 399.9f, 399.9f);
            Near(below.Mesh!, 950, 0, 0);
            var r2 = BossDistance.Evaluate(p, below, 120);
            Need("G02b", !r2.UsedBody && r2.Reason == "fallback-not-large" && r2.Meters == 120 && below.Mesh.ContactCalls == 0, $"reason={r2.Reason} m={F(r2.Meters)} contact={below.Mesh.ContactCalls}");
            var neg = NewBoss("负范围", new FVector(12000, 0, 0), -1, 5000);
            Near(neg.Mesh!, 500, 0, 0);
            var r3 = BossDistance.Evaluate(p, neg, 120);
            Need("G02c", !r3.UsedBody && r3.Reason == "fallback-invalid-bounds" && r3.Meters == 120, $"reason={r3.Reason}");
        });

        Case("G03", "普通敌人即使体型和接触点都像大 Boss 也不改", () =>
        {
            var p = SetPlayer(); var b = Ordinary("小妖", new FVector(12000, 0, 0), 3000, 5000);
            Near(b.Mesh!, 275, 0, 0);
            var r = BossDistance.Evaluate(p, b, 120);
            Need("G03a", !r.UsedBody && r.Reason == "fallback-not-boss" && r.Meters == 120, $"reason={r.Reason} m={F(r.Meters)}");
            Need("G03b", b.BoundsCalls == 0 && b.Mesh.ContactCalls == 0 && b.Mesh.BoneIndexCalls == 0, $"bounds={b.BoundsCalls} contact={b.Mesh.ContactCalls} bones={b.Mesh.BoneIndexCalls}");
            var playerBar = NewBoss("玩家条", new FVector(12000, 0, 0), 3000, 5000, BtlShare.EBGUBloodBarType.PlayerBar);
            Near(playerBar.Mesh!, 275, 0, 0);
            Need("G03c", !BossDistance.Evaluate(p, playerBar, 120).UsedBody, "PlayerBar 必须跳过");
            var unlit = NewBoss("未亮普通", new FVector(12000, 0, 0), 3000, 5000, BtlShare.EBGUBloodBarType.None);
            unlit.DebugBar!.PlayerInBossBattle = false;
            Near(unlit.Mesh!, 275, 0, 0);
            var r4 = BossDistance.Evaluate(p, unlit, 120);
            Need("G03d", !r4.UsedBody && r4.Reason == "fallback-not-boss", $"None 无 Boss 战标志必须跳过 reason={r4.Reason}");
        });

        Case("G04", "Boss 档口径：BossBar/EliteBar、带 Boss 战标志的 None 可估，其它不明档不猜", () =>
        {
            var p = SetPlayer();
            foreach (var bar in new[] { BtlShare.EBGUBloodBarType.BossBar, BtlShare.EBGUBloodBarType.EliteBar, BtlShare.EBGUBloodBarType.None })
            {
                var b = NewBoss("档" + bar, new FVector(12000, 0, 0), 20000, 20000, bar);
                b.DebugBar!.PlayerInBossBattle = true;
                Near(b.Mesh!, 275, 0, 0);
                var r = BossDistance.Evaluate(p, b, 120);
                Need("G04-" + bar, r.UsedContact && Approx(r.Meters, 2.75), $"bar={bar} reason={r.Reason} m={F(r.Meters)}");
            }
            var unknown = NewBoss("未知档", new FVector(12000, 0, 0), 3000, 5000, (BtlShare.EBGUBloodBarType)99);
            unknown.DebugBar!.PlayerInBossBattle = true;
            Near(unknown.Mesh!, 275, 0, 0);
            Need("G04-unknown", !BossDistance.Evaluate(p, unknown, 120).UsedBody, "未知档不能猜成 Boss");
        });

        Case("G05", "缺失/死亡/析构/同体/非角色都原值退回", () =>
        {
            var p = SetPlayer();
            var missing = NewBoss("缺数据", new FVector(12000, 0, 0)); missing.DebugBar = null;
            Need("G05a", !BossDistance.Evaluate(p, missing, 61).UsedBody && BossDistance.Evaluate(p, missing, 61).Meters == 61, "null bar");
            var dead = NewBoss("尸体", new FVector(12000, 0, 0), dead: true); Near(dead.Mesh!, 275, 0, 0);
            var rd = BossDistance.Evaluate(p, dead, 62);
            Need("G05b", !rd.UsedBody && rd.Reason == "fallback-dead" && rd.Meters == 62 && dead.Mesh.ContactCalls == 0, $"reason={rd.Reason}");
            var destroyed = NewBoss("已销毁", new FVector(12000, 0, 0)); destroyed.IsDestroyed = true; Near(destroyed.Mesh!, 275, 0, 0);
            Need("G05c", !BossDistance.Evaluate(p, destroyed, 63).UsedBody, "destroyed target");
            var pDead = SetPlayer(); pDead.IsDestroyed = true;
            var b = NewBoss("活体", new FVector(12000, 0, 0)); Near(b.Mesh!, 275, 0, 0);
            Need("G05d", !BossDistance.Evaluate(pDead, b, 64).UsedBody && b.Mesh.ContactCalls == 0, "destroyed player");
            Need("G05e", !BossDistance.Evaluate(null, b, 65).UsedBody && !BossDistance.Evaluate(p, null, 66).UsedBody, "null actor");
            Need("G05f", !BossDistance.Evaluate(b, b, 67).UsedBody && b.Mesh.ContactCalls == 0, "player==target");
            var plain = new AActor { Position = b.Position };
            Need("G05g", !BossDistance.Evaluate(p, plain, 68).UsedBody, "非 BGUCharacterCS 不猜");
        });

        Case("G06", "原距离 -1/NaN/±∞ 原样退回，不修成零或猜数", () =>
        {
            var p = SetPlayer(); var b = NewBoss("巨灵", new FVector(12000, 0, 0)); Near(b.Mesh!, 275, 0, 0);
            foreach (double v in new[] { -1.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                var r = BossDistance.Evaluate(p, b, v);
                bool same = double.IsNaN(v) ? double.IsNaN(r.Meters) : r.Meters.Equals(v);
                Need("G06-" + (double.IsNaN(v) ? "NaN" : v.ToString(Inv)), !r.UsedBody && same && b.Mesh.ContactCalls == 0, $"orig={v} out={r.Meters} reason={r.Reason}");
            }
        });

        Case("G07", "Mesh 缺失/销毁/非本目标所有权：不查碰撞，原值退回", () =>
        {
            var p = SetPlayer();
            var a = NewBoss("无网格", new FVector(12000, 0, 0)); a.Mesh = null;
            Need("G07a", !BossDistance.Evaluate(p, a, 71).UsedBody, "Mesh=null 回原值");
            var b = NewBoss("坏网格", new FVector(12000, 0, 0)); b.Mesh!.IsDestroyed = true; Near(b.Mesh, 275, 0, 0);
            var rb = BossDistance.Evaluate(p, b, 72);
            Need("G07b", !rb.UsedBody && rb.Reason == "fallback-mesh-unavailable" && rb.Meters == 72 && b.Mesh.ContactCalls == 0, $"reason={rb.Reason}");
            var c = NewBoss("别人的网格", new FVector(12000, 0, 0)); var other = new AActor(); c.Mesh!.Owner = other; Near(c.Mesh, 275, 0, 0);
            var rc = BossDistance.Evaluate(p, c, 73);
            Need("G07c", !rc.UsedBody && rc.Reason == "fallback-mesh-unavailable" && rc.Meters == 73 && c.Mesh.ContactCalls == 0, $"reason={rc.Reason}");
        });

        Case("G08", "贴身真实零：显式成功、骨名/骨索引/所有权/有效点齐全才返回 0 米", () =>
        {
            var p = SetPlayer(1000, 0, 100);
            var b = NewBoss("贴脸", new FVector(1000, 0, 500), 1000, 1000);
            Near(b.Mesh!, 1000, 0, 100, "body", 0);
            var r = BossDistance.Evaluate(p, b, 88.0);
            Need("G08a", r.UsedContact && r.Reason == "contact", $"source={r.Reason}");
            Need("G08b", r.RawDistanceCm == 0.0 && r.Meters == 0.0, $"raw={F(r.RawDistanceCm)} m={F(r.Meters)}");
            Need("G08c", b.Mesh.ContactCalls == 1 && b.Mesh.BoneIndexCalls == 1, $"contact={b.Mesh.ContactCalls} bone={b.Mesh.BoneIndexCalls}");
        });

        Case("G09", "无效零不冒充贴身：失败 bool、out 默认原点、负/NaN 距离都不算 0 米", () =>
        {
            var p = SetPlayer();
            var failed = NewBoss("失败默认零", new FVector(12000, 0, 0)); failed.Mesh!.ContactResult = false; failed.Mesh.ContactReportedDistance = 0f;
            var rf = BossDistance.Evaluate(p, failed, 42);
            Need("G09a", !rf.UsedBody && rf.Meters == 42 && rf.RawDistanceCm == 0, $"失败返回应保留42而不是0: m={rf.Meters} reason={rf.Reason}");
            var zeroPoint = NewBoss("默认点零", new FVector(12000, 0, 0)); Near(zeroPoint.Mesh!, 0, 0, 0, "body", 0);
            var rz = BossDistance.Evaluate(p, zeroPoint, 43);
            Need("G09b", !rz.UsedBody && rz.Meters == 43, $"out 点=(0,0,0) 但中心不在原点: m={F(rz.Meters)} reason={rz.Reason}");
            foreach (float bad in new[] { -1f, float.NaN, float.PositiveInfinity })
            {
                var x = NewBoss("坏距离", new FVector(12000, 0, 0)); Near(x.Mesh!, 275, 0, 0, "body", bad);
                var rx = BossDistance.Evaluate(p, x, 44);
                Need("G09-" + bad, !rx.UsedBody && rx.Meters == 44, $"API distance={bad} reason={rx.Reason}");
            }
        });

        Case("G10", "世界原点接触点确实属于原点单位时不算无效默认值", () =>
        {
            var p = SetPlayer(0, 0, 0); var b = NewBoss("原点单位", new FVector(0, 0, 0), 400, 400);
            Near(b.Mesh!, 0, 0, 0, "body", 0);
            var r = BossDistance.Evaluate(p, b, 9);
            Need("G10", r.UsedContact && r.RawDistanceCm == 0 && r.Meters == 0, $"source={r.Reason} m={F(r.Meters)} center=0 允许真实原点零");
        });

        Case("G11", "接触结果的骨名/索引/坐标/边界/返回距离逐项验坏", () =>
        {
            var p = SetPlayer();
            var a = NewBoss("NaN点", new FVector(12000, 0, 0)); Near(a.Mesh!, float.NaN, 0, 0); Near(a.Mesh!, 500, 0, 0); a.Mesh.ContactPoint = new FVector(float.NaN, 0, 0);
            Need("G11a", !BossDistance.Evaluate(p, a, 81).UsedBody, "NaN点");
            var b = NewBoss("Inf点", new FVector(12000, 0, 0)); Near(b.Mesh!, float.PositiveInfinity, 0, 0);
            Need("G11b", !BossDistance.Evaluate(p, b, 81).UsedBody, "∞点");
            var c = NewBoss("None骨", new FVector(12000, 0, 0)); Near(c.Mesh!, 500, 0, 0, "body"); c.Mesh.ContactBone = FName.None;
            Need("G11c", !BossDistance.Evaluate(p, c, 81).UsedBody, "None骨名");
            var d = NewBoss("不存在骨", new FVector(12000, 0, 0)); Near(d.Mesh!, 500, 0, 0, "ghost");
            Need("G11d", !BossDistance.Evaluate(p, d, 81).UsedBody, "GetBoneIndex<0");
            var e = NewBoss("越界点", new FVector(12000, 0, 0)); Near(e.Mesh!, 50000, 0, 0);
            var re = BossDistance.Evaluate(p, e, 81);
            Need("G11e", !re.UsedBody && re.Meters == 81 && re.Reason == "fallback-geometry-unconfirmed", $"越界点 reason={re.Reason}");
            var f = NewBoss("padding内", new FVector(12000, 0, 0)); Near(f.Mesh!, 15004.9f, 0, 0);
            Need("G11f", BossDistance.Evaluate(p, f, 81).UsedContact, "包围盒边界 5cm 数值余量内应可接受");
            var g = NewBoss("padding外", new FVector(12000, 0, 0), 3000, 5000); Near(g.Mesh!, 15005.1f, 0, 0);
            Need("G11g", !BossDistance.Evaluate(p, g, 81).UsedBody, "超出数值余量应拒绝");
        });

        Case("G12", "几何读取抛异常、属性抛异常：全捕获回原值，故障解除后不受污染", () =>
        {
            var p = SetPlayer(); var b = NewBoss("抛异常", new FVector(12000, 0, 0)); Near(b.Mesh!, 275, 0, 0);
            b.Mesh!.ThrowOnContact = true;
            var r = BossDistance.Evaluate(p, b, 91);
            Need("G12a", !r.UsedBody && r.Meters == 91 && r.Reason == "fallback-exception", $"reason={r.Reason}");
            b.Mesh.ThrowOnContact = false;
            Need("G12b", BossDistance.Evaluate(p, b, 91).UsedContact, "后一次正确调用成功（无静态毒化）");

            var x = NewBoss("所有异常", new FVector(12000, 0, 0)); Near(x.Mesh!, 275, 0, 0);
            x.ThrowOnLocation = true; Need("G12c", BossDistance.Evaluate(p, x, 92).Reason == "fallback-exception", "目标位置抛");
            x.ThrowOnLocation = false; x.ThrowOnBounds = true; Need("G12d", BossDistance.Evaluate(p, x, 93).Reason == "fallback-exception", "包围盒抛");
            x.ThrowOnBounds = false; x.Mesh.ThrowOnOwner = true; Need("G12e", BossDistance.Evaluate(p, x, 94).Reason == "fallback-exception", "Owner抛");
            x.Mesh.ThrowOnOwner = false; x.Mesh.ThrowOnBoneIndex = true; Need("G12f", BossDistance.Evaluate(p, x, 95).Reason == "fallback-exception", "骨索引抛");
            x.Mesh.ThrowOnBoneIndex = false; x.DebugBar!.ThrowOnBarType = true; Need("G12g", BossDistance.Evaluate(p, x, 96).Reason == "fallback-exception", "血条档位抛");
            x.DebugBar.ThrowOnBarType = false;
            var pp = SetPlayer(); pp.ThrowOnLocation = true;
            Need("G12h", BossDistance.Evaluate(pp, x, 97).Reason == "fallback-exception", "玩家位置抛");
        });

        Case("G13", "包围盒缺失/非有限：不得把 NaN 当大，回原值", () =>
        {
            var p = SetPlayer();
            foreach (var ext in new[] { new FVector(float.NaN, 0, 0), new FVector(0, 0, float.PositiveInfinity), new FVector(0, 0, 0) })
            {
                var b = NewBoss("坏盒", new FVector(12000, 0, 0)); b.BoundsExtent = ext; Near(b.Mesh!, 275, 0, 0);
                var r = BossDistance.Evaluate(p, b, 101);
                string expectedReason = ext.X == 0 && ext.Y == 0 && ext.Z == 0 ? "fallback-not-large" : "fallback-invalid-bounds";
                Need("G13-" + ext, !r.UsedBody && r.Reason == expectedReason && r.Meters == 101, $"ext={ext} reason={r.Reason}");
            }
            var n = NewBoss("坏中心", new FVector(float.NaN, 0, 0)); Need("G13-centre", !BossDistance.Evaluate(p, n, 102).UsedBody, "target center NaN");
        });

        Case("G14", "厘米/米与三维口径：123cm=1.23m；300cm 水平+400cm 高=5m 而非 3m/500m", () =>
        {
            var p = SetPlayer();
            var a = NewBoss("单位", new FVector(12345, 0, 0), 13000, 20000); Near(a.Mesh!, 123, 0, 0);
            var ra = BossDistance.Evaluate(p, a, 123.45);
            Need("G14a", ra.UsedContact && Approx(ra.RawDistanceCm, 123) && Approx(ra.Meters, 1.23), $"raw={F(ra.RawDistanceCm)}cm meters={F(ra.Meters)}");
            var b = NewBoss("高差三维", new FVector(10000, 0, 5000), 20000, 20000); Near(b.Mesh!, 300, 0, 400);
            var rb = BossDistance.Evaluate(p, b, 100);
            Need("G14b", rb.UsedContact && Approx(rb.RawDistanceCm, 500) && Approx(rb.Meters, 5.0), $"raw={F(rb.RawDistanceCm)} m={F(rb.Meters)}；仅投影会是3m");
        });

        Case("G15", "主路失败→部件根骨备路：几何最近，不按增伤/收益/可破坏标签排序", () =>
        {
            var p = SetPlayer(); var b = NewBoss("多部位", new FVector(10000, 0, 0));
            b.Mesh!.ContactResult = false;
            b.Mesh.Bones.Add("farBoost"); b.Mesh.Bones.Add("nearPlain");
            b.Mesh.SocketPoints["farBoost"] = new FVector(5000, 0, 0);
            b.Mesh.SocketPoints["nearPlain"] = new FVector(1000, 0, 0);
            b.Parts!.Parts = new()
            {
                [1] = new PartInfoData { RootBoneName = new() { "farBoost" }, CanReduceUnitHP = true, ReduceHPAdditionRatio = 250, PartName = "增伤弱点", DescID = 9001 },
                [2] = new PartInfoData { RootBoneName = new() { "nearPlain" }, CanReduceUnitHP = false, ReduceHPAdditionRatio = 0, PartName = "普通身体", DescID = 9002 },
            };
            var r = BossDistance.Evaluate(p, b, 120);
            Need("G15a", r.UsedPartRoot && r.Reason == "part-root", $"source={r.Reason}");
            Need("G15b", Approx(r.RawDistanceCm, 1000) && Approx(r.Meters, 10), $"raw={F(r.RawDistanceCm)} m={F(r.Meters)}（若优先增伤会报50m）");
            Need("G15c", b.Mesh.ContactCalls == 1 && b.Parts.GetAllCalls == 1, $"contact={b.Mesh.ContactCalls} partsGetAll={b.Parts.GetAllCalls}");
        });

        Case("G16", "根骨正碰撞用碰撞点，gap=0 的模糊零只作无结果并改用骨点", () =>
        {
            var p = SetPlayer(); var b = NewBoss("根骨碰撞", new FVector(10000, 0, 0)); b.Mesh!.ContactResult = false;
            b.Mesh.CollisionPoints["root"] = new FVector(700, 0, 0); b.Mesh.CollisionGaps["root"] = 10f;
            b.Mesh.SocketPoints["root"] = new FVector(2500, 0, 0);
            b.Parts!.Parts = new() { [1] = new PartInfoData { RootBoneName = new() { "root" } } };
            var r = BossDistance.Evaluate(p, b, 100);
            Need("G16a", r.UsedPartRoot && Approx(r.RawDistanceCm, 700), $"raw={F(r.RawDistanceCm)}；用 socket 会成25m");

            ResetCommon(); p = SetPlayer(); b = NewBoss("根骨零歧义", new FVector(10000, 0, 1600)); b.Mesh!.ContactResult = false;
            b.Mesh.CollisionPoints["root"] = new FVector(500, 0, 0); b.Mesh.CollisionGaps["root"] = 0f;
            b.Mesh.SocketPoints["root"] = new FVector(2000, 0, 0);
            b.Parts!.Parts = new() { [1] = new PartInfoData { RootBoneName = new() { "root" } } };
            var rz = BossDistance.Evaluate(p, b, 100);
            Need("G16b", rz.UsedPartRoot && Approx(rz.RawDistanceCm, 2000) && rz.Meters != 0, $"gap=0 不当真实贴身，改用已确认骨点: raw={F(rz.RawDistanceCm)}");
        });

        Case("G17", "根骨缺失/越界/坏骨名：跳过坏候选，仍取可确认的最近", () =>
        {
            var p = SetPlayer(); var b = NewBoss("坏候选", new FVector(10000, 0, 0)); b.Mesh!.ContactResult = false;
            b.Mesh.SocketPoints["root"] = new FVector(900, 0, 0);
            b.Mesh.CollisionPoints["body"] = new FVector(50000, 0, 0); b.Mesh.CollisionGaps["body"] = 5f; // 正 gap 但点越界，应改用骨点
            b.Mesh.SocketPoints["body"] = new FVector(250, 0, 0);
            b.Parts!.Parts = new()
            {
                [1] = new PartInfoData { RootBoneName = new() { "ghost", "root", "body", "root" } },
                [2] = new PartInfoData { RootBoneName = new() { "", "root" } },
                [3] = new PartInfoData { RootBoneName = null! },
            };
            var r = BossDistance.Evaluate(p, b, 100);
            Need("G17a", r.UsedPartRoot && Approx(r.RawDistanceCm, 250), $"raw={F(r.RawDistanceCm)} m={F(r.Meters)}");
            Need("G17b", b.Mesh.CollisionCalls == 2, $"ghost 先被 GetBoneIndex<0 跳过，重复 root 去重，应只查 root/body 两点: collision={b.Mesh.CollisionCalls}");
            var one = NewBoss("只有坏骨点", new FVector(10000, 0, 0)); one.Mesh!.ContactResult = false;
            one.Mesh.SocketPoints["root"] = new FVector(float.NaN, 0, 0);
            one.Parts!.Parts = new() { [1] = new PartInfoData { RootBoneName = new() { "root" } } };
            var r2 = BossDistance.Evaluate(p, one, 104);
            Need("G17c", !r2.UsedBody && r2.Meters == 104, $"全坏回原值: reason={r2.Reason}");
        });

        Case("G18", "根骨异常、空数据、超数量上限：不完整/不确定就原值退回", () =>
        {
            var p = SetPlayer();
            var nullParts = NewBoss("无部件", new FVector(10000, 0, 0)); nullParts.Mesh!.ContactResult = false; nullParts.Parts = null;
            Need("G18a", !BossDistance.Evaluate(p, nullParts, 110).UsedBody, "Parts null");
            var empty = NewBoss("空部件", new FVector(10000, 0, 0)); empty.Mesh!.ContactResult = false; empty.Parts!.Parts = new();
            Need("G18b", !BossDistance.Evaluate(p, empty, 111).UsedBody, "Parts 空");
            var thr = NewBoss("取部件抛", new FVector(10000, 0, 0)); thr.Mesh!.ContactResult = false;
            thr.Mesh.SocketPoints["root"] = new FVector(300, 0, 0); thr.Parts!.Parts = new() { [1] = new PartInfoData { RootBoneName = new() { "root" } } };
            thr.Parts.ThrowOnGetAll = true;
            var rt = BossDistance.Evaluate(p, thr, 112);
            Need("G18c", !rt.UsedBody && rt.Meters == 112 && rt.Reason == "fallback-exception", $"GetAllPartInfo异常 reason={rt.Reason}");
            thr.Parts.ThrowOnGetAll = false;
            thr.Mesh.ThrowOnCollision = true;
            var rc = BossDistance.Evaluate(p, thr, 113);
            Need("G18d", !rc.UsedBody && rc.Meters == 113 && rc.Reason == "fallback-exception", $"根骨碰撞异常 reason={rc.Reason}");
            thr.Mesh.ThrowOnCollision = false; thr.Mesh.ThrowOnSocket = true;
            var rs = BossDistance.Evaluate(p, thr, 114);
            Need("G18e", !rs.UsedBody && rs.Meters == 114 && rs.Reason == "fallback-exception", $"根骨点异常 reason={rs.Reason}");

            var tooManyRoots = NewBoss("过多根骨", new FVector(10000, 0, 0)); tooManyRoots.Mesh!.ContactResult = false;
            var names = new List<string>(); for (int i = 0; i <= BossDistance.MaxRootCandidates; i++) { string n = "root" + i; names.Add(n); tooManyRoots.Mesh.Bones.Add(n); tooManyRoots.Mesh.SocketPoints[n] = new FVector(100 + i, 0, 0); }
            tooManyRoots.Parts!.Parts = new() { [1] = new PartInfoData { RootBoneName = names } };
            var rr = BossDistance.Evaluate(p, tooManyRoots, 115);
            Need("G18f", !rr.UsedBody && rr.Meters == 115, $"超过 MaxRootCandidates={BossDistance.MaxRootCandidates} 拒绝不完整选择 reason={rr.Reason}");

            var tooManyParts = NewBoss("过多部件", new FVector(10000, 0, 0)); tooManyParts.Mesh!.ContactResult = false;
            tooManyParts.Parts!.Parts = new(); for (int i = 0; i <= BossDistance.MaxPartEntries; i++) tooManyParts.Parts.Parts[i] = new PartInfoData { RootBoneName = new() { "root" } };
            tooManyParts.Mesh.SocketPoints["root"] = new FVector(100, 0, 0);
            var rp = BossDistance.Evaluate(p, tooManyParts, 116);
            Need("G18g", !rp.UsedBody && rp.Meters == 116, $"超过 MaxPartEntries={BossDistance.MaxPartEntries} 拒绝 reason={rp.Reason}");
        });

        Case("G19", "查询中/查询后对象失效或换主：不信刚返回的点", () =>
        {
            var p = SetPlayer(); var a = NewBoss("打断销毁", new FVector(12000, 0, 0)); Near(a.Mesh!, 275, 0, 0);
            a.Mesh!.AfterContact = () => a.IsDestroyed = true;
            var ra = BossDistance.Evaluate(p, a, 121);
            Need("G19a", !ra.UsedBody && ra.Meters == 121, $"AfterContact析构 reason={ra.Reason}");
            var b = NewBoss("打断换主", new FVector(12000, 0, 0)); Near(b.Mesh!, 275, 0, 0);
            var other = new AActor(); b.Mesh!.AfterContact = () => b.Mesh.Owner = other;
            var rb = BossDistance.Evaluate(p, b, 122);
            Need("G19b", !rb.UsedBody && rb.Meters == 122, $"AfterContact换主 reason={rb.Reason}");
            var c = NewBoss("打断析构网格", new FVector(12000, 0, 0)); Near(c.Mesh!, 275, 0, 0);
            c.Mesh!.AfterContact = () => c.Mesh.IsDestroyed = true;
            Need("G19c", !BossDistance.Evaluate(p, c, 123).UsedBody, "AfterContact网格销毁");
        });

        Case("G21", "换图或换网格后不能用过期身体点", () =>
        {
            var p = SetPlayer(); var b = NewBoss("巨灵", new FVector(12000, 0, 0));
            Near(b.Mesh!, 275, 0, 0); b.World = new object();
            Need("G21a", BossDistance.ForSpeech(p,b,120)==120, "不同世界");
            b.World = p.World;
            b.Mesh!.AfterContact = () => p.IsDestroyed = true;
            Need("G21b", BossDistance.ForSpeech(p,b,120)==120, "玩家离场");
            p.IsDestroyed = false;
            b.Mesh.AfterContact = () => b.Mesh = null;
            Need("G21c", BossDistance.ForSpeech(p,b,120)==120, "原组件离开当前模型");
        });
        Case("G20", "无状态：重复调用、同名换目标、改位置、旧对象销毁后重来不借上一只身体", () =>
        {
            ResetCommon(); var p = SetPlayer();
            var a = NewBoss("同名巨灵", new FVector(12000, 0, 0)); Near(a.Mesh!, 100, 0, 0);
            var r1 = BossDistance.Evaluate(p, a, 120); var r2 = BossDistance.Evaluate(p, a, 120);
            Need("G20a", r1.UsedContact && r2.UsedContact && Approx(r2.RawDistanceCm, 100) && a.Mesh.ContactCalls == 2, $"重复调用各自计算不缓存: calls={a.Mesh.ContactCalls}");
            var b = NewBoss("同名巨灵", new FVector(13000, 0, 0)); Near(b.Mesh!, 800, 0, 0);
            var r3 = BossDistance.Evaluate(p, b, 130);
            Need("G20b", r3.UsedContact && Approx(r3.RawDistanceCm, 800) && a.Mesh.ContactCalls == 2 && b.Mesh.ContactCalls == 1, $"新对象只用自己接触点 raw={F(r3.RawDistanceCm)}");
            a.IsDestroyed = true;
            var ra = BossDistance.Evaluate(p, a, 120);
            Need("G20c", !ra.UsedBody && ra.Meters == 120 && Approx(BossDistance.Evaluate(p, b, 130).RawDistanceCm, 800), "旧对象销毁后退回，不污染新对象");
            b.Mesh!.ContactPoint = new FVector(950, 0, 0);
            var r4 = BossDistance.Evaluate(p, b, 130);
            Need("G20d", r4.UsedContact && Approx(r4.RawDistanceCm, 950), $"同对象位置改变后重算 raw={F(r4.RawDistanceCm)}");
            b.Mesh.ContactResult = false; b.Parts!.Parts.Clear();
            var rf = BossDistance.Evaluate(p, b, 130);
            Need("G20e", !rf.UsedBody && rf.Meters == 130, "后来几何失败回原值，不保留上次5m/9.5m");
        });
    }
#endif
}
