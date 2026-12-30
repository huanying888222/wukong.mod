using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.BM.Features.Page;

namespace WkAccess.BM.UI;

/// <summary>
/// 行囊二级分类播报（2026-08-29）：行囊页内部有 物品/材料/泡制/炼制/任务 5 个分类，
/// 玩家按肩键切换分类时播报当前分类名。
/// 与 BagTabAnnouncer 的区别：那是角色主界面一级页签（行囊/披挂/修行/游记/设置，
/// 订 DSRoleMain.WorkingTab 这个<b>服务级单例</b>）；本类只管"行囊页内部"二级分类。
/// 2026-08-29 用户反馈：进入行囊页时首分类"用品"会打断"行囊"播报——改为首次进入
/// 只建基线不播报，等玩家在分类间切换时才报。
///
/// <para><b>2026-10-10 性能改造（计划 §四.5·5.2）</b>：原来由 XInputPoller 的 33ms 循环
/// 每拍取栈顶页、反射读 <c>DSBagMain.WorkingTab</c>；现在改订
/// <c>DSBagMain.WorkingTab</c> 的 <c>OnValueChanged</c>——
/// 但行囊页<b>不是保活页</b>（<c>B1GSUIMgr.cs:30 IsKeepAlive:false</c>），DataStore 每开一次
/// 新建，服务单例里也没有它（<c>GSDStoreSvc</c> 无 <c>GetDSBagMain</c>），
/// 所以必须"页面起来时订、关页时退"（挂 <c>UIBagMain.OnUIPageConstructImpl</c> 后置，
/// 游戏自己就在那里绑它，<c>UIBagMain.cs:92</c>）。</para>
/// </summary>
public static class BagSubTabAnnouncer
{
    public static event Action<string>? OnAnnounce;

    // ── 订阅句柄（2026-10-10：替掉 XInputPoller 33ms 那一趟投递）──
    static object? _page;                          // 当前行囊页实例（读 TxtDesc 用）
    static GSUIBiProp<EBagTab>? _tabProp;
    static GSUIBiProp<EBagTab>.ValueChangedHandler? _hTab;

    /// <summary>页面构造钩子调用（<c>BagMainPatch</c> 挂 UIBagMain.OnUIPageConstructImpl 后置）：
    /// 订 <c>DSBagMain.WorkingTab</c> 并按当前值建基线（进页面首分类不播）。</summary>
    public static void NotifyPageBuilt(object? page)
    {
        try
        {
            if (SceneMonitor.LoadingLocked || page == null) return;
            var ds = ReflectCache.FieldValue(page, "DataStore");
            var tabProp = ReflectCache.FieldValue(ds, "WorkingTab") as GSUIBiProp<EBagTab>;
            if (tabProp == null)
            {
                A11yLog.Warning("[BagSubTabAnnouncer] 找不到 DataStore.WorkingTab，本次订不上");
                return;
            }
            Unbind();
            _page = page;
            _tabProp = tabProp;
            _hTab ??= OnWorkingTabChanged;
            tabProp.OnValueChanged += _hTab;
            var raw = ReflectCache.BiPropValue(tabProp);
            PageRules.Current.Tabs.SetBaseline(raw == null ? null : Convert.ToInt32(raw));
            A11yLog.Info($"[BagSubTabAnnouncer] 已订 WorkingTab（当前 tab={PageRules.Current.Tabs.LastTab}）");
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[BagSubTabAnnouncer] 订 WorkingTab 失败: {ex.Message}");
        }
    }

    /// <summary>退订并复位基线（页面关闭 / 卸载 / 换实例前；幂等）。</summary>
    public static void Unbind()
    {
        if (_tabProp == null && _page == null) return;
        try { if (_tabProp != null && _hTab != null) _tabProp.OnValueChanged -= _hTab; } catch { }
        _tabProp = null;
        _page = null;
        PageRules.Current.Tabs.Reset();
        PageRules.Current.Focus.Reset();   // 离开行囊页作废吞标记
    }

    /// <summary>页面开/关通知（SceneMonitor.OnEvtUIActived 调用，放在 SetPageActive 之后）：
    /// 行囊页关了 → 退订（原来靠 33ms 轮询每拍判"行囊页没开"来复位，那趟投递已删）。</summary>
    public static void OnAnyPageActivityChanged(bool bagActivated)
    {
        try
        {
            if (!GameState.IsPageOpen((int)EnPageID.BagMain)) Unbind();
            // Prebuilt while locked. The activation can be the first live
            // event for this instance even when WorkingTab never changed.
            else if (bagActivated) RebindOnBagTabEnter();
        }
        catch { }
    }

