using System;
using System.Collections.Generic;
using b1;
using B1UI;
using UnrealEngine.Engine;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;

namespace WkAccess.Exploration;

internal sealed partial class ExplorationSession
{
    private LocalComparison? _anchorComparison;
    private sealed class LocalComparison
    {
        internal readonly AActor Destination;
        internal readonly WorldPoint Origin, Target;
        internal readonly long Revision;
        internal readonly Queue<(TravelPoint Point, bool Arrival)> Pending = new();
        internal readonly List<ShrineLeg> Starts = new(), Ends = new();
        internal RouteDistance? Direct;
        internal NativeWalkQuery? Walk;
        internal AActor? Station;
        internal LocalComparison(AActor actor, WorldPoint here, WorldPoint target, long revision) =>
            (Destination,Origin,Target,Revision)=(actor,here,target,revision);
    }

    // One user request, one revision. Compare direct walking with both measured legs of a
    // real transfer. A missing actor, navmesh, landing transform or final leg cannot win.
    private bool CompareLocal(ref LocalComparison? scan, AActor destination, MapJourney trip, NearbyTarget target, ShrinePreference preference)
    {
        if (_world.Player is not WorldPoint here || destination.IsDestroyed || target.InteractionMetres is not > 0 || trip.FinalMap != StationSearch.Map ||
            _world.CanUse(target.Id)) return false;
        if (scan == null)
        {
            var available = _regions.ReadDestinations();
            if (available == null) return false;
            var options = new LocalComparison(destination,here,target.Position,++_searchRevision);
            foreach (var point in available)
            {
                if (point.MapId != trip.FinalMap || StationSearch.Registered(_world,point.Id)==null ||
                    RegionReader.TeleportEnabled(point.Id)!=true) continue;
                options.Pending.Enqueue((point,false));
                options.Pending.Enqueue((point,true));
            }
            if (options.Pending.Count < 4) return false;
            scan = options;
        }
        var check=scan;
        _comparedLocal=true;
        if (!ReferenceEquals(check.Destination,destination) || Math.Abs(check.Origin.Z-here.Z)>.02 || check.Origin.HorizontalTo(here)>.30 || check.Target.DistanceTo(target.Position)>.02)
        { _autoJourney=false; return false; }
        if (check.Direct == null)
        {
            check.Walk ??= new NativeWalkQuery(destination,target.Position,target.InteractionMetres!.Value,_errors,_map);
            if (!check.Walk.Step(24)) return Continue();
            check.Direct=RoutePlanner.Native(check.Revision,check.Walk.Candidates).Distance;
            check.Walk=null;
            if (check.Direct.Value.WalkingMetres==0) return false;
        }
        while (check.Pending.Count>0)
        {
            var (point,arrival)=check.Pending.Peek();
            var actor=StationSearch.Registered(_world,point.Id);
            if (actor==null || check.Walk!=null && !ReferenceEquals(check.Station,actor))
            { check.Walk=null; check.Pending.Dequeue(); continue; }
            if (check.Walk==null)
            {
                check.Station=actor;
                var p=actor.GetActorLocation();
                var pos=WorldPoint.FromCentimetres(p.X,p.Y,p.Z);
                if (arrival)
                {
                    if (!UBGWFunctionLibraryCS.GetRebirthPointTransform(GSG.Context,point.Id,out var transform,out var live)
                        || !ReferenceEquals(live,actor)) { check.Pending.Dequeue(); continue; }
                    var v=transform.GetLocation();
                    var floor=WorldPoint.FromCentimetres(v.X,v.Y,v.Z);
                    if (check.Direct.Value.WalkingMetres is double direct &&
                        floor.DistanceTo(target.Position) > direct+target.InteractionMetres!.Value+3)
                    { check.Pending.Dequeue(); continue; }
                    check.Walk=new NativeWalkQuery(destination,target.Position,target.InteractionMetres!.Value,_errors,_map,arrivalFloor:floor);
                }
                else if (ShrineJourney.Stand()?.Id==point.Id)
                {
                    check.Starts.Add(new ShrineLeg(point,RouteDistance.Verified(check.Revision,0)));
                    check.Pending.Dequeue();
                    continue;
                }
                else
                {
                    var interaction=BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor);
                    if (WorldTargetReaderData.Value(WorldTargetReaderData.Value(interaction,"InteractiveUnitCommDesc"),"InteractDistance") is not float cm ||
                        !(cm>0) || check.Direct.Value.WalkingMetres is double direct && here.DistanceTo(pos)>direct+cm/100+3)
                    { check.Pending.Dequeue(); continue; }
                    check.Walk=new NativeWalkQuery(actor,pos,cm/100d,_errors,_map);
                }
            }
            if (!check.Walk.Step(24)) return Continue();
            var path=RoutePlanner.Native(check.Revision,check.Walk.Candidates).Distance;
            if (path.WalkingMetres.HasValue) (arrival ? check.Ends : check.Starts).Add(new ShrineLeg(point,path));
            check.Pending.Dequeue();
            check.Walk=null;
            return Continue();
        }
        var list=_regions.ReadDestinations();
        check.Starts.RemoveAll(s=>RegionReader.TeleportEnabled(s.Point.Id)!=true ||
            StationSearch.Registered(_world,s.Point.Id)==null ||
            !_journey.CanRetryFrom(s.Point,trip.Station.Id) ||
            s.Walk.WalkingMetres==0 && ShrineJourney.Stand()?.Id!=s.Point.Id ||
            list==null || !System.Linq.Enumerable.Any(list,p=>p.Id==s.Point.Id && p.MapId==s.Point.MapId));
        check.Ends.RemoveAll(s=>RegionReader.TeleportEnabled(s.Point.Id)!=true ||
            StationSearch.Registered(_world,s.Point.Id)==null);
        var best=ShrineRoute.Compare(check.Direct.Value,check.Starts,check.Ends,list,preference,
            (_world.Pawn as ACharacter)?.CharacterMovement?.MaxWalkSpeed/100d,_journey.MeasuredSeconds);
        if (!best.RecommendTransfer || best.End is not { } end) return false;
        Depart(end.Point,best);
        return true;

        bool Continue()
        {
            _comparedLocal=false;
            return true;
        }
    }
}
