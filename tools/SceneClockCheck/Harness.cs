using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using WkAccess.A11y;
using WkAccess.BM.Battle;

// SceneClockCheck 的测试替身与时钟注入。
//
// 被直接编译的正式源码是 csharp/WkAccess/BM/SceneMonitor.Polling.cs（整份原样链接）、
// csharp/WkAccess/A11y/Runtime/MonotonicClock.cs（整份原样链接）以及从
// csharp/WkAccess/BM/SceneMonitor.cs 原样抽取的 Start()/Stop()。
//
// 取时注入利用 C# 的命名空间优先规则：本文件在 WkAccess.BM 里定义同名的
// Environment / MonotonicClock / Timer，于是正式源码里写成 Environment.TickCount
// 或 MonotonicClock.Now 的表达式会绑定到这里的可控替身，而不是真实系统时钟或真实
// Stopwatch。这样同一份正式源码既能在“旧口径（有符号 TickCount）”下回放，也能在
// “新口径（long 单调毫秒）”下回放。真实 MonotonicClock 也在同一个程序集里（命名空间
// WkAccess.A11y），由 Program 的 F01 直接验证它不是测试重写的算法。
namespace WkAccess.BM
{
    /// <summary>可控的两套时钟与游戏世界状态。只给 SceneClockCheck 使用。</summary>
    public static class SimEnv
    {
        /// <summary>模拟原始 Environment.TickCount 的 int 值（可为负）。</summary>
        public static int TickCountValue;
        /// <summary>模拟新的 64 位单调毫秒时钟，从进程启动起算、永不回退。</summary>
        public static long MonoMs;
        /// <summary>模拟 AttackAlertMonitor.NowMs 自己的单调时钟（与上面两套无关）。</summary>
        public static long AlertMs;
        public static bool WorldAvailable = true;
        public static UObject WorldObject = new UObject("world-A");
        public static int FsmState = SGI_Global.InBattleStandAlone;
        public static bool TravelLevel;
        public static bool AlertEventDriven = true;
        public static bool AlertFullySubscribed;
        public static bool AlertCanSubscribe = true;

        public static void Reset()
        {
            TickCountValue = 0;
            MonoMs = 0;
            AlertMs = 5000;
            WorldAvailable = true;
            WorldObject = new UObject("world-A");
            FsmState = SGI_Global.InBattleStandAlone;
            TravelLevel = false;
            AlertEventDriven = true;
            AlertFullySubscribed = false;
            AlertCanSubscribe = true;
        }
    }

    /// <summary>模块替身的调用记录与“是否订阅成功”开关。</summary>
    public static class Probe
    {
        public static readonly Dictionary<string, int> Attempts = new();
        public static readonly Dictionary<string, UObject?> LastWorld = new();
        public static readonly Dictionary<string, List<string>> WorldLog = new();
        public static readonly Dictionary<string, bool> Success = new();
        public static readonly Dictionary<string, int> Polls = new();
        public static readonly List<GameState.GameScene> SceneChanges = new();
        public static int PopupStarts, PopupStops, PopupPolls, GameStateClearCount;

        public static void Record(string name, UObject? world)
        {
            Attempts[name] = Count(name) + 1;
            LastWorld[name] = world;
            if (!WorldLog.TryGetValue(name, out var list)) WorldLog[name] = list = new List<string>();
            list.Add(world == null ? "<null>" : world.GetName());
        }

        public static int Count(string name) => Attempts.TryGetValue(name, out var n) ? n : 0;
        public static bool IsSubscribed(string name) => !Success.TryGetValue(name, out var ok) || ok;
        public static void SetSubscribed(string name, bool ok) => Success[name] = ok;
        public static void Poll(string name) => Polls[name] = (Polls.TryGetValue(name, out var n) ? n : 0) + 1;
        public static int PollCount(string name) => Polls.TryGetValue(name, out var n) ? n : 0;

        public static void Reset()
        {
            Attempts.Clear(); LastWorld.Clear(); WorldLog.Clear(); Success.Clear();
            Polls.Clear(); SceneChanges.Clear();
            PopupStarts = PopupStops = PopupPolls = GameStateClearCount = 0;
        }
    }

    /// <summary>模拟原 System.Environment（只有有符号 TickCount 与 64 位值）。</summary>
    public static class Environment
    {
        public static int TickCount => SimEnv.TickCountValue;
        public static long TickCount64 => unchecked((uint)SimEnv.TickCountValue);
    }

    /// <summary>在 WkAccess.BM 命名空间里遮住真实 WkAccess.A11y.MonotonicClock，供确定性回放。</summary>
    public static class MonotonicClock
    {
        public static long Now => SimEnv.MonoMs;
    }

