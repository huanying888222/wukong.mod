using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using b1;
using b1.Plugins.GSInput;
using WkAccess.BM;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

/// <summary>
/// AD659-06 操作场景与动态提示的唯一策略端。只在既有输入事件或查询时读取当前状态，不缓存页面、
/// 不建定时器/线程/订阅，不执行动作。Current 的细页面位只描述此刻；Overlaps 只看两个动作
/// 在所有可执行页面上是否可能撞到同一输入，绝不取决于此刻正打开哪一页。
/// </summary>
internal static partial class BindingScene
{
    static int _inputDevice = -1; // -1：尚无本模组事件，向游戏自己的最近输入设备查询；0 键盘；1 手柄。
    /// <summary>
    /// 此刻的页面。优先级：失焦 → 改键/文本录入（None）→ 确认弹框 → 只读表 → 帮助 → 复查 →
    /// F3/属性菜单/剧情菜单 → 原生页面（先校验显示、焦点、文本录入，再按页 ID 细分）→ 世界 HUD。
    /// 没有焦点或处于标题时只允许白名单上的原生页详情。未知页和隐藏页不开放详情。
    /// </summary>
    internal static BindingContext Current()
    {
        if (BindingInput.Loading || !GameWindow.IsForeground()) return BindingContext.None;
        if (ModBindingCore.IsCapturing || NativeKeySettings.Capturing || PadTableRuntime.IsEditorActive)
            return BindingContext.None;

        if (ConfirmSpeaker.IsHandling || AnyVisible(EnPageID.Confirm, EnPageID.ConfirmThree,
                EnPageID.ShaderCompilingConfirm, EnPageID.GMConfirm))
            return WithRoute(BindingContext.ConfirmPage);
        if (PadTableRuntime.IsReading) return WithRoute(BindingContext.ReadOnlyTable);
        if (PageHelpAction.IsOpen) return WithRoute(BindingContext.Help);
        if (ReviewMode.IsOpen) return WithRoute(RV);
        if (SettingsMenu.IsOpen)
            return WithRoute(BindingContext.ModSettings);
        if (PlayerAttrMenu.IsOpen) return WithRoute(PA);
        if (NavMenu.CurrentMode == NavMenu.Mode.TeleportConfirm) return WithRoute(BindingContext.ConfirmPage);
        if (NavMenu.CurrentMode == NavMenu.Mode.Selecting) return WithRoute(ST);

        if (!GameState.IsInGame) return NativeDetails(false);

        var page = GSG.UIMgr?.GetStackTopUIPage();
        if (page == null) return GameState.IsBattleMainShowing ? WithRoute(W) : BindingContext.None;

        bool showing;
        try { showing = page.IsShowing.Value; }
        catch { showing = false; }
        if (!showing) return GameState.IsBattleMainShowing ? WithRoute(W) : BindingContext.None;

        string type = page.GetType().Name;
        if (type is "UIBattleMain" or "UIBattleMainCon" or "UIBattle" or "UIHUD")
            return GameState.IsBattleMainShowing ? WithRoute(W) : BindingContext.None;

        if (HasEditableText(page)) return BindingContext.None;
        object? focus;
        try { focus = page.GetFocusWidgetBtn(); }
        catch { focus = null; }
        var kind = PageKind(page.PageID);
        return focus != null && kind != BindingContext.None ? WithRoute(kind) : NativeDetails(true);
    }

    static BindingContext WithRoute(BindingContext context)
    {
        if (!GameState.IsInGame) return BindingContext.None;
        return RouteFollower.IsFollowing ? context | BindingContext.Navigating : context;
    }

    static BindingContext NativeDetails(bool inGame)
    {
        try
        {
            // 与详情读取共用顶层、可见、活动窗口及游戏线程校验。录入框仍优先。
            var page = NativeUI.NativePages.Current();
            if (page == null || HasEditableText(page)) return BindingContext.None;
            var focus = page.GetFocusWidgetBtn();
            bool focused = NativeUI.StartupWidgets.Visible(focus) && focus.GSButtonStat != ButtonStat.Hide;
            return DetailContext((EnPageID)page.PageID, inGame, focused);
        }
        catch { return BindingContext.None; }
    }

