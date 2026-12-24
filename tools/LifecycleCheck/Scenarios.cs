using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using WkAccess.A11yMod;

namespace WkAccess.LifecycleCheck;

public static class ScenarioRunner
{
    public const string MainThreadName = "LifecycleCheckMain";
    public const string BId = "LifecycleCheck.Other";
    public const int T02FirstWaitMs = 15000;
    public const int T02SecondWaitMs = 3000;
    public const int T04FirstWaitMs = 5000;
    public const int T04JoinWaitMs = 3000;
    public const int T05PumpWaitMs = 15000;
    public const int T05NormalIntervalMs = 50;
    public const int T05SlowIntervalMs = 100;
    public const int T05SlowEntryWaitMs = 3000;
    public const int T05SlowEndWaitMs = 3000;
    public const int T05NormalDueWaitMs = 150;
    public const int T05AfterFrameWaitMs = 150;
    public const int T05ContinueGapMs = 150;
    public const int T05ThreadJoinMs = 3000;
    public const int T05FinalWaitMs = 150;

    public static void Run(string key, EventRecorder recorder)
    {
        switch (key)
        {
            case "H01": RunH(recorder, controlByAId: false); break;
            case "H02": RunH(recorder, controlByAId: true); break;
            case "T01": RunT01(recorder); break;
            case "T02": RunT02(recorder); break;
            case "T03": RunT03(recorder); break;
            case "T04": RunT04(recorder); break;
            case "T05": RunT05(recorder); break;
            default: throw new InvalidOperationException("未配置场景：" + key);
        }
    }

