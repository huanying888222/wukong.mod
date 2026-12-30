using System;
using b1;
using b1.Plugins.GSInput;
using B1UI;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Navigation;

namespace WkAccess.Exploration;

internal sealed partial class ExplorationSession
{
    // A map change may interrupt the request while its temporary streaming
    // source is active. Do not inspect a tearing-down actor, or search for a
    // replacement. The old world owns destruction if it was actually unloaded.
    private (WeakReference<UWorld> Level, WeakReference<AGSWCStreamingSourceActor> Actor)? _retiredSource;

    private void ReleaseRetiredSource()
    {
        if (_retiredSource is not { } retired || !CanReadWorld || _world.Pawn is not { IsDestroyed: false } pawn)
            return;
        _retiredSource = null;
        if (retired.Level.TryGetTarget(out var level) && ReferenceEquals(pawn.World, level) &&
            retired.Actor.TryGetTarget(out var source))
            ReleaseSource(level, source);
    }

    private static void ReleaseSource(UWorld level, AGSWCStreamingSourceActor source)
    {
        if (level.IsDestroyed || source.IsDestroyed || source.IsActorBeingDestroyed() ||
            !ReferenceEquals(source.World, level)) return;
        try
        {
            if (source.StreamingSorceComponent is { IsDestroyed: false } component)
                component.DisableStreamingSource();
        }
        finally
        {
            if (global::WkAccess.Integration.Journey.WorldReady && !source.IsDestroyed &&
                !source.IsActorBeingDestroyed() && ReferenceEquals(source.World, level)) source.DestroyActor();
        }
    }

    // A single request owns its game objects. Never resolve the selection again by name.
    private sealed class TeleportAccess : ITeleportAccess
    {
        private readonly ExplorationSession _owner;
        private readonly AActor _actor;
        private readonly ACharacter _player;
        private readonly APlayerController _controller;
        private readonly UWorld _level;
        private readonly NearbyKind _kind;
        private readonly object? _route;
        private readonly StoryStation? _station;
        private readonly object _cameraOwner;
        private readonly AActor? _initialFocus;
        private bool _moved;
        private AGSWCStreamingSourceActor? _source;
        private WorldPoint _destination;
        private int _settled;
        private int _offeredArea;

        internal TeleportAccess(ExplorationSession owner, AActor actor, NearbyKind kind, object? route,
            ACharacter player, APlayerController controller, StoryStation? station = null)
        {
            _station = station;
            _owner = owner;
            _actor = actor;
            _kind = kind;
            _route = route;
            _cameraOwner = route ?? new object();
            if (route == null) _initialFocus = owner._world.ReadSelection()?.BestInteractEntityRef?.Actor();
            _player = player;
            _controller = controller;
            _level = player.World;
        }

        public long Scene => _owner.Targets.Scene;
        private bool SamePlayer => _owner.CanReadWorld && FThreading.IsInGameThread() && !_player.IsDestroyed &&
            !_player.IsActorBeingDestroyed() && !_level.IsDestroyed && ReferenceEquals(_player.World, _level) &&
            ReferenceEquals(_owner._world.Pawn, _player) && !_controller.IsDestroyed &&
            ReferenceEquals(_owner._world.Controller, _controller) &&
            ReferenceEquals(_controller.GetControlledPawn(), _player) && GSG.Context is { IsDestroyed: false } context &&
            ReferenceEquals(UGSE_EngineFuncLib.GetFirstLocalPlayerController(context), _controller);

        public int Map
        {
            get
            {
                if (!SamePlayer) return 0;
                int map = StationSearch.Map;
                if (map <= 0 || !BGUFuncLibMap.IsValidLevelId(map)) return 0;
                string path = BGUFuncLibMap.GetLevelPathById(map);
                return !string.IsNullOrEmpty(path) && string.Equals(path, UGameplayStatics.GetCurrentLevelName(_player, true),
                    StringComparison.OrdinalIgnoreCase) ? map : 0;
            }
        }

