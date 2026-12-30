using System;
using System.Collections.Generic;
using System.Reflection;
using b1;
using b1.EventDelDefine;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Runtime;

namespace WkAccess.Exploration;

/// <summary>Per-instance descriptor copies. Never edit the shared game table.</summary>
internal sealed class InteractionAngleControl
{
    private static readonly PropertyInfo? Descriptor = typeof(BUC_InteractData).GetProperty("InteractiveUnitCommDesc");
    private static readonly MethodInfo? Clone = Descriptor?.PropertyType.GetMethod("Clone", Type.EmptyTypes);
    private static readonly PropertyInfo? Angle = Descriptor?.PropertyType.GetProperty("InteractAngle");
    private static readonly PropertyInfo? Orientation = Descriptor?.PropertyType.GetProperty("IgnorePlayerOrientation");
    private readonly Dictionary<AActor, InteractionAngleLease<object>> _slots = new();
    private readonly HashSet<AActor> _near = new();
    private readonly RuntimeDiagnostics _errors;
    private BUS_GSEventCollection? _events;
    private Del_EnterInteractActiveArea? _enter, _leave;
    private bool _enabled;
    private long _next;
    public InteractionAngleControl(RuntimeDiagnostics errors) => _errors = errors;

    // The second parameter is EInteractType, defined only in the embedded GSE.ProtobufDB assembly.
    private Del_EnterInteractActiveArea Listener(string name)
    {
        var signature = typeof(Del_EnterInteractActiveArea).GetMethod("Invoke")!;
        var method = GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (Del_EnterInteractActiveArea)method.MakeGenericMethod(signature.GetParameters()[1].ParameterType)
            .CreateDelegate(typeof(Del_EnterInteractActiveArea), this);
    }

    private void Enter<T>(AActor actor, T type)
    {
        if (!global::WkAccess.Integration.Journey.WorldReady || !FThreading.IsInGameThread() ||
            actor == null || actor.IsDestroyed) return;
        _near.Add(actor);
        if (_enabled) Apply(actor);
    }

    private void Leave<T>(AActor actor, T type)
    {
        if (!global::WkAccess.Integration.Journey.WorldReady || !FThreading.IsInGameThread() ||
            ReferenceEquals(actor, null)) return;
        _near.Remove(actor);
        Restore(actor);
    }

    private void Apply(AActor actor)
    {
        try
        {
            if (_slots.ContainsKey(actor) || actor.IsDestroyed || Descriptor == null ||
                Angle == null || Orientation == null || Clone == null) return;
            var data = BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor);
            if (data == null || !data.bInActiveArea || Descriptor.GetValue(data) is not object original ||
                WorldTargetReaderData.Value(original, "InteractType")?.ToString() is null or "None" or "NotForPlayer" or "EnumMax" ||
                Angle.GetValue(original) is not float originalAngle || !(originalAngle >= 0 && originalAngle <= 360)) return;
            _slots.Add(actor, new InteractionAngleLease<object>(() => Descriptor.GetValue(data),
                value => Descriptor.SetValue(data, value), value => Clone.Invoke(value, null),
                (copy, degrees) =>
                {
                    Angle.SetValue(copy, degrees);
                    Orientation.SetValue(copy, Enum.Parse(Orientation.PropertyType, "Yes"));
                }));
        }
        catch (Exception error) { _errors.Fault("interaction.angle", error); }
    }

    private void Restore(AActor actor)
    {
        if (!_slots.TryGetValue(actor, out var slot)) return;
        try
        {
            slot.Dispose();
            _slots.Remove(actor);
        }
        catch (Exception error) { _errors.Fault("interaction.restore", error); }
    }

    public void Tick(APawn pawn, long now, bool enabled)
    {
        if (_events == null && BUS_EventCollectionCS.Get(pawn) is { } events)
        {
            _enter = Listener(nameof(Enter));
            _leave = Listener(nameof(Leave));
            _events = events;
            events.Evt_EnterActiveArea += _enter;
            events.Evt_LeaveActiveArea += _leave;
        }
        if (_enabled == enabled && now < _next) return;
        _next = now + 500;
        _enabled = enabled;
        if (_near.Count == 0) return;
        foreach (var actor in new List<AActor>(_near))
        {
            if (actor.IsDestroyed || BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor)?.bInActiveArea != true)
                Leave(actor, 0);
            else if (enabled) Apply(actor);
            else Restore(actor);
        }
    }

    public void Clear()
    {
        if (_events != null)
        {
            if (_enter != null) _events.Evt_EnterActiveArea -= _enter;
            if (_leave != null) _events.Evt_LeaveActiveArea -= _leave;
            _events = null;
        }
        foreach (var actor in new List<AActor>(_slots.Keys)) Restore(actor);
        _near.Clear();
        _next = 0;
    }
}
