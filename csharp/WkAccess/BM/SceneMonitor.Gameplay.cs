using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.BM;

public static partial class SceneMonitor
{
    static GameplayReadiness _entry = new();
    static GSBindProp<GSUIPage>? _entryTop;
    static bool _checkingEntry;
    static Action? _startPlayer;

    internal static void SetPlayerStartup(Action start)
    {
        _startPlayer = start;
        CheckEntry();
    }

    static void DetachEntryPage()
    {
        var old = _entryTop;
        _entryTop = null;
        try { if (old != null) old.OnValueChanged -= OnEntryPage; }
        catch (Exception ex) { A11yLog.Warning("[进场] 退订顶页失败 " + ex.GetType().Name); }
    }

    static void OnEntryPage(EChangeReason reason, GSUIPage? previous, GSUIPage? next)
    {
        if (_entryTop != null && next is UIBattleMainCon) CheckEntry();
    }

    // 加载结束和玩家通知谁先来都可以。最后一个条件到达时才接入游戏数据。
    // 不以缓存页面、页面构造、登录成功或经过若干秒代替条件。
    static void CheckEntry()
    {
        if (_checkingEntry || _entry.Entered || !GameState.InGameScene ||
            (!_entry.CanCheckHud && !_entry.CanConfirmSnapshot) || _startPlayer == null) return;
        _checkingEntry = true;
        try
        {
            var op = GSG.GSPageOP;
            if (op == null) return;
            var top = op.TopPage;
            if (top != null && !ReferenceEquals(_entryTop, top))
            {
                DetachEntryPage();
                top.OnValueChanged += OnEntryPage;
                _entryTop = top;
            }
            if (!op.PageGraphRawIsUiPageShowIng((int)EnPageID.BattleMainCon)) return;
            if (top?.Value is not UIBattleMainCon) return;

            // 热重载会错过历史通知。只核对加载状态和角色初始化标志，不取属性、地图或单位表。
            if (!_entry.CanCheckHud && _entry.CanConfirmSnapshot)
            {
                var context = GSG.Context;
                if (context == null) return;
                var instance = BGWGameInstanceCS.Get(context);
                if (instance == null || (int)instance.GetCurLoadingScreenState() != 0) return;
                bool initialized = _entry.PlayerReady;
                if (!initialized)
                {
                    var controller = UGSE_EngineFuncLib.GetFirstLocalPlayerController(context);
                    initialized = controller?.GetControlledPawn() is BGUCharacterCS actor &&
                                  !actor.IsDestroyed && actor.IsBeginPlayFinished();
                }
                _entry.ConfirmSnapshot(true, initialized);
            }
            if (!_entry.TryEnter(GameState.InGameScene, true)) return;
            DetachEntryPage();
            GameState.GameplayReady = true;
            A11yLog.Info("[进场] 加载结束、玩家就绪、战斗主界面已显示，开放游戏数据");
            ResetGameplayGates();
            TryBackfillMapName();
            RunStep("玩家", _startPlayer);
            RunStep("属性", PopupSpeaker.BeginGameplay);
            RunStep("经验", SoundHintSpeaker.OnPlayerReady);
            RestoreSceneServices();
            var world = WkUtils.GetWorld();
            if (world != null) PollGameplay(world, MonotonicClock.Now);
        }
        catch (Exception ex) { A11yLog.Warning("[进场] 就绪确认异常 " + ex.Message); }
        finally { _checkingEntry = false; }
    }

    static void RestoreSceneServices()
    {
        RunStep("坐标收集", RebirthPointLibrary.NotifySceneReady);
        RunStep("跟随", FollowLock.OnSceneReady);
#if !WKA_STABLE
        RunStep("隐身", InvisibleMonitor.ResumeAfterSceneChange);
#endif
        RunStep("技能", SkillCdMonitor.ResumeAfterSceneChange);
    }

    static void RunStep(string name, Action action)
    {
        try { action(); }
        catch (Exception ex) { A11yLog.Warning($"[进场] {name} 处理失败 {ex.Message}"); }
    }

    static void OnScreenOpened()
    {
        _entry.OpenScreen();
        CloseGameplay();
    }

    static void OnScreenClosed()
    {
        _entry.CloseScreen();
        CheckEntry();
    }

    static void LeavingWorld()
    {
        _entry.Begin(newWorld: true);
        CloseGameplay();
    }

    static void CloseGameplay()
    {
        DetachEntryPage();
        if (!GameState.GameplayReady) return;
        GameState.GameplayReady = false;
        A11yLog.Info("[进场] 暂停游戏数据读取");
        RunStep("锁敌", NativeLockObserver.OnLeaving);
        RunStep("锁敌监听", NativeLockObserver.Stop);
        RunStep("棍式", PlayerStanceFacts.Stop);
        RunStep("穿戴", EquipChangeAnnouncer.Stop);
        RunStep("异常状态", StatusOnset.Stop);
        RunStep("跟随", FollowLock.Reset);
        RunStep("战斗", CombatGate.Reset);
        RunStep("技能", SkillCdMonitor.LeaveGameplay);
#if !WKA_STABLE
        RunStep("隐身", InvisibleMonitor.LeaveGameplay);
#endif
        RunStep("攻击预警", AttackAlertMonitor.Stop);
        RunStep("伤害", BattleDamageMonitor.LeaveGameplay);
        RunStep("击杀", DefeatSpeaker.Stop);
        RunStep("横幅", DefeatBannerSpeaker.Stop);
        RunStep("经验", SoundHintSpeaker.EndGameplay);
        RunStep("属性", PopupSpeaker.EndGameplay);
        RunStep("坐标收集", RebirthPointLibrary.Stop);
        RunStep("交互", InteractTracker.Stop);
        RunStep("导航", NavMenu.LeaveGameplay);
        RunStep("路标", WaypointSonar.ClearAnchor);
        RunStep("场景缓存", WorldEntityScanner.InvalidateCache);
    }

    static void ResetEntry()
    {
        DetachEntryPage();
        _entry = new GameplayReadiness();
        _startPlayer = null;
        GameState.GameplayReady = false;
    }
}