        public bool Free => !_owner._disposed && !_owner._loading && _owner._live && _owner._reader.Ready &&
            _owner._allowed() && SamePlayer && GSG.IsPlayerReady() && UGSE_InputFuncLib.IsAppActive() &&
            BGWGameInstanceCS.Get(null) is { IsDestroyed: false, InitGameInstObjDone: true } instance &&
            !instance.IsInLoading() && !B1Global.GIsBossRushMode &&
            !BGUFuncLibMap.IsPartyLevel(_player) && !BGUFuncLibMap.IsEndingLevel(_player) &&
            BGU_DataUtil.GetGameInstanceReadonlyData<IBIC_TeleportData, BIC_TeleportData>(GSG.Context)?.IsTeleporting() == false &&
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(_player) is { } simple &&
            !simple.HasSimpleState(EBGUSimpleState.Frozen) && !simple.HasSimpleState(EBGUSimpleState.Immobilizing) &&
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_UnitStateData>(_player)?.HasState(EBGUUnitState.JumpMoving) == false &&
            NativeActionPermission.Solo(_player) &&
            !UGameplayStatics.IsGamePaused(_player) && BGW_PauseGameMgr.Get(GSG.Context)?.IsBattlePaused == false &&
            BGW_EnhancedInputMgrV2.Get(GSG.Context)?.InputModeTracker?.InputMode == EGSInputMode.GameOnly &&
            !_controller.IsMoveInputIgnored() && ReferenceEquals(_controller.GetViewTarget(), _player) &&
            _owner._world.ReadSelection() is { CurrentStep: null } selection && !selection.IsInInteraction() &&
            CameraControl.Free(_controller, _player);

        private static WorldPoint Location(AActor actor)
        {
            var v = actor.GetActorLocation();
            return WorldPoint.FromCentimetres(v.X, v.Y, v.Z);
        }

        private static FVector Native(WorldPoint point) => new(point.X * 100, point.Y * 100, point.Z * 100);

        public WorldPoint? Player => SamePlayer ? Location(_player) : null;

        private string Area(int map, out int rowId)
        {
            rowId = 0;
            if (_actor.IsDestroyed || _actor.IsActorBeingDestroyed() || !ReferenceEquals(_level, _actor.World) ||
                BGUFuncLibMap.GetCurLevelId(_actor) != map || map <= 0) return "";
            return TerrainReader.TargetArea(_controller, _actor, map, out rowId);
        }

        internal TeleportOffer? Offer(NearbyTarget target)
        {
            TeleportOffer? Reject(string reason)
            {
                global::WkAccess.A11y.A11yLog.Info($"[扫描直传] {target.Name} 未受理，{reason}");
                return null;
            }
            if (!Free) return Reject("角色、交互或输入状态未通过检查");
            int map = Map;
            if (map <= 0) return Reject("原生关卡编号或关卡名未核实");
            string area = Area(map, out _offeredArea);
            if (area.Length == 0) return Reject("目标所在区域或图层未核实");
            if (!NativeWalkQuery.TryTeleportSeat(_actor,target,_owner._errors,null,out var seat,_owner._map))
                return Reject("目标条件、实时碰撞或安全落点未通过检查");
            var source = _station != null ? (_station.Id.StartsWith("collection:",StringComparison.Ordinal)
                ? TeleportSource.Collection : TeleportSource.Story) :
                _route == null ? TeleportSource.Selected : TeleportSource.Locked;
            return new TeleportOffer(source, target.Id, map, target.Name, area, target.Position, seat, true);
        }

        private bool MatchesSource(TeleportOffer request)
        {
            if (_station != null) return request.Source is TeleportSource.Story or TeleportSource.Collection &&
                (_station.Objective is { } goal ? _owner.MatchesObjective(goal,_actor) :
                    _station.MapId == Map && ReferenceEquals(StationSearch.Registered(_owner._world,_station.ShrineId),_actor)) &&
                (_moved || ReferenceEquals(_owner._world.ReadSelection()?.BestInteractEntityRef?.Actor(), _initialFocus));
            if (_route != null) return request.Source == TeleportSource.Locked &&
                ReferenceEquals(_owner._route, _route) && !_owner._stationAnchor &&
                request.Target == _owner._locked && _owner.Targets.Navigation?.Id == request.Target;
            // A native interaction may gain focus as a result of landing. Before movement,
            // neither that interaction nor the player's explicit scan selection may change.
            return request.Source == TeleportSource.Selected &&
                _owner.Targets.Selected is { MissingItem: false } selected && selected.Id == request.Target &&
                (_moved || (_owner._world.ReadSelection() is { } selection &&
                    ReferenceEquals(selection.BestInteractEntityRef?.Actor(), _initialFocus)));
        }

        public bool SameTarget(TeleportOffer request) =>
            (_station != null ? _owner._world.Observe(_actor,registeredStation:true)?.Id == request.Target :
                _owner._world.TryGetActor(request.Target, out var live) && ReferenceEquals(live, _actor)) &&
            ReferenceEquals(_actor.World, _level) && MatchesSource(request) &&
            _owner.Targets.Find(request.Target) is { } target && target.Kind == _kind && target.Name == request.Name &&
            Location(_actor).DistanceTo(request.Position) <= .02;

        public bool SafeLanding(TeleportOffer request)
        {
            if (!SameTarget(request)) return false;
            string name = Area(request.Map, out int currentArea);
            return TerrainEvidence.SameTargetArea(_offeredArea, request.Area, currentArea, name) &&
                _owner.Targets.Find(request.Target) is { } target &&
                NativeWalkQuery.TryTeleportSeat(_actor, target, _owner._errors, request.Landing, out _);
        }

