using ResB1;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod.Features.Item;
using WkAccess.BM.Battle;
using WkAccess.BM.Features.Reward;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

// The upstream possession/HUD hooks provide the actual current pawn. Mark changes in
// event handlers and observe committed values only once on the next game-thread frame.
internal sealed class PlayerFeedback : IDisposable
{
    private readonly APawn _player;
    private readonly BUS_GSEventCollection _events;
    private readonly BUC_AttrContainer _container;
    private readonly HashSet<int> _applied = new();
    private bool _drank, _refilled, _focusChanged, _disposed;
    private int? _level;
    private PlayerMeter _last;

    private PlayerFeedback(APawn pawn, BUC_AttrContainer container, BUS_GSEventCollection events)
    {
        (_player, _container, _events) = (pawn, container, events);
        _last = Gourd();
        _level = BattleStatusReader.Focus(pawn);
    }

    public static PlayerFeedback Attach(APawn player, BUC_AttrContainer container, BUS_GSEventCollection events)
    {
        var feedback = new PlayerFeedback(player, container, events);
        try
        {
            container.BindOneValueChanged(feedback.OnAttribute);
            events.Evt_OnTriggerHuluEffectSuccess += feedback.OnDrink;
            events.Evt_OnPEConfigChange += feedback.OnFocus;
            events.Evt_TriggerItemEffectReal += feedback.OnEffect;
            events.Evt_UnitCastSkillBeforePlayMontage += feedback.OnCast;
            events.Evt_OnSkillEnd += feedback.OnEnd;
            return feedback;
        }
        catch { feedback.Dispose(); throw; }
    }

    public bool Matches(APawn pawn, BUC_AttrContainer container, BUS_GSEventCollection? events) =>
        !_disposed && ReferenceEquals(_player, pawn) && ReferenceEquals(_container, container) &&
        ReferenceEquals(_events, events);

    private void OnEffect(int id, OPReason reason)
    {
        if (!_disposed && !BM.SceneMonitor.LoadingLocked && id > 0 && reason is OPReason.ItemUse or OPReason.PlayerCostItem)
            _applied.Add(id);
    }

    public bool Pending => !_disposed && (_drank || _refilled || _focusChanged || _applied.Count > 0);
    public bool IsPendingUse(int id) => !_disposed && _applied.Contains(id);

    private void OnCast(int id)
    {
        if (!_disposed && id > 0) CombatFeedbackSession.AttackStarted(id);
    }
    private void OnEnd(int id) { if (!_disposed) CombatFeedbackSession.AttackEnded(id); }

    private void OnDrink() => _drank = !BM.SceneMonitor.LoadingLocked;
    private void OnFocus() => _focusChanged = !BM.SceneMonitor.LoadingLocked;
    private void OnAttribute(int id, float oldValue, float value)
    {
        if (BM.SceneMonitor.LoadingLocked) return;
        if (id == 186 && value > oldValue) _refilled = true;
        // GetCurPELevel 按第 191 项换算段数。数值变化只置脏，同一段内的变化不朗读。
        if (id == 191 && value != oldValue) OnFocus();
    }

    private PlayerMeter Gourd() => _container.FloatAttrs is { Count: > 186 } attrs
        ? new PlayerMeter(attrs[186], attrs[36]) : default;

    internal void DiscardPending()
    {
        _applied.Clear();
        _drank = _refilled = _focusChanged = false;
    }

    public void Deliver(bool active)
    {
        if (!Pending) return;
        try
        {
            if (BM.SceneMonitor.LoadingLocked || _player.IsDestroyed || _events.IsDestroyed || !ReferenceEquals(_player, WkUtils.GetControlledPawn()) ||
                !ReferenceEquals(_container, BGU_DataUtil.GetReadOnlyData<BUC_AttrContainer>(_player)) ||
                BGUFunctionLibraryCS.BGUIsUnitDead(_player)) return;
            var messages = new List<string>();
            if (_focusChanged)
            {
                var now = BattleStatusReader.Focus(_player);
                if (now is int level && _level != level) messages.Add(CombatText.Format("player.level", level));
                _level = now;
            }
            if (_drank || _refilled)
            {
                var current = Gourd();
                if (current.Valid && (_drank || (_last.Valid && _last.Limit == current.Limit &&
                    current.Value > _last.Value))) messages.Add(RewardRules.Gourd.Compose((int)current.Value));
                _last = current;
            }
            foreach (int id in _applied)
            {
                if (QuickItemResultReader.IsUsableConsumable(id) &&
                    QuickItemResultReader.TryReadRemaining(id, out int remaining) &&
                    QuickItemResultPolicy.UseText(QuickItemResultReader.ResolveItemName(id), remaining) is { } line)
                    messages.Add(line);
            }
            if (active && messages.Count != 0)
                A11yTolk.Speak(string.Join(CombatText.Labels["speech.fieldSeparator"], messages), interrupt: true);
        }
        catch (Exception error) { CombatText.Fault("player.receipts", error); }
        finally { DiscardPending(); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _applied.Clear();
        try { _container.UnBindOneValueChanged(OnAttribute); }
        catch (Exception error) { CombatText.Fault("player.unsubscribe", error); }
        if (_events.IsDestroyed) return;
        try { _events.Evt_OnTriggerHuluEffectSuccess -= OnDrink; }
        finally
        {
            try { _events.Evt_OnPEConfigChange -= OnFocus; }
            finally
            {
                try { _events.Evt_TriggerItemEffectReal -= OnEffect; }
                finally
                {
                    try { _events.Evt_UnitCastSkillBeforePlayMontage -= OnCast; }
                    finally { _events.Evt_OnSkillEnd -= OnEnd; }
                }
            }
        }
    }
}
