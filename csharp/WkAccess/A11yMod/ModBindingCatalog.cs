using System;
using System.Collections.Generic;

namespace WkAccess.A11yMod;

/// <summary>
/// 第五批改键基础的动作目录。它记录“人主动触发的功能”，不是按键清单：
/// 同一个键在不同设备、不同手势上承载的独立功能，各有稳定 ID，便于分别改键。
///
/// <para>键盘 28 条来自当前 KeyBindings.RegisterAll 中 playerEditable 的条目，ID 与默认
/// 修饰键一字不改。手柄的短按/长按/双击/三连来自 XInputPoller 的实际分发；带
/// “类型一/类型二”的两套状态键默认值同时登记在 DefaultGamepadB/DefaultGamepadA。</para>
///
/// <para>学生 1—3 约定的六个新 ID 默认未分配；其中 kb.ui.help 的手柄默认已由玩家决定为
/// 未绑定，恢复默认仍为空。没有为了填表而发明临时默认键。</para>
/// </summary>
internal static class ModBindingCatalog
{
    const BindingModifier Any = BindingModifier.Any;
    const BindingModifier No = BindingModifier.No;
    const BindingModifier Yes = BindingModifier.Yes;
    const BindingContext World = BindingContext.World;
    const BindingContext Inventory = BindingContext.Inventory;
    const BindingContext Story = BindingContext.StoryMenu;
    const BindingContext ModSettings = BindingContext.ModSettings;
    const BindingContext Review = BindingContext.Review;
    const BindingContext Help = BindingContext.Help;
    const BindingContext NativeSettings = BindingContext.NativeSettings;
    const BindingContext Attr = BindingContext.PlayerAttrMenu;

