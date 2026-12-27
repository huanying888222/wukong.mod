// 离线替身：只模拟引擎对象、原生事件/属性设备、读屏出口与 Harmony 挂点发现。
// 不包含生产算法；四个被链接的生产文件才是被测对象。
using System.Reflection;
using System.Runtime.CompilerServices;
using WkAccess.A11y.UE;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace UnrealEngine.Engine
{
    public class UObject { }

    public class UWorld : UObject { }

    public class AActor : UObject
    {
        public FVector Pos;
        public int Reads;
        public FVector GetActorLocation() { Reads++; return Pos; }
        public FRotator GetControlRotation() => default;
        public bool IsDestroyed { get; set; }
        public bool Dead { get; set; }
        public bool IsEnemy { get; set; } = true;
        public string EnemyName { get; set; } = "无名敌";
        public object? ReadOnlyData { get; set; }
        public Dictionary<Type, object> ReadOnlyByType { get; } = new();
        public bool ThrowOnRead { get; set; }
    }

    public class APawn : AActor { }
}

namespace b1
{
    using UnrealEngine.Engine;

    public enum ELockTargetWayType : byte { Auto, Manual, Skill, Combo, AimOffset, MoveTo }

    public class UnitLockTargetInfo
    {
        public AActor? LockTargetActor { get; set; }
        public ELockTargetWayType LockTargetWayType { get; set; } = ELockTargetWayType.Manual;
        public bool IsValidManualTargetInfo() => LockTargetActor != null && LockTargetWayType == ELockTargetWayType.Manual;
    }

    public class BGUCharacterCS : APawn { }

    public class BUC_TargetInfoData
    {
        Action<UnitLockTargetInfo, UnitLockTargetInfo>? _changed;
        public int SubscribeCalls { get; private set; }
        public int UnsubscribeCalls { get; private set; }
        public int EffectiveHandlers => _changed == null ? 0 : _changed.GetInvocationList().Length;
        public bool ThrowAfterSubscribe { get; set; }
        public bool ThrowBeforeUnsubscribe { get; set; }
        public UnitLockTargetInfo Current { get; private set; } = new UnitLockTargetInfo();
        public Action<UnitLockTargetInfo, UnitLockTargetInfo>[] SnapshotHandlers()
            => _changed == null ? Array.Empty<Action<UnitLockTargetInfo, UnitLockTargetInfo>>() : _changed.GetInvocationList().Cast<Action<UnitLockTargetInfo, UnitLockTargetInfo>>().ToArray();

        public event Action<UnitLockTargetInfo, UnitLockTargetInfo> OnTargetInfoChg
        {
            add
            {
                SubscribeCalls++;
                _changed += value;
                if (ThrowAfterSubscribe) throw new InvalidOperationException("stub-target-subscribe-after-add");
            }
            remove
            {
                UnsubscribeCalls++;
                if (ThrowBeforeUnsubscribe) throw new InvalidOperationException("stub-target-unsubscribe-before-remove");
                _changed -= value;
            }
        }

        // 对应 BUC_TargetInfoData.TargetInfo setter：先写入，再把旧/新对象交给所有监听者。
        public void SetTargetInfo(UnitLockTargetInfo info)
        {
            var old = Current;
            Current = info;
            _changed?.Invoke(old, info);
        }
    }

    public class BUC_AttrContainer
    {
        readonly Dictionary<EBGUAttrFloat, float> _values = new();
        Action<int, float, float>? _handlers;
        public string Label { get; set; } = "";
        public int BindCalls { get; private set; }
        public int UnbindCalls { get; private set; }
        public int GetValueCalls { get; private set; }
        public int EffectiveHandlers => _handlers == null ? 0 : _handlers.GetInvocationList().Length;
        public bool ThrowBeforeBind { get; set; }
        public bool ThrowAfterBind { get; set; }
        public bool ThrowBeforeUnbind { get; set; }
        public bool ThrowAfterUnbind { get; set; }
        public bool ThrowOnGetValue { get; set; }

        public void SetInitial(EBGUAttrFloat id, float value) => _values[id] = value;

        public float GetFloatValue(EBGUAttrFloat id)
        {
            GetValueCalls++;
            if (ThrowOnGetValue) throw new InvalidOperationException("stub-read-failed");
            return _values.TryGetValue(id, out float value) ? value : 0f;
        }

        // 对应 GSBindList<T>.this[int]：值已写入才发 OnSetIdxValue；相同值不回调。
        public void SetValue(EBGUAttrFloat id, float value)
        {
            if (_values.TryGetValue(id, out float old) && old.Equals(value)) return;
            _values[id] = value;
            _handlers?.Invoke((int)id, old, value);
        }

        public void BindOneValueChanged(Action<int, float, float> handler)
        {
            BindCalls++;
            if (ThrowBeforeBind) throw new InvalidOperationException("stub-bind-before-add");
            _handlers += handler;
            if (ThrowAfterBind) throw new InvalidOperationException("stub-bind-after-add");
        }

        public void UnBindOneValueChanged(Action<int, float, float> handler)
        {
            UnbindCalls++;
            if (ThrowBeforeUnbind) throw new InvalidOperationException("stub-unbind-before-remove");
            _handlers -= handler;
            if (ThrowAfterUnbind) throw new InvalidOperationException("stub-unbind-after-remove");
        }

        public Action<int, float, float>[] SnapshotHandlers()
            => _handlers == null ? Array.Empty<Action<int, float, float>>() : _handlers.GetInvocationList().Cast<Action<int, float, float>>().ToArray();

