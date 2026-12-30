using System;
using System.Collections.Generic;
using b1;
using UnrealEngine.Engine;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;

namespace WkAccess.Exploration;

internal sealed partial class ExplorationSession
{
    private DirectRequest? _direct;
    private MapObjective? _objective;

    // A reader menu posts only immutable identities. Re-resolve them in the current world.
    private sealed class DirectRequest
    {
        internal readonly MapObjective Goal;
        internal readonly bool Walk;
        internal readonly long Scene;
        internal IReadOnlyList<AActor>? Candidates;
        internal int Offset;
        internal AActor? Actor;
        internal NativeWalkQuery? Probe;
        internal readonly StoryRequest? Transfer;
        internal LocalComparison? Local;

        internal DirectRequest(MapObjective goal, bool walk, long scene, StoryRequest? transfer=null)
            => (Goal, Walk, Scene, Transfer) = (goal, walk, scene, transfer);
    }

    // A Tamer is the spawn owner. Only its currently spawned character is a drop source.
    private bool LiveSource(MapObjective goal, BGUCharacterCS actor)
    {
        var data = BGU_DataUtil.GetGameStateReadonlyData<BGC_TamerData>(actor);
        return data != null && data.TryGetTamerEntityRef(goal.Identity,out var owner) &&
            owner.Phase == ETamerPhase.Spawned && owner.MonsterInstancePtr.IsValid() &&
            ReferenceEquals(owner.MonsterInstancePtr.Get(),actor) &&
            BGU_DataUtil.GetFinalBattleInfoExtendID(actor) == goal.SourceBattleId &&
            BGUFunctionLibraryCS.BGUIsEnemyTeam(_world.Pawn,actor) && !BGUFunctionLibraryCS.BGUIsUnitDead(actor);
    }

    private bool MatchesObjective(MapObjective goal, AActor actor)
    {
        if (!MatchesIdentity(goal,actor,out int battle)) return false;
        return goal.Kind != ObjectiveKind.Spirit ||
            actor is BGUCharacterCS unit && WorldTargetReaderData.MatchesSpirit(unit,battle,goal);
    }