    static Dictionary<string, string> Data(params (string Key, string Value)[] pairs)
    {
        var data = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in pairs) data[pair.Key] = pair.Value;
        return data;
    }

    static string Bool(bool value) => value ? "true" : "false";
    static string Int(long value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // ── 补丁组 ───────────────────────────────────────────────────────────────

    public static class PatchTargets
    {
        static long _sharedOriginal;
        static long _otherOriginal;
        static long _aShared;
        static long _bShared;
        static long _bOther;

        public static long SharedOriginal => Interlocked.Read(ref _sharedOriginal);
        public static long OtherOriginal => Interlocked.Read(ref _otherOriginal);
        public static long AShared => Interlocked.Read(ref _aShared);
        public static long BShared => Interlocked.Read(ref _bShared);
        public static long BOther => Interlocked.Read(ref _bOther);

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void SharedTarget() => Interlocked.Increment(ref _sharedOriginal);

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void OtherOnlyTarget() => Interlocked.Increment(ref _otherOriginal);

        public static void HitAShared() => Interlocked.Increment(ref _aShared);
        public static void HitBShared() => Interlocked.Increment(ref _bShared);
        public static void HitBOther() => Interlocked.Increment(ref _bOther);
    }

    public static class HPatches
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void A_Shared() => PatchTargets.HitAShared();

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void B_Shared() => PatchTargets.HitBShared();

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void B_Other() => PatchTargets.HitBOther();
    }

    static readonly MethodInfo SharedTargetMethod =
        typeof(PatchTargets).GetMethod(nameof(PatchTargets.SharedTarget), BindingFlags.Public | BindingFlags.Static)
        ?? throw new InvalidOperationException("找不到 SharedTarget");
    static readonly MethodInfo OtherTargetMethod =
        typeof(PatchTargets).GetMethod(nameof(PatchTargets.OtherOnlyTarget), BindingFlags.Public | BindingFlags.Static)
        ?? throw new InvalidOperationException("找不到 OtherOnlyTarget");
    static readonly MethodInfo PrefixAShared =
        typeof(HPatches).GetMethod(nameof(HPatches.A_Shared), BindingFlags.Public | BindingFlags.Static)
        ?? throw new InvalidOperationException("找不到 A_Shared");
    static readonly MethodInfo PrefixBShared =
        typeof(HPatches).GetMethod(nameof(HPatches.B_Shared), BindingFlags.Public | BindingFlags.Static)
        ?? throw new InvalidOperationException("找不到 B_Shared");
    static readonly MethodInfo PrefixBOther =
        typeof(HPatches).GetMethod(nameof(HPatches.B_Other), BindingFlags.Public | BindingFlags.Static)
        ?? throw new InvalidOperationException("找不到 B_Other");

    static void RunH(EventRecorder recorder, bool controlByAId)
    {
        var harmonyA = LifecycleBridge.TestHarmony;
        string aId = LifecycleBridge.TestHarmonyId;
        var harmonyB = new Harmony(BId);
        string legacy = "";
        try
        {
            legacy = string.Join("|", LifecycleBridge.TestLegacyHarmonyIds);
        }
        catch
        {
            legacy = "";
        }
        recorder.Record("harmony", "setup", "正式 WkAccess Harmony 实例与独立 B 实例",
            data: Data(
                ("aId", aId),
                ("bId", BId),
                ("aInstanceId", harmonyA.Id),
                ("bInstanceId", harmonyB.Id),
                ("legacyIds", legacy),
                ("aIdSource", "ModMain.WkAccess 字段 HarmonyId/_harmony（语法树提取并编译）")));

        if (harmonyA.Id != aId || harmonyB.Id != BId || aId == BId)
            throw new InvalidOperationException("Harmony 实例 ID 与预期不符。");

        try
        {
            RecordCall(recorder, "prePatch", "Shared", SharedTargetMethod);
            RecordCall(recorder, "prePatch", "OtherOnly", OtherTargetMethod);

            harmonyA.Patch(SharedTargetMethod, prefix: new HarmonyMethod(PrefixAShared));
            recorder.Record("patch", "A_Shared", "使用正式 WkAccess Harmony 实例给 Shared 加补丁",
                data: Data(("target", "Shared"), ("owner", aId), ("patchMethod", PrefixAShared.DeclaringType!.FullName + "." + PrefixAShared.Name)));
            harmonyB.Patch(SharedTargetMethod, prefix: new HarmonyMethod(PrefixBShared));
            recorder.Record("patch", "B_Shared", "使用独立 B 实例给 Shared 加补丁",
                data: Data(("target", "Shared"), ("owner", BId), ("patchMethod", PrefixBShared.DeclaringType!.FullName + "." + PrefixBShared.Name)));
            harmonyB.Patch(OtherTargetMethod, prefix: new HarmonyMethod(PrefixBOther));
            recorder.Record("patch", "B_Other", "使用独立 B 实例给 OtherOnly 加补丁",
                data: Data(("target", "OtherOnly"), ("owner", BId), ("patchMethod", PrefixBOther.DeclaringType!.FullName + "." + PrefixBOther.Name)));

            RecordPatchInfo(recorder, "afterPatch", aId, BId);
            RecordCall(recorder, "afterPatch", "Shared", SharedTargetMethod);
            RecordCall(recorder, "afterPatch", "OtherOnly", OtherTargetMethod);

            if (!controlByAId)
            {
                LifecycleBridge.RunDeInitUnpatchAll();
                recorder.Record("unload", "DeInit", LifecycleSourceInfo.DeInitUnpatchStatement,
                    data: Data(
                        ("statement", LifecycleSourceInfo.DeInitUnpatchStatement),
                        ("line", Int(LifecycleSourceInfo.DeInitUnpatchLine)),
                        ("phase", "required")));
                RecordPatchInfo(recorder, "afterUnload", aId, BId);
                RecordCall(recorder, "afterUnload", "Shared", SharedTargetMethod);
                RecordCall(recorder, "afterUnload", "OtherOnly", OtherTargetMethod);
            }
            else
            {
                harmonyA.UnpatchAll(aId);
                recorder.Record("control-unpatch", "A", "按 A 的 HarmonyId 清理 A 的补丁",
                    data: Data(
                        ("id", aId),
                        ("harmonyId", aId),
                        ("statement", "harmonyA.UnpatchAll(aId);"),
                        ("phase", "afterAControl"),
                        ("mode", "byId")));
                RecordPatchInfo(recorder, "afterAControl", aId, BId);
                RecordCall(recorder, "afterAControl", "Shared", SharedTargetMethod);
                RecordCall(recorder, "afterAControl", "OtherOnly", OtherTargetMethod);

                harmonyB.UnpatchAll(BId);
                recorder.Record("control-unpatch", "B", "按 B 的 ID 清理 B 的补丁",
                    data: Data(
                        ("id", BId),
                        ("harmonyId", BId),
                        ("statement", "harmonyB.UnpatchAll(BId);"),
                        ("phase", "afterBControl"),
                        ("mode", "byId")));
                RecordPatchInfo(recorder, "afterBControl", aId, BId);
                RecordCall(recorder, "afterBControl", "Shared", SharedTargetMethod);
                RecordCall(recorder, "afterBControl", "OtherOnly", OtherTargetMethod);
            }
        }
        finally
        {
            // 取证完成后按各自 ID 清理；绝不在准备或收尾使用无参全局清理。
            try
            {
                harmonyA.UnpatchAll(aId);
                recorder.Record("cleanup", "A", "按 A 的 ID 收尾。", data: Data(("id", aId), ("mode", "byId")));
            }
            catch (Exception e)
            {
                recorder.Record("cleanup-error", "A", e.GetType().Name + ": " + e.Message, data: Data(("id", aId)));
            }
            try
            {
                harmonyB.UnpatchAll(BId);
                recorder.Record("cleanup", "B", "按 B 的 ID 收尾。", data: Data(("id", BId), ("mode", "byId")));
            }
            catch (Exception e)
            {
                recorder.Record("cleanup-error", "B", e.GetType().Name + ": " + e.Message, data: Data(("id", BId)));
            }
        }
    }

    static void RecordCall(EventRecorder recorder, string phase, string target, MethodInfo method)
    {
        long originalBefore, originalAfter, aBefore, aAfter, bBefore, bAfter;
        if (target == "Shared")
        {
            originalBefore = PatchTargets.SharedOriginal;
            aBefore = PatchTargets.AShared;
            bBefore = PatchTargets.BShared;
            method.Invoke(null, null);
            originalAfter = PatchTargets.SharedOriginal;
            aAfter = PatchTargets.AShared;
            bAfter = PatchTargets.BShared;
        }
        else
        {
            originalBefore = PatchTargets.OtherOriginal;
            aBefore = 0;
            bBefore = PatchTargets.BOther;
            method.Invoke(null, null);
            originalAfter = PatchTargets.OtherOriginal;
            aAfter = aBefore;
            bAfter = PatchTargets.BOther;
        }
        recorder.Record("target-call", target,
            data: Data(
                ("phase", phase),
                ("target", target),
                ("originalBefore", Int(originalBefore)),
                ("originalAfter", Int(originalAfter)),
                ("originalDelta", Int(originalAfter - originalBefore)),
                ("aBefore", Int(aBefore)),
                ("aAfter", Int(aAfter)),
                ("aDelta", Int(aAfter - aBefore)),
                ("bBefore", Int(bBefore)),
                ("bAfter", Int(bAfter)),
                ("bDelta", Int(bAfter - bBefore))));
    }

    static void RecordPatchInfo(EventRecorder recorder, string phase, string aId, string bId)
    {
        foreach (var pair in new[]
                 {
                     ("Shared", SharedTargetMethod),
                     ("OtherOnly", OtherTargetMethod),
                 })
        {
            var info = Harmony.GetPatchInfo(pair.Item2);
            var patches = new List<(string Kind, Patch Patch)>();
            if (info != null)
            {
                if (info.Prefixes != null) patches.AddRange(info.Prefixes.Select(p => ("Prefix", p)));
                if (info.Postfixes != null) patches.AddRange(info.Postfixes.Select(p => ("Postfix", p)));
                if (info.Transpilers != null) patches.AddRange(info.Transpilers.Select(p => ("Transpiler", p)));
                if (info.Finalizers != null) patches.AddRange(info.Finalizers.Select(p => ("Finalizer", p)));
            }
            var owners = patches.Select(p => p.Patch.owner).Where(o => !string.IsNullOrEmpty(o))
                .Distinct(StringComparer.Ordinal).OrderBy(o => o, StringComparer.Ordinal).ToList();
            var patchList = patches.Select(p =>
                    p.Patch.owner + ":" + p.Kind + ":" + (p.Patch.PatchMethod?.DeclaringType?.FullName ?? "?")
                    + "." + (p.Patch.PatchMethod?.Name ?? "?"))
                .OrderBy(s => s, StringComparer.Ordinal).ToList();
            recorder.Record("patch-info", pair.Item1,
                string.Join("；", patchList),
                data: Data(
                    ("phase", phase),
                    ("target", pair.Item1),
                    ("owners", string.Join("|", owners)),
                    ("patchCount", Int(patches.Count)),
                    ("aPatches", Int(patches.Count(p => p.Patch.owner == aId))),
                    ("bPatches", Int(patches.Count(p => p.Patch.owner == bId))),
                    ("patches", string.Join("|", patchList))));
        }
    }

    // ── 调度器组 ─────────────────────────────────────────────────────────────

    sealed class Counter
    {
        long _value;
        public long Value => Interlocked.Read(ref _value);
        public void Increment() => Interlocked.Increment(ref _value);
    }

    sealed class T05Snapshot
    {
        public long NormalCompleted;
        public long SlowCompleted;
        public int ActiveNormal;
        public int ActiveSlow;
        public int ActiveTotal;
        public int MaxNormal;
        public int MaxSlow;
        public int MaxTotal;
        public long BlockedExecution;
        public Thread? PumpThread;
    }

    sealed class T05Observation : IDisposable
    {
        readonly EventRecorder _recorder;
        readonly object _gate = new();
        readonly Counter _normalCompleted = new();
        readonly Counter _slowCompleted = new();
        readonly ManualResetEventSlim _pumpReady = new(false);
        readonly ManualResetEventSlim _slowEntered = new(false);
        readonly ManualResetEventSlim _slowRelease = new(false);
        readonly ManualResetEventSlim _blockedSlowEnded = new(false);
        long _execution;
        long _blockedExecution;
        int _activeNormal;
        int _activeSlow;
        int _activeTotal;
        int _maxNormal;
        int _maxSlow;
        int _maxTotal;
        bool _holdSlow;
        bool _pumpReadySet;
        Thread? _pumpThread;

        public T05Observation(EventRecorder recorder) => _recorder = recorder;

        public Counter NormalCompleted => _normalCompleted;
        public Counter SlowCompleted => _slowCompleted;

        public void ArmSlow()
        {
            _slowEntered.Reset();
            _blockedSlowEnded.Reset();
            lock (_gate) _holdSlow = true;
        }

        public bool WaitPumpReady(int timeoutMs) => _pumpReady.Wait(timeoutMs);
        public bool WaitSlowEntry(int timeoutMs) => _slowEntered.Wait(timeoutMs);
        public bool WaitSlowEnded(int timeoutMs) => _blockedSlowEnded.Wait(timeoutMs);

        public void ReleaseSlow()
        {
            lock (_gate) _holdSlow = false;
            _slowRelease.Set();
        }

        public T05Snapshot Snapshot()
        {
            lock (_gate)
            {
                return new T05Snapshot
                {
                    NormalCompleted = _normalCompleted.Value,
                    SlowCompleted = _slowCompleted.Value,
                    ActiveNormal = _activeNormal,
                    ActiveSlow = _activeSlow,
                    ActiveTotal = _activeTotal,
                    MaxNormal = _maxNormal,
                    MaxSlow = _maxSlow,
                    MaxTotal = _maxTotal,
                    BlockedExecution = _blockedExecution,
                    PumpThread = _pumpThread,
                };
            }
        }

        public void NormalCallback()
        {
            long execution;
            lock (_gate)
            {
                execution = ++_execution;
                _activeNormal++;
                _activeTotal++;
                _maxNormal = Math.Max(_maxNormal, _activeNormal);
                _maxTotal = Math.Max(_maxTotal, _activeTotal);
                _recorder.Record("callback-start", "T05-normal", data: Data(
                    ("execution", Int(execution)),
                    ("activeNormal", Int(_activeNormal)),
                    ("activeSlow", Int(_activeSlow)),
                    ("activeTotal", Int(_activeTotal)),
                    ("maxNormal", Int(_maxNormal)),
                    ("maxSlow", Int(_maxSlow)),
                    ("maxTotal", Int(_maxTotal))));
            }
            try
            {
                Thread.Sleep(5);
            }
            finally
            {
                lock (_gate)
                {
                    _activeNormal--;
                    _activeTotal--;
                    _normalCompleted.Increment();
                    _recorder.Record("callback-end", "T05-normal", data: Data(
                        ("execution", Int(execution)),
                        ("activeNormal", Int(_activeNormal)),
                        ("activeSlow", Int(_activeSlow)),
                        ("activeTotal", Int(_activeTotal)),
                        ("maxNormal", Int(_maxNormal)),
                        ("maxSlow", Int(_maxSlow)),
                        ("maxTotal", Int(_maxTotal))));
                    SignalPumpReadyIfNeeded();
                }
            }
        }

        public void SlowCallback()
        {
            long execution;
            bool blocked;
            bool overlap;
            lock (_gate)
            {
                execution = ++_execution;
                _activeSlow++;
                _activeTotal++;
                _maxSlow = Math.Max(_maxSlow, _activeSlow);
                _maxTotal = Math.Max(_maxTotal, _activeTotal);
                blocked = _holdSlow && _activeSlow == 1;
                overlap = _activeSlow > 1;
                if (blocked)
                {
                    _blockedExecution = execution;
                    _pumpThread = Thread.CurrentThread;
                }
                _recorder.Record("callback-start", "T05-slow", data: Data(
                    ("execution", Int(execution)),
                    ("blocked", Bool(blocked)),
                    ("overlap", Bool(overlap)),
                    ("activeNormal", Int(_activeNormal)),
                    ("activeSlow", Int(_activeSlow)),
                    ("activeTotal", Int(_activeTotal)),
                    ("maxNormal", Int(_maxNormal)),
                    ("maxSlow", Int(_maxSlow)),
                    ("maxTotal", Int(_maxTotal))));
            }

            if (blocked)
            {
                _slowEntered.Set();
                _slowRelease.Wait();
            }
            else if (overlap)
            {
                // 防重入被破坏时，第二次进入必须立即留下证据并返回，不能让测试主线程卡住。
                Thread.Sleep(20);
            }

            lock (_gate)
            {
                _activeSlow--;
                _activeTotal--;
                _slowCompleted.Increment();
                _recorder.Record("callback-end", "T05-slow", data: Data(
                    ("execution", Int(execution)),
                    ("blocked", Bool(blocked)),
                    ("overlap", Bool(overlap)),
                    ("activeNormal", Int(_activeNormal)),
                    ("activeSlow", Int(_activeSlow)),
                    ("activeTotal", Int(_activeTotal)),
                    ("maxNormal", Int(_maxNormal)),
                    ("maxSlow", Int(_maxSlow)),
                    ("maxTotal", Int(_maxTotal))));
                SignalPumpReadyIfNeeded();
            }
            if (blocked) _blockedSlowEnded.Set();
        }

        void SignalPumpReadyIfNeeded()
        {
            if (_pumpReadySet || _normalCompleted.Value < 1 || _slowCompleted.Value < 1) return;
            _pumpReadySet = true;
            _pumpReady.Set();
        }

        public void Dispose()
        {
            _pumpReady.Dispose();
            _slowEntered.Dispose();
            _slowRelease.Dispose();
            _blockedSlowEnded.Dispose();
        }
    }

    static void CallRequired(EventRecorder recorder, string name, Action action, string statement, int line,
        string phase = "required", int round = 0)
    {
        double started = recorder.ElapsedMs;
        action();
        double returned = recorder.ElapsedMs;
        recorder.Record("call", name, statement,
            data: Data(
                ("statement", statement),
                ("line", Int(line)),
                ("phase", phase),
                ("startedAtMs", started.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)),
                ("returnedAtMs", returned.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))),
            round: round);
    }

    static void CallCleanup(EventRecorder recorder, string name, Action action, string statement)
    {
        action();
        recorder.Record("cleanup", name, statement);
    }

    static int ConstInt(string name)
    {
        var field = typeof(GameFrameTick).GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
        if (field == null) throw new InvalidOperationException("找不到 GameFrameTick 的内部常量 " + name);
        object? value = field.GetRawConstantValue();
        if (value is int i) return i;
        throw new InvalidOperationException("GameFrameTick." + name + " 不是 int 常量。");
    }

    public static int SilentThresholdMs => ConstInt("HookSilenceWatchdogMs");
    public static int FallbackPumpMs => ConstInt("FallbackPumpMs");

    static void SetHookMounted(EventRecorder recorder, bool value, int round = 0)
    {
        GameFrameTick.HookMounted = value;
        recorder.Record("state", "hookMounted", data: Data(("value", Bool(value))), round: round);
    }

    static void RecordCounts(EventRecorder recorder, string kind, string name, int round, params (string Name, Counter Counter)[] counters)
    {
        var pairs = counters.Select(c => (c.Name, Int(c.Counter.Value))).ToArray();
        recorder.Record(kind, name, data: Data(pairs), round: round);
    }

    static void WaitSilent(double durationMs)
    {
        // 没有事件需要唤醒时，用单调时钟守住完整窗口；不靠猜测线程是否已经启动。
        var never = new ManualResetEventSlim(false);
        var sw = Stopwatch.StartNew();
        while (true)
        {
            double remaining = durationMs - sw.Elapsed.TotalMilliseconds;
            if (remaining <= 0) break;
            never.Wait((int)Math.Max(1, Math.Ceiling(remaining)));
        }
        never.Dispose();
    }

    static void WaitUntil(EventRecorder recorder, double targetMs)
    {
        var never = new ManualResetEventSlim(false);
        while (true)
        {
            double remaining = targetMs - recorder.ElapsedMs;
            if (remaining <= 0) break;
            never.Wait((int)Math.Max(1, Math.Ceiling(remaining)));
        }
        never.Dispose();
    }

    static (Dictionary<string, string> Counts, long Total) Snapshot(params (string Name, Counter Counter)[] counters)
    {
        var counts = counters.ToDictionary(c => c.Name, c => Int(c.Counter.Value), StringComparer.Ordinal);
        return (counts, counters.Sum(c => c.Counter.Value));
    }

    static void SendFrame(EventRecorder recorder, string frameName, int round, Counter[] counters, (string Name, Counter Counter)[] named)
    {
        RecordCounts(recorder, "frame-before", frameName, round, named);
        GameFrameTick.OnFrame();
        RecordCounts(recorder, "frame-after", frameName, round, named);
    }

    static void SendRecordedFrame(EventRecorder recorder, string frameName, string phase, (string Name, Counter Counter)[] named)
    {
        RecordCounts(recorder, "frame-before", frameName, 0, named);
        double called = recorder.ElapsedMs;
        GameFrameTick.OnFrame();
        double returned = recorder.ElapsedMs;
        recorder.Record("call", "onFrame", data: Data(
            ("frame", frameName),
            ("phase", phase),
            ("calledAtMs", called.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)),
            ("returnedAtMs", returned.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))));
        RecordCounts(recorder, "frame-after", frameName, 0, named);
    }

    static Dictionary<string, string> T05SnapshotData(T05Snapshot snapshot, string mode)
    {
        return Data(
            ("mode", mode),
            ("normalCompleted", Int(snapshot.NormalCompleted)),
            ("slowCompleted", Int(snapshot.SlowCompleted)),
            ("activeNormal", Int(snapshot.ActiveNormal)),
            ("activeSlow", Int(snapshot.ActiveSlow)),
            ("activeTotal", Int(snapshot.ActiveTotal)),
            ("maxNormal", Int(snapshot.MaxNormal)),
            ("maxSlow", Int(snapshot.MaxSlow)),
            ("maxTotal", Int(snapshot.MaxTotal)),
            ("blockedExecution", Int(snapshot.BlockedExecution)));
    }

    static void RunT01(EventRecorder recorder)
    {
        var a = new Counter();
        var b = new Counter();
        GameFrameTick.Entry? aEntry = null;
        GameFrameTick.Entry? bEntry = null;
        var named = new[] { ("T01-A", a), ("T01-B", b) };
        int threshold = SilentThresholdMs;
        try
        {
            CallRequired(recorder, "reset", LifecycleBridge.RunInitReset,
                LifecycleSourceInfo.InitResetStatement, LifecycleSourceInfo.InitResetLine);
            SetHookMounted(recorder, true);
            aEntry = GameFrameTick.Register("T01-A", 100, () =>
            {
                a.Increment();
                recorder.Record("callback", "T01-A");
            });
            bEntry = GameFrameTick.Register("T01-B", 100, () =>
            {
                b.Increment();
                recorder.Record("callback", "T01-B");
            });
            recorder.Record("register", "T01-A", data: Data(("intervalMs", "100")));
            recorder.Record("register", "T01-B", data: Data(("intervalMs", "100")));
            CallRequired(recorder, "startDriver", LifecycleBridge.RunInitStartDriver,
                LifecycleSourceInfo.InitStartDriverStatement, LifecycleSourceInfo.InitStartDriverLine);
            CallRequired(recorder, "startDriver", LifecycleBridge.RunInitStartDriver,
                LifecycleSourceInfo.InitStartDriverStatement, LifecycleSourceInfo.InitStartDriverLine);

            WaitSilent(300);
            RecordCounts(recorder, "wait", "afterStart", 0, named);

            SendFrame(recorder, "F1", 0, new[] { a, b }, named);
            WaitSilent(250);
            RecordCounts(recorder, "wait", "betweenF1F2", 0, named);

            SendFrame(recorder, "F2", 0, new[] { a, b }, named);
            WaitSilent(250);
            RecordCounts(recorder, "wait", "betweenF2F3", 0, named);

            GameFrameTick.Unregister(bEntry);
            recorder.Record("unregister", "T01-B");
            WaitSilent(250);
            RecordCounts(recorder, "wait", "afterUnregister", 0, named);

            SendFrame(recorder, "F3", 0, new[] { a, b }, named);
            double afterFrame3 = recorder.ElapsedMs;
            WaitSilent(threshold + 750);
            RecordCounts(recorder, "wait", "silenceAfterFrames", 0, named);
            recorder.Record("observation", "silence", data: Data(
                ("frame3AtMs", afterFrame3.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)),
                ("thresholdMs", Int(threshold)),
                ("waitedMs", (recorder.ElapsedMs - afterFrame3).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))));
        }
        finally
        {
            try { if (aEntry != null) GameFrameTick.Unregister(aEntry); } catch { }
            try { if (bEntry != null) GameFrameTick.Unregister(bEntry); } catch { }
            CallCleanup(recorder, "stopPump", LifecycleBridge.RunDeInitStopPump, LifecycleSourceInfo.DeInitStopPumpStatement);
            CallCleanup(recorder, "reset", LifecycleBridge.RunInitReset, LifecycleSourceInfo.InitResetStatement);
        }
    }

    static void RunT02(EventRecorder recorder)
    {
        var counter = new Counter();
        var first = new ManualResetEventSlim(false);
        var second = new ManualResetEventSlim(false);
        int seen = 0;
        GameFrameTick.Entry? entry = null;
        int threshold = SilentThresholdMs;
        try
        {
            CallRequired(recorder, "reset", LifecycleBridge.RunInitReset,
                LifecycleSourceInfo.InitResetStatement, LifecycleSourceInfo.InitResetLine);
            SetHookMounted(recorder, true);
            entry = GameFrameTick.Register("T02-task", 100, () =>
            {
                int n = Interlocked.Increment(ref seen);
                counter.Increment();
                recorder.Record("callback", "T02-task");
                if (n == 1) first.Set();
                if (n == 2) second.Set();
            });
            recorder.Record("register", "T02-task", data: Data(("intervalMs", "100")));
            CallRequired(recorder, "startDriver", LifecycleBridge.RunInitStartDriver,
                LifecycleSourceInfo.InitStartDriverStatement, LifecycleSourceInfo.InitStartDriverLine);
            double startReturned = recorder.ElapsedMs;

            double waitStart = recorder.ElapsedMs;
            bool firstFound = first.Wait(T02FirstWaitMs);
            recorder.Record("wait", "firstCallback",
                data: Data(
                    ("found", Bool(firstFound)),
                    ("limitMs", Int(T02FirstWaitMs)),
                    ("waitedMs", (recorder.ElapsedMs - waitStart).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)),
                    ("startReturnedMs", startReturned.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))));
            if (firstFound)
            {
                double wait2Start = recorder.ElapsedMs;
                bool secondFound = second.Wait(T02SecondWaitMs);
                recorder.Record("wait", "secondCallback",
                    data: Data(
                        ("found", Bool(secondFound)),
                        ("limitMs", Int(T02SecondWaitMs)),
                        ("waitedMs", (recorder.ElapsedMs - wait2Start).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))));
            }
            recorder.Record("state", "threshold", data: Data(
                ("thresholdMs", Int(threshold)),
                ("callbackCount", Int(counter.Value)),
                ("noFramesSent", "true")));
        }
        finally
        {
            try { if (entry != null) GameFrameTick.Unregister(entry); } catch { }
            CallCleanup(recorder, "stopPump", LifecycleBridge.RunDeInitStopPump, LifecycleSourceInfo.DeInitStopPumpStatement);
            CallCleanup(recorder, "reset", LifecycleBridge.RunInitReset, LifecycleSourceInfo.InitResetStatement);
            first.Dispose();
            second.Dispose();
        }
    }

    static void RunT03(EventRecorder recorder)
    {
        var observer = new Counter();
        GameFrameTick.Entry? entry = null;
        int threshold = SilentThresholdMs;
        int requiredObservation = Math.Max(12000, threshold + 2000);
        try
        {
            CallRequired(recorder, "reset", LifecycleBridge.RunInitReset,
                LifecycleSourceInfo.InitResetStatement, LifecycleSourceInfo.InitResetLine);
            SetHookMounted(recorder, true);
            entry = GameFrameTick.Register("T03-observer", 100, () =>
            {
                lock (observer)
                {
                    observer.Increment();
                    recorder.Record("callback", "T03-observer");
                }
            });
            recorder.Record("register", "T03-observer", data: Data(("intervalMs", "100")));
            recorder.Record("state", "startCount", data: Data(("value", Int(observer.Value))));
            double startCall = recorder.ElapsedMs;
            LifecycleBridge.RunInitStartDriver();
            double startReturned = recorder.ElapsedMs;
            recorder.Record("call", "startDriver", LifecycleSourceInfo.InitStartDriverStatement,
                data: Data(
                    ("statement", LifecycleSourceInfo.InitStartDriverStatement),
                    ("line", Int(LifecycleSourceInfo.InitStartDriverLine)),
                    ("phase", "required"),
                    ("startedAtMs", startCall.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)),
                    ("returnedAtMs", startReturned.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))));

            long beforeStop = observer.Value;
            double stopCall = recorder.ElapsedMs;
            LifecycleBridge.RunDeInitStopPump();
            double stopReturned = recorder.ElapsedMs;
            long afterStop = observer.Value;
            recorder.Record("call", "stopPump", LifecycleSourceInfo.DeInitStopPumpStatement,
                data: Data(
                    ("statement", LifecycleSourceInfo.DeInitStopPumpStatement),
                    ("line", Int(LifecycleSourceInfo.DeInitStopPumpLine)),
                    ("phase", "required"),
                    ("calledAtMs", stopCall.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)),
                    ("returnedAtMs", stopReturned.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)),
                    ("countBefore", Int(beforeStop)),
                    ("countAfter", Int(afterStop))));
            recorder.Record("state", "stopReturn", data: Data(("count", Int(afterStop))));

            double beforeThresholdTarget = startReturned + threshold - 1000;
            WaitUntil(recorder, beforeThresholdTarget);
            lock (observer) recorder.Record("state", "beforeThreshold", data: Data(
                ("count", Int(observer.Value)),
                ("thresholdMs", Int(threshold))));

            WaitUntil(recorder, stopReturned + requiredObservation);
            lock (observer) recorder.Record("state", "observationEnd", data: Data(
                ("count", Int(observer.Value)),
                ("requiredMs", Int(requiredObservation)),
                ("thresholdMs", Int(threshold))));
            lock (observer) recorder.Record("observation", "complete", data: Data(
                ("stopReturnedMs", stopReturned.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)),
                ("requiredMs", Int(requiredObservation)),
                ("callbackCount", Int(observer.Value))));
        }
        finally
        {
            try { if (entry != null) GameFrameTick.Unregister(entry); } catch { }
            CallCleanup(recorder, "stopPump", LifecycleBridge.RunDeInitStopPump, LifecycleSourceInfo.DeInitStopPumpStatement);
            CallCleanup(recorder, "reset", LifecycleBridge.RunInitReset, LifecycleSourceInfo.InitResetStatement);
        }
    }

    static void RunT04(EventRecorder recorder)
    {
        var oldCounter = new Counter();
        var newCounter = new Counter();
        var oldFirst = new ManualResetEventSlim(false);
        int oldSeen = 0;
        Thread? oldThread = null;
        GameFrameTick.Entry? oldEntry = null;
        GameFrameTick.Entry? newEntry = null;
        var namedRound1 = new[] { ("T04-old", oldCounter), ("T04-new", newCounter) };
        try
        {
            CallRequired(recorder, "reset", LifecycleBridge.RunInitReset,
                LifecycleSourceInfo.InitResetStatement, LifecycleSourceInfo.InitResetLine, "round1", 1);
            SetHookMounted(recorder, false, round: 1);
            oldEntry = GameFrameTick.Register("T04-old", 100, () =>
            {
                Interlocked.Increment(ref oldSeen);
                oldThread ??= Thread.CurrentThread;
                oldCounter.Increment();
                recorder.Record("callback", "T04-old", round: 1);
                oldFirst.Set();
            });
            recorder.Record("register", "T04-old", data: Data(("intervalMs", "100")), round: 1);
            CallRequired(recorder, "startDriver", LifecycleBridge.RunInitStartDriver,
                LifecycleSourceInfo.InitStartDriverStatement, LifecycleSourceInfo.InitStartDriverLine, "round1", 1);
            bool oldRan = oldFirst.Wait(T04FirstWaitMs);
            recorder.Record("wait", "oldFirstCallback", round: 1, data: Data(
                ("found", Bool(oldRan)),
                ("limitMs", Int(T04FirstWaitMs)),
                ("count", Int(oldCounter.Value))));
            Thread? capturedThread = oldThread;
            double stopCall = recorder.ElapsedMs;
            LifecycleBridge.RunDeInitStopPump();
            double stopReturned = recorder.ElapsedMs;
            recorder.Record("call", "stopPump", LifecycleSourceInfo.DeInitStopPumpStatement,
                data: Data(
                    ("statement", LifecycleSourceInfo.DeInitStopPumpStatement),
                    ("line", Int(LifecycleSourceInfo.DeInitStopPumpLine)),
                    ("phase", "round1"),
                    ("calledAtMs", stopCall.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)),
                    ("returnedAtMs", stopReturned.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))),
                round: 1);
            bool joined = false;
            if (capturedThread != null) joined = capturedThread.Join(T04JoinWaitMs);
            recorder.Record("thread-exit", "T04-old", round: 1, data: Data(
                ("threadObserved", Bool(capturedThread != null)),
                ("joined", Bool(joined)),
                ("stopReturnedMs", stopReturned.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))));

            CallRequired(recorder, "reset", LifecycleBridge.RunInitReset,
                LifecycleSourceInfo.InitResetStatement, LifecycleSourceInfo.InitResetLine, "round2", 2);
            SetHookMounted(recorder, true, round: 2);
            newEntry = GameFrameTick.Register("T04-new", 100, () =>
            {
                newCounter.Increment();
                recorder.Record("callback", "T04-new", round: 2);
            });
            recorder.Record("register", "T04-new", data: Data(("intervalMs", "100")), round: 2);
            CallRequired(recorder, "startDriver", LifecycleBridge.RunInitStartDriver,
                LifecycleSourceInfo.InitStartDriverStatement, LifecycleSourceInfo.InitStartDriverLine, "round2", 2);
            CallRequired(recorder, "startDriver", LifecycleBridge.RunInitStartDriver,
                LifecycleSourceInfo.InitStartDriverStatement, LifecycleSourceInfo.InitStartDriverLine, "round2", 2);
            WaitSilent(300);
            RecordCounts(recorder, "wait", "afterRestart", 2, namedRound1);
            for (int i = 1; i <= 3; i++)
            {
                SendFrame(recorder, "F" + i, 2, new[] { oldCounter, newCounter }, namedRound1);
                WaitSilent(250);
                RecordCounts(recorder, "wait", "afterF" + i, 2, namedRound1);
            }
            WaitSilent(300);
            RecordCounts(recorder, "wait", "afterFrames", 2, namedRound1);
        }
        finally
        {
            try { if (oldEntry != null) GameFrameTick.Unregister(oldEntry); } catch { }
            try { if (newEntry != null) GameFrameTick.Unregister(newEntry); } catch { }
            CallCleanup(recorder, "stopPump", LifecycleBridge.RunDeInitStopPump, LifecycleSourceInfo.DeInitStopPumpStatement);
            CallCleanup(recorder, "reset", LifecycleBridge.RunInitReset, LifecycleSourceInfo.InitResetStatement);
            oldFirst.Dispose();
        }
    }

    static void RunT05(EventRecorder recorder)
    {
        var observation = new T05Observation(recorder);
        GameFrameTick.Entry? normalEntry = null;
        GameFrameTick.Entry? slowEntry = null;
        var named = new[]
        {
            ("T05-normal", observation.NormalCompleted),
            ("T05-slow", observation.SlowCompleted),
        };
        int threshold = SilentThresholdMs;
        try
        {
            CallRequired(recorder, "reset", LifecycleBridge.RunInitReset,
                LifecycleSourceInfo.InitResetStatement, LifecycleSourceInfo.InitResetLine);
            SetHookMounted(recorder, true);
            normalEntry = GameFrameTick.Register("T05-normal", T05NormalIntervalMs, observation.NormalCallback);
            slowEntry = GameFrameTick.Register("T05-slow", T05SlowIntervalMs, observation.SlowCallback);
            recorder.Record("register", "T05-normal", data: Data(("intervalMs", Int(T05NormalIntervalMs))));
            recorder.Record("register", "T05-slow", data: Data(("intervalMs", Int(T05SlowIntervalMs))));
            recorder.Record("stage", "A");

            CallRequired(recorder, "startDriver", LifecycleBridge.RunInitStartDriver,
                LifecycleSourceInfo.InitStartDriverStatement, LifecycleSourceInfo.InitStartDriverLine);
            double startReturned = recorder.ElapsedMs;
            double pumpWaitStart = recorder.ElapsedMs;
            bool pumpFound = observation.WaitPumpReady(T05PumpWaitMs);
            recorder.Record("wait", "pumpReady",
                data: Data(
                    ("found", Bool(pumpFound)),
                    ("limitMs", Int(T05PumpWaitMs)),
                    ("waitedMs", (recorder.ElapsedMs - pumpWaitStart).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)),
                    ("startReturnedMs", startReturned.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)),
                    ("thresholdMs", Int(threshold))));
            if (!pumpFound)
            {
                recorder.Record("state", "complete",
                    data: Data(
                        ("phase", "pump-wait"),
                        ("normalCompleted", Int(observation.NormalCompleted.Value)),
                        ("slowCompleted", Int(observation.SlowCompleted.Value))));
                return;
            }
            recorder.Record("state", "pumpConfirmed", data: T05SnapshotData(observation.Snapshot(), "pump"));

            // 首帧一旦到达就会永久交出驱动权。为了同时覆盖普通任务和“交接时仍未结束”的慢任务，
            // 先让备用线程停在慢任务的门闩上，再用同一次首帧同时核对两边。
            recorder.Record("stage", "B-C");
            observation.ArmSlow();
            recorder.Record("state", "slowArmed", data: Data(("armed", "true")));
            double slowWaitStart = recorder.ElapsedMs;
            bool slowFound = observation.WaitSlowEntry(T05SlowEntryWaitMs);
            recorder.Record("wait", "slowEntry",
                data: Data(
                    ("found", Bool(slowFound)),
                    ("limitMs", Int(T05SlowEntryWaitMs)),
                    ("waitedMs", (recorder.ElapsedMs - slowWaitStart).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))));
            if (!slowFound)
            {
                recorder.Record("state", "complete",
                    data: Data(
                        ("phase", "slow-wait"),
                        ("normalCompleted", Int(observation.NormalCompleted.Value)),
                        ("slowCompleted", Int(observation.SlowCompleted.Value))));
                return;
            }

            // 备用线程已被慢任务占住；等普通任务到点，再由游戏线程送首帧。
            WaitSilent(T05NormalDueWaitMs);
            recorder.Record("state", "beforeHandoff", data: T05SnapshotData(observation.Snapshot(), "pump"));
            recorder.Record("stage", "B");
            SendRecordedFrame(recorder, "Handoff", "handoff", named);
            recorder.Record("state", "afterHandoff", data: T05SnapshotData(observation.Snapshot(), "game-frame"));

            // 慢任务仍未释放；无游戏帧的这段时间不应再出现备用线程新回调。
            WaitSilent(T05AfterFrameWaitMs);
            var held = observation.Snapshot();
            recorder.Record("state", "postHandoffWait", data: T05SnapshotData(held, "game-frame"));

            recorder.Record("state", "slowRelease",
                data: Data(
                    ("blockedExecution", Int(held.BlockedExecution)),
                    ("releasedAtMs", recorder.ElapsedMs.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))));
            observation.ReleaseSlow();
            double slowEndWaitStart = recorder.ElapsedMs;
            bool slowEnded = observation.WaitSlowEnded(T05SlowEndWaitMs);
            recorder.Record("wait", "slowEnded",
                data: Data(
                    ("found", Bool(slowEnded)),
                    ("limitMs", Int(T05SlowEndWaitMs)),
                    ("waitedMs", (recorder.ElapsedMs - slowEndWaitStart).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))));
            if (!slowEnded)
            {
                recorder.Record("state", "complete",
                    data: Data(
                        ("phase", "slow-release-wait"),
                        ("blockedExecution", Int(held.BlockedExecution))));
                return;
            }
            recorder.Record("state", "afterSlowEnd", data: T05SnapshotData(observation.Snapshot(), "game-frame"));

            Thread? pumpThread = observation.Snapshot().PumpThread;
            bool threadObserved = pumpThread != null && pumpThread != Thread.CurrentThread;
            bool joined = false;
            if (threadObserved) joined = pumpThread!.Join(T05ThreadJoinMs);
            recorder.Record("thread-exit", "T05-pump",
                data: Data(
                    ("threadObserved", Bool(threadObserved)),
                    ("joined", Bool(joined)),
                    ("pumpThreadId", threadObserved ? Int(pumpThread!.ManagedThreadId) : ""),
                    ("pumpThreadName", threadObserved ? (pumpThread!.Name ?? "") : "")));

            WaitSilent(T05ContinueGapMs);
            recorder.Record("stage", "C");
            SendRecordedFrame(recorder, "F2", "afterHandoff", named);
            WaitSilent(T05ContinueGapMs);
            SendRecordedFrame(recorder, "F3", "afterHandoff", named);
            WaitSilent(T05FinalWaitMs);
            recorder.Record("state", "final", data: T05SnapshotData(observation.Snapshot(), "game-frame"));
        }
        finally
        {
            observation.ReleaseSlow();
            try { observation.WaitSlowEnded(1000); } catch { }
            try
            {
                Thread? pumpThread = observation.Snapshot().PumpThread;
                if (pumpThread != null && pumpThread != Thread.CurrentThread) pumpThread.Join(1000);
            }
            catch { }
            try { if (normalEntry != null) GameFrameTick.Unregister(normalEntry); } catch { }
            try { if (slowEntry != null) GameFrameTick.Unregister(slowEntry); } catch { }
            CallCleanup(recorder, "stopPump", LifecycleBridge.RunDeInitStopPump, LifecycleSourceInfo.DeInitStopPumpStatement);
            CallCleanup(recorder, "reset", LifecycleBridge.RunInitReset, LifecycleSourceInfo.InitResetStatement);
            observation.Dispose();
        }
    }
}
