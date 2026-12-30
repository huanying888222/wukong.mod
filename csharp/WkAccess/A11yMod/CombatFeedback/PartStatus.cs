namespace WkAccess.A11yMod;

/// <summary>Explicit lock-point changes and independent attack-range feedback for a manual lock.</summary>
internal sealed class PartStatus : IDisposable
{
    internal WeakPointSession Selection { get; } = new();
    private readonly AttackRangeCue _cue = new();
    private APawn? _player;
    private BGUCharacterCS? _enemy;
    private int _form, _enemyForm;
    private string? _socket;
    internal static (APawn Player, BGUCharacterCS Enemy, UnitLockTargetInfo Target, string Socket)? Observe()
    {
        if (GSG.Context == null || GSG.Context.IsDestroyed || !GSG.IsPlayerReady()) return null;
        var controller = UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context);
        if (controller == null || controller.IsDestroyed || controller.GetControlledPawn() is not APawn pawn ||
            pawn.IsDestroyed || pawn.IsActorBeingDestroyed() || BGUFunctionLibraryCS.BGUIsUnitDead(pawn)) return null;
        var target = BGU_DataUtil.GetReadOnlyData<BUC_TargetInfoData>(pawn)?.GetTargetInfo();
        if (target == null || !target.IsValidManualTargetInfo() || target.LockTargetActor is not BGUCharacterCS enemy ||
            enemy.IsDestroyed || enemy.IsActorBeingDestroyed() || enemy.Hidden || ReferenceEquals(enemy, pawn) ||
            !ReferenceEquals(enemy.World, pawn.World) || !BGUFunctionLibraryCS.BGUIsEnemyTeam(pawn, enemy) ||
            BGUFunctionLibraryCS.BGUIsUnitDead(enemy)) return null;
        if (PartAim.Socket(target) is not { Length: > 0 } socket ||
            BGU_DataUtil.GetReadOnlyData<BUC_TargetInfoData>(enemy)?.DisabledLockSkeletonSocket?.Contains(socket) != false)
            return null;
        return (pawn, enemy, target, socket);
    }

    public bool Select(int step)
    {
        if (!FThreading.IsInGameThread() || step is not (-1 or 1)) return false;
        try
        {
            if (!Selection.Select(step))
                return false;
            Release();
            return true;
        }
        catch (Exception error) { CombatText.Fault("combat.switchPoint", error); Selection.Clear(); Release(); return false; }
    }

    private void Refresh()
    {
        if (Observe() is not { } state || !BGUFunctionLibraryCS.BGUIsUnitInBattle(state.Player))
        {
            if (_player != null) Release();
            return;
        }
        var (pawn, enemy, _, socket) = state;
        int form = BGU_DataUtil.GetActorResID(pawn), enemyForm = enemy.GetResID();
        if (!ReferenceEquals(_player, pawn) || !ReferenceEquals(_enemy, enemy) || _socket != socket ||
            _form != form || _enemyForm != enemyForm)
        {
            Release();
            (_player, _enemy, _socket, _form, _enemyForm) = (pawn, enemy, socket, form, enemyForm);
        }
        var range = PartRules.Attack(pawn);
        var marker = Selection.Marker(pawn, enemy, socket);
        double distance = double.NaN, height = double.NaN;
        if (marker != null)
        {
            if (marker.RequiresRepositioning)
            {
                _cue.Clear();
                return;
            }
            var origin = pawn.BGUGetActorLocation();
            distance = FVector.Dist(origin, marker.Location);
            height = marker.Location.Z - origin.Z;
        }
        else if (range.Skill > 0)
            (distance, height) = PartContacts.Measure(pawn, enemy, socket);
        if (_cue.Entered(marker?.Key ?? socket, range, distance, height))
            CombatFeedbackSession.PlayRange();
    }

    public void Tick()
    {
        try { Selection.Tick(CombatFeedbackSession.Automatic); }
        catch (Exception error) { CombatText.Fault("combat.pointTick", error); Selection.Clear(); }
        if (!CombatFeedbackSession.CheckingRange)
        {
            if (_enemy != null) Release();
            return;
        }
        try { Refresh(); }
        catch (Exception error) { CombatText.Fault("combat.attackRange", error); Release(); }
    }

    private void Release()
    {
        _player = null;
        _enemy = null;
        _socket = null;
        _cue.Clear();
    }

    public void Clear()
    {
        Selection.Clear();
        Release();
    }

    public void Dispose()
    {
        Release();
        Selection.Dispose();
    }
}
