using System.Threading;
using b1.Plugins.GSInput;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.BM;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

internal static class CombatFeedbackSession
{
    static volatile bool _running;
    static bool _wasActive;
    static int _posted, _skill, _castAt;
    static bool _refresh;
    internal static bool CheckingRange => Range && _skill > 0 && unchecked(Environment.TickCount - _castAt) < 10000;
    internal static void AttackStarted(int id)
    {
        if (!_running || (!Range && !Automatic)) return;
        if (Automatic) { _refresh = true; _parts?.Selection.MarkChanged(); }
        if (Range) { _skill = id; _castAt = Environment.TickCount; }
    }
    internal static void AttackEnded(int id)
    {
        if (_skill != id) return;
        _skill = 0;
        _refresh = true;
    }
    static NarrationAudio.Clip? _sound;
    static PartStatus? _parts;
    internal static bool Automatic { get; private set; }
    internal static bool Range { get; private set; }
    internal static int RangeVolume { get; private set; } = 100;
    internal static void SetAutomatic(bool enabled)
    {
        Automatic = enabled;
        _refresh = true;
        _parts?.Selection.MarkChanged();
    }
    internal static void SetRange(bool enabled)
    {
        Range = enabled;
        if (!enabled) { _skill = 0; _refresh = true; ResidentAudio.Clear(AudioLane.AttackRange); }
    }

    internal static void SetRangeVolume(int volume)
    {
        RangeVolume = Math.Max(0, Math.Min(100, volume));
        if (RangeVolume == 0) ResidentAudio.Clear(AudioLane.AttackRange);
    }

    internal static void PlayRange() => Play(AudioLane.AttackRange);
    internal static void PreviewRange() => Play(AudioLane.Preview);
    static void Play(AudioLane lane)
    {
        if (RangeVolume > 0 && _sound != null)
            ResidentAudio.Submit(lane, _sound.Player(RangeVolume / 100f));
    }

    internal static void Start(string modDir)
    {
        if (_running) return;
        NativeLockObserver.LockChanged += OnLock;
        _running = true;
        try { _sound = NarrationAudio.Clip.Load(Path.Combine(modDir, "sounds", "reach-in.wav")).ForMix(); }
        catch (Exception error) { CombatText.Fault("range.sound", error); }
    }

    static void OnLock(AActor? player, AActor? enemy)
    {
        _refresh = Automatic || Range || _parts != null;
        _parts?.Selection.MarkChanged();
    }

    internal static void Stop()
    {
        NativeLockObserver.LockChanged -= OnLock;
        _running = _wasActive = _refresh = false;
        _skill = 0;
        BattleSpeaker.Stop();
        _parts?.Dispose();
        _parts = null;
        _sound = null;
        ResidentAudio.Clear(AudioLane.AttackRange);
    }

    static bool Active => _running && GameState.IsInGame && !CgSpeaker.IsInCg &&
        !SettingsMenu.IsOpen && !ReviewMode.IsOpen && !PlayerAttrMenu.IsOpen &&
        NavMenu.CurrentMode == NavMenu.Mode.Idle && !EnvironmentScanSpeaker.IsInputPageBlocked();

    internal static void Frame()
    {
        // 空闲帧只看事件置位的托管标记，不查场景、UI 或角色。后备驱动绝不在工作线程访问 UE。
        if (!_running || !(_refresh || _skill > 0 || BattleSpeaker.Pending ||
            PopupSpeaker.PlayerFeedbackPending || _parts?.Selection.Pending == true)) return;
        if (!FThreading.IsInGameThread())
        {
            if (Interlocked.Exchange(ref _posted, 1) != 0) return;
            try { FThreading.RunOnGameThread(PostedFrame); }
            catch { Interlocked.Exchange(ref _posted, 0); throw; }
            return;
        }
        try
        {
            _refresh = false;
            if (!CheckingRange) _skill = 0;
            bool active = Active;
            PopupSpeaker.DeliverPlayerFeedback(active);
            if (!active)
            {
                if (_wasActive || _parts?.Selection.Pending == true) _parts?.Clear();
                _skill = 0;
                _wasActive = false;
                BattleSpeaker.Stop();
                return;
            }
            _wasActive = true;
            BattleSpeaker.Deliver();
            if (_parts == null && (Automatic || CheckingRange))
            {
                _parts = new PartStatus();
                _parts.Selection.MarkChanged();
            }
            _parts?.Tick();
        }
        catch (Exception error) { CombatText.Fault("feedback.frame", error); }
    }

    static void PostedFrame()
    {
        Interlocked.Exchange(ref _posted, 0);
        if (FThreading.IsInGameThread()) Frame();
    }

    internal static bool IsPendingUse(int itemId) => PopupSpeaker.IsPendingUse(itemId);

