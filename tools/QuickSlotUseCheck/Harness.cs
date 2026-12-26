using System;
using System.Collections.Generic;
using System.Linq;
using b1;
using b1.GSSvc;
using b1.Plugins.GSInput;
using CsB1;
using ResB1;
using UnrealEngine.Engine;
using UnrealEngine.InputCore;
using UnrealEngine.Plugins.EnhancedInput;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Patches;
using WkAccess.BM;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace QuickSlotUseCheck;

internal sealed class CheckFailed : Exception
{
    internal CheckFailed(string message) : base(message) { }
}

internal static class Check
{
    internal static void True(bool condition, string message)
    {
        if (!condition) throw new CheckFailed(message);
    }

    internal static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new CheckFailed(what + "：期望=" + Format(expected) + " 实际=" + Format(actual));
    }

    internal static void Spoken(params string[] expected)
    {
        var actual = A11yTolk.Spoken.Select(x => x.Text).ToArray();
        if (!expected.SequenceEqual(actual))
            throw new CheckFailed("播报序列不符：期望=[" + string.Join(" | ", expected) + "] 实际=[" + string.Join(" | ", actual) + "]");
    }

    static string Format<T>(T value) => value == null ? "<null>" : value.ToString() ?? "";
}

internal sealed class CaseDef
{
    internal readonly string Id;
    internal readonly string Title;
    internal readonly Action Body;
    internal CaseDef(string id, string title, Action body) { Id = id; Title = title; Body = body; }
}

internal static class Registry
{
    static readonly List<CaseDef> Cases = new();
    internal static void Add(string id, string title, Action body) => Cases.Add(new CaseDef(id, title, body));
    internal static IReadOnlyList<CaseDef> All => Cases;
}

internal static class FakeInputRuntime
{
    internal static Fixture? Current;
    internal static void OnActionBody(FInputActionInstance instance, ETriggerEvent trigger, EInputActionTriggerReason reason)
        => Current?.OnActionBody(instance.ActionName, trigger, reason);
}

/// <summary>
/// 一项测试一个独立替身世界。正式 QuickSlotAction / QuickSlotUsePatch / QuickItemResultReader /
/// QuickItemResultPatch / QuickItemResultPolicy 均直接链接，Harmony 真挂到输入替身和原生背包替身。
/// 设备、时间、角色、槽位、背包、读屏只是可控外部替身；没有假造生产成功路径。
/// </summary>
internal sealed partial class Fixture : IDisposable
{
    internal readonly string CaseId;
    internal readonly Harmony Harmony;
    internal FakeGamePlayer Player;
    internal FakeBagHelper Bag;
    internal UWorld World;
    internal APawn ControlledPawn;
    internal APlayerState State;
    internal readonly FInputActionProcessor Processor;
    internal readonly FInputSettingTracker Tracker;
    internal readonly BUS_PlayerInputActionComp Native;
    internal readonly List<(string Action, ETriggerEvent Trigger, EInputActionTriggerReason Reason)> BodyReached = new();
    internal readonly HashSet<ETriggerEvent> DispatchOn = new();
    internal readonly Dictionary<string, FKey> Bindings = new(StringComparer.Ordinal);
    readonly Dictionary<string, FKey> _pressed = new(StringComparer.Ordinal);
    readonly HashSet<FKey> _down = new();
    readonly Dictionary<int, BagItemBlind> _blinds = new();
    internal int SelectedSlot;
    internal bool RejectNative;
    internal Action<Fixture, ETriggerEvent>? OnPhase;
    internal ETriggerEvent? ThrowBeforeCastAt;
    internal ETriggerEvent? ThrowAfterCastAt;
    internal int? ForceItem;
    internal int? ForcePosition;
    bool _disposed;