    /// <summary>模拟 System.Threading.Timer：只记录 5000/2000 节奏，Fire 由测试驱动。</summary>
    public sealed class Timer : IDisposable
    {
        public static readonly List<Timer> All = new();
        readonly Action<object?> _callback;
        public readonly int DueTime, Period;
        public bool Disposed;
        public Timer(Action<object?> callback, object? state, int dueTime, int period)
        {
            _callback = callback;
            DueTime = dueTime;
            Period = period;
            All.Add(this);
        }
        public void Fire() => _callback(null);
        public void Dispose() { Disposed = true; }
    }

    public sealed class UObject
    {
        public readonly string Name;
        public UObject? Outer;
        public UObject(string name) { Name = name; }
        public UObject? GetOutermost() => Outer ?? this;
        public string GetName() => Name;
    }

    public class GSUIPage
    {
        public string Name = "TestPage";
    }

    public sealed class PageOperator
    {
        public GSBindProp<GSUIPage> TopPage = new();
        public bool Showing;
        public bool PageGraphRawIsUiPageShowIng(int pageId) => Showing;
    }

    public static class GSG
    {
        public static object Context = new();
        public static PageOperator? GSPageOP = new PageOperator();
    }

    public static class B1PageCache
    {
        public static bool TryGetPageId(string ueName, out int pid) { pid = 1; return ueName.Length > 0; }
    }

    public static class GameState
    {
        // 原时钟场景假定已进入存档。进场回放从未就绪状态开始。
        public static bool GameplayReady;
        public static bool InGameScene => LastScene == GameScene.InGame;
        public static bool InLoadingScene => LastScene == GameScene.Loading;
        public static bool IsInGame => GameplayReady && InGameScene;
        public enum GameScene { MainMenu, InGame, Startup, LogIn, Loading }
        public static string? CurrentMapName;
        public static readonly HashSet<int> VisiblePages = new();
        public static GameScene LastScene;
        public static void SetScene(GameScene scene) { LastScene = scene; Probe.SceneChanges.Add(scene); }
        public static void SetMapName(string name) => CurrentMapName = name;
        public static void SetPageActive(int pageId, bool active)
        {
            if (active) VisiblePages.Add(pageId); else VisiblePages.Remove(pageId);
        }
        public static void RemovePageSilent(int pageId) => VisiblePages.Remove(pageId);
        public static void Clear()
        {
            Probe.GameStateClearCount++;
            LastScene = GameScene.Startup;
            CurrentMapName = null;
            VisiblePages.Clear();
        }
    }

    public static class SGI_Global
    {
        public const int None = 0;
        public const int MainMenu = 1;
        public const int InBattleStandAlone = 2;
        public const int WaitGameStart = 3;
        public const int WXLogin = 4;
    }

    public sealed class BGW_GameLifeTimeMgr
    {
        public bool IsInFSMState(int state) => SimEnv.FsmState == state;
        public bool IsInTravelLevel() => SimEnv.TravelLevel;
    }

    /// <summary>SceneMonitor 在原文件里的私有静态字段，抽出 Start/Stop 时需要由本文件补齐。</summary>
    public static partial class SceneMonitor
    {
        static BGW_GameLifeTimeMgr? _lifeTime;
        static object? _events;
        static bool _eventsSubscribed;
        static bool _gsgAvailable;

        static void UnsubscribeEvents() { }

        /// <summary>正式 SceneMonitor.TryInit 的替身：只记录调用与成功状态。</summary>
        static void TryInit(UObject context)
        {
            Probe.Record("scene", context);
            if (Probe.IsSubscribed("scene"))
            {
                _eventsSubscribed = true;
                _lifeTime = new BGW_GameLifeTimeMgr();
            }
        }

        /// <summary>正式 RetryGate 的直接入口：用新闸验证一个 now 是否到期（修前回放表用）。</summary>
        public static bool TestFreshGateDue(long nowMs) => new RetryGate().Due(nowMs);

        /// <summary>取指定的正式 RetryGate 是否到期。</summary>
        public static bool TestGateDue(string which, long nowMs) => GateOf(which).Due(nowMs);

        static RetryGate GateOf(string which) => which switch
        {
            "keyboard" => _gateKeyboard,
            "mouse" => _gateMouse,
            "xinput" => _gateXInput,
            "scene" => _gateMonitor,
            "attackAlert" => _gateAttackAlert,
            "soundHint" => _gateSoundHint,
            _ => throw new ArgumentException("未知闸：" + which),
        };

