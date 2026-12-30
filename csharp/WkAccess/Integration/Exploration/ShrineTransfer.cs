using System;
using System.Reflection;
using b1;
using b1.Plugins.GSInput;
using b1.UI;
using B1UI;
using B1UI.GSUI;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Navigation;

namespace WkAccess.Exploration;

// The enum is embedded in GSE.ProtobufDB. Match its name and value in this game build.
internal static class NativeActionPermission
{
    private static readonly MethodInfo? Check =
        typeof(BGUFuncLibInput).GetMethod("BGUIsCanReceiveBattleInputByActionType",BindingFlags.Public|BindingFlags.Static);
    private static object? Action(string name, int value)
    {
        if (Check?.GetParameters() is not { Length:2 } args || !args[1].ParameterType.IsEnum) return null;
        var type=args[1].ParameterType;
        var action=Enum.ToObject(type,value);
        return Enum.GetName(type,action)==name ? action : null;
    }
    private static readonly object? Move=Action("Move",14), Interact=Action("Interact",3);
    internal static bool CanMove(AActor player) => Allowed(player,Move);
    internal static bool CanInteract(AActor player) => Allowed(player,Interact);
    internal static bool Solo(AActor player) =>
        player is ACharacter pawn && !pawn.IsDestroyed && !pawn.IsActorBeingDestroyed() &&
        pawn.World is { IsDestroyed:false } world && !UGSE_EngineFuncLib.IsClient(world) &&
        !UGSE_EngineFuncLib.IsListenServer(world) && pawn.BGUGetActorHasAuthority() &&
        GSG.GamePlayer?.IsLocalPlayer()==true;
    private static bool Allowed(AActor player, object? permission) =>
        permission != null && Solo(player) && BGUFuncLibInput.BGUIsCanReceiveBattleInput(player) &&
        Check?.Invoke(null,new[] {player,permission}) is true;
}

internal sealed partial class ShrineJourney
{
    private static readonly MethodInfo? SelectShrine = typeof(UIShrineMain).GetMethod(
        "OnRebirthPointTransfer", Private, null, new[] {typeof(int)}, null);
    private bool _autoOpening;
    private long _openDeadline;

    private bool CanContinueTransfer() => !_disposed && !_loading && _reader.Ready && _allowsPresentation() &&
        _reader.Stations?.ReplacingRoute!=true &&
        UGSE_InputFuncLib.IsAppActive() && !B1Global.GIsBossRushMode &&
        _reader.Choices is { } choices && ShrineSearch.Preference(choices["route.preference"])!=ShrinePreference.WalkOnly;

    private static bool ImmediateShrineAction(BUC_InteractData data)
    {
        var action = WorldTargetReaderData.CurrentAction(data);
        return WorldTargetReaderData.Value(data,"InteractUnitState")?.ToString()=="BeforeActive" &&
            WorldTargetReaderData.Value(WorldTargetReaderData.Value(data,"InteractiveUnitCommDesc"),"InteractType")
                ?.ToString()=="RebirthPoint" &&
            WorldTargetReaderData.Value(action,"ID") is int id &&
            WorldTargetReaderData.Value(action,"OriginID") is int origin &&
            WorldTargetReaderData.Value(action,"GroupID") is int group && group==data.ActionGroupID &&
            WorldTargetReaderData.Value(action,"InteractAction") is { } kind &&
            WorldTargetReaderData.Value(action,"InteractInputTime") is float hold &&
            WorldTargetReaderData.Value(action,"ActionCanInteract")?.ToString()=="Yes" &&
            ShrineJourneyState.ImmediateAction(data.InteractiveUnitID,id,origin,group,Convert.ToInt32(kind),hold);
    }