        public void ResetCounters() { BindCalls = UnbindCalls = GetValueCalls = 0; }
    }

    public static class BGU_DataUtil
    {
        public static T? GetReadOnlyData<T>(AActor actor) where T : class
        {
            if (actor == null) throw new ArgumentNullException(nameof(actor));
            if (actor.ThrowOnRead) throw new InvalidOperationException("stub-readonly-data-failed");
            if (actor.ReadOnlyByType.TryGetValue(typeof(T), out object? exact)) return exact as T;
            return actor.ReadOnlyData as T;
        }
    }

    public static class BGUFunctionLibraryCS
    {
        public static UnitLockTargetInfo BGUGetTargetInfo(AActor? unit)
        {
            if (unit == null) return new UnitLockTargetInfo();
            return BGU_DataUtil.GetReadOnlyData<BUC_TargetInfoData>(unit)?.Current ?? new UnitLockTargetInfo();
        }

        public static bool BGUIsUnitDead(AActor? unit)
            => unit == null || unit.IsDestroyed || unit.Dead;
    }

    public class BPS_GSEventCollection
    {
        EventDelDefine.Del_Param_APawn? _pawnChanged;
        public int SubscribeCalls { get; private set; }
        public int UnsubscribeCalls { get; private set; }
        public int EffectiveHandlers => _pawnChanged == null ? 0 : _pawnChanged.GetInvocationList().Length;
        public bool ThrowAfterSubscribe { get; set; }

        public event EventDelDefine.Del_Param_APawn Evt_BPS_OnControlledPawnChange
        {
            add
            {
                SubscribeCalls++;
                _pawnChanged += value;
                if (ThrowAfterSubscribe) throw new InvalidOperationException("stub-pawn-subscribe-after-add");
            }
            remove
            {
                UnsubscribeCalls++;
                _pawnChanged -= value;
            }
        }

        public void FirePawnChanged(APawn pawn) => _pawnChanged?.Invoke(pawn);
    }

    public static class BPS_EventCollectionCS
    {
        public static BPS_GSEventCollection? Current { get; set; }
        public static BPS_GSEventCollection? GetLocal(UWorld? world) => Current;
    }
}

namespace BtlShare
{
    public enum EBGUAttrFloat { None = 0, Hp = 100, HpMax = 101, Stamina = 104, Atk = 105 }
}

namespace b1.EventDelDefine
{
    using UnrealEngine.Engine;
    public delegate void Del_Param_APawn(APawn pawn);
}

namespace WkAccess.A11y
{
    public static class A11yLog
    {
        public static readonly List<string> Lines = new();
        public static void Info(string message) => Lines.Add("INFO " + message);
        public static void Warning(string message) => Lines.Add("WARN " + message);
    }

    public sealed class SpeechRecord
    {
        public string Text { get; set; } = "";
        public bool Interrupt { get; set; }
        public override string ToString() => Text + "|interrupt=" + Interrupt;
    }

    public static class A11yTolk
    {
        public static readonly List<SpeechRecord> Spoken = new();
        public static void Reset() => Spoken.Clear();
        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
            => Spoken.Add(new SpeechRecord { Text = text, Interrupt = interrupt });
    }
}

namespace WkAccess.A11y.UE
{
    public static class WkUtils
    {
        public static UWorld? World { get; set; }
        public static APawn? Pawn { get; set; }
        public static UWorld? GetWorld() => World;
        public static APawn? GetPlayerController() => Pawn;
        public static APawn? GetControlledPawn() => Pawn;
    }
}

namespace WkAccess.BM
{
    public static class GameState { public static bool IsInGame { get; set; } = true; }
}

namespace WkAccess.BM.UI
{
    public static class CgSpeaker { public static bool IsInCg { get; set; } }
}

namespace WkAccess.BM.Navigation
{
    public static class WorldEntityScanner
    {
        public static bool IsHostileAlive(AActor player, BGUCharacterCS unit)
            => player != null && unit != null && unit.IsEnemy && !unit.Dead && !unit.IsDestroyed && !ReferenceEquals(player, unit);
    }

    public static class EnemyTracker
    {
        public static string ResolveEnemyName(AActor actor) => actor.EnemyName;
    }
}

namespace b1
{
    // 仅让 Harmony 替身做挂点发现。方法体绝不执行游戏逻辑；离线回放由 Harness 显式调用真实 Prefix/Postfix。
    internal sealed class BUIACameraLock
    {
        private bool OnTriggerInputAction() => true;
    }

    internal sealed class BUIAAxisCameraLockSwitchTarget
    {
        private bool OnTriggerInputAction() => true;
    }
}

namespace HarmonyLib
{
    public class HarmonyMethod
    {
        public MethodInfo? Method { get; }
        public HarmonyMethod(MethodInfo? method) { Method = method; }
    }

    public class Harmony
    {
        public readonly List<string> Patched = new();
        public Harmony(string id) { }
        public void Patch(MethodBase? original, HarmonyMethod? prefix = null, HarmonyMethod? postfix = null, HarmonyMethod? transpiler = null, HarmonyMethod? finalizer = null)
        {
            if (original == null) throw new ArgumentNullException(nameof(original));
            Patched.Add(original.DeclaringType?.Name + "." + original.Name);
        }
    }

    public static class AccessTools
    {
        public static Type? TypeByName(string name) => typeof(AccessTools).Assembly.GetType(name) ?? Type.GetType(name);
        public static MethodInfo? Method(Type type, string name)
            => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).FirstOrDefault(m => m.Name == name);
    }
}
