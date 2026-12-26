global using UnrealEngine.InputCore;
global using UnrealEngine.SlateCore;
namespace UnrealEngine.InputCore
{
    public record struct FKey(string Name);
    public static class EKeys
    {
        public static FKey Gamepad_DPad_Down = new("Gamepad_DPad_Down");
        public static FKey Gamepad_DPad_Left = new("Gamepad_DPad_Left");
        public static FKey Gamepad_DPad_Right = new("Gamepad_DPad_Right");
        public static FKey Gamepad_DPad_Up = new("Gamepad_DPad_Up");
        public static FKey Gamepad_FaceButton_Bottom = new("Gamepad_FaceButton_Bottom");
        public static FKey Gamepad_FaceButton_Left = new("Gamepad_FaceButton_Left");
        public static FKey Gamepad_FaceButton_Right = new("Gamepad_FaceButton_Right");
        public static FKey Gamepad_FaceButton_Top = new("Gamepad_FaceButton_Top");
        public static FKey Gamepad_LeftThumbstick = new("Gamepad_LeftThumbstick");
        public static FKey Gamepad_LeftTrigger = new("Gamepad_LeftTrigger");
        public static FKey Gamepad_LeftTriggerAxis = new("Gamepad_LeftTriggerAxis");
        public static FKey Gamepad_RightShoulder = new("Gamepad_RightShoulder");
        public static FKey Gamepad_RightThumbstick = new("Gamepad_RightThumbstick");
        public static FKey Gamepad_RightTrigger = new("Gamepad_RightTrigger");
        public static FKey Gamepad_RightTriggerAxis = new("Gamepad_RightTriggerAxis");
        public static FKey Gamepad_Special_Left = new("Gamepad_Special_Left");
        public static FKey Gamepad_Special_Right = new("Gamepad_Special_Right");
        public static FKey F2 = new("F2");
        public static FKey F3 = new("F3");
        // AD659-05 wired probes add only the keys the new dedicated cases press.
        public static FKey F1 = new("F1");
        public static FKey F7 = new("F7");
        public static FKey One = new("One");
        public static FKey Two = new("Two");
        public static FKey Three = new("Three");
        public static FKey Four = new("Four");
        public static FKey Five = new("Five");
        public static FKey Six = new("Six");
        public static FKey Unlock = new("Unlock");
        public static FKey J = new("J");
        public static FKey Z = new("Z");
        public static FKey X = new("X");
        public static FKey C = new("C");
    }
}
namespace UnrealEngine.SlateCore
{
    public record struct FKeyEvent(FKey Key);
    public record struct FAnalogInputEvent(FKey Key);
}
namespace b1.EventDelDefine
{
    public delegate void Del_Void_FKeyEvent(FKeyEvent e);
    public delegate void Del_Void_FAnalogInputEvent(FAnalogInputEvent e);
}
namespace b1
{
    static class UGSE_EngineFuncLib { public static FKey GetInputKey(FKeyEvent e)=>e.Key; }
    static class UGSE_UMGFuncLib
    {
        public static FKey GetAnalogKey(FAnalogInputEvent e)=>e.Key;
        public static float GetAnalogValue(FAnalogInputEvent e)=>0;
    }
}
namespace WkAccess.A11yMod
{
    static class GamepadScheme { public static bool IsTypeA=true; public static void LoadFallbackFromIni(){} public static void RefreshNow(){} }
    static class WaypointSonar { public static bool NeedsTick=>false; public static void Poll(){} public static void HandleGamepadTap(){} }
    static class ConfirmSpeaker { public static bool IsHandling; public static void NotifyPlayerNav(){} }
    static class BattleSpeaker
    {
        public static void OnVigorFabaoKeyShortPress(bool k){}
        public static void OnStatusKeyShortPress(bool k){}
        public static void OnStaminaEnergyKeyShortPress(bool k){}
    }
    static class RouteFollower { public static bool IsFollowing; public static void RequestRepath(){} }
    static class MenuGate { public static bool Allow=true; public static bool CanOpenInBattle(out string why){why="test";return Allow;} }
    static class KeyCapture { public static bool IsActive; public static bool TryKeyDown(FKey k)=>IsActive; public static void ClearPress(){} public static void TryAnnounceEditing(){} }
    static class Utils { public static void TryRunOnGameThread(Action f)=>FThreading.RunOnGameThread(f); }
    static class MouseHoldKeys { public static void RecheckGates(){} }
    internal static partial class KeyBindings
    {
        public static void OnStoryMenuKey() { }
        public static void OnMenuKey() { }
        public static bool TryFixedMenuEnter(FKey k,bool s,bool c,bool a)=>false;
        public static Action Story => OnStoryMenuKey;
        public static Action Settings => OnMenuKey;
    }
    static class KeyTable
    {
        public static int Downs, Ups;
        // AD659-05 测试替身保留一条旧F1旁路计数器，用来观察新核心是否把同一下也漏给旧键表。
        public static int LegacyF1Calls;
        public static Entry? Get(string id) => Entries.Find(e => e.Id == id);
        public static string Describe(Entry e) => e.Key.Name;
        public enum Req { Any, Yes }
        public class Entry { public string Id=""; public FKey Key; public Req Shift, Ctrl, Alt; public Action Fn=null!; public Action? FnUp; }
        public static List<Entry> Entries=new(){
            new Entry{Key=EKeys.F1,Fn=()=>LegacyF1Calls++},
            new Entry{Key=EKeys.F2,Fn=KeyBindings.Story},
            new Entry{Key=EKeys.F3,Fn=KeyBindings.Settings},
            new Entry{Key=EKeys.Unlock, Id="kb.lock.unlockAll",Fn=NavMenu.UnlockAll},
            new Entry{Key=EKeys.J,Fn=()=>Downs++,FnUp=()=>Ups++}};
        public static string KeyName(FKey key)=>key.Name;
        public static Entry? Match(FKey key, bool s,bool c,bool a)=>Entries.Find(e=>e.Key==key);
        public static Entry? MatchUp(FKey key)=>Match(key,false,false,false);
        public static bool IsBound(FKey key)=>MatchUp(key)!=null;
    }
}
namespace WkAccess.A11yMod.Patches
{
    // 只模拟学生 5 旧原生招云闸门的“原牌”：离线根据原生回调自行排队，生产端只调用原方法一次。
    static class CloudMoveGate
    {
        public static int ConsumeCalls;
        public static bool NextToken, NextFire;
        public static void Queue(bool fire = false) { NextToken = true; NextFire = fire; }
        public static void ResetForTest() { ConsumeCalls = 0; NextToken = false; NextFire = false; }
        public static bool ConsumeCloudPress(out bool fire)
        {
            ConsumeCalls++;
            fire = NextFire;
            bool token = NextToken;
            NextToken = false; NextFire = false;
            return token;
        }
    }
}