    internal static void NextPart()
    {
        if (!FThreading.IsInGameThread() || !Active) return;
        (_parts ??= new PartStatus()).Select(1);
    }

    internal static void SelectEnemy(AActor? actor) => EnemyRadar.Select(actor);

    internal static bool TryLockNearest()
    {
        try
        {
            if (!FThreading.IsInGameThread() || !Active ||
                WkUtils.GetControlledPawn() is not { IsDestroyed: false } player ||
                WkUtils.GetPlayerController() is not APlayerController { IsDestroyed: false } controller) return false;
            var existing = BGUFunctionLibraryCS.BGUGetTargetInfo(player);
            if (existing?.IsValidManualTargetInfo() == true &&
                existing.LockTargetActor is BGUCharacterCS current && !current.IsDestroyed)
            {
                SpeakEnemy(current, EnvironmentScanner.ResolveUnitName(current, out _));
                return true;
            }

            var origin = player.GetActorLocation();
            ScanTarget? nearest = null;
            double shortest = 5000;
            foreach (var entry in EnvironmentScanner.ScanEnemies())
            {
                if (entry.Actor is not BGUCharacterCS enemy || enemy.IsDestroyed ||
                    !WorldEntityScanner.IsHostileAlive(player, enemy)) continue;
                double distance = FVector.Dist(origin, enemy.GetActorLocation());
                if (!(distance <= shortest) || WorldEntityScanner.IsDormantBossBody(enemy, out _) ||
                    !TargetVisibility.Clear(player, controller, enemy)) continue;
                shortest = distance;
                nearest = entry;
            }
            if (nearest == null) return false;
            EnvironmentScanner.NoteEnemySpoken(nearest.Actor, nearest.Name);
            GameTargetLock.LockScannedEnemy();
            return true;
        }
        catch (Exception error) { CombatText.Fault("lock.nearest", error); return false; }
    }

    internal static void SpeakEnemy(BGUCharacterCS enemy, string name)
    {
        if (!FThreading.IsInGameThread() || enemy.IsDestroyed || string.IsNullOrWhiteSpace(name) ||
            WkUtils.GetControlledPawn() is not { IsDestroyed: false } player ||
            !WorldEntityScanner.IsHostileAlive(player, enemy)) return;
        var fields = new List<string> { name };
        var location = enemy.GetActorLocation();
        var offset = location - player.GetActorLocation();
        if (!offset.ContainsNaN())
        {
            if ((WkUtils.GetPlayerController() as APlayerController)?.PlayerCameraManager is { IsDestroyed: false } camera &&
                offset.Size2D() > 0)
            {
                double relative = FRotator.NormalizeAxis(offset.Rotation().Yaw - camera.GetCameraRotation().Yaw);
                if (!double.IsNaN(relative))
                    fields.Add(EnvironmentScanner.AzimuthToWord((relative + 360) % 360).TrimEnd('方'));
            }
            fields.Add(CombatText.Format("enemy.distance", Math.Round(offset.Size() / 100d, 1)));
        }
        double hp = WorldEntityScanner.ReadHpPercent(enemy);
        if (hp >= 0 && hp <= 100) fields.Add(CombatText.Format("enemy.health", Math.Round(hp)));
        if (Shield(enemy) is float shield && shield > 0 && shield <= 1)
            fields.Add(CombatText.Format("enemy.shield", Math.Ceiling(100d * shield)));
        var target = BGU_DataUtil.GetReadOnlyData<BUC_TargetInfoData>(player)?.GetTargetInfo();
        if (target?.IsValidManualTargetInfo() == true && ReferenceEquals(target.LockTargetActor, enemy))
        {
            var (key, percent) = LockedPart(player, enemy, target, _parts?.Selection);
            if (!string.IsNullOrEmpty(key)) fields.Add(WeakPointRules.Describe(CombatText.Labels, key!, percent));
        }
        A11yTolk.Speak(string.Join(CombatText.Labels["speech.fieldSeparator"], fields), interrupt: true);
    }

    private static float? Shield(BGUCharacterCS actor)
    {
        try
        {
            var bar = BGU_DataUtil.GetReadOnlyData<BUC_UnitBarInfoData>(actor);
            if (bar == null) return null;
            bool boss = bar.BossBarAcived.Value || bar.EliteBarActived.Value;
            if (!bar.BloodBarActived && !boss) return null;
            return bar.BloodBarActived && bar.ShieldBarActived || boss && bar.BossShieldBarActived
                ? bar.ShieldBarPercent : 0f;
        }
        catch (Exception error) { CombatText.Fault("combat.queryShield", error); return null; }
    }

