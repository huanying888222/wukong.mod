using System;
using System.Collections.Generic;
using System.Linq;
using BtlShare;
using b1;
using UnrealEngine.Engine;

internal sealed class SpeechCall
{
    internal readonly string Text;
    internal readonly bool Interrupt;
    internal readonly bool BypassSuppress;
    internal readonly bool BypassBannerHold;

    internal SpeechCall(string text, bool interrupt, bool bypassSuppress, bool bypassBannerHold)
    {
        Text = text; Interrupt = interrupt; BypassSuppress = bypassSuppress; BypassBannerHold = bypassBannerHold;
    }
}

public abstract class EventSlotBase
{
    internal readonly string Name;
    internal int AddCalls, AddStored, RemoveCalls, RemoveSucceeded;
    internal bool FailAddBeforeStore, FailAddAfterStore, FailRemove;

    protected EventSlotBase(string name) { Name = name; }
    internal abstract int Effective { get; }
    internal abstract int ClearAllHandlers();
}

public sealed class EventSlot<T> : EventSlotBase where T : Delegate
{
    readonly List<T> _handlers = new();

    internal EventSlot(string name) : base(name) { }
    internal override int Effective => _handlers.Count;

    internal void Add(T handler)
    {
        AddCalls++;
        if (FailAddBeforeStore)
        {
            FailAddBeforeStore = false;
            throw new InvalidOperationException("harness: add failed before store: " + Name);
        }
        _handlers.Add(handler);
        AddStored++;
        if (FailAddAfterStore)
        {
            FailAddAfterStore = false;
            throw new InvalidOperationException("harness: add failed after store: " + Name);
        }
    }

    internal void Remove(T handler)
    {
        RemoveCalls++;
        bool removed = _handlers.Remove(handler);
        if (FailRemove)
        {
            FailRemove = false;
            throw new InvalidOperationException("harness: remove failed: " + Name);
        }
        if (removed) RemoveSucceeded++;
    }

    internal void Fire(Action<T> invoke)
    {
        foreach (var handler in _handlers.ToArray()) invoke(handler);
    }

    internal T[] Snapshot() => _handlers.ToArray();

    internal void InvokeSnapshot(T[] handlers, Action<T> invoke)
    {
        foreach (var handler in handlers) invoke(handler);
    }

    internal override int ClearAllHandlers()
    {
        int n = _handlers.Count;
        _handlers.Clear();
        return n;
    }
}

internal sealed class SlotInfo
{
    internal string Name = "";
    internal int AddCalls, AddStored, RemoveCalls, RemoveSucceeded, Effective;
}

internal sealed class Simulation
{
    internal static Simulation? Active;
    internal UObject World = new();
    internal BGW_EventCollection Scene = new();
    internal BPS_GSEventCollection Players = new();
    internal readonly List<APawn> Actors = new();
    internal readonly Dictionary<int, FUStBuffDesc> Rows = new();
    internal APawn? Controlled;
    internal readonly List<SpeechCall> Speech = new();
    internal readonly List<string> Logs = new();
    internal readonly List<string> Warnings = new();
    internal readonly List<string> Debugs = new();
    internal int RawRejectedRequests;

    internal Simulation()
    {
        TestCatalog.AddRows(this);
    }

    internal APawn AddActor()
    {
        var actor = new APawn();
        Actors.Add(actor);
        return actor;
    }

    internal APawn AddActorWithControl()
    {
        var actor = AddActor();
        Controlled = actor;
        return actor;
    }

    internal List<SlotInfo> SnapshotSlots()
    {
        var result = new List<SlotInfo>();
        void Add(string prefix, EventSlotBase slot) => result.Add(new SlotInfo
        {
            Name = prefix + slot.Name, AddCalls = slot.AddCalls, AddStored = slot.AddStored,
            RemoveCalls = slot.RemoveCalls, RemoveSucceeded = slot.RemoveSucceeded, Effective = slot.Effective
        });
        foreach (var slot in Scene.Slots()) Add("scene/", slot);
        Add("player/", Players.PawnChanging);
        Add("player/", Players.PawnChanged);
        for (int i = 0; i < Actors.Count; i++)
        {
            var events = Actors[i].Events;
            Add($"actor{i}/", events.AbnormalFinal);
            Add($"actor{i}/", events.AbnormalRemoved);
            Add($"actor{i}/", events.BuffAdded);
            Add($"actor{i}/", events.BuffRemoved);
            Add($"actor{i}/", events.Effect);
            Add($"actor{i}/", Actors[i].Buffs.BuffInstsDict.ClearSlot);
        }
        return result;
    }

    internal void SeedAbnormal(APawn actor, EAbnormalStateType type) => actor.Final.Add(type);

    internal void TriggerAbnormalFinal(APawn actor, EAbnormalStateType type, int buffId = 0)
    {
        actor.Final.Add(type);
        actor.Events.AbnormalFinal.Fire(h => h(type, buffId));
    }

    internal void RefreshAbnormal(APawn actor, EAbnormalStateType type, int buffId = 0)
    {
        actor.Events.AbnormalFinal.Fire(h => h(type, buffId));
    }

    internal void RemoveAbnormal(APawn actor, EAbnormalStateType type)
    {
        actor.Final.Remove(type);
        actor.Events.AbnormalRemoved.Fire(h => h(type));
    }

