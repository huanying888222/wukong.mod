using System.Reflection;
using WkAccess.A11yMod.Patches;

// 只模拟游戏方法与 Harmony 查找、挂载边界。Apply、Hook 和五个后置回调由正式源码提供。
namespace WkAccess.A11yMod.Patches
{
    internal sealed class DSRoleItem { }
    internal sealed class DSBossRushSettlement { public void EndSwitchPageState() { } }
    internal sealed class VIBossRushAward { public void SetFocusItem(DSRoleItem item, bool animate) { } }
    internal static class AccessTools
    {
        internal static string? Missing;
        internal static MethodInfo? Method(Type type, string name, Type[]? args = null)
        {
            if (name == Missing) return null;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static |
                                       BindingFlags.Public | BindingFlags.NonPublic;
            return args == null ? type.GetMethod(name, flags) : type.GetMethod(name, flags, null, args, null);
        }
    }
    internal sealed record HarmonyMethod(MethodInfo Method);
    internal sealed class Harmony
    {
        internal readonly Dictionary<string, Action> Hooks = new();
        internal void Patch(MethodInfo target, HarmonyMethod postfix)
            => Hooks.Add(target.Name, postfix.Method.CreateDelegate<Action>());
    }
}

namespace WkAccess.A11y
{
    public static partial class Program
    {
        static void Case413()
        {
            UseTolk(); AttachBossObservers(); WireBossRush();
            string[] hooks = { "OnUIPageConstructImpl", "OnUIPageDestructImpl",
                "OnSettlementInitInfoChange", "EndSwitchPageState", "SetFocusItem" };
            var expected = new List<string>();
            for (int i = -1; i < hooks.Length; i++)
            {
                string? missing = i < 0 ? null : hooks[i];
                Input("模拟缺少的游戏方法：" + (missing ?? "无"));
                var patch = new Harmony();
                AccessTools.Missing = missing;
                try { BossRushSettlementPatch.Apply(patch); }
                finally { AccessTools.Missing = null; }
                Need(patch.Hooks.Keys.ToHashSet().SetEquals(hooks.Where(h => h != missing)),
                    $"挂载的方法集合不对，缺失项 {missing}");
                Need(BossField<bool>("_eventsOk") == (missing == null), $"五钩子模式选择错误，缺失项 {missing}");
                var p = NewBossPage(state: "Start");
                GSG.UIMgr!.Show(p.Page);
                GSG.GSPageOP!.TopPage.Value = p.Page;
                if (missing == null)
                {
                    patch.Hooks[hooks[0]]();
                    Need(BossActive && BossTimer == null, "构造回调应开启无定时器的事件模式");
                    patch.Hooks[hooks[2]]();
                    NeedDeliveries(SummaryRech);
                    p.Ds.CurrentDisplayPageState = "Award";
                    patch.Hooks[hooks[4]]();
                    NeedDeliveries(SummaryRech, AwardA);
                    p.Ds.CurrentDisplayPageState = "BattleInfo";
                    patch.Hooks[hooks[3]]();
                    Need(BattlePending, "阶段回调应挂起数据页");
                    BossRushSettlementAnnouncer.NotifySpeechIdle();
                    patch.Hooks[hooks[1]]();
                    Need(!BossActive, "销毁回调应停止监听");
                    expected.AddRange(new[] { SummaryRech, AwardA, BattleStd });
                }
                else
                {
                    if (patch.Hooks.TryGetValue(hooks[0], out var construct)) construct();
                    BossRushSettlementAnnouncer.Poll();
                    Need(BossActive && BossTimer != null, $"缺少 {missing} 时应启动备用定时器");
                    expected.Add(SummaryRech);
                    WaitFor(() => DeliveryTexts().Length >= expected.Count, 3000, $"缺少 {missing} 时的首拍摘要");
                    if (patch.Hooks.TryGetValue(hooks[2], out var dataReady)) dataReady();
                    BossRushSettlementAnnouncer.Poll();
                }
                NeedDeliveries(expected.ToArray());
                StopSession();
            }
            NeedModuleEvents(expected.ToArray());
            NeedRouteDetails(expected.Select(text => ("BossRushSettlement", text)).ToArray());
            Expect("五个回调逐一转发。分别缺少任一个方法时均回退轮询，剩余回调不重复读摘要。");
        }