    internal Fixture(string caseId, bool applySlots = true, bool applyResults = true, bool mirrorPipeline = false)
    {
        CaseId = caseId;
        FakeInputRuntime.Current = this;
        QuickSlotAction.SetPressedBindingProbe(null);
        QuickItemResultPatch.Stop();
        QuickSlotAction.Stop();
        A11yLog.Reset();
        A11yTolk.Reset();
        GameDBRuntime.Reset();
        GameDBRuntime.SetName(201, "回生丹");
        GameDBRuntime.SetName(202, "保命丹");
        GameDBRuntime.SetName(203, "朝元膏");
        GameDBRuntime.SetName(204, "避凶药");
        GameState.Reset();
        GameWindow.Foreground = true;
        KeyCapture.Active = false;
        MenuGate.Off = false;
        EnvironmentScanSpeaker.InputPageBlocked = false;
        NavMenu.CurrentMode = NavMenu.Mode.Idle;
        BGW_EnhancedInputMgrV2.Instance = new BGW_EnhancedInputMgrV2();
        BGW_EnhancedInputMgrV2.Device = EGSInputType.KeyboardMouse;
        Processor = BGW_EnhancedInputMgrV2.Instance.InputActionProcessor;
        Tracker = BGW_EnhancedInputMgrV2.Instance.InputSettingTracker;
        Native = Processor.Player;
        Processor.Actions.Add("IA_B1UseItem"); // 游戏“用当前选中格”的独立动作，用于原生回归/故障回放。
        foreach (int slot in new[] { 0, 1, 2, 3 }) Processor.Actions.Add("IA_B1UseItem_" + (slot + 1));
        DispatchOn.Add(ETriggerEvent.Started);
        DispatchOn.Add(ETriggerEvent.Triggered);
        DispatchOn.Add(ETriggerEvent.Completed);
        World = new UWorld();
        ControlledPawn = new APawn();
        State = new APlayerState { Pawn = ControlledPawn };
        Player = new FakeGamePlayer();
        Bag = Player.BagHelper;
        GSG.GamePlayer = Player;
        GSG.Context = new object();
        WkAccess.A11y.UE.WkUtils.World = World;
        WkAccess.A11y.UE.WkUtils.Controlled = ControlledPawn;
        Harmony = new Harmony("QuickSlotUseCheck." + caseId + "." + Guid.NewGuid().ToString("N"));
        if (applyResults) QuickItemResultPatch.Apply(Harmony);
        if (applySlots) QuickSlotUsePatch.Apply(Harmony);
        if (!mirrorPipeline) QuickSlotAction.SetPressedBindingProbe(ProbPressedKey);
        else
        {
#if MIRROR_ADAPTER
            StartMirrorPipeline();
#else
            throw new InvalidOperationException("此构建未链接镜像接线；只能对 _work/wired 以 MirrorAdapter=true 构建。");
#endif
        }
    }

    FKey? ProbPressedKey(string actionId)
        => _pressed.TryGetValue(actionId, out var key) ? key : (FKey?)null;

    internal string Name(int itemId) => GameDBRuntime.GetItemDesc(itemId)?.Name?.Trim() ?? "";

    internal void SetCount(int itemId, int count) => Bag.Counts[itemId] = count;
    internal int Count(int itemId) => Bag.Counts.TryGetValue(itemId, out int n) ? n : 0;

    internal void SetSlot(int position, int itemId, bool allowDuplicate = false)
    {
        var slots = Player.Actor.Wear.ShortcutsList.ValueList;
        if (!allowDuplicate)
        {
            foreach (var slot in slots)
            {
                if (slot.Position == position) { slot.ItemId = itemId; return; }
            }
        }
        slots.Add(new ShortcutSlot { Position = position, ItemId = itemId });
    }

    internal void RemoveSlot(int position)
        => Player.Actor.Wear.ShortcutsList.ValueList.RemoveAll(x => x.Position == position);

    internal int Slot(int position)
    {
        foreach (var slot in Player.Actor.Wear.ShortcutsList.ValueList)
            if (slot.Position == position) return slot.ItemId;
        return 0;
    }

    internal void StandardLoad()
    {
        SelectedSlot = 1;
        RemoveAllSlots();
        SetSlot(0, 201); SetSlot(1, 202); SetSlot(2, 203); SetSlot(3, 204);
        Bag.Counts.Clear();
        SetCount(201, 5); SetCount(202, 4); SetCount(203, 3); SetCount(204, 6);
    }

    void RemoveAllSlots() => Player.Actor.Wear.ShortcutsList.ValueList.Clear();

    internal BagItemBlind Blind(int itemId)
    {
        if (!_blinds.TryGetValue(itemId, out var blind))
        {
            blind = new BagItemBlind(State, itemId);
            _blinds[itemId] = blind;
        }
        return blind;
    }

    internal BagItemBlind Observe(int itemId, int before, int after, ChangeReason? reason = null, bool mutate = true)
    {
        if (mutate) SetCount(itemId, after);
        var blind = Blind(itemId);
        blind.OnItemChange(reason ?? ChangeReason.Server(OPReason.ItemUse), before, after);
        return blind;
    }

    internal void CommitUse(int itemId, int before, int after)
        => Observe(itemId, before, after);

    internal void SwitchPlayer(bool keepSlots, bool copyBag)
    {
        var nextWorld = new UWorld();
        var nextPawn = new APawn();
        var nextState = new APlayerState { Pawn = nextPawn };
        var nextPlayer = new FakeGamePlayer();
        if (keepSlots)
        {
            foreach (var s in Player.Actor.Wear.ShortcutsList.ValueList)
                nextPlayer.Actor.Wear.ShortcutsList.ValueList.Add(new ShortcutSlot { Position = s.Position, ItemId = s.ItemId });
        }
        if (copyBag)
        {
            foreach (var pair in Bag.Counts) nextPlayer.BagHelper.Counts[pair.Key] = pair.Value;
        }
        Player = nextPlayer;
        Bag = nextPlayer.BagHelper;
        State = nextState;
        ControlledPawn = nextPawn;
        World = nextWorld;
        _blinds.Clear();
        GSG.GamePlayer = nextPlayer;
        WkAccess.A11y.UE.WkUtils.World = nextWorld;
        WkAccess.A11y.UE.WkUtils.Controlled = nextPawn;
        GameState.CurrentLevelId++;
    }

