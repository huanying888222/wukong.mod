using System;
using System.Collections.Generic;
using BtlShare;

namespace UnrealEngine.Engine
{
    public class UObject { }
}

namespace b1
{
    using UnrealEngine.Engine;

    public enum EAbnormalStateType : byte
    {
        None, Abnormal_Freeze, Abnormal_Burn, Abnormal_Poison, Abnormal_Thunder, Abnormal_Yin, Abnormal_Yang, EnumMax
    }

    public enum EBuffSourceType : byte
    {
        Default, SkillInsts, MFOverlapEvent, EnvironmentSurfaceEffect, AbnormalState, PlayerItem, Talent, Armor, EquipFabao, Birth, AutoTest, GM
    }

    public class AActor : UObject
    {
        public bool IsDestroyed;
        public bool DataMissing;
        public BUS_GSEventCollection Events = new();
        public readonly BUC_BuffData Buffs = new();
        public readonly HashSet<EAbnormalStateType> Final = new();
    }

    public class APawn : AActor { }

    public sealed class BuffInstData
    {
        public int BuffID;
        public bool bActive;
        public float DelayTime;
        public float Duration;
        public float LeftTime;
        public int Layer;
        public EBuffSourceType BuffSourceType;
    }

    public struct FEffectInstReq { }
    public delegate void BuffEffect(int id, AActor target, int index, in FEffectInstReq request, bool periodical);
    public sealed class BindDictInt_BuffInstData
    {
        internal readonly EventSlot<Action> ClearSlot = new("OnClear");
        public event Action OnClear { add => ClearSlot.Add(value); remove => ClearSlot.Remove(value); }
    }

    public sealed class BUC_BuffData
    {
        public readonly BindDictInt_BuffInstData BuffInstsDict = new();
        public void Clear() { BuffInstsDict.ClearSlot.Fire(h => h()); Active.Clear(); }
        public readonly Dictionary<int, BuffInstData> Active = new();

        public bool GetBuffInstData(int buffId, out BuffInstData data)
        {
            if (Active.TryGetValue(buffId, out var found)) { data = found; return true; }
            data = null!;
            return false;
        }

        public List<BuffInstData> GetAllBuffInstData() => new List<BuffInstData>(Active.Values);
        public bool HasBuff(int buffId) => Active.TryGetValue(buffId, out var inst) && inst.bActive;
    }

    public delegate void Del_OnTrigerAbnormalFinalEffect(EAbnormalStateType type, int buffId);
    public delegate void Del_AbnormalRemoved(EAbnormalStateType type);
    public delegate void Del_BuffInstsDictOnAdd(int buffId, float duration, EBuffSourceType source, AActor caster);
    public delegate void Del_BuffInstsDictOnRemove(int buffId);

    public sealed class BUS_GSEventCollection
    {
        public readonly EventSlot<BuffEffect> Effect = new("Evt_TriggerSkillEffectByBuff");
        public event BuffEffect Evt_TriggerSkillEffectByBuff { add => Effect.Add(value); remove => Effect.Remove(value); }
        public void Apply(int id, AActor target, int index = 0, bool recurring = false)
        {
            Effect.Fire(h => h(id, target, index, default, recurring));
        }
        public readonly EventSlot<Del_OnTrigerAbnormalFinalEffect> AbnormalFinal =
            new("Evt_OnTrigerAbnormalFinalEffect");
        public readonly EventSlot<Del_AbnormalRemoved> AbnormalRemoved =
            new("Evt_AbnormalRemoved");
        public readonly EventSlot<Del_BuffInstsDictOnAdd> BuffAdded =
            new("Evt_BuffInstsDictOnAdd");
        public readonly EventSlot<Del_BuffInstsDictOnRemove> BuffRemoved =
            new("Evt_BuffInstsDictOnRemove");

        public event Del_OnTrigerAbnormalFinalEffect? Evt_OnTrigerAbnormalFinalEffect
        {
            add => AbnormalFinal.Add(value!);
            remove => AbnormalFinal.Remove(value!);
        }

        public event Del_AbnormalRemoved? Evt_AbnormalRemoved
        {
            add => AbnormalRemoved.Add(value!);
            remove => AbnormalRemoved.Remove(value!);
        }

        public event Del_BuffInstsDictOnAdd? Evt_BuffInstsDictOnAdd
        {
            add => BuffAdded.Add(value!);
            remove => BuffAdded.Remove(value!);
        }

        public event Del_BuffInstsDictOnRemove? Evt_BuffInstsDictOnRemove
        {
            add => BuffRemoved.Add(value!);
            remove => BuffRemoved.Remove(value!);
        }
    }

    public sealed class BGW_EventCollection
    {
        public readonly EventSlot<Action<string>> PreLoadMap = new("Evt_PreLoadMap");
        public readonly EventSlot<Action<string>> SeamlessTravelStart = new("Evt_OnSeamlessTravelStart");
        public readonly EventSlot<Action> LeavingMap = new("Evt_leavingMap");
        public readonly EventSlot<Action<int>> NextChapterTravelBegin = new("Evt_NextChapterTravelBegin");
        public readonly EventSlot<Action> ClearAllGameData = new("Evt_ClearAllGameData");
        public readonly EventSlot<Action> PlayerControllerEndPlay = new("Evt_PlayerControllerEndPlay");
        public readonly EventSlot<Action> PostLoadMapWithWorld = new("Evt_PostLoadMapWithWorld");
        public readonly EventSlot<Action> PostSeamlessTravel = new("Evt_PostSeamlessTravel");
        public readonly EventSlot<Action> OpenLevelFinished = new("Evt_OpenLevelFinished");
        public readonly EventSlot<Action> TeleportFinished = new("Evt_OnTeleportFinished");
        public readonly EventSlot<Action> PlayerPostLogin = new("Evt_OnPlayerPostLogin");
        public readonly EventSlot<Action> PlayerDelayBeginPlayFinished = new("Evt_PlayerDelayBeginPlayFinished");

