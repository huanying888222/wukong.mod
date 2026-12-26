#if MIRROR_ADAPTER
using System;
using UnrealEngine.InputCore;
using WkAccess.A11yMod;
using WkAccess.A11yMod.TestAdapters;

namespace QuickSlotUseCheck;

internal sealed partial class Fixture
{
    internal b1.BGW_EventCollection Keys = null!;

    /// <summary>
    /// 镜像接线入口：执行与镜像 ModMain.Init 同样的关键调用序列（KeyTable 装配 → 原 KeyboardPoller
    /// 启动 → 镜像临时适配器 Install）。之后所有 M 用例从真实 DownKey/UpKey 游戏事件开始，
    /// 经已链接的实际 KeyTable/KeyboardPoller/适配器/QuickSlotAction/补丁直到原生 Cast 和读屏输出。
    /// </summary>
    void StartMirrorPipeline()
    {
        KeyboardPoller.Stop();
        QuickSlotMirrorAdapter.Uninstall();
        KeyTable.Init();
        Keys = b1.BGW_EventCollection.Instance = new b1.BGW_EventCollection();
        KeyboardPoller.Start();
        QuickSlotMirrorAdapter.Install();
    }

    void StopMirrorPipeline()
    {
        QuickSlotMirrorAdapter.Uninstall();
        KeyboardPoller.Stop();
        b1.BGW_EventCollection.Instance = null;
    }

    internal bool DownKey(FKey key)
    {
        Keys.DownKey(key);
        return true;
    }

    internal void UpKey(FKey key) => Keys.UpKey(key);
}
#endif