        /// <summary>每个场景前的硬复位（反射清掉全部 RetryGate 的 _nextMs/_fails），隔离上一场景。</summary>
        public static void TestReset()
        {
            _fallbackRun = null;
            _fallbackTimer?.Dispose();
            _fallbackTimer = null;
            Timer.All.Clear();
            FThreading.Pending.Clear();
            _eventsSubscribed = false;
            _lifeTime = null;
            _events = null;
            _gsgAvailable = false;
            _fsmHookHits = 0;
            _lastFsmCheck = DateTime.MinValue;
            _hookSilentLogged = false;
            BattleDamageMonitor.LockVitalsEnabled = false;
            A11yLog.Entries.Clear();
            Probe.Reset();
            SimEnv.Reset();
            ResetEntry();
            GameState.LastScene = GameState.GameScene.InGame;
            GameState.GameplayReady = true;
            GSG.GSPageOP = new();
            BGWGameInstanceCS.Loading = 0;
            BGUCharacterCS.Initialized = false;

            foreach (var field in typeof(SceneMonitor).GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (field.FieldType.Name != "RetryGate") continue;
                var gate = field.GetValue(null);
                if (gate == null) continue;
                field.FieldType.GetField("_nextMs", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(gate, 0L);
                field.FieldType.GetField("_fails", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(gate, 0);
            }
        }

        public static int TestGateField(string field)
        {
            var f = typeof(SceneMonitor).GetField(field, BindingFlags.Static | BindingFlags.NonPublic);
            return f == null ? int.MinValue : (int)f.GetValue(null)!;
        }

        public static bool TestFallbackRunNull => _fallbackRun == null;
        public static bool TestFallbackTimerNull => _fallbackTimer == null;
        public static bool TestEventsSubscribed => _eventsSubscribed;
    }

    public static class FThreading
    {
        public static readonly Queue<Action> Pending = new();
        public static void RunOnGameThread(Action action) => Pending.Enqueue(action);
        public static void Flush()
        {
            while (Pending.Count > 0) Pending.Dequeue()();
        }
    }

}

namespace WkAccess.A11y
{
    using WkAccess.BM;

    public static class A11yLog
    {
        public static readonly List<string> Entries = new();
        public static void Debug(string text) => Add("D", text);
        public static void Info(string text) => Add("I", text);
        public static void Warning(string text) => Add("W", text);
        static void Add(string kind, string text) { if (Entries.Count < 2000) Entries.Add(kind + ":" + text); }
    }

    public static class FThreading
    {
        public static void RunOnGameThread(Action action) => WkAccess.BM.FThreading.RunOnGameThread(action);
    }
}

namespace WkAccess.A11y.UE
{
    using WkAccess.BM;

    public static class WkUtils
    {
        public static UObject? GetWorld()
        {
            Probe.Poll("world");
            return SimEnv.WorldAvailable ? SimEnv.WorldObject : null;
        }
    }
}

namespace WkAccess.A11yMod.Patches
{
    public static class GlobalFsmStatePatch
    {
        public static bool Mounted { get; set; }
    }
}

namespace WkAccess.BM.UI
{
    using WkAccess.BM;

    public static class PageHintDetector
    {
        public static bool EventDriven => false;
        public static void Poll() => Probe.Poll("PageHintDetector");
    }
    public static class LearnTalentAnnouncer
    {
        public static bool EventDriven => false;
        public static void Poll() => Probe.Poll("LearnTalentAnnouncer");
    }
    public static class ChapterAwardAnnouncer
    {
        public static bool NeedsTopPageReconcile => true;
        public static void ReconcileTopPage() => Probe.Poll("ChapterAwardAnnouncer");
    }
    public static class BossRushSettlementAnnouncer
    {
        public static void Poll() => Probe.Poll("BossRushSettlementAnnouncer");
    }
    public static class BenchMarkPage
    {
        public static void Poll() => Probe.Poll("BenchMarkPage");
    }
    public static class ConfirmSpeaker
    {
        public static bool EventDriven => true;
        public static void Poll() => Probe.Poll("ConfirmSpeaker");
    }
    public static class PopupSpeaker
    {
        public static void BeginGameplay() => Probe.Poll("PopupSpeaker.BeginGameplay");
        public static void EndGameplay() => Probe.Poll("PopupSpeaker.EndGameplay");
        public static void Start() => Probe.PopupStarts++;
        public static void Stop() => Probe.PopupStops++;
        public static void Poll() => Probe.PopupPolls++;
    }
    public static class SoundHintSpeaker
    {
        public static void OnPlayerReady() => Probe.Poll("SoundHintSpeaker.OnPlayerReady");
        public static void EndGameplay() => Probe.Poll("SoundHintSpeaker.EndGameplay");
        public static void TryInit(UObject? world) => Probe.Record("soundHint", world);
        public static bool EventDriven => Probe.IsSubscribed("soundHint");
        public static void Tick() => Probe.Poll("SoundHintSpeaker.Tick");
    }
    public static class CgSpeaker
    {
        public static void TryInit(UObject world) => Probe.Record("cg", world);
        public static bool Subscribed => Probe.IsSubscribed("cg");
        public static void Poll() => Probe.Poll("CgSpeaker.Poll");
    }
    public static class ChapterCardAnnouncer
    {
        public static void TryInit(UObject world) => Probe.Record("chapterCard", world);
        public static bool Subscribed => Probe.IsSubscribed("chapterCard");
    }
    public static class LoadingTipsSpeaker
    {
        public static void TryInit(UObject world) => Probe.Record("tipsSpeaker", world);
        public static bool Subscribed => Probe.IsSubscribed("tipsSpeaker");
    }
    public static class LoadingAnnouncer
    {
        public static void OnLoadingPauseEnded() => Probe.Poll("LoadingAnnouncer.OnLoadingPauseEnded");
        public static void TryInit(UObject world) => Probe.Record("loadingAnnouncer", world);
        public static bool Subscribed => Probe.IsSubscribed("loadingAnnouncer");
    }
}

namespace WkAccess.BM.Navigation
{
    using WkAccess.BM;

