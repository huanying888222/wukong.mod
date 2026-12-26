using CommB1;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod.Patches;

/// <summary>
/// 兵器铸造页（<c>UIWeaponBuild</c>，页 46 兵器铸造 / 47 角色兵器铸造）的**事件钩子**
/// （2026-10-08 六改：把 100ms 轮询换成游戏自己的回调）。
///
/// <para><b>为什么能这么做（反编译 <c>B1UI_GSE.Script.dll</c> 的
/// <c>B1UI.GSUI/UIWeaponBuild.cs</c> 实锤）</b>：这一页本来就把"选中件变了"绑好了——
/// <c>OnUIPageConstructImpl</c>（:128 那一批绑定就在它里面）里
/// <c>BindValueToCustom(DataStore.EquipDetailCompare.SelectEquipDetail.ItemId, OnChangeSelectDetailEquipItemId)</c>（:132）
/// ＝**右侧选中件变了**（列表跳格子、武器树挪光标都会走），
/// <c>DataStore.WeaponBuildPageType → OnChangeWeaponBuildPageType</c>（:130）＝**列表↔武器树切换**。</para>
///
/// <para>Uid 早于 ItemId 刷新。只在角色列表、且背包证实新实例与上次编号相同时处理 Uid。
/// 不同款仍等 ItemId，铸造和树视图也沿用原入口。</para>
///
/// <para>页面销毁不挂钩子：这一页离开后，别的页面激活那一下 <c>SceneMonitor.OnEvtUIActived</c>
/// 会走到 <c>WeaponBuildAnnouncer.NotifyPageActivated</c> 的收摊分支（<c>StopListening</c>），
/// 而事件本身出了这一页就不会再有（挂基类的销毁收尾没必要）。原来这里还写着"与 2 秒兜底 <c>Poll()</c>
/// 会收摊"——那支轮询已于 2026-10-10 §四.6·6.5 删除。</para>
///
/// <para><b>为什么按名字挂、每条自己 try/catch</b>：属性式 <c>[HarmonyPatch]</c> 补丁全在
/// <c>ModMain</c> 那一次 <c>PatchAll()</c> 里一起挂，任何一个目标找不到都会抛出去，连累后面所有
/// 补丁。这里照 <see cref="ChapterAwardPatch"/>/<see cref="BossRushSettlementPatch"/> 那套：
/// 每条自己 try/catch，挂不上只写一行警告、游戏里一切照旧。补丁按固定 owner id 挂，
/// 热重载时被现成的 <c>UnpatchAll(HarmonyId)</c> 摘干净，不会念两遍。</para>
/// </summary>
internal static class WeaponBuildPatch
{
    // 2026-10-11 清理：这里原来有一个 public static bool Mounted（"三条钩子是否都挂上了"），
    // 全仓没有任何一处读它——挂没挂全靠下面那行日志说，已删。

    /// <summary>挂补丁（ModMain.Init 在 PatchAll 之后调用）。</summary>
    public static void Apply(Harmony harmony)
    {
        CraftFocus.DetailUpdatesObserved = false;
        bool ok = true;
        ok &= Hook(harmony, "OnUIPageConstructImpl", nameof(H_Construct), "页面构造");
        ok &= Hook(harmony, "OnChangeSelectDetailEquipUid", nameof(H_RoleUidChanged), "同款武器实例变化");
        ok &= Hook(harmony, "OnChangeSelectDetailEquipItemId", nameof(H_SelectChanged), "右侧选中件变化");
        ok &= Hook(harmony, "OnChangeWeaponBuildPageType", nameof(H_PageTypeChanged), "列表↔武器树切换");
        ok &= HookDetailUpdated(harmony);
        A11yLog.Info(ok
            ? "[WeaponBuild] ✅ 事件钩子全挂上：选中件／同款实例／视图切换／构造／本轮详情完成（本页零定时器，不再轮询）"
            : "[WeaponBuild] ⚠ 有事件钩子没挂上（见上面各行）→ 本页已无轮询兜底；选中/视图对应部分不会念，"
              + "详情完成钩子失败时只退回收到的原名，不猜铸造/强化状态；把上面几行日志发我补挂点");
    }

