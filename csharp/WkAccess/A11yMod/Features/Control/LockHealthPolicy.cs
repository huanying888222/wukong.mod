using System.Runtime.CompilerServices;
using WkAccess.A11y;
using WkAccess.BM.Battle;

namespace WkAccess.A11yMod.Features.Control;

/// <summary>
/// AD659 48/49 的提示规则：只处理已确认的血量变化与锁敌提示，不读游戏对象、不订阅、不计时。
/// 48 只在玩家原生动作确实换了有效敌人后调用 <see cref="AnnounceLocked"/>。
/// 49 按活体对象引用（弱键）保留已达的最深档位；Invalid 不建基线、不占档，Dead 只返回退订。
/// </summary>
internal sealed class LockHealthPolicy : ILockHealthRules
{
    internal enum HealthStage
    {
        None = 0,
        Half = 1,
        Severe = 2,
        Dying = 3,
    }

    internal enum SampleKind
    {
        Invalid,
        Dead,
        Live,
    }

    sealed class Reached
    {
        internal bool HasBaseline;
        internal HealthStage Deepest;
        internal bool CriticalReached;

        // 语音的 25% 和 10% 之间还有一档 20% 的音效。关着时也记进度，打开后不补报。
        internal void Advance(HealthStage stage, bool critical, string? name = null)
        {
            bool announce = HasBaseline && stage > Deepest;
            bool cue = HasBaseline && (critical ? !CriticalReached : Deepest == HealthStage.None && stage >= HealthStage.Half);
            HasBaseline = true;
            if (stage > Deepest) Deepest = stage;
            CriticalReached |= critical;
            if (cue) EnemyHealthAlerts.Play(critical);
            if (announce && EnemyHealthAlerts.SpeechEnabled)
                SpeakHealth(DisplayName(name) + StageText(stage) + "。");
        }
    }

    // 弱键不会把已失锁、已销毁的敌人留在策略层。切换目标只移动监听，不删除这张历史表。
    ConditionalWeakTable<object, Reached> _reached = new();

    public void Reset()
    {
        _reached = new ConditionalWeakTable<object, Reached>();
    }

    /// <summary>零上限、非有限数、负血量或超过上限均不可信；回到满血的可靠读数不撤销历史。</summary>
    internal static SampleKind Classify(float hp, float max, out HealthStage stage)
    {
        stage = HealthStage.None;
        if (float.IsNaN(hp) || float.IsInfinity(hp) || float.IsNaN(max) || float.IsInfinity(max)) return SampleKind.Invalid;
        if (!(max > 0f) || hp < 0f || hp > max) return SampleKind.Invalid;
        if (hp == 0f) return SampleKind.Dead;
        double remaining = (double)hp / (double)max; // 不先取百分比、不四舍五入。
        stage = remaining <= 0.10 ? HealthStage.Dying
            : remaining <= 0.25 ? HealthStage.Severe
            : remaining <= 0.50 ? HealthStage.Half
            : HealthStage.None;
        return SampleKind.Live;
    }

    /// <summary>首次读到可靠值、换回一只已有历史的活敌人都静默；首次坏值留给下次可靠通知。</summary>
    public void BeginBinding(object target)
    {
        if (_reached.TryGetValue(target, out Reached? record)) record.HasBaseline = false;
    }

    public void Baseline(object target, float hp, float max)
    {
        var kind = Classify(hp, max, out HealthStage stage);
        if (kind != SampleKind.Live) return;
        var record = _reached.GetOrCreateValue(target);
        record.HasBaseline = false;
        record.Advance(stage, (double)hp / max <= 0.20);
    }

    /// <summary>每次真实血量属性通知只调用一次；返回 true 时调用方立即退订并忘掉这条命。</summary>
    public bool Observe(object target, string? name, float hp, float max)
    {
        var kind = Classify(hp, max, out HealthStage stage);
        if (kind == SampleKind.Invalid) return false;
        if (kind == SampleKind.Dead)
        {
            _reached.Remove(target);
            return true;
        }
        _reached.GetOrCreateValue(target).Advance(stage, (double)hp / max <= 0.20, name);
        return false;
    }

    /// <summary>死亡、销毁或整轮卸载时移除；仅换走一只仍活着的敌人不能调用这里。</summary>
    public void Forget(object target)
    {
        if (target != null) _reached.Remove(target);
    }

    internal static string StageText(HealthStage stage)
    {
        switch (stage)
        {
            case HealthStage.Half: return "半血";
            case HealthStage.Severe: return "重伤";
            case HealthStage.Dying: return "濒死";
            default: return "";
        }
    }

    internal static string DisplayName(string? name)
    {
        string value = name == null ? "" : name.Trim();
        return value.Length == 0 ? "敌人" : value;
    }

    /// <summary>48：主语音即时短句。</summary>
    public void AnnounceLocked(string? name)
    {
        A11yTolk.Speak(CombatText.Format("lock.start", DisplayName(name)), interrupt: true);
    }

    /// <summary>AD659-49 唯一出口：暂借现有即时读屏，将来换副语音只替换本方法，不动开关/订阅/基线。</summary>
    internal static void SpeakHealth(string text)
    {
        A11yTolk.Speak(text, interrupt: true);
    }
}