    public static class XInputPoller
    {
        public static void TryInitKeyEvents(UObject? world) => Probe.Record("xinput", world);
        public static bool Subscribed => Probe.IsSubscribed("xinput");
    }
    public static class RebirthPointLibrary
    {
        public static void NotifySceneReady() => Probe.Poll("RebirthPointLibrary.NotifySceneReady");
        public static void Stop() => Probe.Poll("RebirthPointLibrary.Stop");
        public static bool EventDriven => false;
        public static void PollCollect() => Probe.Poll("RebirthPointLibrary.PollCollect");
    }
    public static class EnemyTracker
    {
        public static void EnsureNameTables() => Probe.Poll("EnemyTracker.EnsureNameTables");
    }
}

namespace WkAccess.A11yMod
{
    using WkAccess.BM;

    public static class KeyboardPoller
    {
        public static void TryInit(UObject? world) => Probe.Record("keyboard", world);
        public static bool Subscribed => Probe.IsSubscribed("keyboard");
    }
    public static class MouseHoldKeys
    {
        public static void RecheckGates() => Probe.Poll("MouseHoldKeys.RecheckGates");
        public static void TryInit(UObject? world) => Probe.Record("mouse", world);
        public static bool Subscribed => Probe.IsSubscribed("mouse");
    }
}

namespace WkAccess.BM.Battle
{
    using WkAccess.BM;

    public static class BattleDamageMonitor
    {
        public static void LeaveGameplay() => Probe.Poll("BattleDamageMonitor.LeaveGameplay");
        public static bool LockVitalsEnabled;
        public static void TryInit(UObject context) => Probe.Record("battleDamage", context);
        public static bool Subscribed => Probe.IsSubscribed("battleDamage");
    }
    public static class AttackAlertMonitor
    {
        public static void Stop() => Probe.Poll("AttackAlertMonitor.Stop");
        public static long NowMs => SimEnv.AlertMs;
        public static bool EventDriven => SimEnv.AlertEventDriven;
        public static bool FullySubscribed => SimEnv.AlertFullySubscribed;
        public static void TryInit(UObject context)
        {
            Probe.Record("attackAlert", context);
            SimEnv.AlertFullySubscribed = EventDriven && SimEnv.AlertCanSubscribe;
        }
    }
    public static class CombatGate
    {
        public static void Reset() => Probe.Poll("CombatGate.Reset");
        public static bool EventDriven => false;
        public static void Poll() => Probe.Poll("CombatGate.Poll");
    }
    public static class DefeatSpeaker
    {
        public static void Stop() => Probe.Poll("DefeatSpeaker.Stop");
        public static void TryInit(UObject context) => Probe.Record("defeat", context);
        public static bool Subscribed => Probe.IsSubscribed("defeat");
    }
    public static class DefeatBannerSpeaker
    {
        public static void Stop() => Probe.Poll("DefeatBannerSpeaker.Stop");
        public static void TryInit(UObject world) => Probe.Record("defeatBanner", world);
        public static bool Subscribed => Probe.IsSubscribed("defeatBanner");
    }
}

namespace WkAccess.BM
{
    internal static class MapBoundsProvider { internal static void InvalidateMapCache() { } }
}
