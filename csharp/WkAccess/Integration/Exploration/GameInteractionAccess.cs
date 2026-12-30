using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using b1;
using b1.Plugins.GSInput;
using B1UI;
using B1UI.GSUI;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Runtime;
using WkAccess.Speech;
using static WkAccess.Exploration.WorldTargetReaderData;

namespace WkAccess.Exploration;

internal sealed class GameInteractionAccess : IDisposable
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo? Components = typeof(UActorCompContainerCS).GetField("CompCSs", Private);
    private static readonly FieldInfo? Data = typeof(BUS_InteractCompImpl).GetField("InteractData", Private);
    private static readonly MethodInfo? CanShow = typeof(BUS_InteractCompImpl).GetMethod("InterActivePreCheckInvisable", Private);
    private static readonly MethodInfo? CanFocus = typeof(BUS_InteractCompImpl).GetMethod("InterActivePreCheckFocus", Private);
    private readonly RouteContext _reader;
    private readonly RuntimeDiagnostics _errors;
    private readonly WorldTargetReader _world;
    private readonly InteractionAngleControl _angles;
    private readonly RemoteCollection _remote = new();
    // Leaving and re-entering the scan radius can assign a fresh NearbyId to the same native instance.
    private readonly ConditionalWeakTable<BUC_CollectionData, object> _unconfirmed = new();
    private readonly ConditionalWeakTable<BUC_InteractData, object> _lootRequests = new();
    private APawn? _pawn;
    private bool _disposed;

    public GameInteractionAccess(RouteContext reader, RuntimeDiagnostics errors, WorldTargetReader world)
    {
        _reader = reader;
        _errors = errors;
        _world = world;
        _angles = new InteractionAngleControl(errors);
    }

    public bool SimpleEnabled { get; set; } = true;
    public int RemoteMetres { set => _remote.Range = value; }

    public void Tick(long now)
    {
        if (_disposed || !FThreading.IsInGameThread()) return;
        try
        {
            var pawn = _world.Pawn;
            if (!ReferenceEquals(pawn, _pawn)) Clear();
            if (pawn == null || pawn.IsDestroyed) return;
            _pawn = pawn;
            _angles.Tick(pawn, now, SimpleEnabled);
        }
        catch (Exception error) { _errors.Fault("interaction.access", error); }
    }

    // Never take E from a native prompt or an interaction already in progress.
    public bool CanCollect => !_disposed && FThreading.IsInGameThread() && _reader.Ready &&
        _pawn is { IsDestroyed: false } pawn &&
        _world.Targets.Selected is { Kind: NearbyKind.Herb or NearbyKind.Pickup or NearbyKind.Chest } selected &&
        _world.TryGetActor(selected.Id, out var actor) && actor is BGUInteractiveActorBase && Ready(pawn);

    // This is the sole request boundary. No tick, focus or automatic retry calls it.
    public RemoteCollectionResult RequestRemote(NearbyId expected)
    {
        if (_disposed || !FThreading.IsInGameThread() || !_reader.Ready || _pawn == null) return RemoteCollectionResult.Unavailable;
        bool submitted = false;
        try
        {
            var pawn = _pawn;
            if (_world.Targets.Selected?.Id != expected || !Ready(pawn) ||
                !_world.TryGetActor(expected, out var actor) || actor == null)
                return RemoteCollectionResult.Unavailable;
            if (_world.Targets.Selected is { Kind: NearbyKind.Chest or NearbyKind.Pickup } loot)
                return RequestLoot(pawn, actor, loot);
            if (actor is not BGUCollectionBase herb) return RemoteCollectionResult.Unavailable;
            var p = pawn.GetActorLocation();
            var location = herb.GetActorLocation();
            var harvest = BGU_DataUtil.GetReadOnlyData<BUC_CollectionData>(herb);
            var events = BUS_EventCollectionCS.Get(herb);
            if (harvest == null || events == null) return RemoteCollectionResult.Unavailable;
            if (_unconfirmed.TryGetValue(harvest, out _)) return RemoteCollectionResult.AlreadyRequested;
            return _remote.Request(expected, _world.Targets.Selected, WorldPoint.FromCentimetres(p.X, p.Y, p.Z),
                () => Eligible(pawn, herb, harvest) && _world.Targets.Selected?.Id == expected && Ready(pawn) &&
                    _world.TryGetActor(expected, out var same) && ReferenceEquals(same, herb) &&
                    ReferenceEquals(BGU_DataUtil.GetReadOnlyData<BUC_CollectionData>(herb), harvest),
                () =>
                {
                    _unconfirmed.Add(harvest, new object());
                    submitted = true;
                    events.Evt_InteractCollection.Invoke(pawn);
                    // The collection flag acknowledges consumption only. Actual items come from the game's award events.
                    if (!harvest.BeCollected) return false;
                    _unconfirmed.Remove(harvest);
                    _world.Targets.Remove(expected);
                    return true;
                }, WorldPoint.FromCentimetres(location.X, location.Y, location.Z));
        }
        catch (Exception error)
        {
            _errors.Fault("interaction.request", error);
            return submitted ? RemoteCollectionResult.Unconfirmed : RemoteCollectionResult.Unavailable;
        }
    }

    private RemoteCollectionResult RequestLoot(APawn pawn, AActor actor, NearbyTarget loot)
    {
        var data = BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor);
        var events = BUS_EventCollectionCS.Get(actor);
        if (data == null || events == null || Value(data, "ActionList") is not IList { Count: 1 } list ||
            list[0] is not object action || Value(action, "ID") is not int id ||
            Value(action, "OriginID") is not int origin) return RemoteCollectionResult.Unavailable;
        if (_lootRequests.TryGetValue(data, out _)) return RemoteCollectionResult.AlreadyRequested;
        bool box = loot.Kind == NearbyKind.Chest;
        bool Allowed()
        {
            if (!NativeActionPermission.Solo(pawn) || !NativeActionPermission.CanInteract(pawn) ||
                B1Global.GIsBossRushMode || BGUFuncLibMap.IsPartyLevel(pawn) || BGUFuncLibMap.IsEndingLevel(pawn) ||
                actor.IsDestroyed || actor.Hidden || actor.IsActorBeingDestroyed() || !Ready(pawn) ||
                _world.Targets.Selected?.Id != loot.Id || !ReferenceEquals(pawn.World, actor.World) ||
                !ReferenceEquals(data, BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor)) ||
                data.bIsNPC || data.bIsInteracting || data.CD > 0 || data.ItemRequireCondition ||
                data.InteractConstraint != EInteractConstraint.None || data.InteractinputTime > 0 ||
                Value(data, "InteractUnitState")?.ToString() != "BeforeActive" ||
                Value(data, "InteractUnitStatePersistent")?.ToString() == "AfterInactive" ||
                Value(Value(data, "InteractiveUnitCommDesc"), "InteractType")?.ToString() !=
                    (box ? "StandardObj" : "DropItem") ||
                Value(data, "ActionList") is not IList { Count: 1 } current ||
                !ReferenceEquals(current[0], action) || data.ActionGroupID != id ||
                Value(action, "GroupID") is not int group || group != id ||
                Value(action, "Condition") is not object cond || Convert.ToInt32(cond) != 0 ||
                Value(action, "InteractAction") is not object op || Convert.ToInt32(op) != (box ? 1 : 4) ||
                Value(action, "ActionCanInteract")?.ToString() != "Yes" ||
                Value(action, "TriggerActionID") is not 0 || Value(action, "InteractInputTime") is not 0f ||
                Value(action, "GraphTriggerTime") is not 0f ||
                Value(action, "InteractCondition") is not ICollection { Count: 0 } ||
                !CheckNative(pawn, actor, data)) return false;
            if (box)
            {
                string guid = BGU_DataUtil.GetActorGuid(actor);
                return Value(action, "ResetAction") is object reset && Convert.ToInt32(reset) == 0 &&
                    !actor.Tags.Contains(B1GlobalFNames.InteractTarget) &&
                    CollectionCatalog.Default.Find("collection:Chest:" + guid) is { Flags: "entity" } row &&
                    row.Anchor.MapId == StationSearch.Map && ReferenceEquals(BGU_DataUtil.GetActorByGuid(pawn, guid), actor);
            }
            var drop = BGU_DataUtil.GetReadOnlyData<BUC_DropItemData>(actor);
            return actor is BGUDropItemActor && drop != null && !drop.UseSoulBottleCondition &&
                drop.State == BUS_DropItemLogicComp.DropItemState.Waiting && ReferenceEquals(drop.Player, pawn) &&
                drop.TempleteDA != null && drop.TempleteDA.PickingConditionConfig.Count == 0 &&
                drop.ItemResID > 0 && GameDBRuntime.GetItemDesc(drop.ItemResID) is { } item &&
                Value(item, "ItemType")?.ToString() is not (null or "SoulSkill" or "Task") &&
                GSG.GamePlayer?.BagHelper is { } bag &&
                RemoteCollection.CanCarry(bag.GetBagItemNum(drop.ItemResID), 1, item.CarryMax);
        }
        bool Send()
        {
            _lootRequests.Add(data, new object());
            if (!box)
            {
                events.Evt_OnPickDropItem.Invoke();
                return true;
            }
            // Only the box receives the interaction. Never run the player's MatchPos
            // step, change availability, or write an award, quest flag or save entry.
            bool began = false, ended = false;
            try
            {
                events.Evt_TriggerPreInteract.Invoke(pawn);
                if (!Allowed()) return false;
                // Native actor-side dispatch without a nearby player input session.
                events.Evt_TriggerBeInteract.Invoke(pawn, true);
                began = !actor.IsDestroyed && actor.Tags.Contains(B1GlobalFNames.InteractTarget);
                if (!began || data.ModifiedGroupWhenInteracting || data.ActionGroupID != id) return false;
                events.Evt_TriggerFinishInteract.Invoke(pawn);
                ended = true;
                return true;
            }
            finally
            {
                if (!ended && !actor.IsDestroyed)
                {
                    if (began || actor.Tags.Contains(B1GlobalFNames.InteractTarget))
                        events.Evt_TriggerBreakInteract.Invoke(pawn);
                    else events.Evt_TriggerInteractRollback.Invoke();
                }
            }
        }
        var p = pawn.GetActorLocation();
        var t = actor.GetActorLocation();
        try
        {
            var result = _remote.RequestLoot(loot.Id, loot, WorldPoint.FromCentimetres(p.X,p.Y,p.Z),
                WorldPoint.FromCentimetres(t.X,t.Y,t.Z), data.InteractiveUnitID, origin, id, Allowed, Send);
            // Bag gains are asynchronous. The ordinary award event announces the actual result.
            return result == RemoteCollectionResult.Submitted ? RemoteCollectionResult.Pending : result;
        }
        catch (Exception e)
        {
            _errors.Fault("interaction.loot", e);
            return _lootRequests.TryGetValue(data, out _) ? RemoteCollectionResult.Unconfirmed : RemoteCollectionResult.Unavailable;
        }
    }

    private bool Ready(APawn pawn)
    {
        var context = GSG.Context;
        if (context == null || context.IsDestroyed || GSG.UIMgr == null || !GSG.IsPlayerReady() ||
            pawn.IsDestroyed || !ReferenceEquals(pawn, _world.Pawn) ||
            !ReferenceEquals(pawn, _world.Controller?.GetControlledPawn()) || !UGSE_InputFuncLib.IsAppActive() ||
            UGameplayStatics.IsGamePaused(pawn) || BGUFunctionLibraryCS.BGUIsUnitDead(pawn) ||
            BGUFunctionLibraryCS.BGUIsUnitInBattle(pawn) || _world.ReadSelection() is not { CurrentStep: null } focus ||
            focus.IsInInteraction() || focus.BestInteractEntityRef?.Actor() is { IsDestroyed: false } ||
            BGW_EnhancedInputMgrV2.Get(context)?.InputModeTracker?.InputMode != EGSInputMode.GameOnly) return false;
        var page = GSG.UIMgr.GetStackTopUIPage();
        return page != null && page.IsShowing.Value ? page.PageID == (int)EnPageID.BattleMainCon :
            GSG.GSPageOP?.PageGraphRawIsUiPageShowIng((int)EnPageID.BattleMainCon) == true;
    }

    private static bool Eligible(APawn pawn, AActor actor, BUC_CollectionData c)
    {
        if (c.GroupId <= 0 || c.TaskId != 0 || c.EventId != 0 || c.PlusEventId != 0 || c.ChiefEventId != 0 ||
            c.NeedReBirthMonster || c.bInPendingSpawnTamer || c.bInPendingDestroyTamer || c.bTamerSpawned ||
            c.UnitEnterBattle || !c.IsRandomed || c.BeCollected || c.IsFullInBag || c.NeedDestroy || c.NeedHidden ||
            c.CollectionDropId <= 0 || c.ForceType > 0 || DebugConfig.CollectionForceType > 0 ||
            Value(c, "CollectiontType")?.ToString() != "Item") return false;
        var group = GroupFor(c.GroupId);
        if (Value(group, "EventId") is not 0 || Value(group, "PlusEventId") is not 0 ||
            Value(group, "ChiefEventId") is not 0 || Value(group, "PlusRate") is not 0 ||
            Value(group, "ChiefRate") is not 0) return false;
        var data = BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor);
        if (data == null || data.bIsNPC || data.bIsInteracting || data.ItemRequireCondition || data.CD > 0 ||
            data.InteractConstraint != EInteractConstraint.None || data.InteractinputTime > 0 ||
            Value(data, "InteractUnitState")?.ToString() != "BeforeActive" ||
            Value(data, "InteractUnitStatePersistent")?.ToString() == "AfterInactive" ||
            Value(Value(data, "InteractiveUnitCommDesc"), "InteractType")?.ToString() != "Collection" ||
            Value(data, "ActionList") is not IList { Count: 1 } actions) return false;
        var action = actions[0];
        if (Value(action, "ID") is not int id || Value(action, "OriginID") is not int origin ||
            !RemoteCollection.ApprovedMapping(data.InteractiveUnitID, origin, id) ||
            Value(action, "GroupID") is not int groupId || groupId != data.ActionGroupID ||
            Value(action, "Condition") is not object condition || Convert.ToInt32(condition) != 0 ||
            Value(action, "InteractAction") is not object operation || Convert.ToInt32(operation) != 4 ||
            Value(action, "ActionCanInteract")?.ToString() != "Yes" ||
            Value(action, "TriggerActionID") is not 0 || Value(action, "InteractInputTime") is not 0f ||
            Value(action, "InteractCondition") is not ICollection { Count: 0 }) return false;
        return HasRoom(c) && CheckNative(pawn, actor, data);
    }

    private static bool HasRoom(BUC_CollectionData c)
    {
        if (Value(c, "CollectionQuality") is not object quality || GSG.GamePlayer?.BagHelper is not { } bag) return false;
        int level = Convert.ToInt32(quality) + 1;
        var drop = GameDBRuntime.GetCollectionDropDesc(c.CollectionDropId, level);
        if (drop == null || drop.Id != c.CollectionDropId || drop.DropLevel != level || drop.DropId <= 0) return false;
        var rule = GameDBRuntime.GetCommDropRuleDesc(drop.DropId);
        if (rule == null || rule.DropId != drop.DropId || rule.DropLib.Count != 0 || rule.RandDrop.Count == 0 ||
            rule.RollNum > 1 || rule.UniqueDropOnce.Count != 0 || rule.UniqueDropReplace.Count != 0 ||
            rule.LimitParam?.CalculateSize() > 0) return false;
        var totals = new Dictionary<int, int>();
        foreach (var entry in rule.RandDrop)
        {
            if (entry.ItemId <= 0 || entry.MaxNum <= 0 || entry.MinNum < 0 || entry.MaxNum < entry.MinNum) return false;
            totals.TryGetValue(entry.ItemId, out var max);
            totals[entry.ItemId] = checked(max + entry.MaxNum);
        }
        foreach (var pair in totals)
        {
            var item = GameDBRuntime.GetItemDesc(pair.Key);
            if (item == null || (int)item.PackageType != 11 ||
                !RemoteCollection.CanCarry(bag.GetBagItemNum(pair.Key), pair.Value, item.CarryMax)) return false;
        }
        return true;
    }

    internal static bool CheckNative(APawn pawn, AActor actor, BUC_InteractData data)
    {
        if (actor is not IECSWorldObj ecs || !ecs.IsBeginPlayFinished() ||
            Components?.GetValue(ecs.ActorCompContainerCS) is not IEnumerable components) return false;
        foreach (var component in components)
        {
            if (component is not BUS_InteractCompImpl native || !ReferenceEquals(Data?.GetValue(native), data)) continue;
            // The game's own prechecks can set a constraint for the HUD. Restore the previous observation.
            var previous = data.InteractConstraint;
            try
            {
                return CanShow?.Invoke(native, new object[] { pawn, false }) is true &&
                    CanFocus?.Invoke(native, new object[] { pawn }) is true &&
                    data.InteractConstraint == EInteractConstraint.None;
            }
            finally { if (data.InteractConstraint != previous) data.InteractConstraint = previous; }
        }
        return false;
    }

    public void Clear()
    {
        _angles.Clear();
        _remote.Clear();
        _pawn = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Clear();
    }
}