    internal static IReadOnlyList<ModAction> Build()
    {
        var list = new List<ModAction>();
        ModKeyChord K(string key, BindingModifier shift = Any, BindingModifier ctrl = Any, BindingModifier alt = Any)
            => new(key, shift, ctrl, alt);
        ModPadBinding P(string control, BindingGesture gesture) => ModPadBinding.Create(control, null, gesture)!;

        void Add(string id, string name, string group, ModKeyChord? defaultKey, string source, string timing,
            BindingContext? kbScopes = null, ModPadBinding? defaultPad = null, ModPadBinding? defaultPadTypeA = null,
            BindingContext? padScopes = null, bool keyboard = true, bool gamepad = true, bool coreKeyboard = false,
            bool coreGamepad = false, string migration = "")
        {
            list.Add(new ModAction
            {
                Id = id, Name = name, Group = group, DefaultKeyboard = defaultKey,
                DefaultGamepadB = defaultPad, DefaultGamepadA = defaultPadTypeA,
                SupportsKeyboard = keyboard, SupportsGamepad = gamepad,
                KeyboardScopes = kbScopes ?? World, GamepadScopes = padScopes ?? World,
                CoreNativeKeyboard = coreKeyboard,
                CoreNativeGamepad = coreGamepad,
                Source = source, Timing = timing,
                Migration = migration.Length == 0 ? (coreKeyboard ? "本组新接口" : "统一绑定分发") : migration,
            });
        }

        // ── 扫描：旧键表的扫描 6 条，默认与修饰键逐条保持。手柄三个方向短按同功能。 ──
        string scanTiming = "按下沿；键盘入游戏线程队列；手柄在有效短按松开沿即时触发";
        Add("kb.scan.interact", "扫描交互物", "扫描", K("O", No), "KeyboardHotkeys.InteractScan / NavMenu.OnInteractScanKey", scanTiming,
            defaultPad: P("Right", BindingGesture.Tap));
        Add("kb.scan.interactBack", "反向扫描交互物", "扫描", K("O", Yes), "KeyboardHotkeys.InteractScanBack", "按下沿");
        Add("kb.scan.building", "扫描建筑", "扫描", K("U", No), "KeyboardHotkeys.BuildingScan / NavMenu.OnShortPress", scanTiming,
            defaultPad: P("Left", BindingGesture.Tap));
        Add("kb.scan.buildingBack", "反向扫描建筑", "扫描", K("U", Yes), "KeyboardHotkeys.BuildingScanBack", "按下沿");
        Add("kb.scan.enemy", "扫描怪物", "扫描", K("I", No), "KeyboardHotkeys.EnemyScan / EnvironmentScanSpeaker.OnEnemyScanKey", scanTiming,
            defaultPad: P("Down", BindingGesture.Tap));
        Add("kb.scan.enemyBack", "反向扫描怪物", "扫描", K("I", Yes), "KeyboardHotkeys.EnemyScanBack", "按下沿");

        // ── 播报与技能查询。 ──
        Add("kb.speak.heading", "报声呐方位", "播报", K("Backslash", No, alt: No), "KeyboardHotkeys.SpeakBeaconHeading / NavMenu.OnUpShortPress", "按下沿；手柄为世界内有效短按松开沿",
            defaultPad: P("Up", BindingGesture.Tap));
        Add("kb.speak.nextnode", "报节点方位", "播报", K("RightBracket"), "KeyboardHotkeys.SpeakNextNode", "按下沿");
        Add("kb.speak.coords", "报当前坐标", "播报", K("Backslash", Yes), "KeyboardHotkeys.SpeakCoords", "按下沿；世界与背包等界面均可能响应", kbScopes: World | Inventory, padScopes: World | Inventory);
        Add("kb.speak.status", "报自己状态", "播报", K("H", No, alt: No), "KeyboardHotkeys.SpeakSelfStatus / BattleSpeaker.OnStatusKeyShortPress", "按下沿；手柄在有效松开沿，类型二 X／类型一 RB 短按",
            defaultPad: P("X", BindingGesture.Tap), defaultPadTypeA: P("RB", BindingGesture.Tap));
        Add("kb.speak.staminaEnergy", "报气力神力", "播报", K("H", Yes), "KeyboardHotkeys.SpeakStaminaEnergy / BattleSpeaker.OnStaminaEnergyKeyShortPress", "按下沿；手柄在有效松开沿识别双击",
            defaultPad: P("X", BindingGesture.Double), defaultPadTypeA: P("RB", BindingGesture.Double));
        Add("kb.speak.vigorFabao", "报元气", "播报", K("H", No, No, Yes), "KeyboardHotkeys.SpeakVigorFabao / BattleSpeaker.OnVigorFabaoKeyShortPress", "按下沿；手柄在有效松开沿识别三连",
            defaultPad: P("X", BindingGesture.Triple), defaultPadTypeA: P("RB", BindingGesture.Triple));
        Add("kb.speak.vitals", "报锁定目标血量", "播报", K("Y", ctrl: No), "KeyboardHotkeys.SpeakLockVitals", "按下沿");
        Add("kb.speak.itemDesc", "念物品描述", "播报", K("N"), "KeyBindings.OnDescKey / KeyBindings.SpeakCurrentItemDescription", "按下沿；手柄默认 Y 使用统一分发，在支持页面当次查询",
            kbScopes: Inventory | NativeSettings, defaultPad: P("Y", BindingGesture.Tap), padScopes: Inventory | NativeSettings);
        Add("kb.speak.fps", "播报帧率", "播报", K("F1", ctrl: No, alt: No), "KeyboardHotkeys.SpeakFps", "按下沿；前台检查后读当前帧率", kbScopes: BindingContext.EditableAll);
        Add("kb.fps.realtime", "实时帧率播报", "播报", K("F1", No, Yes, No), "KeyboardHotkeys.ToggleRealtimeFps", "按下沿切换", kbScopes: BindingContext.EditableAll, padScopes: BindingContext.EditableAll);
        Add("kb.beacon.toggle", "声呐信标开关", "播报", K("Backslash", alt: Yes), "KeyboardHotkeys.ToggleBeacon", "按下沿；受战斗主界面闸与前台检查");

        // ── 菜单与导航。 ──
        Add("kb.ui.playerAttr", "属性菜单（披挂页）", "菜单与导航", K("L"), "KeyboardHotkeys.TogglePlayerAttrMenu / PlayerAttrMenu.Toggle", "按下沿；仅披挂页；手柄 L3 单击与双击路由有旧优先级",
            kbScopes: Inventory | Attr, defaultPad: P("L3", BindingGesture.Tap), padScopes: Inventory | Attr);
        Add("kb.route.repath", "重刷导航路线", "菜单与导航", K("Tab", alt: No), "KeyboardHotkeys.RepathRoute / RouteFollower.RequestRepath", "按下沿；键盘只在导航且非输入页，手柄为导航中 L3 双击且不挡输入页",
            defaultPad: P("L3", BindingGesture.Double), padScopes: World | Inventory);
        Add("kb.menu.story", "剧情站点菜单", "菜单与导航", K("F2"), "KeyBindings.OnStoryMenuKey / NavMenu.OnUpLongPress", "按下沿开关；手柄上键长按500毫秒。菜单内上下/确认/退出固定",
            kbScopes: World | Story, defaultPad: P("Up", BindingGesture.Hold), padScopes: World | Story);
        Add("kb.menu.settings", "设置菜单", "菜单与导航", K("F3"), "KeyBindings.OnMenuKey / SettingsMenu.Toggle", "按下沿开关；设置开着时负责关闭，复查开着时仍先关复查", kbScopes: World | ModSettings | Review, padScopes: World | ModSettings | Review);
        Add("kb.menu.descriptionExport", "导出口述测试记录", "菜单与导航", K("F8"), "NarrationFeedback.ExportFromUserAction", "按下沿执行导出", kbScopes: BindingContext.EditableAll, padScopes: BindingContext.EditableAll);
        Add("kb.item.wheelUp", "丹药格往前", "快捷格", K("PageUp"), "MouseHoldKeys.WheelUp", "按下沿投滚轮上一格；复查门内固定翻阅优先");
        Add("kb.item.wheelDown", "丹药格往后", "快捷格", K("PageDown"), "MouseHoldKeys.WheelDown", "按下沿投滚轮下一格；复查门内固定翻阅优先");
        Add("kb.camera.recenter", "视角回中", "菜单与导航", K("Semicolon"), "CameraTurnKeys.RequestRecenter", "按下沿；手柄 R3 双击在第二次松开沿触发",
            defaultPad: P("R3", BindingGesture.Double));
        Add("kb.sound.preview", "试听当前提示音", "菜单与导航", K("V", No, No, No), "SettingsMenu.PreviewCurrentSound / SoundMenuGamepadInput.ObserveLeftTrigger", "提示音子菜单内按下沿试听当前项；原键盘 V、手柄 LT 均按下试听", kbScopes: ModSettings, padScopes: ModSettings, defaultPad: P("LT", BindingGesture.Tap));

        // ── 世界锁与传送。 ──
        Add("kb.world.lock", "锁定目标", "菜单与导航", K("Enter", No, No, No), "KeyboardHotkeys.LockScannedTarget", "按下沿；按最后扫到的类型锁/解锁；门内回车固定确认优先");
        Add("kb.lock.teleport", "传送到锁定目标", "菜单与导航", K("Enter", Yes, No, No), "KeyboardHotkeys.TeleportToLockedTarget", "按下沿；世界内即时，免询问，受 WorldKeyOk/CG/前台");
        Add("kb.lock.unlockAll", "解锁全部目标", "菜单与导航", K("Enter", No, No, Yes), "NavMenu.UnlockAll", "键盘按下沿；手柄 R3 长按500毫秒并在松开前到点触发，受输入页/菜单闸",
            kbScopes: BindingContext.EditableAll, defaultPad: P("R3", BindingGesture.Hold));

        // ── 第 28/29/32 项约定：学生 1—3 的六个动作。默认开发期保持未分配。 ──
        Add("kb.item.left", "快捷使用左槽", "跨组动作", null, "QuickSlotAction.TryUse", "按下沿回调；true=已消费，不代表槽已成功使用；原生槽索引3",
            keyboard: true, gamepad: false, coreKeyboard: true, migration: "本次只交核心接口与适配器回放；正式页面下一批");
        Add("kb.item.up", "快捷使用上槽", "跨组动作", null, "QuickSlotAction.TryUse", "按下沿回调；true=已消费，不代表槽已成功使用；原生槽索引0",
            keyboard: true, gamepad: false, coreKeyboard: true, migration: "本次只交核心接口与适配器回放；正式页面下一批");
        Add("kb.item.right", "快捷使用右槽", "跨组动作", null, "QuickSlotAction.TryUse", "按下沿回调；true=已消费，不代表槽已成功使用；原生槽索引1",
            keyboard: true, gamepad: false, coreKeyboard: true, migration: "本次只交核心接口与适配器回放；正式页面下一批");
        Add("kb.item.down", "快捷使用下槽", "跨组动作", null, "QuickSlotAction.TryUse", "按下沿回调；true=已消费，不代表槽已成功使用；原生槽索引2",
            keyboard: true, gamepad: false, coreKeyboard: true, migration: "本次只交核心接口与适配器回放；正式页面下一批");
        Add("kb.ui.help", "查看当前页面帮助", "跨组动作", null, "PageHelpAction.TryOpen", "按下沿回调，参数 bool gamepad；true=已消费；真实页面状态由另一组判定",
            kbScopes: BindingContext.EditableAll, defaultPad: null, padScopes: World | Inventory | Help | NativeSettings,
            coreKeyboard: true, coreGamepad: true, migration: "默认均未分配；手柄恢复默认也未绑定");
        Add("kb.menu.history", "查看朗读历史", "跨组动作", null, "ReviewShortcutAction.TryOpen", "按下沿回调，参数 bool gamepad；true=已消费；复用 ReviewMode",
            kbScopes: World | Review | NativeSettings, padScopes: World | Review | NativeSettings,
            coreKeyboard: true, coreGamepad: true, migration: "默认开发期待定，保持未分配");

        // ── 我方已有手柄动作中，与键盘旧 ID 不同语义的独立项。全部保持现默认，不照协作版。 ──
        const string padTimingMulti = "松开到松开的窗口：双击400毫秒，前三连200毫秒；不延后第一下";
        Add("kb.lock.landmark", "建筑锁定或解锁", "手柄操作", null, "NavMenu.OnLeftLongPress", "左十字长按500毫秒，到点满足守卫即触发，不等松开",
            keyboard: false, defaultPad: P("Left", BindingGesture.Hold));
        Add("kb.teleport.landmark", "询问传送到建筑", "手柄操作", null, "NavMenu.OnLandmarkTeleportRequest", padTimingMulti,
            keyboard: false, defaultPad: P("Left", BindingGesture.Double));
        Add("kb.stance.heavy", "三连切劈棍", "手柄操作", null, "StanceGestureGate → b1.BUIASwitchWeaponPoseHeavy（AD659-42）", "左十字三次有效短按松开，相邻≤200毫秒；只重放第三下原生请求，前两下扫描不延迟",
            keyboard: false, defaultPad: P("Left", BindingGesture.Triple));
        Add("kb.lock.interact", "交互物锁定或解锁", "手柄操作", null, "NavMenu.OnInteractLongPress", "右十字长按500毫秒，到点满足守卫即触发",
            keyboard: false, defaultPad: P("Right", BindingGesture.Hold));
        Add("kb.teleport.interact", "询问传送到交互物", "手柄操作", null, "NavMenu.OnInteractTeleportRequest", padTimingMulti,
            keyboard: false, defaultPad: P("Right", BindingGesture.Double));
        Add("kb.stance.poke", "三连切戳棍", "手柄操作", null, "StanceGestureGate → b1.BUIASwitchWeaponPosePoke（AD659-42）", "右十字三次有效短按松开，相邻≤200毫秒；前两下原功能即时",
            keyboard: false, defaultPad: P("Right", BindingGesture.Triple));
        Add("kb.lock.enemy", "怪物锁定或解锁", "手柄操作", null, "NavMenu.OnDownLongPress → GameTargetLock.LockScannedEnemy", "下十字长按500毫秒，原生锁优先且保留我方锁槽",
            keyboard: false, defaultPad: P("Down", BindingGesture.Hold));
        Add("kb.teleport.enemy", "询问传送到怪物", "手柄操作", null, "NavMenu.OnEnemyTeleportRequest", padTimingMulti + "；仅在可用活怪锁时双击成立",
            keyboard: false, defaultPad: P("Down", BindingGesture.Double));
        Add("kb.cloud.toggle", "召唤或收起筋斗云", "手柄操作", null, "XInputPoller.DownUpEdge / CloudMoveGate / b1.BUIAToggleCloudMove", "下键第三次有效短按松开；前两下不延迟；实际招云仍由游戏原闸执行。第30/31/42项不改",
            keyboard: false, defaultPad: P("Down", BindingGesture.Triple));
        Add("kb.stance.prop", "三连切立棍", "手柄操作", null, "StanceGestureGate → b1.BUIASwitchWeaponPoseProp（AD659-42）", "上十字三次有效短按松开，相邻≤200毫秒；前两下原方向引导即时",
            keyboard: false, defaultPad: P("Up", BindingGesture.Triple));
        Add("kb.sonar.waypoint", "路标声呐开关", "手柄操作", K("BackSpace"), "WaypointSonar.HandleBackspace / XInputPoller.Tick → WaypointSonar.HandleGamepadTap", "键盘只在战斗主界面用退格开关，菜单退格另归固定返回；手柄 LT 干净短按，≤400毫秒且按住期间无组合另一半；不接 LB",
            kbScopes: World, defaultPad: P("LT", BindingGesture.Tap), padScopes: World);

        // 时间档案属于动作（迁移后仍是同一种手感），不写进按键名。当前值直接对齐 XInputPoller。
        foreach (var a in list)
        {
            if (a.Id == "kb.route.repath") a.PadDoubleWindowMs = 500;
            if (a.Id == "kb.scan.building" || a.Id == "kb.scan.enemy" || a.Id == "kb.scan.interact" || a.Id == "kb.speak.heading")
                a.PadTapMaxMs = 499;
            if (a.Id == "kb.speak.staminaEnergy") a.PadDoubleWindowMs = 500;
            else if (a.Id == "kb.speak.vigorFabao") a.PadTripleWindowMs = 500;
            else if (a.Id == "kb.stance.heavy" || a.Id == "kb.stance.prop" || a.Id == "kb.stance.poke") a.PadTripleWindowMs = 200;
        }
        return list.AsReadOnly();
    }
}