    /// <summary>切回行囊页签时补挂（2026-12-14 修实机 bug）：行囊 ↔ 披挂 来回切时页面实例是
    /// <b>复用</b>的（不走 <c>OnUIPageConstructImpl</c>，日志里「缓存页面」和「已订」两行都不出现），
    /// 而离开行囊那一拍一级页签会把行囊从页面账里注销 → <see cref="OnAnyPageActivityChanged"/> 把这里的
    /// 订阅退掉；回来又没人重挂，于是 Z/C 切分类从此不念（实机 11:43:55 那次）。
    /// 由 <see cref="BagTabAnnouncer"/> 在"进入背包分类: 行囊"那一拍调用。
    /// <b>幂等、零轮询</b>：订阅还挂着直接返回；没挂着就从游戏页账里取现存实例重订
    /// （<see cref="NotifyPageBuilt"/> 内部先退再订，并按当前分类重建基线——所以切回来不会立刻
    /// 多念一句当前分类）。页面还没建出来时这里取不到，构造钩子那一条路会兜住。</summary>
    public static void RebindOnBagTabEnter()
    {
        try
        {
            if (SceneMonitor.LoadingLocked) return;
            var page = PageRules.Current.FindPage((int)EnPageID.BagMain);
            if (page == null) return;   // 页面还没建出来，构造钩子那条路会兜住
            if (ReferenceEquals(page, _page) && IsSameTabProp(page)) return;   // 同一个页面、同一个订阅对象：不用管
            NotifyPageBuilt(page);
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[BagSubTabAnnouncer] 切回行囊补挂失败: {ex.Message}");
        }
    }

    /// <summary>这个页面实例当前的 <c>DataStore.WorkingTab</c> 是不是我们正订着的那个对象
    /// （不是 = 游戏把 DataStore 换新的了，旧订阅等于挂在死对象上，必须重订）。</summary>
    static bool IsSameTabProp(object page)
    {
        try
        {
            if (_tabProp == null) return false;
            var ds = ReflectCache.FieldValue(page, "DataStore");
            var prop = ReflectCache.FieldValue(ds, "WorkingTab") as GSUIBiProp<EBagTab>;
            return ReferenceEquals(prop, _tabProp);
        }
        catch { return false; }
    }

    /// <summary>分类变化回调（游戏线程：跑在 SetValue 里，必须整体 try/catch）。</summary>
    static void OnWorkingTabChanged(ChangeReason reason, EBagTab oldValue, EBagTab newValue)
    {
        try
        {
            if (SceneMonitor.LoadingLocked || _page == null || !GameState.IsPageOpen((int)EnPageID.BagMain) ||
                !ReferenceEquals(_page, PageRules.Current.FindPage((int)EnPageID.BagMain)) || !IsSameTabProp(_page)) return;
            // 关键：枚举是装箱值，不能用 (int) 直转，必须 Convert
            int tab = Convert.ToInt32(newValue);
            if (PageRules.Current.Tabs.OnTabChanged(tab) != PageBagTabDecision.Announce) return;

            // 名字：读游戏自己显示的 TxtDesc（官方中文，反编译实锤 1889+tab 词条，不硬编码）
            var name = PageRules.Current.Tabs.ResolveName(
                ReadWidgetText(ReflectCache.FieldValue(_page, "TxtDesc")), tab);

            A11yLog.Info($"[BagSubTabAnnouncer] 行囊分类: {name} (tab={tab})");
            OnAnnounce?.Invoke(name);
            PageRules.Current.Focus.Arm(DateTime.Now);    // 吞下一个首格子（分类名播报后首格物品名会截断它）
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[BagSubTabAnnouncer] 异常: {ex.Message}");
        }
    }

    /// <summary>聚焦入口（UIFocusBuffer 调用）。返回 true = 吞掉本次格子朗读（只吞首格物品名，不负责播报）。</summary>
    public static bool NotifyFocusEnter(string className)
    {
        try
        {
            return PageRules.Current.Focus.ShouldEat(className, () => GameState.IsPageOpen((int)EnPageID.BagMain), () => DateTime.Now);
        }
        catch { return false; }
    }

    static string? ReadWidgetText(object? w)
    {
        try
        {
            if (w == null) return null;
            var m = w.GetType().GetMethod("GetText", Type.EmptyTypes);
            var s = m?.Invoke(w, null)?.ToString();
            if (!string.IsNullOrEmpty(s)) return s;
            var p = w.GetType().GetProperty("Text");
            return p?.GetValue(w)?.ToString();
        }
        catch { return null; }
    }
}
