// AD659-06 学生5 专项的引擎/数据库/处理器替身。仅在测试进程内模拟；不加载游戏 DLL、不连接设备。
using System.Collections;
using BtlShare;
using UnrealEngine.Plugins.EnhancedInput;

namespace UnrealEngine.Runtime
{
    public struct FVector
    {
        public float X, Y, Z;
        public FVector(float x, float y, float z) { X = x; Y = y; Z = z; }
    }
}

namespace UnrealEngine.Plugins.EnhancedInput
{
    public enum EInputActionValueType { Boolean = 0, Axis1D = 1, Axis2D = 2, Axis3D = 3 }
}

namespace BtlShare
{
    public sealed class FUStEnhancedInputActionDesc
    {
        public int ID { get; set; }
        public string ActionName { get; set; } = "";
        public ETriggerEvent EnhancedTriggerEvent { get; set; }
        public int ResID { get; set; }
        public b1.EInputActionType InputActionType { get; set; }
    }
}

namespace b1
{
    public enum EInputActionType
    {
        None = 0,
        SwitchWeaponPoseHeavy = 101,
        SwitchWeaponPoseProp = 102,
        SwitchWeaponPosePoke = 103,
        ToggleCloudMove = 104,
        OtherAction = 199,
    }

    public enum EInputActionTriggerReason { EnhancedInput, Inject, FlushPressedInput, ConflictSingle }

    public enum EnhancedInputActionType { Battle, UI, Replay, GM }

    public sealed class UInputAction { public string Name { get; set; } = ""; }
    public sealed class BPS_PlayerInteractComp { }

    public sealed class FInputActionInstance
    {
        public string ActionName { get; set; } = "";
        public UInputAction InputAction { get; set; } = new();
        public bool IsTriggering { get; private set; }
        public ETriggerEvent LastTrigger { get; private set; }
        public FInputActionValue LastValue { get; private set; } = new();
        public int CallbackCalls { get; private set; }
        private Dictionary<ETriggerEvent, Dictionary<EnhancedInputActionType, Delegate>> TriggerCallbackDic { get; } = new();

        public void Bind(ETriggerEvent trigger, EnhancedInputActionType kind, Delegate callback)
        {
            if (!TriggerCallbackDic.TryGetValue(trigger, out var at)) TriggerCallbackDic[trigger] = at = new();
            at[kind] = callback;
        }

        public void Trigger(ETriggerEvent trigger, FInputActionValue value, EInputActionTriggerReason reason)
        {
            LastTrigger = trigger; LastValue = value;
            if (trigger == ETriggerEvent.Completed) IsTriggering = false;
            else if (trigger == ETriggerEvent.Started || trigger == ETriggerEvent.Triggered) IsTriggering = true;
            if (!TriggerCallbackDic.TryGetValue(trigger, out var at)) return;
            foreach (var callback in at.Values.ToArray())
            {
                CallbackCalls++;
                callback.DynamicInvoke(ActionName, trigger, value, reason);
            }
        }
    }

    public sealed class FInputActionProcessor
    {
        private Dictionary<string, FInputActionInstance> InputActionMap { get; } = new(StringComparer.Ordinal);
        public readonly List<(string Action, ETriggerEvent Trigger, FInputActionValue Value)> Injections = new();
        public readonly List<(string Action, ETriggerEvent Trigger)> CallbackReached = new();
        public bool DuplicateCallbackOnce;
        private bool _duplicated;

        // 与实机反编译一致：未注册也可能从缓存拿到资源，因此它不是注册证明。
        public UInputAction? TryGetInputAction(string actionName) => new UInputAction { Name = actionName };

        public void Register(string actionName, ETriggerEvent trigger, int descriptorId)
        {
            if (!InputActionMap.TryGetValue(actionName, out var instance))
                InputActionMap[actionName] = instance = new FInputActionInstance { ActionName = actionName, InputAction = new UInputAction { Name = actionName } };
            instance.Bind(trigger, EnhancedInputActionType.Battle, new Action<string, ETriggerEvent, FInputActionValue, EInputActionTriggerReason>(
                (name, evt, value, _) => BindingNativeProbeCallback(name, evt, value)));
        }

        private void BindingNativeProbeCallback(string actionName, ETriggerEvent trigger, FInputActionValue value)
        {
            CallbackReached.Add((actionName, trigger));
            NativeBridgeFixture.OnProcessorCallback(actionName, trigger, value);
        }

        public void InjectInputTriggerEvent(string actionName, ETriggerEvent trigger, FInputActionValue value)
        {
            Injections.Add((actionName, trigger, value));
            if (!InputActionMap.TryGetValue(actionName, out var instance)) return;
            instance.Trigger(trigger, value, EInputActionTriggerReason.Inject);
            if (DuplicateCallbackOnce && !_duplicated)
            {
                _duplicated = true;
                instance.Trigger(trigger, value, EInputActionTriggerReason.Inject);
            }
        }
    }