    static bool AnyVisible(params EnPageID[] pages)
    {
        try
        {
            foreach (var page in pages) if (GameState.IsPageOpen((int)page)) return true;
        }
        catch { }
        return false;
    }

    static bool HasEditableText(GSUIPage page)
    {
        try
        {
            // 与 KeyFocusReclaim 的保护闸同源；查不到时宁可挡住动作，也不把字母键送进输入框。
            var method = typeof(GSUIPage).GetMethod("HasEditableText",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return method == null || !(method.Invoke(page, null) is bool editable) || editable;
        }
        catch { return true; }
    }

    // 只列真实游戏界面。死亡、过场、加载、未知弹层不进这张白名单：未知 = 禁止主动功能，不是背包。
    static BindingContext PageKind(int pageId)
    {
        var id = (EnPageID)pageId;
        switch (id)
        {
            case EnPageID.EquipMain:
                return BindingContext.Inventory | BindingContext.EquipMain;
            case EnPageID.BagMain:
                return BindingContext.Inventory | BindingContext.BagMain;
            case EnPageID.Shop:
            case EnPageID.EquipShop:
                return BindingContext.Inventory | BindingContext.Shop;
            case EnPageID.WeaponBuild:
            case EnPageID.RoleWeaponBuild:
            case EnPageID.EquipBuild:
            case EnPageID.SoulSkillStrength:
            case EnPageID.Alchemy:
            case EnPageID.MedicineRecipe:
                return BindingContext.Inventory | BindingContext.Craft;
            case EnPageID.NpcInteract:
            case EnPageID.HuluStrength:
            case EnPageID.WineStrength:
            case EnPageID.SoakingMain:
                return BindingContext.Inventory | BindingContext.Shenhou;
            case EnPageID.CollectionMain:
            case EnPageID.TravelNotesMain:
                return BindingContext.Inventory | BindingContext.Collection;
            case EnPageID.ChapterAward:
            case EnPageID.BossRushSettlement:
            case EnPageID.BossIterationsAward:
                return BindingContext.Inventory | BindingContext.Settlement;
            case EnPageID.Setting:
            case EnPageID.InitSetting:
            case EnPageID.SettingInputKeyBoard:
            case EnPageID.SettingScreenDetail:
            case EnPageID.BrightnessSetting:
            case EnPageID.HDRSetting:
                return BindingContext.Inventory | BindingContext.NativeSettings;
            case EnPageID.RoleMain:
            case EnPageID.ShrineMain:
            case EnPageID.TalentMain:
            case EnPageID.LearnTalent:
            case EnPageID.LearnLegacyTalent:
            case EnPageID.Map:
            case EnPageID.SoulSkillCollect:
            case EnPageID.Farm:
            case EnPageID.EditionAward:
            case EnPageID.BossReChallengeMain:
            case EnPageID.BossIterationsMain:
                return BindingContext.Inventory | BindingContext.OtherNativeUi;
            default:
                return BindingContext.None;
        }
    }

    /// <summary>未绑定时不回落到旧键名。</summary>
    internal static string? Label(string id, bool gamepad) => BindingKeyText.Label(id, gamepad);

    /// <summary>当前最近输入设备。事件入口调用 Observe；尚未收到本轮输入时查询游戏原生最近输入。</summary>
    internal static BindingDevice InputDevice
    {
        get
        {
            int observed = Volatile.Read(ref _inputDevice);
            if (observed == 0) return BindingDevice.Keyboard;
            if (observed == 1) return BindingDevice.Gamepad;
            return QueryGameDevice();
        }
    }

    internal static bool IsGamepadActive => InputDevice == BindingDevice.Gamepad;

    /// <summary>事件更新入口：只有真实收到键盘/手柄输入的游戏线程入口才调用；不自动把翻页键当设备切换。</summary>
    internal static void Observe(bool gamepad) => Volatile.Write(ref _inputDevice, gamepad ? 1 : 0);

    internal static void ResetDevice() => Volatile.Write(ref _inputDevice, -1);

    internal static BindingDevice QueryGameDevice()
    {
        try { return BGW_EnhancedInputMgrV2.GetCurrentInputType() == EGSInputType.Gamepad ? BindingDevice.Gamepad : BindingDevice.Keyboard; }
        catch { return BindingDevice.Keyboard; }
    }

}