    internal void Bind(string actionId, FKey key) => Bindings[actionId] = key;

    internal void Rebind(string actionId, FKey key)
    {
        ReleaseAction(actionId);
        Bindings[actionId] = key;
    }

    internal void Unbind(string actionId)
    {
        ReleaseAction(actionId);
        Bindings.Remove(actionId);
    }

    internal void ReleaseAll()
    {
        _pressed.Clear();
        _down.Clear();
    }

    internal void ReleaseAction(string actionId)
    {
        if (!Bindings.TryGetValue(actionId, out var key)) { _pressed.Remove(actionId); return; }
        _pressed.Remove(actionId);
        _down.Remove(key);
    }

    internal void ReleaseKey(FKey key)
    {
        _down.Remove(key);
        foreach (var id in _pressed.Where(p => p.Value.Equals(key)).Select(p => p.Key).ToArray()) _pressed.Remove(id);
    }

    /// <summary>仅替身绑定层：真实按下沿才调用统一动作；自动重复返回 false 且不调用。</summary>
    internal bool PressKey(FKey key)
    {
        if (_down.Contains(key)) return false;
        _down.Add(key);
        string? action = Bindings.Where(p => p.Value.Equals(key)).Select(p => p.Key).FirstOrDefault();
        if (action == null) return false;
        _pressed[action] = key;
        return QuickSlotAction.TryUse(action);
    }

    internal bool PressAction(string actionId)
    {
        if (!Bindings.TryGetValue(actionId, out var key)) return false;
        return PressKey(key);
    }

    internal void NativeMap(string action, string mappable, FKey key)
    {
        Tracker.MappableCustomizedKeyConfigs[new FName(mappable)] = new FCustomizedKeyConfig { ActionName = action };
        Tracker.KeyboardSetting.Keys[new FName(mappable)] = key;
    }

    internal void NativeClearCurrent(string mappable) => Tracker.KeyboardSetting.Keys[new FName(mappable)] = default;
    internal void NativeRemoveConfig(string mappable) => Tracker.MappableCustomizedKeyConfigs.Remove(new FName(mappable));
    internal void NativeFallbackMap(string action, FKey key)
        => Tracker.Mappings.Add(new FActionKeyMapping { Key = key, InputAction = new InputActionRef(action) });

    internal void Physical(string action, ETriggerEvent trigger,
        EInputActionTriggerReason reason = EInputActionTriggerReason.EnhancedInput)
        => PhysicalCount(action, trigger, reason);

    internal int PhysicalCount(string action, ETriggerEvent trigger,
        EInputActionTriggerReason reason = EInputActionTriggerReason.EnhancedInput)
    {
        var instance = new FInputActionInstance(action);
        instance.TriggerEventImpl(trigger, EInputActionValueType.Boolean, new UnrealEngine.Runtime.FVector(), reason);
        return instance.Calls;
    }

    internal void OnActionBody(string action, ETriggerEvent trigger, EInputActionTriggerReason reason)
    {
        BodyReached.Add((action, trigger, reason));
        if (reason != EInputActionTriggerReason.Inject)
        {
            if (action == "IA_B1UseItem")
            {
                // 原生“用当前物品”走独立路径；正常原生入口不应被本次使用令牌干预。
                int currentItem = Slot(SelectedSlot);
                Native.CastForFixture(currentItem, SelectedSlot);
            }
            return;
        }

        if (!action.StartsWith("IA_B1UseItem", StringComparison.Ordinal)) return;
        int position;
        if (action == "IA_B1UseItem") position = SelectedSlot;
        else
        {
            string suffix = action.Substring("IA_B1UseItem_".Length);
            if (!int.TryParse(suffix, out int oneBased) || oneBased < 1 || oneBased > 4) return;
            position = oneBased - 1;
        }
        OnPhase?.Invoke(this, trigger);
        if (RejectNative) return;
        int item = ForceItem ?? Slot(position);
        int argumentPosition = ForcePosition ?? position;
        if (ThrowBeforeCastAt == trigger) throw new InvalidOperationException("模拟原生阶段异常（进入 Cast 之前）");
        if (DispatchOn.Contains(trigger)) Native.CastForFixture(item, argumentPosition);
        if (ThrowAfterCastAt == trigger) throw new InvalidOperationException("模拟原生阶段异常（Cast 返回之后）");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
#if MIRROR_ADAPTER
        StopMirrorPipeline();
#endif
        QuickSlotUsePatch.Stop();
        QuickItemResultPatch.Stop();
        QuickSlotAction.SetPressedBindingProbe(null);
        FakeInputRuntime.Current = null;
        try { Harmony.UnpatchAll(Harmony.Id); } catch { }
    }
}
