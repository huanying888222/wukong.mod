using b1;
using B1UI;
using UnrealEngine.Engine;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;

namespace WkAccess.Exploration;

internal static partial class CollectionReader
{
    // Runs once on F2, after the player and save have been checked. The only
    // handoff to the menu consists of ids, state flags and measured positions.
    private static void ReadWorld(CollectionFacts facts)
    {
        facts.CurrentMap=StationSearch.Map;
        var context=GSG.Context;
        var player=UGSE_EngineFuncLib.GetFirstLocalPlayerController(context)?.GetControlledPawn();
        if (player is { IsDestroyed:false })
        {
            var at=player.GetActorLocation();
            if (!at.ContainsNaN()) facts.Player=WorldPoint.FromCentimetres(at.X,at.Y,at.Z);
        }
        var actors=BGU_DataUtil.GetGameInstanceReadonlyData<BIC_GlobalActorData,BIC_GlobalActorData>(context);
        var states=BGU_DataUtil.GetGameInstanceReadonlyData<BIC_StateMachineData,BIC_StateMachineData>(context);
        foreach (var e in CollectionEvidence.All)
        {
            string guid=e.Identity;
            if (e.Kind is EvidenceKind.Actor or EvidenceKind.Unit)
            {
                if (actors!=null && actors.HasActorAliveState(guid))
                    facts.Defeated[guid]=!actors.GetActorAliveState(guid);
            }
            if (e.Kind!=EvidenceKind.Jar) continue;
            if (states!=null && states.GetCurrentSceneObjState(guid,out var tags,false) &&
                tags.HasTag(BGW_FlowUtils.DestructionTag.State_CantGen_CantDrop)) facts.Broken[guid]=true;
            else if (e.Map==facts.CurrentMap && player is { IsDestroyed:false } &&
                Resolve(player,guid) is { } jar && WorldTargetReaderData.HasJarReward(jar) &&
                WorldTargetReaderData.BreakableStand(jar,player,out _)) facts.Broken[guid]=false;
        }
        foreach (var station in StoryCatalog.Default.Stations)
        {
            if (station.Objective is not { Kind:ObjectiveKind.Scene or ObjectiveKind.Bell } o ||
                facts.SceneCompleted.ContainsKey(o.Identity) || states==null ||
                !states.GetCurrentSceneObjState(o.Identity,out var tags,false)) continue;
            if (tags.HasTag(BGW_FlowUtils.PerformerTag.State_Completed)) facts.SceneCompleted[o.Identity]=true;
            else if (tags.HasTag(BGW_FlowUtils.PerformerTag.State_Waiting)) facts.SceneCompleted[o.Identity]=false;
        }
        if (player is not { IsDestroyed:false }) return;
        foreach (var row in CollectionCatalog.Default.Items)
        {
            if (row.Anchor.MapId!=facts.CurrentMap || row.Kind is not (CollectionKind.Chest or CollectionKind.Harvest) ||
                Resolve(player,row.Id) is not { } actor) continue;
            if (row.Kind==CollectionKind.Harvest)
            {
                if (BGU_DataUtil.GetReadOnlyData<BUC_CollectionData>(actor) is { GroupId:>0,TaskId:0 } collection)
                    facts.Harvest[row.Id]=collection.BeCollected;
                continue;
            }
            if (facts.Inspect(row).Done==true ||
                BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor) is not
                { InteractiveUnitID:>0, ItemRequireCondition:false, TrueActivableDistance:>0 } interact ||
                WorldTargetReaderData.Value(interact,"InteractUnitState")?.ToString()!="BeforeActive") continue;
            var at=actor.GetActorLocation();
            if (at.ContainsNaN()) continue;
            facts.Live[row.Id]=WorldPoint.FromCentimetres(at.X,at.Y,at.Z);
            facts.Containers[row.Id]=new CollectState(WorldTargetReaderData.Focused(interact),false);
        }
    }

    private static AActor? Resolve(AActor player,string id) =>
        BGU_DataUtil.GetActorByGuid(player,id) is { IsDestroyed:false, Hidden:false } actor &&
        !actor.IsActorBeingDestroyed() && ReferenceEquals(player.World,actor.World) &&
        BGU_DataUtil.GetActorGuid(actor)==id ? actor : null;
}