        public event Action<string>? Evt_PreLoadMap { add => PreLoadMap.Add(value!); remove => PreLoadMap.Remove(value!); }
        public event Action<string>? Evt_OnSeamlessTravelStart { add => SeamlessTravelStart.Add(value!); remove => SeamlessTravelStart.Remove(value!); }
        public event Action? Evt_leavingMap { add => LeavingMap.Add(value!); remove => LeavingMap.Remove(value!); }
        public event Action<int>? Evt_NextChapterTravelBegin { add => NextChapterTravelBegin.Add(value!); remove => NextChapterTravelBegin.Remove(value!); }
        public event Action? Evt_ClearAllGameData { add => ClearAllGameData.Add(value!); remove => ClearAllGameData.Remove(value!); }
        public event Action? Evt_PlayerControllerEndPlay { add => PlayerControllerEndPlay.Add(value!); remove => PlayerControllerEndPlay.Remove(value!); }
        public event Action? Evt_PostLoadMapWithWorld { add => PostLoadMapWithWorld.Add(value!); remove => PostLoadMapWithWorld.Remove(value!); }
        public event Action? Evt_PostSeamlessTravel { add => PostSeamlessTravel.Add(value!); remove => PostSeamlessTravel.Remove(value!); }
        public event Action? Evt_OpenLevelFinished { add => OpenLevelFinished.Add(value!); remove => OpenLevelFinished.Remove(value!); }
        public event Action? Evt_OnTeleportFinished { add => TeleportFinished.Add(value!); remove => TeleportFinished.Remove(value!); }
        public event Action? Evt_OnPlayerPostLogin { add => PlayerPostLogin.Add(value!); remove => PlayerPostLogin.Remove(value!); }
        public event Action? Evt_PlayerDelayBeginPlayFinished { add => PlayerDelayBeginPlayFinished.Add(value!); remove => PlayerDelayBeginPlayFinished.Remove(value!); }

        public static BGW_EventCollection? Get(UObject world) => Sim.Active?.Scene;

        public IEnumerable<EventSlotBase> Slots()
        {
            yield return PreLoadMap; yield return SeamlessTravelStart; yield return LeavingMap;
            yield return NextChapterTravelBegin; yield return ClearAllGameData; yield return PlayerControllerEndPlay;
            yield return PostLoadMapWithWorld; yield return PostSeamlessTravel; yield return OpenLevelFinished;
            yield return TeleportFinished; yield return PlayerPostLogin; yield return PlayerDelayBeginPlayFinished;
        }
    }

    public sealed class BPS_GSEventCollection
    {
        public readonly EventSlot<Action<AActor, AActor>> PawnChanging = new("Evt_OnControlledPawnChange_Local");
        public readonly EventSlot<Action<APawn>> PawnChanged = new("Evt_BPS_OnControlledPawnChange");

        public event Action<AActor, AActor>? Evt_OnControlledPawnChange_Local
        {
            add => PawnChanging.Add(value!);
            remove => PawnChanging.Remove(value!);
        }

        public event Action<APawn>? Evt_BPS_OnControlledPawnChange
        {
            add => PawnChanged.Add(value!);
            remove => PawnChanged.Remove(value!);
        }
    }

    public static class BPS_EventCollectionCS
    {
        public static BPS_GSEventCollection? GetLocal(UObject world) => Sim.Active?.Players;
    }

    public static class BUS_EventCollectionCS
    {
        public static BUS_GSEventCollection? Get(AActor actor) => actor?.Events;
    }

    public static class BGUFuncLib_AbnormalState
    {
        public static bool IsInFinalAbnormalState(AActor actor, EAbnormalStateType type) =>
            actor != null && actor.Final.Contains(type);
    }

    public static class BGU_DataUtil
    {
        public static T? GetReadOnlyData<T>(AActor actor) where T : class => actor.DataMissing ? null : actor.Buffs as T;
    }

    public static class GameDBRuntime
    {
        public static FUStBuffDesc? GetFUStBuffDesc(int buffId)
        {
            var db = Sim.Active?.Rows;
            return db != null && db.TryGetValue(buffId, out var row) ? row : null;
        }
    }
}

namespace BtlShare
{
    public enum EBuffEffectTriggerType { None, Generation, Time, LayerMax, Remove }
    public enum EBuffAndSkillEffectCategory : byte { Neutral, Positive, Negative }
    public enum EBuffAndSkillEffectType : byte { AddAttr = 2, SetSimpleState = 7 }
    public enum EBGUAttrFloat : byte { HpMaxMul = 51, AtkMul = 53, StaminaMaxMul = 58 }
    public enum EBGUSimpleState : byte { IgnoreUnitTransSkill = 107 }

    public sealed class FUStBuffEffectAttr
    {
        public EBuffEffectTriggerType EffectTrigger = EBuffEffectTriggerType.Generation;
        public EBuffAndSkillEffectType EffectType;
        public readonly List<int> EffectParams = new();
        public readonly List<float> EffectParamsFloat = new();
    }

    public sealed class FUStBuffDesc
    {
        public int ID;
        public string BuffTips = "";
        public EBuffAndSkillEffectCategory BuffCategory;
        public readonly List<FUStBuffEffectAttr> BuffEffects = new();
    }
}
