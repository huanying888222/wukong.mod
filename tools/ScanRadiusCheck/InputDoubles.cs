// ScanRadiusCheck 只链接与扫描范围相关的生产文件；这里只保留这些被引用类型所需的最小引擎输入替身。
// 不读取键盘/手柄、不调用真实设备。
global using UnrealEngine.InputCore;
global using UnrealEngine.SlateCore;

namespace UnrealEngine.InputCore
{
    public record struct FKey(string Name);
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
