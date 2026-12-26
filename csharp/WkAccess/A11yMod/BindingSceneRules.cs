using System;
using System.Collections.Generic;

namespace WkAccess.A11yMod;

internal static partial class BindingScene
{
    internal const string ReservedExitId = "fixed.escape";
    internal const string ReservedBackId = "fixed.backspace";
    static readonly ModAction ReservedSound = new ModAction { Id = "fixed.sound.navigation", Name = "提示音菜单操作" };
    static readonly ModAction ReservedExit = new ModAction { Id = ReservedExitId, Name = "固定退出键" };
    static readonly ModAction ReservedBack = new ModAction { Id = ReservedBackId, Name = "固定返回键" };

    const BindingContext W = BindingContext.World;
    const BindingContext UI = BindingContext.Inventory | BindingContext.EquipMain | BindingContext.BagMain
        | BindingContext.Shop | BindingContext.Craft | BindingContext.Shenhou | BindingContext.Collection
        | BindingContext.Settlement | BindingContext.NativeSettings | BindingContext.OtherNativeUi;
    const BindingContext E = W | UI | BindingContext.StoryMenu | BindingContext.ModSettings
        | BindingContext.SoundPreviewReady | BindingContext.Review | BindingContext.Help | BindingContext.PlayerAttrMenu;
    const BindingContext MS = BindingContext.ModSettings | BindingContext.SoundPreviewReady;
    const BindingContext RV = BindingContext.Review;
    const BindingContext NS = BindingContext.NativeSettings;
    const BindingContext ST = BindingContext.StoryMenu;
    const BindingContext PA = BindingContext.PlayerAttrMenu;
    const BindingContext EQ = BindingContext.EquipMain;
    const BindingContext SP = BindingContext.SoundPreviewReady;

    sealed class Rule
    {
        internal BindingContext Keyboard;
        internal BindingContext Gamepad;
    }

    static readonly Dictionary<string, Rule> Rules = BuildRules();

    static Dictionary<string, Rule> BuildRules()
    {
        var d = new Dictionary<string, Rule>(StringComparer.Ordinal);
        void R(string id, BindingContext keyboard, BindingContext gamepad)
            => d.Add(id, new Rule { Keyboard = keyboard, Gamepad = gamepad });
        void WorldBoth(string id) => R(id, W, W);

        // 扫描/方位/世界状态：严格的世界场景。手柄可另绑，未绑只是 GetLabel 为 null，不是场景禁用。
        WorldBoth("kb.scan.interact");
        WorldBoth("kb.scan.interactBack");
        WorldBoth("kb.scan.building");
        WorldBoth("kb.scan.buildingBack");
        WorldBoth("kb.scan.enemy");
        WorldBoth("kb.scan.enemyBack");
        WorldBoth("kb.speak.heading");
        WorldBoth("kb.speak.nextnode");
        WorldBoth("kb.speak.status");
        WorldBoth("kb.speak.staminaEnergy");
        WorldBoth("kb.speak.vigorFabao");
        WorldBoth("kb.speak.vitals");
        WorldBoth("kb.fps.realtime");
        WorldBoth("kb.beacon.toggle");
        R("kb.speak.coords", W | UI, W | UI);
        R("kb.speak.itemDesc", UI, UI);
        R("kb.speak.fps", E, E);
        R("kb.ui.playerAttr", EQ | PA, EQ | PA);
        // 手柄旧路允许原生界面里刷新；键盘只在世界且非输入页。导航进行中的可执行前提由动作层再核。
        R("kb.route.repath", W, W | UI);
        R("kb.menu.story", W | ST, W | ST);
        R("kb.menu.settings", W | MS | RV, W | MS | RV);
        R("kb.menu.descriptionExport", W, W);
        R("kb.item.wheelUp", W, W);
        R("kb.item.wheelDown", W, W);
        R("kb.camera.recenter", W, W);
        R("kb.world.lock", W, W);
        R("kb.lock.teleport", W, W);
        R("kb.lock.unlockAll", E, E);
        R("kb.item.left", W, BindingContext.None);
        R("kb.item.up", W, BindingContext.None);
        R("kb.item.right", W, BindingContext.None);
        R("kb.item.down", W, BindingContext.None);
        // 帮助只对可提供页面事实的原生界面/Mod弹层许可；纯战斗HUD没有可查询页面，不占世界键。
        R("kb.ui.help", E & ~W, E & ~W);
        R("kb.menu.history", W | RV | NS, W | RV | NS);

        // 仅有手柄的操作；键盘仍按旧原生键，不登记这条 ID 的键盘绑定。
        foreach (string id in new[]
                 {
                     "kb.lock.landmark", "kb.teleport.landmark", "kb.stance.heavy", "kb.lock.interact",
                     "kb.teleport.interact", "kb.stance.poke", "kb.lock.enemy", "kb.teleport.enemy",
                     "kb.cloud.toggle", "kb.stance.prop",
                 }) R(id, BindingContext.None, W);

        // 第六批补查项：路标声呐同一个 ID 键盘只在世界退格生效，菜单退格仍是固定返回。
        WorldBoth("kb.sonar.waypoint");
        R("kb.sound.preview", SP, SP);
        foreach (string id in new[]
                 {
                     "kb.camera.left", "kb.camera.right", "kb.camera.up", "kb.camera.down",
                     "kb.hold.mouseLeft", "kb.hold.mouseRight", "kb.hold.leftShift", "kb.hold.leftCtrl",
                 }) WorldBoth(id);
        return d;
    }

