using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using WkAccess.A11y;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;
using WkAccess.A11y.CombatTrackerProbe;
using BtlShare;

namespace WkAccess.A11y;

public static partial class Program
{
    const BindingFlags StaticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Action<string>? _combatObserver;
    static Action<string>? _combatBystander;

    sealed class TestPawn : APawn
    {
        public TestPawn(float x = 0, float y = 0, float z = 0)
        {
            Position = new FVector(x, y, z);
            IsDestroyed = false;
        }
    }

    sealed class TestBoss : BGUCharacterCS
    {
        public TestBoss(string name, float x, float y, float z, EBGUBloodBarType type,
            float hpPercent = 50f, bool flag = true, bool inBattle = true, int resId = 1023)
        {
            DebugName = name;
            Position = new FVector(x, y, z);
            ResId = resId;
            DebugInBattle = inBattle;
            DebugBar = new BUC_UnitBarInfoData
            {
                BarType = type,
                BloodBarPercent = hpPercent / 100f,
                PlayerInBossBattle = flag,
                IsInBattle = inBattle,
            };
        }
    }

    static void Input(string detail) => Sim.Record("input", channel: "Game", detail: detail);
    static void Snapshot(string detail) => Sim.Record("snapshot", channel: "Probe", detail: detail);
    static void SimTick() => Sim.Record("sim-tick", channel: "Timer", detail: "模拟 3 秒定时投递 -> CombatTracker.Poll()");

    static TestPawn SetPlayer(float x = 0, float y = 0, float z = 0)
    {
        var p = new TestPawn(x, y, z);
        WkUtils.ControlledPawn = p;
        return p;
    }

    static TestBoss Boss(string name, float x, float y, float z, EBGUBloodBarType type,
        float hp = 50f, bool flag = true, bool inBattle = true, int resId = 1023)
        => new TestBoss(name, x, y, z, type, hp, flag, inBattle, resId);

    static void EnterFight(bool enabled = true, bool inGame = true, bool gate = true, bool cg = false)
    {
        CombatTracker.SetEnabled(enabled);
        CombatTracker.SetCgMuted(cg);
        GameState.IsInGame = inGame;
        CombatGate.IsActive = gate;
    }

    static void UseTolk()
    {
        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
        A11yTolk.TolkSpeaking = false;
        A11yTolk.IsLikelySpeaking = false;
        A11yTolk.Suppressed = false;
    }

    static void UseDirect()
    {
        Sim.NvdaAvailable = true;
        Sim.DirectOn = false;
        PassiveSpeech.EnsureDirectProbe();
        WaitFor(() => Sim.DirectOn, 3000, "NVDA 直连探测通过");
    }

    static void SetDirectHandler(Func<string, DirectReply> handler) => Sim.DirectHandler = handler;

    static void FirePoll()
    {
        SimTick();
        FThreading.RunOnGameThread(CombatTracker.Poll);
        FThreading.PumpAll();
    }

    static object TimerToken()
    {
        var field = typeof(CombatTracker).GetField("_startToken", StaticAny);
        return field?.GetValue(null) ?? new object();
    }

    static object? TimerObject()
        => typeof(CombatTracker).GetField("_timer", StaticAny)?.GetValue(null);

    static void FireTimer(object? token)
    {
        Sim.Record("timer-callback", channel: "Timer", detail: "模拟正式定时器回调进入 TimerTick");
        var method = typeof(CombatTracker).GetMethod("TimerTick", StaticAny);
        if (method != null)
        {
            method.Invoke(null, new[] { token });
            return;
        }

        // 修前源码没有可调用的正式回调入口；按旧 TryInit 中 Timer lambda 的原样投递逻辑重放。
        Sim.Record("timer-legacy", channel: "Timer", detail: "修前源码定时器回调：Enabled 为真即投递 Poll");
        if (CombatTracker.Enabled) FThreading.RunOnGameThread(CombatTracker.Poll, "CombatTrackerLegacyTimer");
    }

    static void SetPassiveBusy(bool busy)
    {
        typeof(PassiveSpeech).GetField("_inFlight", StaticAny)!.SetValue(null, busy);
        if (busy)
        {
            typeof(PassiveSpeech).GetField("_inFlightAt", StaticAny)!.SetValue(null, Environment.TickCount);
            typeof(PassiveSpeech).GetField("_inFlightText", StaticAny)!.SetValue(null, "占麦");
        }
    }

    static bool WaitFor(Func<bool> cond, int timeoutMs, string what)
    {
        if (Sim.WaitFor(cond, timeoutMs)) return true;
        throw new CaseFailure($"等待超时（{timeoutMs}ms）：{what}");
    }

