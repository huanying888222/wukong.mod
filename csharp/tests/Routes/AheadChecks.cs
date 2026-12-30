using System;
using System.Collections.Generic;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Speech;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class AheadChecks
{
    public static void Run()
    {
        var labels = new Dictionary<string, string>
        {
            ["ahead.sampled"] = "sampled {0}", ["ahead.drop"] = "drop {0} {1}", ["ahead.unknown"] = "unknown",
            ["ahead.missing"] = "unconfirmed {0}", ["ahead.alertDrop"] = "edge", ["ahead.alertMissing"] = "gap"
        };
        AheadReading Ray(double? a, double? b, bool clear = true, double x = 1) =>
            AheadReading.EdgeAt(new WorldPoint(x, 0, 0), 1, .4, .9, a, b, clear);
        var drop = Ray(3, 2);
        var missing = Ray(null, null);
        Require(drop.Kind == AheadKind.Drop && drop.Describe(labels) == "drop 1 2" &&
            Ray(.9, .95).Kind == AheadKind.Drop, "two measurements and conservative depth");
        Require(missing.Kind == AheadKind.MissingSupport && missing.Describe(labels) == "unconfirmed 1",
            "two missing hits do not prove a cliff");
        foreach (var uncertain in new[] { Ray(.2, .3), Ray(.8, .9), Ray(3, .1), Ray(3, null), Ray(null, 3),
                     Ray(3, 3, false), Ray(null, null, false), Ray(double.NaN, 3), Ray(2, double.PositiveInfinity),
                     Ray(1, 1, true, double.NaN), AheadReading.Sampled(0),
                     AheadReading.EdgeAt(default, 1, 2, .8, 3, 3, true) })
            Require(uncertain.Kind == AheadKind.Unknown && uncertain.Describe(labels) == "unknown",
                "normal steps, obstruction or insufficient evidence");
        Require(AheadReading.Sampled(2).Describe(labels) == "sampled 2", "report actual sample span");
        labels["ahead.up"] = "up {1}";
        labels["ahead.down"] = "down {1}";
        Require(AheadReading.Profile(2, .02, .02).Describe(labels) == "sampled 2" &&
            AheadReading.Profile(2, .3, .02).Describe(labels) == "up 0.3" &&
            AheadReading.Profile(2, -.3, .02).Describe(labels) == "down 0.3" &&
            AheadReading.Profile(2, double.NaN, .02).Kind == AheadKind.Unknown, "signed height profile");

        var pending = new Queue<Action<RouteOutput>>();
        var session = new RouteOutput();
        var state = new AheadAlerts(labels, action => { pending.Enqueue(action); return true; });
        void Expect(string? line)
        {
            while (pending.Count > 0) pending.Dequeue()(session);
            Output.Expect(session, line, SpeechPriority.Event);
        }
        state.Observe(drop, 0);
        state.Observe(Ray(2, 2, true, 5), 90);
        state.Observe(drop, 180);
        Expect(null);
        state.Observe(drop, 270);
        state.Observe(drop, 360);
        Expect("edge");
        state.Observe(drop, 450);
        Expect(null);
        state.Observe(missing, 540);
        state.Observe(missing, 630);
        state.Clear();
        Expect(null);
        state.Observe(missing, 720);
        state.Observe(missing, 1250);
        Expect(null);
        state.Observe(missing, 1340);
        Expect("gap");
        state.Observe(drop, 1430);
        state.Observe(drop, 1520);
        // 只处理撤销旧提示的回调。危险消失后才投递的新提示必须失效。
        while (pending.Count > 1) pending.Dequeue()(session);
        state.Observe(default, 1610);
        Require(!WkAccess.A11y.A11yTolk.Speech.Any(), "expired hazard escaped before cancellation reached reader");
        Expect(null);
        state.Observe(drop, 2000);
        state.Observe(drop, 2300);
        Expect("edge");
        state.Clear();
        Require(drop.Describe(ReaderChecks.Labels) == "前方约1米有明显落差；探测深度约2米" &&
            missing.Describe(ReaderChecks.Labels) == "前方约1米未探到支撑；落差无法确认" &&
            !AheadReading.Sampled(2).Describe(ReaderChecks.Labels).Contains("安全"), "live query labels");
    }
}
