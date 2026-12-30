using System;
using System.Reflection;
using b1;
using b1.Plugins.GSInput;
using b1.UI;
using B1UI;
using B1UI.GSUI;
using GSE.GSUI;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using UnrealEngine.UMG;
using WkAccess.Core.Exploration;
using WkAccess.Core.Runtime;
using WkAccess.Speech;

namespace WkAccess.Exploration;

internal sealed partial class RegionReader : IDisposable
{
    private readonly RouteContext _reader;
    private readonly RuntimeDiagnostics _errors;
    private AreaState? _state;
    private bool _disposed, _suspended;
    private long _next;
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Type? Banner = typeof(DSMapTips).Assembly.GetType("B1UI.GSUI.UIMapTips");
    private static readonly FieldInfo? Main = Banner?.GetField("TxtMainName", Private);
    private static readonly FieldInfo? Sub = Banner?.GetField("TxtSubName", Private);
    private static readonly FieldInfo? MountPanel = typeof(UIBattleMainCon).GetField("RideMountCon", Private);
    private static readonly FieldInfo? Mount = typeof(UIBattleMainCon).GetField("RideMount", Private);
    private static readonly FieldInfo? MountRoot = typeof(BI_RideMountCS).GetField("RootCon", Private);

    public RegionReader(RouteContext reader, RuntimeDiagnostics errors) => (_reader, _errors) = (reader, errors);

    private AreaState? State => !_disposed && FThreading.IsInGameThread() &&
        _reader.Ready && _reader.Labels is { } labels ? _state ??= new AreaState(labels, _reader.Post) : null;

    private static bool UiReady()
    {
        var game = BGWGameInstanceCS.Get(null);
        if (game == null || game.IsDestroyed || !game.InitGameInstObjDone || game.IsInLoading()) return false;
        var context = GSG.Context;
        return context != null && !context.IsDestroyed && GSG.UIMgr != null;
    }

    private static bool InWorld() => UiReady() && GSG.IsPlayerReady();

    private static bool Visible(object? o) => o is UWidget widget && !widget.IsDestroyed && widget.IsVisible();
    private static GSUIPage? Page(EnPageID id)
    {
        var page = GSG.UIMgr.FindUIPage(GSG.Context, (int)id);
        return page != null && page.IsShowing.Value && page.IsActiveShowing() && Visible(page.GetRootBUIWidget())
            ? page : null;
    }

    private static string? Text(GSUIPage page, FieldInfo? field) =>
        field?.GetValue(page) is UTextBlock text && Visible(text) ? text.GetText() : null;

    public void Tick(long now)
    {
        if (now < _next || _disposed || !FThreading.IsInGameThread()) return;
        _next = now + global::WkAccess.Core.Runtime.ReadRequests.BackgroundInterval;
        try
        {
            if (!_reader.Ready || !UiReady() || !UGSE_InputFuncLib.IsAppActive())
            {
                Suspend();
                return;
            }
            if (Page(EnPageID.Login) != null || Page(EnPageID.StartGame) != null)
            {
                Clear();
                return;
            }
            if (!GSG.IsPlayerReady()) { Suspend(); return; }
            if (State is not { } state) return;
            _suspended = false;
            ReadLife(state);
            var page = Page(EnPageID.MapTips);
            if (page == null || !page.IsLateShowFinish()) state.Region(null, null);
            else
            {
                int level = BGUFuncLibMap.GetCurLevelId(GSG.Context);
                state.Region(TerrainEvidence.PlaceTitle(level, Text(page, Main) ?? ""),
                    TerrainEvidence.PlaceTitle(level, Text(page, Sub) ?? ""));
            }
            state.Cloud(state.AwaitingRevival ? CloudState.Hidden : ReadCloud());
        }
        catch (Exception error)
        {
            Suspend();
            _errors.Fault("area.tick", error);
        }
    }

    private static void ReadLife(AreaState state)
    {
        if (Page(EnPageID.Death) != null)
        {
            state.ObserveLife(true, false, false);
            return;
        }
        if (!state.AwaitingRevival) return;
        var controller = UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context);
        if (controller == null || controller.IsDestroyed || controller.GetControlledPawn() is not APawn pawn ||
            pawn.IsDestroyed) return;
        var unit = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_UnitStateData>(pawn);
        if (unit == null || unit.HasState(EBGUUnitState.Dead) || unit.HasState(EBGUUnitState.Teleporting) ||
            unit.HasState(EBGUUnitState.LifeSavingHair_FakeDead)) return;
        // CommonRebirthLogic starts the rebirth skill before publishing UnitRebirthFinished.
        // Do not use that event, or a loading screen disappearing, as permission to move.
        state.ObserveLife(false, true, CanAct(controller, pawn));
    }

    internal static bool GameplayInputAvailable() =>
        Page(EnPageID.BattleMainCon) != null &&
        BGW_PauseGameMgr.Get(GSG.Context)?.IsBattlePaused == false &&
        BGW_EnhancedInputMgrV2.Get(GSG.Context)?.InputModeTracker?.InputMode == EGSInputMode.GameOnly;

    internal static bool CanAct(APlayerController controller, APawn pawn)
    {
        if (controller.IsMoveInputIgnored() || !GameplayInputAvailable()) return false;
        var simple = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(pawn);
        var skills = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SkillInstsData>(pawn);
        return skills != null && skills.CurrentCastingSkillID <= 0 && BM.PlayerPerformance.Read(controller) == false &&
            simple != null && !simple.HasSimpleState(EBGUSimpleState.PlayerInSeq) &&
            !simple.HasSimpleState(EBGUSimpleState.InAnimationSyncing) &&
            !simple.HasSimpleState(EBGUSimpleState.IgnoreAllInput) && !simple.HasSimpleState(EBGUSimpleState.IgnoreMoveInput) &&
            !simple.HasSimpleState(EBGUSimpleState.BanInputButCamera) && !simple.HasSimpleState(EBGUSimpleState.CantMove);
    }

    internal static CloudState ReadCloud()
    {
        if (Page(EnPageID.BattleMainCon) is not UIBattleMainCon hud ||
            !Visible(MountPanel?.GetValue(hud)) || Mount?.GetValue(hud) is not BI_RideMountCS icon ||
            !Visible(icon) || !Visible(MountRoot?.GetValue(icon)) || !BGUFuncLibMap.IsSupportMountRide(GSG.Context))
            return CloudState.Hidden;
        var actor = B1GSUIActorMgr.Get(GSG.Context);
        var battle = actor?.GetBattleData<DS_IBPC_BattleMainInfoData>(B1ActorTag.PlayerController);
        var cloud = actor?.GetBattleData<DS_IBUC_CloudMoveData>(B1ActorTag.CurPlayerActor);
        if (battle == null || cloud == null || !battle.GetCloudMoveInfo(out var info)) return CloudState.Unknown;
        if (cloud.IsCloudMoveEnabled) return info.IsDisabled ? CloudState.CannotLand : CloudState.CanLand;
        return info.IsDisabled ? CloudState.Blocked : CloudState.Ready;
    }

    internal void Suspend()
    {
        if (!_suspended) _state?.Suspend();
        _suspended = true;
    }

    public void Clear()
    {
        _state?.Clear();
        _state = null;
        _suspended = false;
    }

    public void Dispose()
    {
        _disposed = true;
        Clear();
    }
}