    private bool MatchesIdentity(MapObjective goal, AActor actor, out int battle)
    {
        battle = 0;
        if (B1Global.GIsBossRushMode || actor == null || actor.IsDestroyed || actor.IsActorBeingDestroyed() || actor.Hidden ||
            !ReferenceEquals(_world.Pawn?.World,actor.World)) return false;
        int level = StationSearch.Map;
        if (goal.SourceBattleId > 0 && (actor is not BGUCharacterCS source || !LiveSource(goal,source))) return false;
        if (goal.Kind == ObjectiveKind.Destructible)
            return actor is BGUDroppableDestructionActorBase or BGUDestructibleActorBase &&
                goal.Accepts(level,BGU_DataUtil.GetActorGuid(actor)) &&
                _world.Pawn is { } player && WorldTargetReaderData.HasJarReward(actor) &&
                WorldTargetReaderData.BreakableStand(actor,player,out _);
        if (goal.Kind == ObjectiveKind.InteractionReward)
            return actor is BGUTriggerObjBase && BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor) is { } reward &&
                goal.AcceptsReward(level,reward.InteractiveUnitID,reward.RewardDropID) &&
                WorldTargetReaderData.Value(reward,"InteractUnitState")?.ToString() == "BeforeActive";
        if (goal.Kind == ObjectiveKind.Wine)
            return actor is BGUTaskStageCollectionBase &&
                BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor)?.InteractiveUnitID == 1036 &&
                goal.Accepts(level, BGU_DataUtil.GetReadOnlyData<BUC_TaskCollectionData>(actor)?.DropID ?? 0);
        if (goal.Kind == ObjectiveKind.Pickup)
            return goal.Accepts(level, BGU_DataUtil.GetReadOnlyData<BUC_DropItemData>(actor)?.ItemResID ?? 0);
        if (goal.Kind == ObjectiveKind.Meditation)
            return goal.Accepts(level, BGU_DataUtil.GetReadOnlyData<BUC_MeditationPointData>(actor)?.MeditationPointConfigID ?? 0);
        if (goal.Kind is ObjectiveKind.Unit or ObjectiveKind.Spirit)
        {
            if (actor is not BGUCharacterCS c || BGUFunctionLibraryCS.BGUIsUnitDead(c)) return false;
            battle = BGU_DataUtil.GetFinalBattleInfoExtendID(c);
            return goal.Accepts(level, battle) && (goal.Kind == ObjectiveKind.Spirit
                ? BGUFunctionLibraryCS.BGUIsEnemyTeam(_world.Pawn,c)
                : string.Equals(WorldTargetReaderData.EnemyName(c), goal.Name, StringComparison.Ordinal));
        }
        if (goal.Kind == ObjectiveKind.Passage &&
            BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor)?.InteractiveUnitID != goal.InteractionId) return false;
        return goal.Accepts(level, BGU_DataUtil.GetActorGuid(actor)) &&
            ReferenceEquals(BGU_DataUtil.GetActorByGuid(_world.Pawn,goal.Identity),actor);
    }

    // Missing encounter actors must not trigger travel, a completion or a
    // guessed coordinate. Offer one local approach to a registered story shrine.
    private bool GuideMissingUnit(MapJourney trip, DirectRequest request)
    {
        int map = StationSearch.Map;
        if (!trip.CanGuide(map,request.Goal) || _journey.Phase != ShrinePhase.Idle ||
            _route != null || request.Scene != Targets.Scene || Combat || !ControlRestored() ||
            !ShrineJourney.Identity(out var save,out var cycle) || !trip.Matches(save,cycle)) return false;
        int id = trip.Station.ShrineId;
        if (StationSearch.Registered(_world,id) is not { } actor ||
            _world.Observe(actor,registeredStation:true) is not
                { Kind:NearbyKind.Shrine, InteractionMetres:>0, MissingItem:false } target ||
            _world.CanUse(target.Id) || _segments != trip || request.Scene != Targets.Scene ||
            !trip.TakeGuide(map,request.Goal,ShrineJourney.Station(actor),ShrineJourney.Stand()?.Id)) return false;
        // Changing to an intermediate anchor is guidance only. Don't carry
        // automatic movement over to a different actor.
        _autoJourney = false;
        _autoLeg = null;
        _comparedLocal = true;
        if (!StartWalking(target,true)) return false;
        JourneyLog($"站点={trip.Station.Id}，目标暂未出现，先导航到已登记土地庙={id}，保留终点");
        Say("journey.leg",target.Name,trip.Station.Name);
        return true;
    }

    private void MissingDirect(DirectRequest request, string reason, bool absent = false)
    {
        JourneyLog($"地图={request.Goal.Level}，目标={request.Goal.Name}，{reason}，候选数={request.Candidates?.Count}");
        if (!request.Walk || _segments == null) { Say("story.notPresent"); return; }
        if (_tries == 0)
        {
            if (absent && GuideMissingUnit(_segments,request)) return;
            Sound(global::WkAccess.Core.Settings.VolumeGroup.RouteFail);
            Say("journey.pending", LegName(request.Goal));
        }
    }

    private void DirectTick(ShrinePreference preference)
    {
        var r = _direct;
        if (r == null) return;
        _direct = null;
        if (_world.Pawn is not { IsDestroyed:false } player || Targets.Scene != r.Scene ||
            r.Goal.Level != StationSearch.Map)
        {
            if (r.Walk) RetryJourney();
            else Say("story.changed");
            return;
        }
        var goal = r.Goal;
        if (r.Candidates == null)
        {
            if (goal.Kind is ObjectiveKind.Unit or ObjectiveKind.Spirit)
                r.Candidates = player.World.GetAllActorsOfClassList<BGUCharacterCS>();
            else if (goal.Kind == ObjectiveKind.Destructible)
            {
                var actors = new List<AActor>();
                actors.AddRange(player.World.GetAllActorsOfClassList<BGUDroppableDestructionActorBase>());
                actors.AddRange(player.World.GetAllActorsOfClassList<BGUDestructibleActorBase>());
                r.Candidates = actors;
            }
            else if (goal.Kind == ObjectiveKind.Pickup)
                r.Candidates = player.World.GetAllActorsOfClassList<BGUDropItemActor>();
            else if (goal.Kind == ObjectiveKind.Wine)
                r.Candidates = player.World.GetAllActorsOfClassList<BGUTaskStageCollectionBase>();
            else if (goal.Kind == ObjectiveKind.InteractionReward)
                r.Candidates = player.World.GetAllActorsOfClassList<BGUTriggerObjBase>();
            else if (goal.Kind == ObjectiveKind.Meditation)
                r.Candidates = player.World.GetAllActorsOfClassList<BGUInteractiveActorBase>();
            else
                r.Candidates = new[] { BGU_DataUtil.GetActorByGuid(player,goal.Identity) };
            if (r.Candidates == null) { MissingDirect(r,"候选列表不可用"); return; }
        }
        int limit = Math.Min(r.Offset+32,r.Candidates.Count);
        for (; r.Offset<limit; ++r.Offset)
        {
            var actor=r.Candidates[r.Offset];
            // Check uniqueness before evaluating a drop gate. Two instances can disagree
            // about the gate while they are being spawned or reset.
            if (!MatchesIdentity(goal,actor,out _)) continue;
            if (r.Actor is not null && !ReferenceEquals(r.Actor,actor)) { MissingDirect(r,"存在多个同身份目标"); return; }
            r.Actor=actor;
        }
        if (r.Offset<r.Candidates.Count) { _direct=r; return; }
        if (r.Actor == null) { MissingDirect(r,"未发现有效目标",absent:true); return; }
        if (!MatchesObjective(goal,r.Actor)) { MissingDirect(r,"身份或奖励条件已变化"); return; }
        if (_world.Observe(r.Actor, registeredStation:true) is not { InteractionMetres: double radius } target ||
            !(radius>0) || goal.Kind == ObjectiveKind.Meditation && target.Kind != NearbyKind.Meditation ||
            goal.Kind is ObjectiveKind.Chest or ObjectiveKind.Bell &&
                BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(r.Actor) is not { InteractiveUnitID: > 0 } ||
            goal.Kind == ObjectiveKind.Destructible && target.Kind != NearbyKind.Breakable ||
            goal.Kind == ObjectiveKind.Pickup && target.Kind != NearbyKind.Pickup ||
            goal.Kind == ObjectiveKind.Spirit && target.Kind != NearbyKind.Enemy ||
            goal.Kind == ObjectiveKind.Scene && r.Actor is not BGUCharacterCS &&
                BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(r.Actor) is not { InteractiveUnitID: > 0 } ||
            goal.Kind == ObjectiveKind.Harvest && (r.Actor is not BGUCollectionBase ||
                BGU_DataUtil.GetReadOnlyData<BUC_CollectionData>(r.Actor) is not
                    { GroupId: > 0, TaskId: 0, bTamerSpawned: false, bInPendingSpawnTamer: false }) ||
            goal.Kind == ObjectiveKind.Unit && target.Kind is not (NearbyKind.Enemy or NearbyKind.Npc))
        { MissingDirect(r,"交互类型、范围或目标条件未确认"); return; }
        if (r.Transfer is { } transfer)
        {
            TeleportStation(transfer, target, r.Actor);
            return;
        }
        if (r.Walk)
        {
            if (!_comparedLocal && _segments is { } trip && goal.Kind != ObjectiveKind.Passage &&
                preference != ShrinePreference.WalkOnly && !target.MissingItem && !Combat &&
                CompareLocal(ref r.Local, r.Actor, trip, target, preference))
            {
                if (!_comparedLocal) _direct = r;
                return;
            }
            if (!StartWalking(target)) { MissingDirect(r,"目标在启动前失效"); return; }
            JourneyLog($"站点={_segments?.Station.Id}，已匹配目标={target.Name}，类型={target.Kind}，自动行走={_autoJourney}");
            _tries = 0;
            _objective=goal;
            if (goal.Kind == ObjectiveKind.Passage)
                Say(ReferenceEquals(goal,_segments?.Passage?.Barrier) && HasScales() == false
                    ? "journey.needScales" : "journey.leg", LegName(goal), _segments!.Station.Name);
            else Say("route.start",goal.Name);
            return;
        }
        if (target.MissingItem) { Say(target.UnavailableKey); return; }
        r.Probe ??= new NativeWalkQuery(r.Actor,target.Position,radius,_errors,_map);
        if (!r.Probe.Step(8)) { _direct=r; return; }
        if (r.Probe.AwaitingSelection) { Say("route.cue.CheckStand"); return; }
        var path=RoutePlanner.Native(0,r.Probe.Candidates);
        if (path.Distance.WalkingMetres is double distance && MatchesObjective(goal,r.Actor))
            Say(goal.Kind == ObjectiveKind.Passage ? "journey.distance" : "story.directDistance",LegName(goal),distance);
        else Say("nearby.unknown");
    }
}
