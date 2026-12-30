// Offline substitutes for game key tokens and the speech sink only.
namespace UnrealEngine.InputCore
{
    internal readonly record struct FKey(string Name);
    internal static class EKeys
    {
        public static readonly FKey Up = new("Up"), Down = new("Down"), Left = new("Left"), Right = new("Right"),
            PageUp = new("PageUp"), PageDown = new("PageDown"), Home = new("Home"), End = new("End"), Enter = new("Enter"),
            Gamepad_DPad_Up = new("Gamepad_Up"), Gamepad_DPad_Down = new("Gamepad_Down"),
            Gamepad_DPad_Left = new("Gamepad_Left"), Gamepad_DPad_Right = new("Gamepad_Right"),
            Gamepad_FaceButton_Bottom = new("Gamepad_A"), Gamepad_FaceButton_Right = new("Gamepad_B");
    }
}

namespace WkAccess.A11yMod
{
    internal static class KeyTable
    {
        internal static string KeyName(UnrealEngine.InputCore.FKey key) => key.Name;
    }
}

namespace WkAccess.A11y
{
    internal static class A11yLog
    {
        public static void Error(string s) => throw new Exception(s);
        public static void Warning(string s) => throw new Exception(s);
        public static void Info(string s) { }
    }

    internal static class A11yTolk
    {
        internal static readonly List<string> Spoken = new();
        public static void Speak(string text, bool interrupt, bool bypassSuppress = false)
        {
            if (!interrupt) throw new Exception("Review should use interrupting speech");
            Spoken.Add(text);
        }
    }
}