    private bool OpenForRoute(ShrineJourneyState state, TravelPoint point, long now)
    {
        if (!CanContinueTransfer() || SelectShrine == null || !_canControl || Teleporting()!=false ||
            RegionReader.TeleportEnabled(point.Id)!=true) return false;
        var pc=UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context);
        if (pc==null || pc.IsDestroyed || pc.GetControlledPawn() is not ACharacter player || player.IsDestroyed ||
            !RegionReader.CanAct(pc,player) || !CameraControl.Free(pc,player) ||
            !NativeActionPermission.CanInteract(player) || !NativeWalkQuery.TryPlayerGround(out _) ||
            BGUFuncLibMap.IsPartyLevel(player) || BGUFuncLibMap.IsEndingLevel(player)) return false;
        var interaction=BGU_DataUtil.GetUnPersistentReadOnlyData<BPC_PlayerInteractData>(pc.PlayerState);
        if (interaction==null || interaction.CurrentStep!=null ||
            interaction.BestInteractEntityRef?.Actor() is not { IsDestroyed:false } shrine ||
            BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(shrine) is not { } data ||
            data.InteractinputTime!=0 || data.CD>0 || !ImmediateShrineAction(data) ||
            Station(shrine)?.Id!=point.Id) return false;
        var events=BUS_EventCollectionCS.Get(player);
        var allowed=_regions.ReadDestinations();
        long token=state.Attempt;
        if (events==null || events.IsDestroyed || !ReferenceEquals(StationSearch.RegisteredSource(pc,point.Id),shrine) ||
            Stand()?.Id!=point.Id || !state.ClaimOpening(token,point,allowed)) return false;
        _timedStart=point;
        _timedAt=System.Diagnostics.Stopwatch.GetTimestamp();
        _autoOpening=true;
        _openDeadline=now+10000;
        // BUIAInteract press/release. Only the game's best, immediately usable shrine can be pressed.
        try { events.Evt_InputInteract.Invoke(); }
        finally
        {
            if (!events.IsDestroyed && !player.IsDestroyed && !pc.IsDestroyed && ReferenceEquals(pc.GetControlledPawn(),player))
                events.Evt_ReleaseInteractInput.Invoke();
        }
        return true;
    }

    private void TransferAtShrine(ShrineJourneyState state, UIShrineMain page)
    {
        if (!ReferenceEquals(GSG.UIMgr.GetStackTopUIPage(),page) || !page.IsLateShowFinish()) return;
        int here=RegionReader.CurrentShrine(page)??0;
        var pc=UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context);
        if (pc==null || pc.IsDestroyed || pc.GetControlledPawn() is not ACharacter player || player.IsDestroyed ||
            !NativeActionPermission.Solo(player) || !state.MatchesSource(StationSearch.Map,here) || RegionReader.Point(here) is not { } origin ||
            RegionReader.TeleportEnabled(here)!=true || !CanContinueTransfer() || BGUFunctionLibraryCS.BGUIsUnitDead(player) ||
            BGUFunctionLibraryCS.BGUIsUnitInBattle(player) || Teleporting()!=false ||
            Data?.GetValue(page) is not DSShrineMain ds || ds.ShrineType.Value!=EShrineType.Main ||
            B1GSUIActorMgr.Get(GSG.Context)?.GetBattleData<DS_IBPC_PlayerInteractData>(B1ActorTag.LocalPlayerState)
                ?.IsInInteraction()!=true ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BPC_PlayerInteractData>(pc.PlayerState) is not { } selection ||
            !selection.IsInInteraction() || selection.CurrentInteractingEntityRef.ToActor() is not { } actor ||
            Station(actor)?.Id!=here || !ReferenceEquals(StationSearch.RegisteredSource(pc,here),actor) ||
            !ReferenceEquals(player.World,actor.World))
        { Pause(); return; }
        long attempt=state.Attempt;
        var allowed=_regions.ReadDestinations();
        state.AtShrine(origin,allowed);
        if (state.Planned(attempt,origin,allowed) is not { } target ||
            !GSEUtil.GetCanTeleportGroupMapList(GSG.Context).Contains(target.GroupMapId) ||
            !Identity(out string save,out int cycle) || !state.MatchesSave(save,cycle) ||
            Effect?.GetValue(GSG.BattleLogicSvc) is not false ||
            state.ClaimTransfer(attempt,origin,_regions.ReadDestinations()) is not int id)
        { Pause(); return; }
        _timedEnd=target;
        _autoOpening=false;
        StopPrompt();
        // Use the same callback as the current-build destination button, including the native camera,
        // interaction exit, UI input block, post-processing and transfer request.
        SelectShrine!.Invoke(page,new object[] { id });
        if (state.Attempt!=attempt || state.Phase==ShrinePhase.Loading) return;
        if (Effect.GetValue(GSG.BattleLogicSvc) is not true ||
            Transfer?.GetValue(GSG.BattleLogicSvc) is not B1UI.GSSvc.B1BattleLogicSvc.FTransferParam choice ||
            choice.UseMap || choice.RebirthPointID!=id) { Pause(); return; }
        if (_reader.Labels is { } labels) Speak(string.Format(labels["journey.shrineAuto"],target.AreaName,target.Name));
    }
}
