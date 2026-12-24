using System.Text.Json.Serialization;

namespace WkAccess.RouteFollowCheck
{
    public enum CaseKind
    {
        Normal,
        Probe,
        Pressure,
    }

    public enum PathResponseKind
    {
        Points,
        Null,
        EmptyList,
        SinglePoint,
        Throw,
    }

    public sealed class Vec3
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }

        public Vec3() { }
        public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }

        public override string ToString() => $"({X:0.###},{Y:0.###},{Z:0.###})";
    }

    public sealed class OwnerToken
    {
        public string Name { get; init; } = "";
        public string Label { get; init; } = "";
        public override string ToString() => Label.Length > 0 ? Label : Name;
    }

    public sealed class FixtureSet
    {
        public byte[] PathsJson { get; set; } = Array.Empty<byte>();
        public byte[] NarrowJson { get; set; } = Array.Empty<byte>();
        public string Description { get; set; } = "";
    }

    public sealed class CaseDefinition
    {
        public string Id { get; init; } = "";
        public string Group { get; init; } = "";
        public string Title { get; init; } = "";
        public CaseKind Kind { get; init; } = CaseKind.Normal;
        public bool UsesOfficialData { get; init; }
        public string InputNote { get; init; } = "";
        public string Suspicion { get; init; } = "";
        public Func<FixtureSet> BuildFixture { get; init; } = () => new FixtureSet();
        public Action<ReplayEngine> Run { get; init; } = _ => { };
        public Action<ReplayEngine> Check { get; init; } = _ => { };
    }

    public sealed class CheckResult
    {
        public string Name { get; set; } = "";
        public string Expected { get; set; } = "";
        public string Actual { get; set; } = "";
        public bool Passed { get; set; }
        public string ContextId { get; set; } = "";
        public string Note { get; set; } = "";
    }

    public sealed class SpeechRecord
    {
        public int Order { get; set; }
        public string ContextId { get; set; } = "";
        public long TimeMs { get; set; }
        public string Text { get; set; } = "";
        public bool Interrupt { get; set; }
    }

    public sealed class LogRecord
    {
        public int Order { get; set; }
        public string ContextId { get; set; } = "";
        public long TimeMs { get; set; }
        public string Level { get; set; } = "";
        public string Message { get; set; } = "";
    }

    public sealed class PathCallRecord
    {
        public int Order { get; set; }
        public string ContextId { get; set; } = "";
        public long TimeMs { get; set; }
        public int Ordinal { get; set; }
        public string Map { get; set; } = "";
        public Vec3 Start { get; set; } = new();
        public Vec3 Goal { get; set; } = new();
        public string Label { get; set; } = "";
        public string ExpectedKind { get; set; } = "";
        public string ActualKind { get; set; } = "";
        public List<Vec3> ExpectedPoints { get; set; } = new();
        public List<Vec3> ReturnedPoints { get; set; } = new();
        public bool Matched { get; set; }
        public bool Unexpected { get; set; }
        public string Mismatch { get; set; } = "";
        public bool ExceptionExpected { get; set; }
        public string ExceptionMessage { get; set; } = "";
    }

    public sealed class MissingPathExpectation
    {
        public int ScriptIndex { get; set; }
        public string Label { get; set; } = "";
        public string Map { get; set; } = "";
        public Vec3 Start { get; set; } = new();
        public Vec3 Goal { get; set; } = new();
        public string ExpectedKind { get; set; } = "";
        public string Why { get; set; } = "";
    }

    public sealed class RouteRecord
    {
        public int Order { get; set; }
        public string ContextId { get; set; } = "";
        public long TimeMs { get; set; }
        public string Reason { get; set; } = "";
        public string TargetName { get; set; } = "";
        public string Mode { get; set; } = "";
        public Vec3 Origin { get; set; } = new();
        public Vec3 Goal { get; set; } = new();
        public List<Vec3> Path { get; set; } = new();
    }

    public sealed class EventRecord
    {
        public int Order { get; set; }
        public string ContextId { get; set; } = "";
        public long TimeMs { get; set; }
        public string Kind { get; set; } = "";
        public string Argument { get; set; } = "";
        public StateSnapshot InsideState { get; set; } = new();
        public StateSnapshot AfterHandlerState { get; set; } = new();
        public StateSnapshot AfterTimelineState { get; set; } = new();
    }

    public sealed class BeaconCallRecord
    {
        public int Order { get; set; }
        public string ContextId { get; set; } = "";
        public long TimeMs { get; set; }
        public string Method { get; set; } = "";
        public Dictionary<string, object?> Data { get; set; } = new();
    }

    public sealed class AutoPathCallRecord
    {
        public int Order { get; set; }
        public string ContextId { get; set; } = "";
        public long TimeMs { get; set; }
        public string Method { get; set; } = "";
        public Dictionary<string, object?> Data { get; set; } = new();
    }

    public sealed class SchedulerRecord
    {
        public int Order { get; set; }
        public string ContextId { get; set; } = "";
        public long TimeMs { get; set; }
        public string Kind { get; set; } = "";
        public string EntryId { get; set; } = "";
        public string Name { get; set; } = "";
        public int IntervalMs { get; set; }
        public long NextDueMs { get; set; }
    }

    public sealed class GameThreadCallRecord
    {
        public int Order { get; set; }
        public string ContextId { get; set; } = "";
        public long TimeMs { get; set; }
        public string Mode { get; set; } = "";
        public string Description { get; set; } = "";
    }

    public sealed class ExceptionRecord
    {
        public int Order { get; set; }
        public string ContextId { get; set; } = "";
        public long TimeMs { get; set; }
        public string Source { get; set; } = "";
        public string Type { get; set; } = "";
        public string Message { get; set; } = "";
        public bool Expected { get; set; }
    }

    public sealed class RouteMarksRecord
    {
        public int Order { get; set; }
        public string ContextId { get; set; } = "";
        public long TimeMs { get; set; }
        public Vec3 Player { get; set; } = new();
    }

    public sealed class NarrowAnchorProbeRecord
    {
        public int Order { get; set; }
        public string ContextId { get; set; } = "";
        public long TimeMs { get; set; }
        public string Label { get; set; } = "";
        public bool Success { get; set; }
        public Vec3 Anchor { get; set; } = new();
        public bool Inside { get; set; }
        public string Surface { get; set; } = "";
        public bool Silent { get; set; }
        public bool WarnLateral { get; set; }
        public float OffsetCm { get; set; }
        public float AlongCm { get; set; }
        public bool Reverse { get; set; }
        public bool Finished { get; set; }
    }

    public sealed class StateSnapshot
    {
        public bool Following { get; set; }
        public string Owner { get; set; } = "";
        public string TargetName { get; set; } = "";
        public Vec3 Goal { get; set; } = new();
        public int PathCount { get; set; }
        public string PathSignature { get; set; } = "";
        public Vec3 PathFirst { get; set; } = new();
        public Vec3 PathLast { get; set; } = new();
        public float TotalCm { get; set; }
        public string Session { get; set; } = "";
        public string TickEntry { get; set; } = "";
        public string TickEntryName { get; set; } = "";
        public bool CgPaused { get; set; }
        public bool NeedReplan { get; set; }
        public bool NeedRepath { get; set; }
        public bool RepathSilent { get; set; }
        public bool StopFlag { get; set; }
        public bool NeedReplanField { get; set; }
        public bool HasBackupGoal { get; set; }
        public Vec3 BackupGoal { get; set; } = new();
        public int OffRouteCount { get; set; }
        public long OffRouteSince { get; set; }
        public double OffRouteStartProgress { get; set; }
        public int EndReplanCount { get; set; }
        public bool EndReachedSpoken { get; set; }
        public long NextStepAtMs { get; set; }
        public int FloorReplanCount { get; set; }
        public long FloorReplanTick { get; set; }
        public float LastTickZ { get; set; }
        public bool CacheRouteNarrow { get; set; }
        public bool CacheGateSpoke { get; set; }
        public Vec3 CacheEndPoint { get; set; } = new();
        public int CachePathCount { get; set; }
        public Vec3 CacheGoal { get; set; } = new();
        public int NarrowWarnSide { get; set; }
        public long NarrowWarnTick { get; set; }
        public float ArriveOverrideCm { get; set; }
        public bool InterimMode { get; set; }
        public int InterimHops { get; set; }
        public float InterimBestCm { get; set; }
        public float LastGoalDistCm { get; set; }
        public float CgStartDistCm { get; set; }
        public bool RelayActive { get; set; }
        public int RelayIndex { get; set; }
        public int RelayListCount { get; set; }
        public int RelayRejoinTries { get; set; }
        public bool RelayRejoinActive { get; set; }
        public int RelaySameLegCount { get; set; }
        public int PlanTransfers { get; set; }
        public int SchedulerEntryCount { get; set; }
        public string CgState { get; set; } = "";
        public bool NarrowInside { get; set; }
        public string NarrowLabel { get; set; } = "";
        public bool NarrowSilent { get; set; }
        public bool NarrowWarnLateral { get; set; }
        public float NarrowOffsetCm { get; set; }
        public float NarrowAlongCm { get; set; }
        public bool NarrowReverse { get; set; }
        public bool NarrowFinished { get; set; }
        public int LoadedRouteCount { get; set; }
        public bool BundledLoaded { get; set; }
        public float PlayerX { get; set; }
        public float PlayerY { get; set; }
        public float PlayerZ { get; set; }
        public string PawnState { get; set; } = "";
        public string Map { get; set; } = "";
        public double Yaw { get; set; }
        public long TimeMs { get; set; }
        public string AnchorState { get; set; } = "";
        public long AnchorAgeMs { get; set; }
        public string CurrentMap { get; set; } = "";
    }

    public sealed class TimelineRecord
    {
        public int Seq { get; set; }
        public int StartOrder { get; set; }
        public int EndOrder { get; set; }
        public string Id { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Label { get; set; } = "";
        public string Args { get; set; } = "";
        public long AtMs { get; set; }
        public StateSnapshot Before { get; set; } = new();
        public StateSnapshot After { get; set; } = new();
        public List<string> Speech { get; set; } = new();
        public List<int> PathCallOrdinals { get; set; } = new();
        public List<string> RouteModes { get; set; } = new();
        public List<string> RouteReasons { get; set; } = new();
        public List<string> EventKinds { get; set; } = new();
        public List<string> FiredEntries { get; set; } = new();
        public List<string> NestedContextIds { get; set; } = new();
        public int LogCount { get; set; }
        public int BeaconCallCount { get; set; }
        public int AutoPathCallCount { get; set; }
        public int SchedulerEventCount { get; set; }
        public int GameThreadCallCount { get; set; }
        public int ExceptionCount { get; set; }
        public bool ToolError { get; set; }
    }

    public sealed class CaseResult
    {
        public string Id { get; set; } = "";
        public string Group { get; set; } = "";
        public string Title { get; set; } = "";
        public string Kind { get; set; } = "";
        public bool UsesOfficialData { get; set; }
        public string InputNote { get; set; } = "";
        public string Suspicion { get; set; } = "";
        public string Outcome { get; set; } = "";
        public string OutcomeDetail { get; set; } = "";
        public int ExitCode { get; set; }
        public int ChildExitCode { get; set; }
        public long StartMs { get; set; }
        public string SourceFingerprint { get; set; } = "";
        public string DataFingerprint { get; set; } = "";
        public List<CheckResult> Checks { get; set; } = new();
        public List<TimelineRecord> Timeline { get; set; } = new();
        public List<SpeechRecord> Speech { get; set; } = new();
        public List<LogRecord> Logs { get; set; } = new();
        public List<PathCallRecord> PathCalls { get; set; } = new();
        public List<MissingPathExpectation> MissingPathExpectations { get; set; } = new();
        public List<RouteRecord> Routes { get; set; } = new();
        public List<EventRecord> Events { get; set; } = new();
        public List<BeaconCallRecord> BeaconCalls { get; set; } = new();
        public List<AutoPathCallRecord> AutoPathCalls { get; set; } = new();
        public List<SchedulerRecord> SchedulerRecords { get; set; } = new();
        public List<GameThreadCallRecord> GameThreadCalls { get; set; } = new();
        public List<ExceptionRecord> Exceptions { get; set; } = new();
        public List<RouteMarksRecord> RouteMarksCalls { get; set; } = new();
        public List<NarrowAnchorProbeRecord> NarrowAnchorProbes { get; set; } = new();
        public List<string> ToolErrors { get; set; } = new();
        public StateSnapshot FinalState { get; set; } = new();
    }

    public sealed class RunSummary
    {
        public string Tool { get; set; } = "RouteFollowCheck";
        public string Batch { get; set; } = "第四阶段第2项导航拆分后回放";
        public string Timestamp { get; set; } = "";
        public string RepoRoot { get; set; } = "";
        public string GitCommit { get; set; } = "";
        public string GitBranch { get; set; } = "";
        public string GitStatus { get; set; } = "";
        public string SourceFingerprint { get; set; } = "";
        public string TempRoot { get; set; } = "";
        public List<string> Cases { get; set; } = new();
        public string Outcome { get; set; } = "";
        public int ExitCode { get; set; }
        public int Total { get; set; }
        public int Pass { get; set; }
        public int SuspicionReproduced { get; set; }
        public int BehaviorAnomaly { get; set; }
        public int PressureDifference { get; set; }
        public int PressureObserved { get; set; }
        public int ToolFailure { get; set; }
        public int ProbeNotReproduced { get; set; }
        public List<string> ToolErrors { get; set; } = new();
    }

    public sealed class InputMeta
    {
        public string CaseId { get; set; } = "";
        public string PathsSha256 { get; set; } = "";
        public string NarrowSha256 { get; set; } = "";
        public bool OfficialData { get; set; }
        public string Description { get; set; } = "";
    }
}
