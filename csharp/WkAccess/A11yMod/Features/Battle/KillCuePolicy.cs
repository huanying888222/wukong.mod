using System.Runtime.CompilerServices;
using WkAccess.BM.Battle;

namespace WkAccess.A11yMod.Features.Battle;

/// <summary>
/// 第 50 项的纯规则：一次场景里，每个敌人实体（对象身份，不是名字）只放行一次。
/// 不读游戏对象、不看时间、不设全局冷却；换世界/地图/关卡号即清账；Stop 清账。
/// 关闭期间也登记“这只已经死过”，故重开不会为关闭时漏掉的击杀补响，迟到的重复回调也静默。
/// </summary>
internal sealed class KillCuePolicy
{
    readonly object _gate = new object();
    // 同名或地址复用都以实际对象为准。迟到回调仍持有旧对象时，弱键也还在。
    // 引擎释放包装后无需等换图才能回收整批死者。
    ConditionalWeakTable<object, object> _seen = new();
    static readonly object Marker = new();
    int _count;
    UWorld? _world;
    string _map = "";
    int _level;
    bool _hasSession;

    internal int SeenCount { get { lock (_gate) return _count; } }

    internal void Reset()
    {
        lock (_gate)
        {
            _seen = new(); _count = 0;
            _world = null;
            _map = "";
            _level = 0;
            _hasSession = false;
        }
    }

    /// <summary>返回 true 表示这是当前场景里该敌人的第一次击杀事实；是否该响还由 enabled 决定。</summary>
    internal bool Observe(KillCueObservation fact, bool enabled)
    {
        lock (_gate)
        {
            if (fact.Victim == null || fact.VictimId == 0 || fact.Registration <= 0) return false;
            NoteSession(fact);
            if (_seen.TryGetValue(fact.Victim, out _)) return false;
            _seen.Add(fact.Victim, Marker);
            _count++;
            return enabled;
        }
    }

    void NoteSession(KillCueObservation fact)
    {
        string map = fact.MapName ?? "";
        if (_hasSession && ReferenceEquals(_world, fact.World)
            && _level == fact.LevelId && string.Equals(_map, map, StringComparison.Ordinal))
            return;
        _seen = new(); _count = 0;
        _world = fact.World;
        _map = map;
        _level = fact.LevelId;
        _hasSession = true;
    }
}
