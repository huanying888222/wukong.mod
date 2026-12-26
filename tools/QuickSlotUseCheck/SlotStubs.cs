using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using b1.Plugins.GSInput;
using UnrealEngine.InputCore;
using UnrealEngine.Plugins.EnhancedInput;

namespace UnrealEngine.Runtime
{
    public class UObject { }

    public struct FVector
    {
        public int X, Y, Z;
        public FVector(int x, int y, int z) { X = x; Y = y; Z = z; }
    }
}

namespace UnrealEngine.InputCore
{
    public readonly struct FKey : IEquatable<FKey>
    {
        public readonly string Name;
        public FKey(string name) { Name = name; }
        public bool Equals(FKey other) => string.Equals(Name, other.Name, StringComparison.Ordinal);
        public override bool Equals(object? obj) => obj is FKey other && Equals(other);
        public override int GetHashCode() => Name == null ? 0 : StringComparer.Ordinal.GetHashCode(Name);
        public override string ToString() => Name ?? "";
    }

    public static class EKeys
    {
        public static readonly FKey A = new("A"), B = new("B"), C = new("C"), D = new("D"), E = new("E"),
            F = new("F"), G = new("G"), H = new("H"), I = new("I"), J = new("J"), K = new("K"), L = new("L"),
            M = new("M"), N = new("N"), O = new("O"), P = new("P"), Q = new("Q"), R = new("R"), S = new("S"),
            T = new("T"), U = new("U"), V = new("V"), W = new("W"), X = new("X"), Y = new("Y"), Z = new("Z");
        public static readonly FKey Zero = new("Zero"), One = new("One"), Two = new("Two"), Three = new("Three"),
            Four = new("Four"), Five = new("Five"), Six = new("Six"), Seven = new("Seven"), Eight = new("Eight"), Nine = new("Nine");
        public static readonly FKey F1 = new("F1"), F2 = new("F2"), F3 = new("F3"), F4 = new("F4"), F5 = new("F5"),
            F6 = new("F6"), F7 = new("F7"), F8 = new("F8"), F9 = new("F9"), F10 = new("F10"), F11 = new("F11"), F12 = new("F12");
        public static readonly FKey Enter = new("Enter"), Escape = new("Escape"), Tab = new("Tab"), BackSpace = new("BackSpace"),
            SpaceBar = new("SpaceBar"), Up = new("Up"), Down = new("Down"), Left = new("Left"), Right = new("Right"),
            PageUp = new("PageUp"), PageDown = new("PageDown"), Home = new("Home"), End = new("End"), Insert = new("Insert"), Delete = new("Delete");
        public static readonly FKey Backslash = new("Backslash"), Comma = new("Comma"), Period = new("Period"), Slash = new("Slash"),
            Semicolon = new("Semicolon"), Apostrophe = new("Apostrophe"), LeftBracket = new("LeftBracket"), RightBracket = new("RightBracket");
        public static new readonly FKey Equals = new("Equals");
        public static readonly FKey Colon = new("Colon");
        public static readonly FKey LeftShift = new("LeftShift"), RightShift = new("RightShift"), LeftControl = new("LeftControl"),
            RightControl = new("RightControl"), LeftAlt = new("LeftAlt"), RightAlt = new("RightAlt");
        public static readonly FKey NumPadZero = new("NumPadZero"), NumPadOne = new("NumPadOne"), NumPadTwo = new("NumPadTwo"),
            NumPadThree = new("NumPadThree"), NumPadFour = new("NumPadFour"), NumPadFive = new("NumPadFive"), NumPadSix = new("NumPadSix"),
            NumPadSeven = new("NumPadSeven"), NumPadEight = new("NumPadEight"), NumPadNine = new("NumPadNine");
    }
}

namespace UnrealEngine.Plugins.EnhancedInput
{
    public enum ETriggerEvent { None, Triggered, Started, Ongoing, Canceled, Completed }
    public enum EInputActionValueType { Boolean }
}

namespace b1.Plugins.GSInput
{
    public enum EGSInputType { KeyboardMouse, Gamepad }
}

namespace b1
{
    public enum EInputActionTriggerReason { EnhancedInput, Inject, FlushPressedInput, ConflictSingle }

    public sealed class FInputActionValue
    {
        public readonly EInputActionValueType ValueType;
        public readonly UnrealEngine.Runtime.FVector Value;
        public FInputActionValue(EInputActionValueType type, UnrealEngine.Runtime.FVector value) { ValueType = type; Value = value; }
        public static readonly FInputActionValue True = new(EInputActionValueType.Boolean, new UnrealEngine.Runtime.FVector(1, 0, 0));
        public static readonly FInputActionValue False = new(EInputActionValueType.Boolean, default);
        public static readonly FInputActionValue CompletedValue = new(default, default);
    }