        static void Case414()
        {
            UseDirect(); AttachBossObservers(); WireBossRush();
            BossRushSettlementAnnouncer.SetEventHooks(true);
            Input("摘要正在直连，奖励已排队。按键打断摘要，随后奖励开口前返回1717。");
            var gate = Sim.NewGate();
            SetDirectHandler(text =>
            {
                if (text == SummaryRech)
                {
                    gate.Wait();
                    return new DirectReply { Result = NvdaDirect.SpeakResult.NoMark };
                }
                return new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717 };
            });
            var p = NewBossPage(state: "Award");
            OpenBossPage(p.Page);
            try
            {
                BossRushSettlementAnnouncer.NotifyAwardFocusChanged();
                WaitFor(() => TextsOf("direct-enter").Contains(SummaryRech), 3000, "摘要开始");
                Need(PassiveQueue().SequenceEqual(new[] { AwardA }), "首件应等待摘要");
                A11yTolk.Speak("玩家按键", interrupt: true);
            }
            finally { gate.Set(); }
            WaitFor(() => !Sim.DirectOn, 3500, "1717 后直连降级");
            WaitPassiveIdle();
            NeedTolkReceives("玩家按键", AwardA);
            SetRootItem(p.Page, "石虎节", "仙品");
            BossRushSettlementAnnouncer.NotifyAwardFocusChanged();
            WaitPassiveIdle();
            var attempts = Of("direct-result");
            Need(attempts.Count == 2 && attempts[0].Text == SummaryRech && attempts[0].Result == "NoMark"
                 && attempts[1].Text == AwardA && attempts[1].Result == "Failed" && attempts[1].Detail == "1717",
                 "应仅有摘要被打断、奖励直连失败两次尝试");
            NeedDeliveries("玩家按键", AwardA, AwardB);
            NeedTolkInterrupts(true, true, true);
            NeedRouteDetails(("BossRushSettlement", SummaryRech), ("BossRushSettlement", AwardA), ("BossRushSettlement", AwardB));
            Expect("不补被打断的摘要，首件失败补一次，第二件按序送达。");
        }

        static void Case415()
        {
            UseDirect(); AttachBossObservers(); WireBossRush();
            BossRushSettlementAnnouncer.SetEventHooks(true);
            Input("先暂停队列，摘要和奖励入队后静音。模拟设置焦点连按三次，放行旧句，解除静音。");
            PassiveSpeech.SetBannerHold(true);
            var p = NewBossPage(state: "Award");
            OpenBossPage(p.Page);
            BossRushSettlementAnnouncer.NotifyAwardFocusChanged();
            Need(PassiveQueue().SequenceEqual(new[] { SummaryRech, AwardA }), "静音前摘要与奖励应已入队");
            A11yTolk.Suppressed = true;
            foreach (string focus in new[] { "设置一", "设置二", "设置三" })
            {
                A11yTolk.Speak(focus, interrupt: true, bypassSuppress: true);
                Need(TextsOf("tolk-receive").LastOrDefault() == focus, "模拟菜单焦点未即时送达");
            }
            PassiveSpeech.SetBannerHold(false);
            WaitPassiveIdle();
            A11yTolk.Suppressed = false;
            SetRootItem(p.Page, "石虎节", "仙品");
            BossRushSettlementAnnouncer.NotifyAwardFocusChanged();
            WaitFor(() => Of("direct-result").Any(e => e.Text == AwardB), 3000, "解除静音后新奖励");
            WaitPassiveIdle();
            NeedDeliveries("设置一", "设置二", "设置三", AwardB);
            NeedDirectMarked(AwardB);
            Need(TextsOf("direct-enter").SequenceEqual(new[] { AwardB }), "静音旧句不应开口");
            NeedRouteDetails(("BossRushSettlement", SummaryRech), ("BossRushSettlement", AwardA), ("BossRushSettlement", AwardB));
            Expect("三个焦点立即送达，已入队两句静音丢弃，解静音后仅播新奖励。");
        }
    }
}