    internal void NotifyAbnormalRemovedOnly(APawn actor, EAbnormalStateType type)
    {
        actor.Events.AbnormalRemoved.Fire(h => h(type));
    }

    internal BuffInstData InsertBuff(APawn actor, int buffId, EBuffSourceType source = EBuffSourceType.SkillInsts,
        bool active = true, float delay = 0f, float duration = 30f, float? left = null, int layer = 1)
    {
        var inst = new BuffInstData
        {
            BuffID = buffId, bActive = active, DelayTime = delay, Duration = duration,
            LeftTime = left ?? duration, Layer = layer, BuffSourceType = source
        };
        actor.Buffs.Active[buffId] = inst;
        return inst;
    }

    internal void RaiseBuffAdded(APawn actor, int buffId, EBuffSourceType source = EBuffSourceType.SkillInsts, float duration = 30f)
    {
        actor.Events.BuffAdded.Fire(h => h(buffId, duration, source, actor));
    }

    internal bool AddBuff(APawn actor, int buffId, EBuffSourceType source = EBuffSourceType.SkillInsts,
        bool active = true, float delay = 0f, float duration = 30f, float? left = null)
    {
        if (actor.Buffs.Active.ContainsKey(buffId)) return false;
        InsertBuff(actor, buffId, source, active, delay, duration, left);
        RaiseBuffAdded(actor, buffId, source, duration);
        return true;
    }

    internal void RefreshBuff(APawn actor, int buffId, bool addLayer = false)
    {
        if (!actor.Buffs.Active.TryGetValue(buffId, out var inst)) return;
        if (addLayer) inst.Layer++;
        inst.LeftTime = inst.Duration;
    }

    internal void TickBuff(APawn actor, int buffId, float seconds)
    {
        if (actor.Buffs.Active.TryGetValue(buffId, out var inst)) inst.LeftTime -= seconds;
    }

    internal void RaiseBuffAddedOnly(APawn actor, int buffId, EBuffSourceType source = EBuffSourceType.SkillInsts,
        float duration = 30f)
    {
        RaiseBuffAdded(actor, buffId, source, duration);
    }

    internal bool RemoveBuff(APawn actor, int buffId, int layers = 1)
    {
        if (!actor.Buffs.Active.TryGetValue(buffId, out var inst)) return false;
        if (inst.Layer > layers)
        {
            inst.Layer -= layers;
            inst.LeftTime = inst.Duration;
            return false;
        }
        actor.Buffs.Active.Remove(buffId);
        actor.Events.BuffRemoved.Fire(h => h(buffId));
        return true;
    }

    internal void NotifyBuffRemovedOnly(APawn actor, int buffId)
    {
        actor.Events.BuffRemoved.Fire(h => h(buffId));
    }

    internal void RejectBuffRequest(int _)
    {
        RawRejectedRequests++;
    }

    internal void BeginLeaveMap(string map)
    {
        Scene.PreLoadMap.Fire(h => h(map));
    }

    internal void FireWorldReady()
    {
        Scene.PostLoadMapWithWorld.Fire(h => h());
    }

    internal void FirePostSeamless()
    {
        Scene.PostSeamlessTravel.Fire(h => h());
    }

    internal void FireOpenLevelFinished()
    {
        Scene.OpenLevelFinished.Fire(h => h());
    }

    internal void FireTeleportFinished()
    {
        Scene.TeleportFinished.Fire(h => h());
    }

    internal void FirePawnChanging(AActor oldPawn, AActor newPawn)
    {
        Players.PawnChanging.Fire(h => h(oldPawn, newPawn));
    }

    internal void FirePawnChanged(APawn pawn)
    {
        Players.PawnChanged.Fire(h => h(pawn));
    }
}

internal static class Sim
{
    internal static Simulation? Active
    {
        get => Simulation.Active;
        set => Simulation.Active = value;
    }
}

internal sealed class CaseFailure : Exception
{
    internal CaseFailure(string message) : base(message) { }
}

internal sealed class StepRecord
{
    internal string Label = "";
    internal List<string> Outputs = new();
    internal List<string> Expected = new();
}

internal sealed class CaseContext
{
    internal readonly Simulation Sim;
    internal readonly List<StepRecord> Steps = new();

    internal CaseContext(Simulation sim) { Sim = sim; }

    internal void Step(string label, Action action, params string[] expected)
    {
        var before = Sim.Speech.Count;
        string? error = null;
        try { action(); }
        catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; }
        var added = Sim.Speech.Skip(before).ToList();
        Steps.Add(new StepRecord
        {
            Label = label, Outputs = added.Select(x => x.Text).ToList(), Expected = expected.ToList()
        });
        if (error != null) throw new CaseFailure($"{label} 执行异常: {error}");
        var actual = added.Select(x => x.Text).ToArray();
        if (!actual.SequenceEqual(expected))
            throw new CaseFailure($"{label} 输出不符: 期望=[{string.Join("|", expected)}] 实际=[{string.Join("|", actual)}]");
        if (added.Any(x => !x.Interrupt || x.BypassSuppress || x.BypassBannerHold))
            throw new CaseFailure($"{label} 语音参数不符: 应为现有 A11yTolk 立即出口且不绕过静音/横幅闸");
    }

    internal void Silent(string label, Action action) => Step(label, action);

    internal void Check(bool condition, string message)
    {
        if (!condition) throw new CaseFailure(message);
    }
}