    private static (string?, int?) LockedPart(APawn player, BGUCharacterCS enemy, UnitLockTargetInfo target,
        WeakPointSession? selection)
    {
        try
        {
            if (PartAim.Socket(target) is not { Length: > 0 } socket || socket == "CAMERA_LOCK_FAKE" ||
                BGU_DataUtil.GetReadOnlyData<BUC_TargetInfoData>(enemy) is not { } locks ||
                locks.DisabledLockSkeletonSocket?.Contains(socket) != false ||
                BGU_DataUtil.GetReadOnlyData<BUC_PlayerCameraData>(player)?.CameraState is not { IsLocked: true } camera ||
                camera.LockTargetId != enemy.GetResID() || !PartAim.Current(target, socket, camera.LockTargetSocketName))
                return default;
            // Recheck the selected object and its current durability without changing the camera or selection.
            if (selection?.Marker(player, enemy, socket, retireMissing: false) is { } point)
                return (point.Name, point.Percent);
            if (locks.CachedLockSkeletonSocket?.Contains(socket) != true ||
                !WeakPartVitals.SocketBone(enemy, socket, out _)) return default;
            string key = WeakPartVitals.Name(enemy.GetResID(), socket);
            if (key is "part.main" or "part.other") return default;
            try { return (key, WeakPartVitals.Socket(enemy, socket, player).Percent); }
            catch (Exception error) { CombatText.Fault("combat.lockDurability", error); return (key, null); }
        }
        catch (Exception error) { CombatText.Fault("combat.lockPart", error); return default; }
    }

    static readonly Type? TimerType = typeof(DSBossRushTimeData).Assembly.GetType("B1UI.GSUI.UIBossRushTime");
    static readonly System.Reflection.FieldInfo? TimerData = TimerType?.GetField("TimeData",
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    static readonly System.Reflection.FieldInfo? BattleData = TimerType?.GetField("BossRushData",
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

    internal static string? ChallengeRemaining(object? expected = null)
    {
        try
        {
            if (!_running || !FThreading.IsInGameThread() || GSG.Context is not { IsDestroyed: false } ||
                GSG.UIMgr?.FindUIPage(GSG.Context, (int)EnPageID.BossRushTime) is not { } timer ||
                TimerType?.IsInstanceOfType(timer) != true ||
                (expected != null && !ReferenceEquals(timer, expected)) || !timer.IsShowing.Value ||
                !timer.IsActiveShowing() || TimerData?.GetValue(timer) is not DSBossRushTimeData data ||
                data.IsPause || BattleData?.GetValue(timer) is not IBIC_BossRushData battle ||
                !battle.IsInBattleState || battle.BossRushBattleData == null) return null;
            var top = GSG.UIMgr.GetStackTopUIPage();
            bool active = top == null
                ? GSG.GSPageOP?.PageGraphRawIsUiPageShowIng((int)EnPageID.BattleMainCon) == true &&
                  BGW_EnhancedInputMgrV2.Get(GSG.Context)?.InputModeTracker?.InputMode == EGSInputMode.GameOnly
                : top.PageID is (int)EnPageID.BattleMainCon or (int)EnPageID.BossRushTime;
            if (!active || data.TimeState.Value is not (DSBossRushTimeData.ETimeState.InitShow or
                DSBossRushTimeData.ETimeState.InitHide or DSBossRushTimeData.ETimeState.AlwaysShow or
                DSBossRushTimeData.ETimeState.ShowWarn)) return null;
            double seconds = battle.GetRemainTime();
            if (!(seconds > 0 && seconds < TimeSpan.MaxValue.TotalSeconds)) return null;
            var duration = TimeSpan.FromSeconds(Math.Truncate(seconds));
            return (duration.TotalHours >= 1 ? ((int)duration.TotalHours).ToString("00") + ":" : "") +
                duration.ToString(@"mm\:ss", System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (Exception error) { CombatText.Fault("challenge.remaining", error); return null; }
    }

    [HarmonyPatch]
    static class TimeWarning
    {
        static bool Prepare() => TimerType != null && TargetMethod() != null;
        static System.Reflection.MethodBase? TargetMethod() => AccessTools.Method(TimerType, "OnChangeTimeState",
            new[] {typeof(ChangeReason), typeof(DSBossRushTimeData.ETimeState), typeof(DSBossRushTimeData.ETimeState)});

        [HarmonyPostfix]
        static void Changed(object __instance, DSBossRushTimeData.ETimeState __1,
            DSBossRushTimeData.ETimeState __2)
        {
            if (__1 != __2 && __2 == DSBossRushTimeData.ETimeState.ShowWarn &&
                ChallengeRemaining(__instance) != null)
                A11yTolk.Speak(CombatText.Labels["challenge.warning"], interrupt: false);
        }
    }
}
