using System.Reflection;
using ArchiveB1;
using b1;
using b1.EventDelDefine;
using b1.Plugins.GSInput;
using HarmonyLib;
using UnrealEngine.InputCore;
using UnrealEngine.Plugins.EnhancedInput;
using UnrealEngine.SlateCore;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Features.Control;
using WkAccess.A11yMod.Patches;
using WkAccess.BM;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
    static readonly FKey[] DirKeys = { EKeys.Gamepad_DPad_Left, EKeys.Gamepad_DPad_Up, EKeys.Gamepad_DPad_Right };
    static readonly string[] DirWords = { "左", "上", "右" };
    static readonly Stance[] DirStances = { Stance.Heavy, Stance.Prop, Stance.Poke };
    static readonly string[] StanceWords = { "劈棍", "立棍", "戳棍" };
    static readonly Stance[] OtherStance = { Stance.Prop, Stance.Heavy, Stance.Heavy };

    static void ResetHarness()
    {
        try { XInputPoller.Stop(); } catch { }
        StanceGestureGate.Stop();
        CloudMoveGate.Stop();
        CloudMoveGate.WatchTimeoutMs = 2500;
        CloudMoveGate.WatchStepMs = 120;
        CloudMoveGate.Clock = () => unchecked((uint)Environment.TickCount);
        BindingNative.Reset();
        StanceSwitchSpeech.Stop();
        PlayerStanceFacts.Stop();
        NativeGame.Reset();
        Sim.Reset();
        SoundMenuGamepadInput.Reset();
        SettingsMenu.IsNarrationPreviewRow = SettingsMenu.CanPreviewSound = SettingsMenu.IsSoundMenuActive = false;
        SettingsMenu.Moves = SettingsMenu.Enters = SettingsMenu.Preview = 0;
        StanceReplay.Reset();
        StanceReplay.Note("harness.reset");
        StanceGestureGate.Clock = () => StanceReplay.NowMs;
    }

    /// <summary>只停外部活门，不清 trace（报告要在停后落盘）。</summary>
    static void Teardown()
    {
        try { XInputPoller.Stop(); } catch { }
        StanceGestureGate.Stop();
        CloudMoveGate.Stop();
        BindingNative.Reset();
        StanceSwitchSpeech.Stop();
        PlayerStanceFacts.Stop();
        StanceGestureGate.Clock = () => StanceReplay.NowMs;
    }

    static APawn PrepareCore(Stance initial = Stance.Heavy, bool startFacts = true)
    {
        ResetHarness();
        StanceGestureGate.Clock = () => StanceReplay.NowMs;
        StanceGestureGate.Apply(new Harmony("stance-check-test"));
        NavMenu.IsLandmarkLocked = false; NavMenu.IsInteractLocked = false;
        NavMenu.EnemyLockUsable = false; NavMenu.HasEnemyLockOrNative = false;
        NavMenu.CurrentMode = NavMenu.Mode.Idle;
        NavMenu.Events.Clear();
        EnvironmentScanner.InteractList.Clear(); EnvironmentScanner.EnemyList.Clear(); EnvironmentScanner.BuildingList.Clear();
        EnvironmentScanner.NextInteractQueue.Clear(); EnvironmentScanner.NextEnemyQueue.Clear(); EnvironmentScanner.NextBuildingQueue.Clear();
        var pawn = new BGUCharacterCS { Name = "controlled-player", ResId = 10 };
        WkUtils.ControlledPawn = pawn;
        GSG.Context = new UObject();
        Sim.InputMgr = new EnhancedInputMgr { InputActionProcessor = new FInputActionProcessor() };
        var ev = new BUS_GSEventCollection();
        Sim.UnitEvents = ev;
        BUS_EventCollectionCS.ByActor[pawn] = ev;
        GSG.GamePlayer = new GSGPlayerStub { Stance = initial };
        if (startFacts)
        {
            StanceSwitchSpeech.Start();
            PlayerStanceFacts.Start();
        }
        CloudMoveGate.Apply(new Harmony("native-check-cloud"));
        return pawn;
    }

    static APawn PrepareWired(Stance initial = Stance.Heavy)
    {
        var pawn = PrepareCore(initial);
        Sim.GlobalCollection = new BGW_EventCollection();
        BindingPad.Clock = () => StanceReplay.NowMs;
        XInputPoller.Start();
        BindingInput.Start();
        foreach (var id in new[] { "kb.stance.heavy", "kb.stance.prop", "kb.stance.poke", "kb.cloud.toggle" })
        {
            string aid = id;
            ModBindingCore.SetHandler(aid, pad => pad && BindingNative.TryRun(aid, pad));
            ModBindingCore.ClaimForDispatch(aid, BindingDevice.Gamepad);
        }
        Check(XInputPoller.Subscribed, "SETUP.wired", "真实 XInputPoller 必须已订阅内存键事件");
        return pawn;
    }

    static Stance Current => GSG.GamePlayer.Stance;
    static void SetStance(Stance s) => GSG.GamePlayer.Stance = s;
    static List<string> StanceSpeech() => Sim.Speech.Select(s => s.Text).Where(t => Array.IndexOf(StanceWords, t) >= 0).ToList();
    static int IndexOfTrace(string fragment)
    {
        for (int i = 0; i < StanceReplay.Trace.Count; i++) if (StanceReplay.Trace[i].Contains(fragment, StringComparison.Ordinal)) return i;
        return -1;
    }
    static int TraceCount(string fragment) => StanceReplay.Trace.Count(t => t.Contains(fragment, StringComparison.Ordinal));
    static List<string> TraceWith(string fragment) => StanceReplay.Trace.Where(t => t.Contains(fragment, StringComparison.Ordinal)).ToList();

    // ── 直接驱动正式 Gate API 的回放入口（主副本公共入口未接线时也能测真实策略/闸门/事实/出口） ──

    static void DirectDown(int dir, long at, bool eligible = true)
    {
        StanceReplay.At(at);
        StanceGestureGate.NoteDirectionDown((StanceDirection)dir, eligible);
        bool originalRan = NativeGame.Hit(dir, ETriggerEvent.Triggered);
        StanceReplay.Note($"direct.down.{DirWords[dir]}.originalRan={originalRan}");
    }

    static void DirectUp(int dir, long at, bool shortPress = true, bool eligible = true, bool teleport = false)
    {
        StanceReplay.At(at);
        StanceReplay.Note($"direct.release.{DirWords[dir]}.short={shortPress}.eligible={eligible}.teleport={teleport}");
        StanceGestureGate.NoteDirectionUp((StanceDirection)dir, shortPress, eligible, teleport);
    }

    /// <summary>一次直接按下/松开；pressAt/releaseAt 由测试明确给单调毫秒。</summary>
    static void DirectTap(int dir, long pressAt, long releaseAt, bool shortPress = true, bool eligible = true, bool teleport = false)
    {
        DirectDown(dir, pressAt, eligible);
        DirectUp(dir, releaseAt, shortPress, eligible, teleport);
    }

    // ── 经真实 XInputPoller.OnKeyDown/OnKeyUp 的实际入口（只存在于完整接线镜像） ──

    static void RawKeyDown(FKey key, long at)
    {
        StanceReplay.At(at);
        Sim.GlobalCollection!.Down!(new FKeyEvent(key));
    }

    static void RawKeyUp(FKey key, long at)
    {
        StanceReplay.At(at);
        Sim.GlobalCollection!.Up!(new FKeyEvent(key));
    }

    /// <summary>普通版本：按下后模拟引擎动作回调（Triggered），原生体是否执行只由正式闸门 Prefix 决定。</summary>
    static void WiredDown(int dir, long at)
    {
        RawKeyDown(DirKeys[dir], at);
        NativeGame.Hit(dir, ETriggerEvent.Triggered);
    }

    static void WiredUp(int dir, long at)
    {
        RawKeyUp(DirKeys[dir], at);
    }

    static void WiredTap(int dir, long downAt, long upAt)
    {
        WiredDown(dir, downAt);
        WiredUp(dir, upAt);
    }

    static void WiredTriple(int dir, long firstRelease, long gap, long hold = 10)
    {
        WiredTap(dir, 0, firstRelease);
        WiredTap(dir, firstRelease + hold, firstRelease + gap);
        WiredTap(dir, firstRelease + gap + hold, firstRelease + gap + gap);
    }

    static Action CaptureLongTimer(string key)
    {
        var watch = typeof(XInputPoller).GetField("_" + key.ToLowerInvariant() + "Watch", Hidden)!.GetValue(null)!;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var timer = (System.Threading.Timer)watch.GetType().GetField("_timer", flags)!.GetValue(watch)!;
        timer.Change(-1, -1);
        var check = typeof(XInputPoller).GetMethod(key + "LongTry", Hidden)!.CreateDelegate<Func<bool>>();
        return () => watch.GetType().GetMethod("OnTick", flags)!.Invoke(watch, new object[] { timer, check });
    }

    /// <summary>仅生成替代旧字段的默认成功基线：先造一个新角色事件集，并令旧角色已销毁。</summary>
    static APawn SwapControlledPawn(string name)
    {
        var old = WkUtils.ControlledPawn;
        if (old != null) old.IsDestroyed = true;
        var next = new APawn { Name = name };
        WkUtils.ControlledPawn = next;
        var ev = new BUS_GSEventCollection();
        BUS_EventCollectionCS.ByActor[next] = ev;
        Sim.UnitEvents = ev;
        return next;
    }
}
