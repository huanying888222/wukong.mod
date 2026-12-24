using System.Collections;
using System.Security.Cryptography;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;
using WkAccess.BM;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.RouteFollowCheck
{
    /// <summary>
    /// 一次子例的完整回放。只调用正式 LoadBundledPaths / StartFollowTo / RequestRepath / Stop /
    /// StopIfOwner，并通过正式的 200ms 回调驱动 FollowMain、FollowStep、FinishFollow。
    /// 这里没有第二套寻路、路线选择、投影、到达或窄桥算法。
    /// </summary>
    public sealed class ReplayEngine
    {
        sealed class PathExpectation
        {
            public string Label = "";
            public string Map = "";
            public FVector Start;
            public FVector Goal;
            public PathResponseKind Kind;
            public List<FVector> Points = new();
            public string ErrorMessage = "";
            public bool Consumed;
        }

        const float PathMatchToleranceCm = 0.5f;

        readonly CaseDefinition _case;
        readonly string _dataRoot;
        readonly List<PathExpectation> _pathScript = new();
        int _nextPathExpectation;
        int _pathCallOrdinal;

        readonly Dictionary<object, string> _ownerLabels = new(ReferenceEqualityComparer.Instance);
        readonly Dictionary<object, string> _sessionLabels = new(ReferenceEqualityComparer.Instance);
        readonly Dictionary<object, string> _entryLabels = new(ReferenceEqualityComparer.Instance);
        readonly HashSet<string> _reportedMissingFields = new(StringComparer.Ordinal);
        readonly Stack<EventRecord> _arrivedStack = new();
        readonly Stack<EventRecord> _autoStoppedStack = new();
        readonly Dictionary<string, TimelineRecord> _timelineById = new(StringComparer.Ordinal);
        readonly Queue<FSimpleDelegate> _gameThreadQueue = new();
        readonly List<GameFrameTick.Entry> _registeredEntries = new();

        int _globalOrder;
        int _timelineSeq;
        int _contextSeq;
        string _currentContextId = "";
        bool _onGameThread = true;
        Action? _whileWaiting;

        int _ownerSerial;
        int _sessionSerial;
        int _entrySerial;

        bool _anchorAvailable;
        FVector _anchorPosition;
        long _anchorSetAtMs;
        bool _anchorNarrow;

        public CaseResult Result { get; }
        public string DataRoot => _dataRoot;
        public Action<ReplayEngine>? ArrivedAction { get; set; }
        public Action<ReplayEngine>? AutoStoppedAction { get; set; }
        public string CurrentMap { get; private set; } = "";
        public FVector PlayerPosition { get; private set; }
        public double PlayerYaw { get; private set; }
        // 仅在模拟引擎返回前插入一次操作。由正式代码判断请求是否还有效。
        public Action? BeforePathReturn { get; set; }
        public bool FailNextDispatch { get; set; }
        public bool PawnNull { get; private set; }
        public bool PawnDestroyed { get; private set; }
        /// <summary>测试注入：下一次说这句话时让模拟读屏边界抛异常。默认 null，不影响其他场景。</summary>
        public string? ThrowOnSpeechText { get; set; }
        /// <summary>测试注入：下一次读方向失败时抛异常，用来核对静默分支的短句也保持安静。</summary>
        public bool FailNextAzimuth { get; set; }
        public ControlledPawn PawnObject { get; } = new();
        public IReadOnlyList<GameFrameTick.Entry> RegisteredEntries => _registeredEntries;
        public int GameThreadQueueCount => _gameThreadQueue.Count;

        public ReplayEngine(CaseDefinition definition, string dataRoot)
        {
            _case = definition;
            _dataRoot = dataRoot;
            Result = new CaseResult
            {
                Id = definition.Id,
                Group = definition.Group,
                Title = definition.Title,
                Kind = definition.Kind.ToString(),
                UsesOfficialData = definition.UsesOfficialData,
                InputNote = definition.InputNote,
                Suspicion = definition.Suspicion,
                StartMs = VirtualEnvironment.CurrentMs,
            };
            VirtualEnvironment.Reset(10000);
            CgSpeaker.IsInCg = false;
            RouteFollower.Arrived += OnArrived;
            RouteFollower.Arrived += OnArrivedTail;
            RouteFollower.AutoStopped += OnAutoStopped;
            RouteFollower.AutoStopped += OnAutoStoppedTail;
        }

        public OwnerToken NewOwner(string name, string? label = null)
        {
            string unique = label ?? name;
            if (_ownerLabels.Values.Contains(unique, StringComparer.Ordinal))
            {
                int n = 2;
                while (_ownerLabels.Values.Contains($"{unique}#{n}", StringComparer.Ordinal)) n++;
                unique = $"{unique}#{n}";
            }
            var token = new OwnerToken { Name = name, Label = unique };
            _ownerLabels[token] = unique;
            return token;
        }

        public void SetMap(string map) => CurrentMap = map ?? "";
        public void SetPlayer(float x, float y, float z) => PlayerPosition = new FVector(x, y, z);
        public void SetPlayer(Vec3 p) => PlayerPosition = new FVector(p.X, p.Y, p.Z);
        public void SetYaw(double yaw) => PlayerYaw = yaw;
        public void SetPawnMissing(bool isNull, bool destroyed)
        {
            PawnNull = isNull;
            PawnDestroyed = destroyed;
        }
        public void SetCg(bool inCg) => CgSpeaker.IsInCg = inCg;
        public void SetTime(long ms) => VirtualEnvironment.Set(ms);
        public void Advance(long ms) => VirtualEnvironment.Advance(ms);
        public void SetAnchor(FVector anchor, long ageMs, bool narrow = false)
        {
            _anchorAvailable = true;
            _anchorPosition = anchor;
            _anchorSetAtMs = VirtualEnvironment.CurrentMs - ageMs;
            _anchorNarrow = narrow;
        }
        public void ClearAnchor() => _anchorAvailable = false;

        // 在投递与执行之间插入另一方的动作，外层调用仍等到回调执行完才返回。
        public void InterleaveNextDispatch(Action whileWaiting)
        {
            _whileWaiting = whileWaiting;
            _onGameThread = false;
        }

        public void ExpectPath(string label, FVector start, FVector goal, params FVector[] points)
        {
            _pathScript.Add(new PathExpectation
            {
                Label = label,
                Map = CurrentMap,
                Start = start,
                Goal = goal,
                Kind = PathResponseKind.Points,
                Points = new List<FVector>(points),
            });
        }

        public void ExpectPath(string label, FVector start, FVector goal, List<FVector> points)
        {
            _pathScript.Add(new PathExpectation
            {
                Label = label,
                Map = CurrentMap,
                Start = start,
                Goal = goal,
                Kind = PathResponseKind.Points,
                Points = new List<FVector>(points),
            });
        }

        public void ExpectNullPath(string label, FVector start, FVector goal)
        {
            _pathScript.Add(new PathExpectation
            {
                Label = label,
                Map = CurrentMap,
                Start = start,
                Goal = goal,
                Kind = PathResponseKind.Null,
            });
        }

        public void ExpectEmptyPath(string label, FVector start, FVector goal)
        {
            _pathScript.Add(new PathExpectation
            {
                Label = label,
                Map = CurrentMap,
                Start = start,
                Goal = goal,
                Kind = PathResponseKind.EmptyList,
            });
        }

        public void ExpectSinglePointPath(string label, FVector start, FVector goal, FVector point)
        {
            _pathScript.Add(new PathExpectation
            {
                Label = label,
                Map = CurrentMap,
                Start = start,
                Goal = goal,
                Kind = PathResponseKind.SinglePoint,
                Points = new List<FVector> { point },
            });
        }

        public void ExpectThrowPath(string label, FVector start, FVector goal, string message)
        {
            _pathScript.Add(new PathExpectation
            {
                Label = label,
                Map = CurrentMap,
                Start = start,
                Goal = goal,
                Kind = PathResponseKind.Throw,
                ErrorMessage = message,
            });
        }

        public void LoadBundled() => RunApi("LoadBundledPaths", "", () => RouteFollower.LoadBundledPaths());

        public void StartFollowTo(string name, FVector goal, object? owner = null, FVector? backup = null, float arriveRadiusM = 0f)
        {
            RunApi("StartFollowTo",
                $"目标={name} 坐标={goal} owner={OwnerLabel(owner)} 备用={backup} 半径米={arriveRadiusM}",
                () => RouteFollower.StartFollowTo(name, goal.X, goal.Y, goal.Z, owner, backup, arriveRadiusM));
        }

        public void RequestRepath() => RunApi("RequestRepath", "", RouteFollower.RequestRepath);
        public void Stop() => RunApi("Stop", "", RouteFollower.Stop);
        public void StopIfOwner(object? owner) =>
            RunApi("StopIfOwner", $"owner={OwnerLabel(owner)}", () => RouteFollower.StopIfOwner(owner));
        public void SpeakHeadingGuide() => RunApi("SpeakHeadingGuide", "", RouteFollower.SpeakHeadingGuide);
        public void TrySpeakBeaconPoint() => RunApi("TrySpeakBeaconPoint", "", () => RouteFollower.TrySpeakBeaconPoint());

        public void Observe(string label) => RunApi("Observe", label, () => { });

        /// <summary>测试专用的直接调用（如强行调用已保存的旧委托），会被记事但不冒充调度器驱动。</summary>
        public void RunDirect(string label, Action action) => RunApi("Direct", label, action);

        public void Tick()
        {
            var oldGameThread = _onGameThread;
            _onGameThread = true;
            RunApi("Tick", "游戏帧泵到点驱动", () => GameFrameTick.RunDue());
            _onGameThread = oldGameThread;
        }

        void FlushGameThreadOne()
        {
            if (_gameThreadQueue.Count == 0)
            {
                Observe("游戏线程队列为空");
                return;
            }
            var oldGameThread = _onGameThread;
            _onGameThread = true;
            var action = _gameThreadQueue.Dequeue();
            RunApi("GameThread", "冲刷队列中的游戏线程回调", () =>
            {
                RecordGameThread("flushed", "执行排队回调");
                action();
            });
            _onGameThread = oldGameThread;
        }

        public void RunOnGameThread(FSimpleDelegate action)
        {
            if (_onGameThread)
            {
                RecordGameThread("immediate", "同步执行");
                action();
                return;
            }
            if (_whileWaiting is Action interleave)
            {
                _whileWaiting = null;
                RecordGameThread("queued", "排队等待游戏线程");
                _gameThreadQueue.Enqueue(action);
                _onGameThread = true;
                interleave();
                FlushGameThreadOne();
                return;
            }
            RecordGameThread("immediate", "同步执行");
            action();
        }

        public List<FVector>? FindPath(ControlledPawn? player, FVector origin, FVector goal)
        {
            int ordinal = ++_pathCallOrdinal;
            PathExpectation? exp = _nextPathExpectation < _pathScript.Count
                ? _pathScript[_nextPathExpectation]
                : null;
            var actualKind = "Points";
            var returned = new List<FVector>();
            var mismatch = new List<string>();

            if (exp == null)
            {
                var unexpected = new PathCallRecord
                {
                    Order = NextOrder(),
                    ContextId = _currentContextId,
                    TimeMs = VirtualEnvironment.CurrentMs,
                    Ordinal = ordinal,
                    Map = CurrentMap,
                    Start = ToVec(origin),
                    Goal = ToVec(goal),
                    ActualKind = "Unexpected",
                    Matched = false,
                    Unexpected = true,
                    Mismatch = "没有约定的寻路请求",
                };
                Result.PathCalls.Add(unexpected);
                AddToolError($"第 {ordinal} 次寻路没有约定：{CurrentMap} {origin} -> {goal}");
                return null;
            }

            _nextPathExpectation++;
            exp.Consumed = true;
            if (!string.Equals(exp.Map, CurrentMap, StringComparison.Ordinal))
                mismatch.Add($"地图 期望={exp.Map} 实测={CurrentMap}");
            if (!Near(origin, exp.Start))
                mismatch.Add($"起点 期望={exp.Start} 实测={origin}");
            if (!Near(goal, exp.Goal))
                mismatch.Add($"终点 期望={exp.Goal} 实测={goal}");

            bool expectedThrow = exp.Kind == PathResponseKind.Throw;
            switch (exp.Kind)
            {
                case PathResponseKind.Points:
                    returned = new List<FVector>(exp.Points);
                    actualKind = "Points";
                    break;
                case PathResponseKind.Null:
                    actualKind = "Null";
                    break;
                case PathResponseKind.EmptyList:
                    returned = new List<FVector>();
                    actualKind = "EmptyList";
                    break;
                case PathResponseKind.SinglePoint:
                    returned = exp.Points.Count > 0 ? new List<FVector> { exp.Points[0] } : new List<FVector>();
                    actualKind = "SinglePoint";
                    break;
                case PathResponseKind.Throw:
                    actualKind = "Throw";
                    break;
            }

            var rec = new PathCallRecord
            {
                Order = NextOrder(),
                ContextId = _currentContextId,
                TimeMs = VirtualEnvironment.CurrentMs,
                Ordinal = ordinal,
                Map = CurrentMap,
                Start = ToVec(origin),
                Goal = ToVec(goal),
                Label = exp.Label,
                ExpectedKind = exp.Kind.ToString(),
                ActualKind = actualKind,
                ExpectedPoints = exp.Points.Select(ToVec).ToList(),
                ReturnedPoints = returned.Select(ToVec).ToList(),
                Matched = mismatch.Count == 0,
                Mismatch = string.Join("；", mismatch),
                ExceptionExpected = expectedThrow,
                ExceptionMessage = expectedThrow ? exp.ErrorMessage : "",
            };
            Result.PathCalls.Add(rec);
            if (mismatch.Count > 0)
                AddToolError($"第 {ordinal} 次寻路与约定不符：{string.Join("；", mismatch)}");

            if (expectedThrow)
            {
                var ex = new InvalidOperationException(exp.ErrorMessage);
                RecordException("FindPathToLocation[脚本异常]", ex, true);
                throw ex;
            }
            return exp.Kind == PathResponseKind.Null ? null : returned;
        }

        public bool TryGetAnchor(out FVector pos, out long ageMs, out bool narrow)
        {
            pos = _anchorPosition;
            ageMs = _anchorAvailable ? VirtualEnvironment.CurrentMs - _anchorSetAtMs : 0;
            narrow = _anchorNarrow;
            return _anchorAvailable;
        }

        public void ProbeNarrowAnchor(string label)
        {
            bool ok = NarrowCenterline.TryAnchor(out FVector anchor);
            var rec = new NarrowAnchorProbeRecord
            {
                Order = NextOrder(),
                ContextId = _currentContextId,
                TimeMs = VirtualEnvironment.CurrentMs,
                Label = label,
                Success = ok,
                Anchor = ToVec(anchor),
                Inside = NarrowCenterline.Inside,
                Surface = NarrowCenterline.Label,
                Silent = NarrowCenterline.Silent,
                WarnLateral = NarrowCenterline.WarnLateral,
                OffsetCm = NarrowCenterline.OffsetCm,
                AlongCm = NarrowCenterline.AlongCm,
                Reverse = NarrowCenterline.Reverse,
                Finished = NarrowCenterline.Finished,
            };
            Result.NarrowAnchorProbes.Add(rec);
        }

        public void Finish()
        {
            if (_whileWaiting != null || GameThreadQueueCount != 0)
                AddToolError("投递交错未执行完毕");
            for (int i = _nextPathExpectation; i < _pathScript.Count; i++)
            {
                var exp = _pathScript[i];
                Result.MissingPathExpectations.Add(new MissingPathExpectation
                {
                    ScriptIndex = i + 1,
                    Label = exp.Label,
                    Map = exp.Map,
                    Start = ToVec(exp.Start),
                    Goal = ToVec(exp.Goal),
                    ExpectedKind = exp.Kind.ToString(),
                    Why = "脚本约定过，但本次回放没有走到",
                });
                AddToolError($"漏掉约定寻路 #{i + 1}：{exp.Label} {exp.Map} {exp.Start} -> {exp.Goal}");
            }

            foreach (var ev in Result.Events)
            {
                if (_timelineById.TryGetValue(ev.ContextId, out var timeline))
                    ev.AfterTimelineState = timeline.After;
            }

            Result.Timeline = Result.Timeline.OrderBy(t => t.Seq).ToList();
            Result.Speech = Result.Speech.OrderBy(x => x.Order).ToList();
            Result.Logs = Result.Logs.OrderBy(x => x.Order).ToList();
            Result.PathCalls = Result.PathCalls.OrderBy(x => x.Order).ToList();
            Result.Routes = Result.Routes.OrderBy(x => x.Order).ToList();
            Result.Events = Result.Events.OrderBy(x => x.Order).ToList();
            Result.BeaconCalls = Result.BeaconCalls.OrderBy(x => x.Order).ToList();
            Result.AutoPathCalls = Result.AutoPathCalls.OrderBy(x => x.Order).ToList();
            Result.SchedulerRecords = Result.SchedulerRecords.OrderBy(x => x.Order).ToList();
            Result.GameThreadCalls = Result.GameThreadCalls.OrderBy(x => x.Order).ToList();
            Result.Exceptions = Result.Exceptions.OrderBy(x => x.Order).ToList();
            Result.RouteMarksCalls = Result.RouteMarksCalls.OrderBy(x => x.Order).ToList();
            Result.NarrowAnchorProbes = Result.NarrowAnchorProbes.OrderBy(x => x.Order).ToList();
            Result.FinalState = Snapshot();
        }

        public void CompleteOutcome()
        {
            if (Result.Checks.Count == 0 || Result.Timeline.Count == 0)
                AddToolError("未产生检查或时间线");
            var failed = Result.Checks.Where(c => !c.Passed).ToList();
            bool toolError = Result.ToolErrors.Count > 0 || Result.Timeline.Any(t => t.ToolError);
            if (toolError)
            {
                Result.Outcome = "工具/证据不全";
                Result.ExitCode = 4;
                Result.OutcomeDetail = Result.ToolErrors.FirstOrDefault() ?? "时间线记录有工具错误";
                return;
            }
            if (_case.Kind == CaseKind.Normal)
            {
                if (failed.Count == 0)
                {
                    Result.Outcome = "通过";
                    Result.ExitCode = 0;
                }
                else
                {
                    Result.Outcome = "行为异常";
                    Result.ExitCode = 3;
                    Result.OutcomeDetail = FirstDifference(failed[0]);
                }
                return;
            }
            if (_case.Kind == CaseKind.Probe)
            {
                if (failed.Count == 0)
                {
                    Result.Outcome = "疑点复现";
                    Result.ExitCode = 3;
                    Result.OutcomeDetail = string.IsNullOrWhiteSpace(_case.Suspicion)
                        ? "当前源码复现了该疑点"
                        : _case.Suspicion;
                }
                else
                {
                    // 与旧疑点的轨迹不同也可能是新故障。修复时须另写正向断言。
                    Result.Outcome = "行为异常";
                    Result.ExitCode = 3;
                    Result.OutcomeDetail = FirstDifference(failed[0]);
                }
                return;
            }

            if (failed.Count == 0)
            {
                Result.Outcome = "压力实验观察";
                Result.ExitCode = 0;
                Result.OutcomeDetail = "人为交错压力实验按观察记录完成";
            }
            else
            {
                Result.Outcome = "压力实验差异";
                Result.ExitCode = 3;
                Result.OutcomeDetail = FirstDifference(failed[0]);
            }
        }

        public void CheckEqual(string name, object? expected, object? actual, string contextId = "", string note = "")
        {
            string e = Format(expected);
            string a = Format(actual);
            Result.Checks.Add(new CheckResult
            {
                Name = name,
                Expected = e,
                Actual = a,
                Passed = string.Equals(e, a, StringComparison.Ordinal),
                ContextId = contextId,
                Note = note,
            });
        }

        public void CheckTrue(string name, bool condition, string detail, string contextId = "", string note = "")
        {
            Result.Checks.Add(new CheckResult
            {
                Name = name,
                Expected = "true",
                Actual = condition ? "true" : $"false（{detail}）",
                Passed = condition,
                ContextId = contextId,
                Note = note,
            });
        }

        public void AddToolError(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            if (Result.ToolErrors.Contains(message, StringComparer.Ordinal)) return;
            Result.ToolErrors.Add(message);
            if (!string.IsNullOrEmpty(_currentContextId) && _timelineById.TryGetValue(_currentContextId, out var t))
                t.ToolError = true;
        }

        public void RecordLog(string level, string message)
        {
            Result.Logs.Add(new LogRecord
            {
                Order = NextOrder(),
                ContextId = _currentContextId,
                TimeMs = VirtualEnvironment.CurrentMs,
                Level = level,
                Message = message,
            });
        }

        public void RecordSpeech(string text, bool interrupt)
        {
            Result.Speech.Add(new SpeechRecord
            {
                Order = NextOrder(),
                ContextId = _currentContextId,
                TimeMs = VirtualEnvironment.CurrentMs,
                Text = text,
                Interrupt = interrupt,
            });
        }

        public void RecordRoute(string reason, string targetName, string mode,
            FVector origin, FVector goal, List<FVector> path)
        {
            Result.Routes.Add(new RouteRecord
            {
                Order = NextOrder(),
                ContextId = _currentContextId,
                TimeMs = VirtualEnvironment.CurrentMs,
                Reason = reason,
                TargetName = targetName,
                Mode = mode,
                Origin = ToVec(origin),
                Goal = ToVec(goal),
                Path = path.Select(ToVec).ToList(),
            });
        }

        public void RecordBeacon(string method, Dictionary<string, object?>? data)
        {
            Result.BeaconCalls.Add(new BeaconCallRecord
            {
                Order = NextOrder(),
                ContextId = _currentContextId,
                TimeMs = VirtualEnvironment.CurrentMs,
                Method = method,
                Data = data ?? new Dictionary<string, object?>(),
            });
        }

        public void RecordAutoPath(string method, Dictionary<string, object?>? data)
        {
            Result.AutoPathCalls.Add(new AutoPathCallRecord
            {
                Order = NextOrder(),
                ContextId = _currentContextId,
                TimeMs = VirtualEnvironment.CurrentMs,
                Method = method,
                Data = data ?? new Dictionary<string, object?>(),
            });
        }

        public void RecordRouteMarks(Vec3 player)
        {
            Result.RouteMarksCalls.Add(new RouteMarksRecord
            {
                Order = NextOrder(),
                ContextId = _currentContextId,
                TimeMs = VirtualEnvironment.CurrentMs,
                Player = player,
            });
        }

        public void RecordGameThread(string mode, string description)
        {
            Result.GameThreadCalls.Add(new GameThreadCallRecord
            {
                Order = NextOrder(),
                ContextId = _currentContextId,
                TimeMs = VirtualEnvironment.CurrentMs,
                Mode = mode,
                Description = description,
            });
        }

        public void RecordException(string source, Exception ex, bool expected)
        {
            Result.Exceptions.Add(new ExceptionRecord
            {
                Order = NextOrder(),
                ContextId = _currentContextId,
                TimeMs = VirtualEnvironment.CurrentMs,
                Source = source,
                Type = ex.GetType().Name,
                Message = ex.Message,
                Expected = expected,
            });
            if (!expected)
                AddToolError($"{source} 异常：{ex.GetType().Name}: {ex.Message}");
        }

        public void RecordScheduler(string kind, GameFrameTick.Entry? entry, int? intervalOverride)
        {
            if (entry != null && !_entryLabels.TryGetValue(entry, out _))
                _entryLabels[entry] = $"task#{++_entrySerial}";
            if (entry != null && kind == "register") _registeredEntries.Add(entry);
            Result.SchedulerRecords.Add(new SchedulerRecord
            {
                Order = NextOrder(),
                ContextId = _currentContextId,
                TimeMs = VirtualEnvironment.CurrentMs,
                Kind = kind,
                EntryId = entry != null ? _entryLabels[entry] : "",
                Name = entry?.Name ?? "",
                IntervalMs = entry?.IntervalMs ?? 0,
                NextDueMs = entry?.NextDueMs ?? 0,
            });
        }

        TimelineRecord BeginTimeline(string kind, string label, string args)
        {
            string old = _currentContextId;
            string id = $"{kind}#{++_contextSeq}";
            if (!string.IsNullOrEmpty(old) && _timelineById.TryGetValue(old, out var parent))
                parent.NestedContextIds.Add(id);
            var timeline = new TimelineRecord
            {
                Seq = ++_timelineSeq,
                StartOrder = _globalOrder,
                Id = id,
                Kind = kind,
                Label = label,
                Args = args,
                AtMs = VirtualEnvironment.CurrentMs,
                Before = Snapshot(),
            };
            Result.Timeline.Add(timeline);
            _timelineById[id] = timeline;
            _currentContextId = id;
            return timeline;
        }

        void CompleteTimeline(TimelineRecord timeline, string oldContext)
        {
            timeline.EndOrder = _globalOrder;
            timeline.After = Snapshot();
            _currentContextId = oldContext;

            int start = timeline.StartOrder;
            int end = timeline.EndOrder;
            timeline.Speech = Result.Speech.Where(x => x.Order > start && x.Order <= end).Select(x => x.Text).ToList();
            timeline.PathCallOrdinals = Result.PathCalls.Where(x => x.Order > start && x.Order <= end).Select(x => x.Ordinal).ToList();
            timeline.RouteModes = Result.Routes.Where(x => x.Order > start && x.Order <= end).Select(x => x.Mode).ToList();
            timeline.RouteReasons = Result.Routes.Where(x => x.Order > start && x.Order <= end).Select(x => x.Reason).ToList();
            timeline.EventKinds = Result.Events.Where(x => x.Order > start && x.Order <= end).Select(x => x.Kind).ToList();
            timeline.FiredEntries = Result.SchedulerRecords
                .Where(x => x.Order > start && x.Order <= end && x.Kind == "fire")
                .Select(x => x.Name)
                .ToList();
            timeline.LogCount = Result.Logs.Count(x => x.Order > start && x.Order <= end);
            timeline.BeaconCallCount = Result.BeaconCalls.Count(x => x.Order > start && x.Order <= end);
            timeline.AutoPathCallCount = Result.AutoPathCalls.Count(x => x.Order > start && x.Order <= end);
            timeline.SchedulerEventCount = Result.SchedulerRecords.Count(x => x.Order > start && x.Order <= end);
            timeline.GameThreadCallCount = Result.GameThreadCalls.Count(x => x.Order > start && x.Order <= end);
            timeline.ExceptionCount = Result.Exceptions.Count(x => x.Order > start && x.Order <= end);
            timeline.ToolError = timeline.ToolError || Result.PathCalls.Any(x => x.Order > start && x.Order <= end && x.Unexpected);
        }

        void RunApi(string kind, string args, Action action)
        {
            string old = _currentContextId;
            var timeline = BeginTimeline(kind == "Tick" ? "tick" : kind == "GameThread" ? "game-thread" : "api", kind, args);
            try
            {
                action();
            }
            catch (Exception ex)
            {
                RecordException(kind, ex, false);
            }
            finally
            {
                CompleteTimeline(timeline, old);
            }
        }

        void OnArrived(string name)
        {
            var snapshot = Snapshot();
            var ev = new EventRecord
            {
                Order = NextOrder(),
                ContextId = _currentContextId,
                TimeMs = VirtualEnvironment.CurrentMs,
                Kind = "Arrived",
                Argument = name,
                InsideState = snapshot,
            };
            Result.Events.Add(ev);
            _arrivedStack.Push(ev);
            try
            {
                ArrivedAction?.Invoke(this);
            }
            catch (Exception ex)
            {
                RecordException("Arrived 监听动作", ex, false);
            }
        }

        void OnArrivedTail(string name)
        {
            if (_arrivedStack.Count > 0)
            {
                var ev = _arrivedStack.Pop();
                ev.AfterHandlerState = Snapshot();
            }
        }

        void OnAutoStopped(string reason)
        {
            var snapshot = Snapshot();
            var ev = new EventRecord
            {
                Order = NextOrder(),
                ContextId = _currentContextId,
                TimeMs = VirtualEnvironment.CurrentMs,
                Kind = "AutoStopped",
                Argument = reason,
                InsideState = snapshot,
            };
            Result.Events.Add(ev);
            _autoStoppedStack.Push(ev);
            try
            {
                AutoStoppedAction?.Invoke(this);
            }
            catch (Exception ex)
            {
                RecordException("AutoStopped 监听动作", ex, false);
            }
        }

        void OnAutoStoppedTail(string reason)
        {
            if (_autoStoppedStack.Count > 0)
            {
                var ev = _autoStoppedStack.Pop();
                ev.AfterHandlerState = Snapshot();
            }
        }

        int NextOrder() => ++_globalOrder;

        string OwnerLabel(object? owner)
        {
            if (owner == null) return "(null)";
            if (_ownerLabels.TryGetValue(owner, out var label)) return label;
            if (owner is OwnerToken token) label = token.Label.Length > 0 ? token.Label : token.Name;
            else label = $"object#{++_ownerSerial}";
            _ownerLabels[owner] = label;
            return label;
        }

        string SessionLabel(object? session)
        {
            if (session == null) return "";
            if (_sessionLabels.TryGetValue(session, out var label)) return label;
            label = $"session#{++_sessionSerial}";
            _sessionLabels[session] = label;
            return label;
        }

        string EntryLabel(object? entry)
        {
            if (entry == null) return "";
            if (_entryLabels.TryGetValue(entry, out var label)) return label;
            label = $"task#{++_entrySerial}";
            _entryLabels[entry] = label;
            return label;
        }

        StateSnapshot Snapshot()
        {
            object? Field(string name)
            {
                var fi = typeof(RouteFollower).GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
                if (fi != null) return fi.GetValue(null);
                if (_reportedMissingFields.Add(name))
                    AddToolError($"观测失效：找不到 RouteFollower.{name}");
                return null;
            }

            bool Bool(string name)
            {
                var v = Field(name);
                return v is bool b && b;
            }

            long Long(string name)
            {
                var v = Field(name);
                return v switch
                {
                    long l => l,
                    int i => i,
                    _ => 0L,
                };
            }

            float Float(string name)
            {
                var v = Field(name);
                return v is float f ? f : 0f;
            }

            double Double(string name)
            {
                var v = Field(name);
                return v switch
                {
                    double d => d,
                    float f => f,
                    _ => 0d,
                };
            }

            var path = Field("_path") as List<FVector> ?? new List<FVector>();
            var cachePath = Field("_cachePath") as List<FVector>;
            var relayList = Field("_relayList") as List<FVector>;
            var backupObj = Field("_backupGoal");
            bool hasBackup = backupObj is FVector;
            FVector backup = backupObj is FVector bv ? bv : default;
            var ownerObj = Field("_owner");
            var sessionObj = Field("_session");
            var entryObj = Field("_tickEntry");
            var cacheGoal = Field("_cacheGoal") is FVector cg ? cg : default;
            var cacheEnd = Field("_cacheEndPt") is FVector ce ? ce : default;
            long anchorAge = _anchorAvailable ? VirtualEnvironment.CurrentMs - _anchorSetAtMs : 0;
            bool anchorFresh = _anchorAvailable && anchorAge <= 3000;

            int loaded = 0;
            var bundled = Field("_bundledPaths");
            if (bundled is ICollection collection) loaded = collection.Count;

            return new StateSnapshot
            {
                Following = Bool("_running"),
                Owner = OwnerLabel(ownerObj),
                TargetName = Field("_targetName") as string ?? "",
                Goal = new Vec3(Float("_goalX"), Float("_goalY"), Float("_goalZ")),
                PathCount = path.Count,
                PathSignature = PathSignature(path),
                PathFirst = path.Count > 0 ? ToVec(path[0]) : new Vec3(),
                PathLast = path.Count > 0 ? ToVec(path[path.Count - 1]) : new Vec3(),
                TotalCm = Float("_totalCm"),
                Session = SessionLabel(sessionObj),
                TickEntry = EntryLabel(entryObj),
                TickEntryName = entryObj is GameFrameTick.Entry e ? e.Name : "",
                CgPaused = Bool("_cgPaused"),
                NeedReplan = Bool("_needReplan"),
                NeedRepath = Bool("_needRepath"),
                RepathSilent = Bool("_repathSilent"),
                StopFlag = Bool("_stop"),
                NeedReplanField = Bool("_needReplan"),
                HasBackupGoal = hasBackup,
                BackupGoal = ToVec(backup),
                OffRouteCount = (int)Long("_offRouteCount"),
                OffRouteSince = Long("_offRouteSince"),
                OffRouteStartProgress = Double("_offRouteStartProgress"),
                EndReplanCount = (int)Long("_endReplanCount"),
                EndReachedSpoken = Bool("_endReachedSpoken"),
                NextStepAtMs = Long("_nextStepAtMs"),
                FloorReplanCount = (int)Long("_floorReplanCount"),
                FloorReplanTick = Long("_floorReplanTick"),
                LastTickZ = Float("_lastTickZ"),
                CacheRouteNarrow = Bool("_cacheRouteNarrow"),
                CacheGateSpoke = Bool("_cacheGateSpoke"),
                CacheEndPoint = ToVec(cacheEnd),
                CachePathCount = cachePath?.Count ?? 0,
                CacheGoal = ToVec(cacheGoal),
                NarrowWarnSide = (int)Long("_narrowWarnSide"),
                NarrowWarnTick = Long("_narrowWarnTick"),
                ArriveOverrideCm = Float("_arriveOverrideCm"),
                InterimMode = Bool("_interimMode"),
                InterimHops = (int)Long("_interimHops"),
                InterimBestCm = Float("_interimBestCm"),
                LastGoalDistCm = Float("_lastGoalDistCm"),
                CgStartDistCm = Float("_cgStartDistCm"),
                RelayActive = Bool("_relayActive"),
                RelayIndex = (int)Long("_relayIndex"),
                RelayListCount = relayList?.Count ?? 0,
                RelayRejoinTries = (int)Long("_relayRejoinTries"),
                RelayRejoinActive = Bool("_relayRejoinActive"),
                RelaySameLegCount = (int)Long("_relaySameLegCount"),
                PlanTransfers = (int)Long("_planTransfers"),
                SchedulerEntryCount = GameFrameTick.ActiveCount,
                CgState = CgSpeaker.IsInCg ? "CG" : "非CG",
                NarrowInside = NarrowCenterline.Inside,
                NarrowLabel = NarrowCenterline.Label,
                NarrowSilent = NarrowCenterline.Silent,
                NarrowWarnLateral = NarrowCenterline.WarnLateral,
                NarrowOffsetCm = NarrowCenterline.OffsetCm,
                NarrowAlongCm = NarrowCenterline.AlongCm,
                NarrowReverse = NarrowCenterline.Reverse,
                NarrowFinished = NarrowCenterline.Finished,
                LoadedRouteCount = loaded,
                BundledLoaded = Bool("_bundledLoaded"),
                PlayerX = PlayerPosition.X,
                PlayerY = PlayerPosition.Y,
                PlayerZ = PlayerPosition.Z,
                PawnState = PawnNull ? "null" : PawnDestroyed ? "destroyed" : "alive",
                Map = CurrentMap,
                Yaw = PlayerYaw,
                TimeMs = VirtualEnvironment.CurrentMs,
                AnchorState = _anchorAvailable ? (anchorFresh ? "fresh" : "stale") : "none",
                AnchorAgeMs = anchorAge,
                CurrentMap = CurrentMap,
            };
        }

        static bool Near(FVector a, FVector b)
            => Math.Abs(a.X - b.X) <= PathMatchToleranceCm
            && Math.Abs(a.Y - b.Y) <= PathMatchToleranceCm
            && Math.Abs(a.Z - b.Z) <= PathMatchToleranceCm;

        static Vec3 ToVec(FVector p) => new(p.X, p.Y, p.Z);

        static string PathSignature(List<FVector> path)
        {
            if (path.Count == 0) return "";
            var sb = new StringBuilder();
            foreach (var p in path)
            {
                sb.Append(p.X.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                  .Append(p.Y.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                  .Append(p.Z.ToString("R", CultureInfo.InvariantCulture)).Append(';');
            }
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
            return Convert.ToHexString(hash);
        }

        static string Format(object? value)
        {
            return value switch
            {
                null => "(null)",
                bool b => b ? "true" : "false",
                float f => f.ToString("0.###", CultureInfo.InvariantCulture),
                double d => d.ToString("0.###", CultureInfo.InvariantCulture),
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString() ?? "",
            };
        }

        static string FirstDifference(CheckResult check)
            => $"{check.Name}：期望 {check.Expected}，实测 {check.Actual}";
    }
}
