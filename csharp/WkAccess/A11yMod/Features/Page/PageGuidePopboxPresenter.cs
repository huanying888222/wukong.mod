using System.Runtime.CompilerServices;
using WkAccess.A11y;
using WkAccess.BM.Features.Page;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod.Features.Page;

/// <summary>每次显示独立防重。已退场的实例只有在重新激活时才能恢复。</summary>
internal static class PageGuidePopboxPresenter
{
    static readonly PageGuidePopboxPolicy Policy = new();
    // 不能让播报延长游戏页面寿命。旧页存活多久，对它的迟到通知就防护多久。
    static readonly ConditionalWeakTable<GSUIPage, object> Retired = new();
    static WeakReference<GSUIPage>? _current;

    internal static void Connect() => GuidePopboxSpeaker.Connect(Reset, Activate, Update);

    static GSUIPage? Current()
        => _current != null && _current.TryGetTarget(out var page) ? page : null;

    static bool IsRetired(GSUIPage page) => Retired.TryGetValue(page, out _);

    static void Reset()
    {
        var old = Current();
        if (old != null) Retired.GetOrCreateValue(old);
        _current = null;
        Policy.ResetContent();
    }

    static void Activate()
    {
        var page = PageGuidePopboxReader.FindShowingPage(Current(), IsRetired);
        if (page == null) return; // 正文可能已到，显示列表仍在更新。此时不清基准。
        Retired.Remove(page);
        Present(page);
    }

    static void Update(GSUIPage? page)
    {
        var current = Current();
        if (page == null)
        {
            if (current == null) return;
            page = current;
        }
        if (!PageGuidePopboxReader.IsGuide(page) || IsRetired(page)) return;
        // 已绑定时，别的实例只能通过激活接管。无当前页时允许新实例正文先到。
        if (current != null && !ReferenceEquals(current, page)) return;
        Present(page);
    }

    static void Present(GSUIPage page)
    {
        if (!ReferenceEquals(Current(), page))
        {
            Reset();
            _current = new WeakReference<GSUIPage>(page);
        }
        var decision = Policy.Evaluate(PageGuidePopboxReader.Read(page));
        if (!decision.Announce || decision.Text == null) return;
        A11yLog.Info($"[GuidePopbox] 朗读: {decision.Text}");
        SpeechHistory.AddGuidance(decision.Text);
        try { GuidePopboxSpeaker.Publish(decision.Text); }
        catch (Exception ex) { A11yLog.Warning($"[GuidePopbox] 提交失败: {ex.GetType().Name}"); }
    }
}