    /// <summary>
    /// 动作计算可能在解锁变化时提前触发。兵器页仅接受选中事件之后的计算结果。
    /// 这是已有的游戏回调（原来由 DelayInvoke 驱动），不是新定时器；只做后置转发，
    /// 由两个既有 Announcer 各自核对“这是我的当前页的 SelectEquipDetail”后才继续。
    /// </summary>
    static bool HookDetailUpdated(Harmony harmony)
    {
        try
        {
            var target = AccessTools.Method(typeof(DSEquipDetail), "UpdateDetailActionType", Type.EmptyTypes);
            if (target == null)
            {
                A11yLog.Warning("[WeaponBuild] 找不到 DSEquipDetail.UpdateDetailActionType，本轮详情完成钩子未挂");
                return false;
            }
            var postfix = AccessTools.Method(typeof(WeaponBuildPatch), nameof(H_DetailUpdated));
            if (postfix == null)
            {
                A11yLog.Warning("[WeaponBuild] 找不到自身 H_DetailUpdated，本轮详情完成钩子未挂");
                return false;
            }
            harmony.Patch(target, postfix: new HarmonyMethod(postfix));
            CraftFocus.DetailUpdatesObserved = true;
            return true;
        }
        catch (Exception ex)
        {
            A11yLog.Error($"[WeaponBuild] 挂 DSEquipDetail.UpdateDetailActionType 异常（详情状态增强降级为仅原名）: "
                          + $"{ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    static bool Hook(Harmony harmony, string targetName, string hookName, string label)
    {
        try
        {
            var target = AccessTools.Method(typeof(UIWeaponBuild), targetName);
            if (target == null)
            {
                A11yLog.Warning($"[WeaponBuild] 找不到 UIWeaponBuild.{targetName}，钩子「{label}」未挂");
                return false;
            }
            var postfix = AccessTools.Method(typeof(WeaponBuildPatch), hookName);
            if (postfix == null)
            {
                A11yLog.Warning($"[WeaponBuild] 找不到自身 {hookName}，钩子「{label}」未挂");
                return false;
            }
            harmony.Patch(target, postfix: new HarmonyMethod(postfix));
            return true;
        }
        catch (Exception ex)
        {
            A11yLog.Error($"[WeaponBuild] 挂 UIWeaponBuild.{targetName} 异常（钩子「{label}」降级为不挂）: "
                          + $"{ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    static void H_RoleUidChanged(UIWeaponBuild __instance) => WeaponBuildAnnouncer.NotifyRoleUidChanged(__instance);

    /// <summary>页面构造完成（DataStore 与那一批绑定刚建好）→ 取基线，不播页名。</summary>
    static void H_Construct(UIWeaponBuild __instance) => WeaponBuildAnnouncer.NotifyPageBuilt(__instance);

    /// <summary>右侧选中件变了（<c>SelectEquipDetail.ItemId</c>，同一延迟刷里最后写入的那个）。</summary>
    static void H_SelectChanged(UIWeaponBuild __instance) => WeaponBuildAnnouncer.NotifySelectionChanged(__instance);

    /// <summary>列表↔武器树切换。</summary>
    static void H_PageTypeChanged(UIWeaponBuild __instance) => WeaponBuildAnnouncer.NotifyPageTypeChanged(__instance);

    /// <summary>本轮详情动作/材料算完（page 自己的候选详情与参照详情都会走到这里，由 Announcer 筛选）。</summary>
    static void H_DetailUpdated(DSEquipDetail __instance)
    {
        try
        {
            WeaponBuildAnnouncer.NotifyDetailUpdated(__instance);
            EquipBuildAnnouncer.NotifyDetailUpdated(__instance);
        }
        catch (Exception ex)
        {
            try { A11yLog.Warning($"[WeaponBuild] 本轮详情完成转发异常: {ex.GetType().Name}: {ex.Message}"); }
            catch { }
        }
    }
}