    static List<string> PassiveQueue()
    {
        var field = typeof(PassiveSpeech).GetField("_queue", StaticAny)!;
        var sync = typeof(PassiveSpeech).GetField("_lock", StaticAny)!.GetValue(null)!;
        lock (sync)
        {
            var raw = (IEnumerable)field.GetValue(null)!;
            var result = new List<string>();
            foreach (var item in raw)
            {
                if (item == null) throw new CaseFailure("被动队列出现空项");
                if (item is string plain) { result.Add(plain); continue; }
                var textField = item.GetType().GetField("Text", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (textField == null || textField.FieldType != typeof(string))
                    throw new CaseFailure("未知的被动队列元素结构：" + item.GetType().FullName);
                result.Add((string)(textField.GetValue(item) ?? ""));
            }
            return result;
        }
    }

    static void WaitPassiveIdle(int timeoutMs = 3500)
    {
        WaitFor(() => !PassiveSpeech.IsSpeaking && PassiveQueue().Count == 0, timeoutMs, "被动队列念空");
        FThreading.PumpAll();
    }

    static T Field<T>(string name)
    {
        var f = typeof(CombatTracker).GetField(name, StaticAny);
        return f == null ? default! : (T)f.GetValue(null)!;
    }

    static void SetField(string name, object? value)
    {
        var f = typeof(CombatTracker).GetField(name, StaticAny);
        if (f == null) throw new CaseFailure("找不到 CombatTracker 字段 " + name);
        f.SetValue(null, value);
    }

    static int Scans => Field<int>("_scans");
    static int Spoken => Field<int>("_spoken");
    static int HitTicks => Field<int>("_hitTicks");
    static bool InFight => Field<bool>("_inFight");
    static string BossName => Field<string>("_bossName") ?? "";
    static string HitName => Field<string>("_hitName") ?? "";

    static int FreshCalls => WorldEntityScanner.FreshCalls;
    static int CachedCalls => WorldEntityScanner.CachedCalls;

    static IDictionary HitTable()
        => (IDictionary)typeof(CombatTracker).GetField("_hits", StaticAny)!.GetValue(null)!;

    static void SetHitTime(AActor actor, long ms)
    {
        var d = HitTable();
        var box = d[actor]!;
        box.GetType().GetField("Ms")!.SetValue(box, ms);
        d[actor] = box;
    }

    static void SetHitDamage(AActor actor, float dmg)
    {
        var d = HitTable();
        var box = d[actor]!;
        box.GetType().GetField("Dmg")!.SetValue(box, dmg);
        d[actor] = box;
    }

    static long HitTime(AActor actor)
    {
        var box = HitTable()[actor]!;
        return (long)box.GetType().GetField("Ms")!.GetValue(box)!;
    }

    static float HitDamage(AActor actor)
    {
        var box = HitTable()[actor]!;
        return (float)box.GetType().GetField("Dmg")!.GetValue(box)!;
    }

    static void AttachCombatObservers(bool withBystander = false)
    {
        var ev = typeof(CombatTracker).GetEvent("OnAnnounce", StaticAny);
        if (ev == null) return;
        _combatObserver = t => Sim.Record("combat-event", text: t, channel: "CombatTracker");
        ev.AddEventHandler(null, _combatObserver);
        if (withBystander)
        {
            _combatBystander = t => Sim.Record("combat-bystander", text: t, channel: "CombatTracker");
            ev.AddEventHandler(null, _combatBystander);
        }
    }

    static void RemoveCombatObservers()
    {
        var ev = typeof(CombatTracker).GetEvent("OnAnnounce", StaticAny);
        if (ev != null)
        {
            try { if (_combatObserver != null) ev.RemoveEventHandler(null, _combatObserver); } catch { }
            try { if (_combatBystander != null) ev.RemoveEventHandler(null, _combatBystander); } catch { }
        }
        _combatObserver = null; _combatBystander = null;
    }

    static void WireAll() => ModMainCombatTrackerSnippet.InitCombatTracker();
    static void UnwireAll() => ModMainCombatTrackerSnippet.DeInitCombatTracker();

    static string[] DeliveryDetails()
        => Sim.Snapshot().Where(e => (e.Kind == "direct-result" && e.Result == "Marked") || e.Kind == "tolk-receive")
            .OrderBy(e => e.Seq).Select(e => e.Kind == "tolk-receive" ? $"Tolk:{e.Text}[interrupt={e.Interrupt}]"
                : $"Direct:{e.Text}[Marked]").ToArray();

    static string[] RouteDetails()
        => Of("combat-route").OrderBy(e => e.Seq).Select(e => $"source={e.Result} text={e.Text}").ToArray();

    static string[] Timeline()
        => Sim.Snapshot()
            .Where(e => e.Kind is "input" or "snapshot" or "sim-tick" or "combat-event" or "combat-bystander"
                        or "combat-route" or "direct-enter" or "direct-result" or "tolk-receive" or "tolk-suppressed"
                        or "game-queued" or "game-executed" or "timer-callback" or "timer-legacy")
            .OrderBy(e => e.Seq).Select(e =>
            {
                var t = e.Text.Length > 0 ? $" text={e.Text}" : "";
                var d = e.Detail.Length > 0 ? $" detail={e.Detail}" : "";
                var r = e.Result.Length > 0 ? $" result={e.Result}" : "";
                return $"{e.Seq}@{e.AtMs}ms {e.Kind}{t}{r}{d}";
            }).ToArray();

    static void CleanupCase()
    {
        try { Sim.ReleaseAllGates(); } catch { }
        try { UnwireAll(); } catch { }
        try { RemoveCombatObservers(); } catch { }
        try { CombatTracker.Stop(); } catch { }
        try { PassiveSpeech.Stop(); } catch { }
        try { FThreading.PumpAll(); } catch { }
    }
}