    public static class BGW_GameDB
    {
        private static Dictionary<int, FUStEnhancedInputActionDesc> _all = new();
        public static void Set(IEnumerable<FUStEnhancedInputActionDesc> rows)
        {
            _all = new Dictionary<int, FUStEnhancedInputActionDesc>();
            foreach (var row in rows) _all[row.ID] = row;
        }
        public static Dictionary<int, FUStEnhancedInputActionDesc> GetAllEnhancedInputActionDesc() => _all;
        public static FUStEnhancedInputActionDesc? GetDescByInputActionNameAndTriggerEvent(int ResID, string ActionName, ETriggerEvent TriggerEvent)
        {
            var byRes = _all.Values.Where(d => d.ResID == ResID).ToList();
            var toSearch = byRes.Count > 0 ? byRes : _all.Values.Where(d => d.ResID == 0).ToList();
            return toSearch.FirstOrDefault(d => d.ResID == (byRes.Count > 0 ? ResID : 0)
                && d.ActionName == ActionName && d.EnhancedTriggerEvent == TriggerEvent);
        }
    }
}

namespace WkAccess.BM.Battle
{
    public static class CombatGate { public static bool IsActive; }
}

namespace BtlShare
{
    public enum EBGUSimpleState { None = 0, CloudMove = 1 }
}

namespace b1
{
    public static partial class BGUFunctionLibraryCS
    {
        public static bool BGUHasUnitSimpleState(AActor p, BtlShare.EBGUSimpleState state)
            => state == BtlShare.EBGUSimpleState.CloudMove && WkAccess.A11yMod.Patches.NativeGame.CloudOn;
        public static bool BGUHasUnitSimpleState(object p, BtlShare.EBGUSimpleState state)
            => state == BtlShare.EBGUSimpleState.CloudMove && WkAccess.A11yMod.Patches.NativeGame.CloudOn;
    }
}

// 只做测试形态映射：生产者与消费者都走正式 BindingNative / Prefix。它把已注册处理器收到的回调交给
// 同签名原生模板替身，不把注入调用本身算成原生到达。
namespace WkAccess.A11yMod.Patches
{
    internal static partial class NativeGame
    {
        internal static b1.BUIAToggleCloudMove CloudInstance = new();
        internal static int CloudId = 1004;
        internal static bool CloudAllows = true, CloudCommitOnRequest = true, CloudOn;
        internal static int CloudRequests, CloudSuccessEvents;
        internal static readonly List<string> RawCloudEntries = new();
        internal static Action? OnTemplateEnter;

        internal static bool Cloud(b1.BUIAToggleCloudMove instance, int id, UnrealEngine.Plugins.EnhancedInput.ETriggerEvent trigger, ref b1.FInputActionValue value)
        {
            RawCloudEntries.Add($"cloud@id{id}/{trigger}");
            OnTemplateEnter?.Invoke();
            if (!CloudAllows) { LastReturn = false; return false; }
            CloudRequests++;
            Requests.Add("down→招云");
            if (CloudCommitOnRequest)
            {
                CloudOn = !CloudOn;
                CloudSuccessEvents++;
            }
            LastReturn = true;
            return true;
        }
    }
}

// 测试驱动的角色/注册观察台。由 Program 设置；生产 BindingNative 只读公开游戏 API。
internal static class NativeBridgeFixture
{
    internal static readonly List<string> Entered = new();
    internal static Func<string, ETriggerEvent, b1.FInputActionValue, bool>? OnProcessorCallbackOverride;
    internal static void OnProcessorCallback(string name, ETriggerEvent trigger, b1.FInputActionValue value)
    {
        if (OnProcessorCallbackOverride != null) { OnProcessorCallbackOverride(name, trigger, value); return; }
        var d = b1.BGW_GameDB.GetAllEnhancedInputActionDesc().Values.FirstOrDefault(x => x.ActionName == name && x.EnhancedTriggerEvent == trigger);
        if (d == null) return;
        Entered.Add(name + "/" + trigger);
        int dir = d.InputActionType switch
        {
            b1.EInputActionType.SwitchWeaponPoseHeavy => 0,
            b1.EInputActionType.SwitchWeaponPoseProp => 1,
            b1.EInputActionType.SwitchWeaponPosePoke => 2,
            _ => -1,
        };
        if (dir >= 0) NativeGameFactory.HitStance(dir, trigger, d.ID);
        else if (d.InputActionType == b1.EInputActionType.ToggleCloudMove)
        {
            var cloud = new b1.BUIAToggleCloudMove();
            var copy = value;
            NativeGameFactory.HitCloud(cloud, d.ID, trigger, ref copy);
        }
    }
}

internal static class NativeGameFactory
{
    internal static bool HitStance(int dir, ETriggerEvent trigger, int id)
    {
        var prefix = typeof(WkAccess.A11yMod.Patches.StanceGestureGate).GetMethod("Prefix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var instance = WkAccess.A11yMod.Patches.NativeGame.Instances[dir];
        var value = new b1.FInputActionValue(1f);
        object?[] args = { instance, id, trigger, value, false };
        bool allow = (bool)prefix.Invoke(null, args)!;
        value = (b1.FInputActionValue)args[3]!;
        return allow && instance.Invoke(id, trigger, ref value);
    }
    internal static bool HitCloud(b1.BUIAToggleCloudMove instance, int id, ETriggerEvent trigger, ref b1.FInputActionValue value)
    {
        var prefix = typeof(WkAccess.A11yMod.Patches.CloudMoveGate).GetMethod("Prefix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        object?[] args = { false };
        bool allow = (bool)prefix.Invoke(null, args)!;
        bool result = (bool)args[0]!;
        return allow && instance.Invoke(id, trigger, ref value);
    }
}