    /// <summary>游戏动作实例替身；Harmony 真挂到本方法的四参重载上。</summary>
    public sealed class FInputActionInstance
    {
        public string ActionName { get; }
        public int Calls;
        public FInputActionInstance(string actionName) { ActionName = actionName; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void TriggerEventImpl(ETriggerEvent TriggerEvent, EInputActionValueType ValueType,
            UnrealEngine.Runtime.FVector Value, EInputActionTriggerReason Reason)
        {
            Calls++;
            QuickSlotUseCheck.FakeInputRuntime.OnActionBody(this, TriggerEvent, Reason);
        }
    }

    /// <summary>游戏原生使用入口替身；Harmony 真挂到本私有方法上，前缀拒绝时原方法不执行。</summary>
    public sealed class BUS_PlayerInputActionComp
    {
        public readonly List<(int Item, int Position)> Calls = new();
        public void CastForFixture(int item, int position) => TryCastConsumeItemSkill(item, position);
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TryCastConsumeItemSkill(int ItemID, int PosIndex) { Calls.Add((ItemID, PosIndex)); }
    }

    public sealed class FInputActionProcessor
    {
        public readonly HashSet<string> Actions = new(StringComparer.Ordinal);
        public readonly List<(string Action, ETriggerEvent Event)> Events = new();
        public BUS_PlayerInputActionComp Player = new();
        public object? TryGetInputAction(string action) => Actions.Contains(action) ? action : null;
        public void InjectInputTriggerEvent(string action, ETriggerEvent trigger, FInputActionValue value)
        {
            Events.Add((action, trigger));
            var instance = new FInputActionInstance(action);
            instance.TriggerEventImpl(trigger, EInputActionValueType.Boolean, value.Value, EInputActionTriggerReason.Inject);
        }
    }

    public sealed class InputActionRef
    {
        public readonly string Name;
        public InputActionRef(string name) { Name = name; }
        public string GetName() => Name;
    }

    public sealed class FActionKeyMapping
    {
        public FKey Key;
        public InputActionRef? InputAction;
    }

    public sealed class FCustomizedKeyConfig
    {
        public string ActionName = "";
    }

    public sealed class FKeyboardTracker
    {
        public readonly Dictionary<FName, FKey> Keys = new();
        public FKey GetCurKey(FName mappableName) => Keys.TryGetValue(mappableName, out var key) ? key : default;
    }

    /// <summary>原生自定义键位表的可注入替身；键用本文件的 FName，不依赖未交付的新改键实现。</summary>
    public sealed class FInputSettingTracker
    {
        public readonly Dictionary<FName, FCustomizedKeyConfig> MappableCustomizedKeyConfigs = new();
        public readonly FKeyboardTracker KeyboardSetting = new();
        public readonly List<FActionKeyMapping> Mappings = new();
        public List<FActionKeyMapping> GetActionKeyMappings() => Mappings;
    }

    public struct FName : IEquatable<FName>
    {
        public readonly string Name;
        public FName(string name) { Name = name; }
        public bool Equals(FName other) => string.Equals(Name, other.Name, StringComparison.Ordinal);
        public override bool Equals(object? obj) => obj is FName other && Equals(other);
        public override int GetHashCode() => Name == null ? 0 : StringComparer.Ordinal.GetHashCode(Name);
        public override string ToString() => Name ?? "";
        public static implicit operator FName(string name) => new FName(name);
    }

    public sealed class BGW_EnhancedInputMgrV2
    {
        public static BGW_EnhancedInputMgrV2 Instance = new();
        public static EGSInputType Device = EGSInputType.KeyboardMouse;
        public FInputActionProcessor InputActionProcessor = new();
        public FInputSettingTracker InputSettingTracker = new();
        public static BGW_EnhancedInputMgrV2 Get(object context) => Instance;
        public static EGSInputType GetCurrentInputType() => Device;
    }
}

namespace WkAccess.A11yMod
{
    public static class GameWindow
    {
        public static bool Foreground = true;
        public static bool IsForeground() => Foreground;
    }

    public static class KeyCapture
    {
        public static bool Active;
        public static bool IsActive => Active;
        public static bool TryKeyDown(FKey key) => Active;
        public static void ClearPress() { }
        public static void TryAnnounceEditing() { }
    }

    public static class MenuGate
    {
        public static bool Off;
        public static string OffReason = "测试闸阻挡";
        public static bool OffBattleMain(out string why) { why = OffReason; return Off; }
    }
}
