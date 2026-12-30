using System;
using b1;
using B1UI;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;

namespace WkAccess.Exploration;

internal sealed partial class ShrineJourney
{
    // Retain the game-instance event source only. Pawn and controller instances can change in transit.
    private sealed class Hooks : IDisposable
    {
        private readonly ShrineJourney _owner;
        private readonly BGW_EventCollection _events;
        private readonly long _attempt;
        private bool _disposed;

        internal Hooks(ShrineJourney owner, BGW_EventCollection events, long attempt)
        {
            (_owner, _events, _attempt) = (owner, events, attempt);
            _events.Evt_TriggerPlayerTeleport += Requested;
            _events.Evt_BGW_PlayerTeleportToTriggered += Triggered;
            _events.Evt_BGW_PlayerTeleportToFinished += Finished;
            _events.Evt_ResetGameInstanceData += Reset;
        }

        internal bool Matches(BGW_EventCollection instance) => !_disposed && !_events.IsDestroyed &&
            ReferenceEquals(_events, instance);

        private void Observe(Action<ShrineJourneyState> read)
        {
            if (_disposed || _owner._disposed || _owner._state is not { } state || state.Attempt != _attempt) return;
            try
            {
                if (!FThreading.IsInGameThread()) return;
                read(state);
                if (state.Phase is ShrinePhase.Paused or ShrinePhase.Idle)
                {
                    _owner.StopPrompt();
                    _owner.Detach();
                }
            }
            catch (Exception error) { _owner._errors.Fault("shrine.event", error); _owner.Pause(); }
        }

        private void Requested(APlayerController player, ETeleportTypeV2 type, ValueType data, EPlayerTeleportReason reason)
        {
            Observe(state =>
            {
                // This callback can run after the game's own delegate has
                // started travelling. Never fetch a controller from a new world.
                bool local = global::WkAccess.Integration.Journey.WorldReady
                    ? player != null && !player.IsDestroyed &&
                      ReferenceEquals(player, UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context))
                    : global::WkAccess.Integration.Journey.OwnsController(player);
                int id = local && type == ETeleportTypeV2.RebirthPointTeleportOnly && reason == EPlayerTeleportReason.RebirthPoint &&
                    data is TeleportParam_RebirthPoint { FromSettingUI: false } param ? param.RebirthPointId : 0;
                state.Requested(_attempt, id);
            });
        }

        private void Triggered(ETeleportTypeV2 type) =>
            Observe(state => state.Triggered(_attempt, type == ETeleportTypeV2.RebirthPointTeleportOnly));

        private void Finished() => Observe(state => state.Finish(_attempt));

        private void Reset(EGameInstanceResetType reason) => Observe(_ => _owner.Cancel());

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_events.IsDestroyed) return;
            _events.Evt_TriggerPlayerTeleport -= Requested;
            _events.Evt_BGW_PlayerTeleportToTriggered -= Triggered;
            _events.Evt_BGW_PlayerTeleportToFinished -= Finished;
            _events.Evt_ResetGameInstanceData -= Reset;
        }
    }
}