    static BindingContext Mask(string id, bool gamepad)
    {
        if (string.IsNullOrEmpty(id) || !Rules.TryGetValue(id, out var r)) return BindingContext.None;
        return gamepad ? r.Gamepad : r.Keyboard;
    }

    /// <summary>只供交付矩阵/专项逐行核对；与 Allows、Overlaps 共用同一张规则表，不是第二份策略。</summary>
    internal static BindingContext PageMask(string id, bool gamepad) => Mask(id, gamepad);

    /// <summary>该动作在该设备上是否允许落在此页面。未登记 ID、设备不支持、确认/录入/只读表一律拒绝。</summary>
    internal static bool Allows(string id, bool gamepad, BindingContext context)
    {
        if (context == BindingContext.None || (context & (BindingContext.ConfirmPage | BindingContext.ReadOnlyTable)) != 0)
            return false;
        BindingContext mask = Mask(id, gamepad);
        if (mask == BindingContext.None) return false;
        if ((context & mask) != 0) return true;
        // 兼容旧调用方只给粗类 Inventory（不知道具体页）的请求；Current 从不产生这种无细位的状态。
        return context == BindingContext.Inventory && (mask & UI) != BindingContext.None;
    }

    /// <summary>两个功能在指定设备上有没有共同可触发页面；与此刻 Current 无关，所以编辑页打开时仍能报占用。</summary>
    internal static bool Overlaps(string firstId, string secondId, bool gamepad)
    {
        BindingContext a = Mask(firstId, gamepad), b = Mask(secondId, gamepad);
        return a != BindingContext.None && b != BindingContext.None && (a & b) != BindingContext.None;
    }

    /// <summary>
    /// 给 ModBindingCore.FindConflictKeyboardUnsafe 的固定返回保护。Esc 是全局固定退出；退格在菜单/界面
    /// 是固定返回，世界里的退格只归 kb.sonar.waypoint。手柄 B 由输入优先级处理且允许组合，不在此一刀切。
    /// </summary>
    internal static ModAction? ReservedConflict(ModAction target, ModKeyChord candidate)
    {
        if (candidate == null || target == null) return null;
        if (target.Id == "kb.sound.preview" && candidate.Key is
            "Up" or "Down" or "Left" or "Right" or "Enter" or "E" or "Home" or "End" or "PageUp" or "PageDown")
            return ReservedSound;
        if (candidate.Key == "Escape") return ReservedExit;
        if (candidate.Key == "BackSpace" && target.Id != "kb.sonar.waypoint") return ReservedBack;
        return null;
    }
}
