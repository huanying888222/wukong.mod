using System;
using UnrealEngine.InputCore;

namespace UnrealEngine.SlateCore
{
    public readonly struct FKeyEvent
    {
        public readonly FKey Key;
        public FKeyEvent(FKey key) { Key = key; }
    }
}

namespace b1.EventDelDefine
{
    public delegate void Del_Void_FKeyEvent(UnrealEngine.SlateCore.FKeyEvent e);
}

namespace b1
{
    /// <summary>按键事件集替身：从 Down/Up 两个真实游戏事件向已链接的 KeyboardPoller 投递。</summary>
    public sealed class BGW_EventCollection
    {
        public b1.EventDelDefine.Del_Void_FKeyEvent? Down;
        public b1.EventDelDefine.Del_Void_FKeyEvent? Up;
        public event b1.EventDelDefine.Del_Void_FKeyEvent Evt_OnKeyDownEvent
        { add => Down += value; remove => Down -= value; }
        public event b1.EventDelDefine.Del_Void_FKeyEvent Evt_OnKeyUpEvent
        { add => Up += value; remove => Up -= value; }
        public static BGW_EventCollection? Instance;
        public static BGW_EventCollection? Get(UnrealEngine.Runtime.UObject? world) => Instance;
        public void DownKey(FKey key) => Down?.Invoke(new UnrealEngine.SlateCore.FKeyEvent(key));
        public void UpKey(FKey key) => Up?.Invoke(new UnrealEngine.SlateCore.FKeyEvent(key));
    }

    public static class UGSE_EngineFuncLib
    {
        public static FKey GetInputKey(UnrealEngine.SlateCore.FKeyEvent e) => e.Key;
    }
}

public static class FThreading
{
    public static void RunOnGameThread(Action action, string caller = "") => action();
}

namespace WkAccess.A11yMod
{
    internal static class Utils
    {
        public static void TryRunOnGameThread(Action action) => FThreading.RunOnGameThread(action);
    }

    internal static class KeyBindings
    {
        public static void RegisterAll() { }
        public static bool TryFixedMenuEnter(FKey key, bool shift, bool ctrl, bool alt) => false;
    }

    internal static class KeyConfig
    {
        public static void Save(KeyTable.Entry entry) { }
        public static void ClearAll() { }
    }

    internal static class NativeKeySettings
    {
        public static bool SuppressModKey(FKey key) => false;
        public static void ReleaseKey(FKey key) { }
    }

    internal static class MouseHoldKeys
    {
        public static void RecheckGates() { }
    }
}

namespace WkAccess.A11yMod.Features.Control
{
    internal static class ControlCameraInput
    {
        public static bool IsKeyDown(int virtualKey) => false;
    }
}

namespace WkAccess.BM.Features.Control
{
    public static class ControlGestureRules
    {
        public static bool IsStale(long nowMs, long lastEventMs, long staleMs) => nowMs - lastEventMs > staleMs;
    }

    public sealed class ControlLockAttemptToken
    {
        public static readonly ControlLockAttemptToken Shared = new();
        public int Snapshot => 0;
    }
}

namespace WkAccess.BM.UI
{
    public static class ReviewMode
    {
        public static bool TryHandleKey(FKey key, bool shift, bool ctrl, bool alt) => false;
    }
}