        public bool Standing(WorldPoint position) => Player is { } actual && actual.DistanceTo(position) <= .15 &&
            NativeWalkQuery.SafeFooting(actual, true);

        public bool MovementIdle => SamePlayer &&
            _player.GetLastMovementInputVector().Size() == 0 &&
            _player.GetPendingMovementInputVector().Size() == 0;

        public bool SafeReturn(WorldPoint origin) => MovementIdle && NativeWalkQuery.SafeFooting(origin, false);

        private bool IdleStreaming() => UBGUWCStreamingFuncLib.GetProcessingStreamingLevelNum(_player) == 0 &&
            UBGUWCStreamingFuncLib.QueryProcessingStreamingLevels(_player)?.Count == 0;

        private bool Resident()
        {
            if (_actor.GetLevel() is not { IsDestroyed: false } level ||
                level.GetOutermost() is not { IsDestroyed: false } package) return false;
            if (ReferenceEquals(package, _level.GetOutermost())) return true;
            var stream = UGameplayStatics.GetStreamingLevel(_player, package.GetFName());
            return stream is { IsDestroyed: false } && !stream.IsStreamingStatePending() && stream.IsLevelLoaded() &&
                stream.IsLevelVisible() && ReferenceEquals(stream.GetLoadedLevel(), level);
        }

        public TeleportLoad Begin(TeleportOffer request)
        {
            if (_route == null)
            {
                // Only an accepted one-key transfer supersedes an existing route.
                _owner.CancelDirections();
                if (!MatchesSource(request)) return TeleportLoad.Failed;
                _owner._camera.Begin(_cameraOwner);
                // Sample manual camera input without sending a turn while the destination loads.
                _owner._camera.WatchManualInput(_cameraOwner, _controller);
            }
            _destination = request.Landing;
            if (Player is not WorldPoint player) return TeleportLoad.Failed;
            if (player.DistanceTo(_destination) < 20 && IdleStreaming() && Resident()) return TeleportLoad.Ready;
            // Never take over a game's existing source or destroy every source in the world.
            var point = Native(_destination);
            var rotation = new FRotator();
            _source = _level.SpawnActor<AGSWCStreamingSourceActor>(ref point, ref rotation);
            if (_source == null || _source.IsDestroyed ||
                _source.StreamingSorceComponent is not { IsDestroyed: false } component) return TeleportLoad.Failed;
            component.EnableStreamingSource();
            UBGUWCStreamingFuncLib.UpdateStreamingState(_player, false);
            return TeleportLoad.Pending;
        }

        public TeleportLoad Check()
        {
            if (_route == null)
            {
                if (_owner.Navigating) return TeleportLoad.Failed;
                _owner._camera.WatchManualInput(_cameraOwner, _controller);
            }
            if (_source is { } source && (source.IsDestroyed || source.IsActorBeingDestroyed() ||
                !ReferenceEquals(source.World, _level) || !(Location(source).DistanceTo(_destination) <= .02) ||
                source.StreamingSorceComponent is not { IsDestroyed: false } component ||
                !component.IsStreamingSourceEnabled())) return TeleportLoad.Failed;
            _settled = IdleStreaming() && Resident() ? _settled + 1 : 0;
            return _settled >= 2 ? TeleportLoad.Ready : TeleportLoad.Pending;
        }

        public void Release()
        {
            if (_route == null && _owner._route == null) _owner._camera.Reset();
            var source = _source;
            _source = null;
            if (source is null) return;
            if (!global::WkAccess.Integration.Journey.WorldReady || !FThreading.IsInGameThread())
            {
                _owner._retiredSource = (new WeakReference<UWorld>(_level),
                    new WeakReference<AGSWCStreamingSourceActor>(source));
                return;
            }
            ReleaseSource(_level, source);
        }

        public WorldPoint? Move(WorldPoint destination)
        {
            if (!Free) return null;
            var rotation = _player.GetActorRotation();
            if (rotation.ContainsNaN()) return null;
            _moved = true;
            _player.Teleport(Native(destination), rotation);
            return Player;
        }

        public void Refresh()
        {
            if (!_owner.CanReadWorld) return;
            _owner.Withdraw();
            _owner._world.Relocated();
            _owner._world.Tick(_owner._teleportNow);
        }

        public bool Face(TeleportOffer request) => Player is WorldPoint point &&
            _owner._camera.FaceLanding(_cameraOwner, point, request.Position, false);
        public bool Facing(TeleportOffer request) => Player is WorldPoint point &&
            _owner._camera.FaceLanding(_cameraOwner, point, request.Position, true);
    }
}
