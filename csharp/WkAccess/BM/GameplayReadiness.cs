namespace WkAccess.BM;

/// <summary>本轮读档的事实。只在游戏线程更新，其他线程只能读最终结果。</summary>
internal sealed class GameplayReadiness
{
    internal bool PlayerReady { get; private set; }
    internal bool LoadFinished { get; private set; }
    internal bool ScreenOpen { get; private set; }
    internal bool Paused { get; private set; }
    internal bool Loading { get; private set; }
    internal bool CanAttach { get; private set; }
    internal bool VerifyRetainedPlayer { get; private set; }
    internal GameplayReadiness(bool allowAttach = true) => CanAttach = allowAttach;
    internal bool Entered { get; private set; }
    internal bool CanCheckHud => !Entered && PlayerReady && LoadFinished && !Paused && !ScreenOpen;

    // 开屏、预加载、玩家就绪、加载暂停没有固定顺序。后到的暂停不清本轮玩家通知。
    internal void Begin(bool newWorld = false)
    {
        CanAttach = false;
        if (!Loading || newWorld)
        {
            // 同图短加载不一定重建角色。只有上一轮已经通过、并且未离开世界时才可复核。
            VerifyRetainedPlayer = Entered && !newWorld;
            PlayerReady = false;
            LoadFinished = false;
        }
        Loading = true;
        Entered = false;
    }

    internal void OpenScreen()
    {
        Begin();
        ScreenOpen = true;
        LoadFinished = false;
    }

    internal void Pause()
    {
        Begin();
        Paused = true;
        LoadFinished = false;
    }

    internal void Resume() { Paused = false; LoadFinished = true; }
    internal void CloseScreen() { ScreenOpen = false; LoadFinished = true; }
    internal void PlayerArrived() => PlayerReady = true;

    internal void PlayerLeft()
    {
        CanAttach = VerifyRetainedPlayer = PlayerReady = Entered = false;
        // 仅控制器换代时，已经结束的加载仍然有效。换图由 Begin(true) 独立作废。
    }

    internal bool CanConfirmSnapshot => !ScreenOpen && !Paused &&
        (CanAttach || (VerifyRetainedPlayer && LoadFinished && !PlayerReady));

    // 仅热接入已在游玩的存档，以及保留原角色的无缝加载，读取一次引擎就绪标志。
    internal void ConfirmSnapshot(bool noLoading, bool playerInitialized)
    {
        if (!CanConfirmSnapshot || !noLoading || !playerInitialized) return;
        LoadFinished = PlayerReady = true;
    }

    // 首次进入后打开背包等不会销毁角色。读档、离场或回标题才结束本轮。
    internal bool TryEnter(bool inGameScene, bool hudVisible)
    {
        if (!inGameScene || !hudVisible || !CanCheckHud) return false;
        Entered = true;
        Loading = CanAttach = VerifyRetainedPlayer = false;
        return true;
    }
}
