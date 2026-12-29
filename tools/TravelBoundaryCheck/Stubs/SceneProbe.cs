namespace WkAccess.TravelBoundaryCheck;

// 接收端只记录。开关页、解除订阅和后备定时器的派发方法从正式源码原样提取。
internal static partial class SceneProbe
{
    // 此工具只回放已进场时的按键、页面和场景定时器派发。
    static void CheckEntry() { }
    static void ResetEntry() { }
    static bool NeedsContext(long now) => true;
    public static List<string> Calls = new();
    public static void Page(int id, bool active) => OnEvtUIActived(id, active);
    public static void Fire() => _fallbackTimer!.Fire();
    static HashSet<EnPageID> _knownPages = new(), _unknownPageLogged = new();
    sealed class Receiver
    {
        readonly string name;
        public Receiver(string name) => this.name = name;
        public void NotifyPageActivated(EnPageID id) => Calls.Add($"{name}+{(int)id}");
        public void NotifyPageClosed(EnPageID id) => Calls.Add($"{name}-{(int)id}");
        public void NotifyPageActive(EnPageID id, bool active) => Calls.Add($"{name}:{(int)id}:{active}");
        public void SetPageActive(int id, bool active) => Calls.Add($"{name}:{id}:{active}");
        public void OnAnyPageActivityChanged() => Calls.Add(name);
        public void RecheckGates() => Calls.Add(name);
        public void OnGateMaybeChanged() => Calls.Add(name);
        public void CaptureB2DFromUI() => Calls.Add(name);
        public bool Subscribed => false;
        public void TryInit(UWorld? world) => Calls.Add(name);
        public void TryInitKeyEvents(UWorld? world) => Calls.Add(name);
        public void Clear() => Calls.Add(name);
        public void Stop() => Calls.Add(name);
    }
    static readonly Receiver PageHintDetector = new("PageHintDetector");
    static readonly Receiver LearnTalentAnnouncer = new("LearnTalentAnnouncer");
    static readonly Receiver GuidePopboxSpeaker = new("GuidePopboxSpeaker");
    static readonly Receiver PopupSpeaker = new("PopupSpeaker");
    static readonly Receiver ShopAnnouncer = new("ShopAnnouncer");
    static readonly Receiver SoulCollectAnnouncer = new("SoulCollectAnnouncer");
    static readonly Receiver WeaponBuildAnnouncer = new("WeaponBuildAnnouncer");
    static readonly Receiver EquipBuildAnnouncer = new("EquipBuildAnnouncer");
    static readonly Receiver FarmAnnouncer = new("FarmAnnouncer");
    static readonly Receiver SoulSkillStrengthAnnouncer = new("SoulSkillStrengthAnnouncer");
    static readonly Receiver AlchemyAnnouncer = new("AlchemyAnnouncer");
    static readonly Receiver ChapterAwardAnnouncer = new("ChapterAwardAnnouncer");
    static readonly Receiver BossRushSettlementAnnouncer = new("BossRushSettlementAnnouncer");
    static readonly Receiver BenchMarkPage = new("BenchMarkPage");
    static readonly Receiver LearnLegacyTalentAnnouncer = new("LearnLegacyTalentAnnouncer");
    static readonly Receiver ConfirmSpeaker = new("ConfirmSpeaker");
    static readonly Receiver LoginNoticeAnnouncer = new("LoginNoticeAnnouncer");
    static readonly Receiver EnemyTracker = new("EnemyTracker");
    static readonly Receiver GameState = new("GameState");
    static readonly Receiver BannerHold = new("BannerHold");
    static readonly Receiver BagTabAnnouncer = new("BagTabAnnouncer");
    static readonly Receiver BagSubTabAnnouncer = new("BagSubTabAnnouncer");
    static readonly Receiver MouseHoldKeys = new("MouseHoldKeys");
    static readonly Receiver MenuGate = new("MenuGate");
    static readonly Receiver KeyboardPoller = new("KeyboardPoller");
    static readonly Receiver XInputPoller = new("XInputPoller");
    static void RecheckPageShowing(int id) => Calls.Add("recheck:" + id);
    sealed class Timer
    {
        readonly Action<object?> action;
        public Timer(Action<object?> a, object? state, int delay, int period)
        {
            if (delay != 5000 || period != 2000) throw new InvalidOperationException("定时器节奏发生变化");
            action = a;
        }
        public void Fire() => action(null);
        public void Dispose() {}
    }
    static object? _fallbackRun, _events, _lifeTime;
    static bool _eventsSubscribed;
    static DateTime _lastFsmCheck;
    static Timer? _fallbackTimer;
    static int _gateKeyboard=1, _gateMouse=2, _gateXInput=3;
    // T18 记录重置时机。各路真实重试及停表逻辑由 SceneClockCheck 回放。
    static void ResetSubscribeGates() => Calls.Add("reset-gates");
    static void UnsubscribeEvents() => Calls.Add($"unsubscribe:{_eventsSubscribed}:{_events}:{_lifeTime}");
    static void TrySubscribe(int gate, long now, UWorld? world, string message, Action<UWorld?> subscribe, Func<bool> success) => subscribe(world);
    static void OnTick(float dt,UWorld? world) => Calls.Add("tick");
}
