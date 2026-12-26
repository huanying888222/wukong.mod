using System;
using System.Linq;
using UnrealEngine.InputCore;
using UnrealEngine.Plugins.EnhancedInput;
using WkAccess.A11yMod.Patches;
using WkAccess.A11yMod;
using WkAccess.BM;

namespace QuickSlotUseCheck;

/// <summary>世界/界面闸、改绑/清空/按住，以及原生同键冲突的临时避让。</summary>
internal static class ControlCases
{
    static void BlockedWorld(string id, string title, Action<Fixture> block, Action<Fixture>? unblock = null)
    {
        Registry.Add(id, title, () =>
        {
            using var fx = new Fixture(id); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            block(fx);
            Check.True(fx.PressKey(EKeys.F6), "可执行世界中已消费，当前闸下静默");
            Check.Equal(0, fx.Processor.Events.Count, "闸下不发 Started/Triggered/Completed");
            Check.Equal(0, fx.Native.Calls.Count, "闸下不调用原生使用");
            Check.Spoken();
            Check.Equal(5, fx.Count(201), "闸下不预报或改动库存");
            if (unblock != null)
            {
                unblock(fx); fx.ReleaseKey(EKeys.F6);
                Check.True(fx.PressKey(EKeys.F6), "闸恢复后重新按下可用");
                Check.Equal(3, fx.Processor.Events.Count, "恢复后恰好一轮三阶段");
                Check.Equal((201, 0), fx.Native.Calls.Single(), "恢复后用上槽/回生丹");
                fx.CommitUse(201, 5, 4);
                Check.Spoken("回生丹剩余4");
            }
        });
    }

    internal static void Register()
    {
        Registry.Add("G00", "可操作世界正向基线", () =>
        {
            using var fx = new Fixture("G00"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "世界内消费");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "世界内用上槽");
        });
        BlockedWorld("G01", "不在游戏内不用物", fx => GameState.IsInGame = false, fx => GameState.IsInGame = true);
        BlockedWorld("G02", "教学序章地图不用物", fx => GameState.IsTutorialMap = true, fx => GameState.IsTutorialMap = false);
        BlockedWorld("G03", "战斗主界面不在台上不用物", fx => GameState.IsBattleMainShowing = false, fx => GameState.IsBattleMainShowing = true);
        BlockedWorld("G04", "游戏窗口不在前台不用物", fx => GameWindow.Foreground = false, fx => GameWindow.Foreground = true);
        BlockedWorld("G05", "录入按键时不用物", fx => KeyCapture.Active = true, fx => KeyCapture.Active = false);
        BlockedWorld("G06", "设置菜单打开时不用物", fx => { MenuGate.Off = true; MenuGate.OffReason = "mod 的设置菜单开着"; }, fx => MenuGate.Off = false);
        BlockedWorld("G07", "复查记录打开时不用物", fx => { MenuGate.Off = true; MenuGate.OffReason = "mod 的复查记录开着"; }, fx => MenuGate.Off = false);
        BlockedWorld("G08", "剧情站点/传送确认时不用物", fx => { MenuGate.Off = true; MenuGate.OffReason = "mod 的剧情站点菜单开着"; }, fx => MenuGate.Off = false);
        BlockedWorld("G09", "输入型页面（背包等）打开时不用物", fx => { MenuGate.Off = true; MenuGate.OffReason = "输入型页面开着"; }, fx => MenuGate.Off = false);
        BlockedWorld("G10", "剧情CG/界面输入态时不用物", fx => { MenuGate.Off = true; MenuGate.OffReason = "剧情 CG 或界面输入态"; }, fx => MenuGate.Off = false);

        Registry.Add("B01", "临时改绑：旧键立即失效，新键使用同一槽", () =>
        {
            using var fx = new Fixture("B01"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "旧临时键先成功");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "旧键仍用上槽");
            fx.CommitUse(201, 5, 4);
            fx.ReleaseKey(EKeys.F6);
            fx.Rebind("kb.item.up", EKeys.F10);
            Check.True(!fx.PressKey(EKeys.F6), "改绑后旧键不命中");
            Check.Equal(3, fx.Processor.Events.Count, "旧键不产生新阶段事件");
            Check.Equal(1, fx.Native.Calls.Count, "旧键不追加原生使用");
            fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F10), "新键命中");
            Check.Equal(6, fx.Processor.Events.Count, "新键恰好第二轮三阶段");
            Check.Equal((201, 0), fx.Native.Calls[1], "改绑不改槽索引");
            fx.CommitUse(201, 4, 3);
            Check.Spoken("回生丹剩余4", "回生丹剩余3");
        });
        Registry.Add("B02", "临时清空：该动作不再接受按键", () =>
        {
            using var fx = new Fixture("B02"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            fx.Unbind("kb.item.up");
            Check.True(!fx.PressKey(EKeys.F6), "清空后旧键不消费");
            Check.True(!fx.PressKey(EKeys.F10), "清空后任意键都不触发");
            Check.Equal(0, fx.Processor.Events.Count, "清空后不发事件");
            Check.Equal(0, fx.Native.Calls.Count, "清空后不调用原生");
            Check.Spoken();
        });
        Registry.Add("B03", "按住不重复：系统自动重复不再次使用，松开重按才是新一次", () =>
        {
            using var fx = new Fixture("B03"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "首次按下");
            Check.Equal(3, fx.Processor.Events.Count, "首次一轮");
            Check.Equal(1, fx.Native.Calls.Count, "首次一次");
            for (int i = 0; i < 5; i++) Check.True(!fx.PressKey(EKeys.F6), "按住的自动重复应被绑定层丢弃");
            Check.Equal(3, fx.Processor.Events.Count, "按住期间不追加事件");
            Check.Equal(1, fx.Native.Calls.Count, "按住期间不重复扣");
            fx.CommitUse(201, 5, 4);
            fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "松开后重按");
            Check.Equal(6, fx.Processor.Events.Count, "重按才是第二轮");
            Check.Equal(2, fx.Native.Calls.Count, "重按才第二次原生使用");
            fx.CommitUse(201, 4, 3);
            Check.Spoken("回生丹剩余4", "回生丹剩余3");
        });
        Registry.Add("B04", "临场四槽逐一改绑后仍各到自己槽", () =>
        {
            using var fx = new Fixture("B04"); fx.StandardLoad();
            fx.Bind("kb.item.left", EKeys.F6); fx.Bind("kb.item.up", EKeys.F7);
            fx.Bind("kb.item.right", EKeys.F9); fx.Bind("kb.item.down", EKeys.F10);
            Check.True(fx.PressKey(EKeys.F6), "左");
            Check.True(fx.PressKey(EKeys.F7), "上");
            Check.True(fx.PressKey(EKeys.F9), "右");
            Check.True(fx.PressKey(EKeys.F10), "下");
            Check.True(fx.Native.Calls.SequenceEqual(new[] { (204, 3), (201, 0), (202, 1), (203, 2) }), "各自槽不因改绑而错位");
            Check.Equal(12, fx.Processor.Events.Count, "四键各一轮");
        });

        Registry.Add("N01", "同键原生法术的按下/触发/持续被临时拦住，松开后迟到 Completed 也拦住，再按恢复", () =>
        {
            using var fx = new Fixture("N01"); fx.StandardLoad();
            fx.Bind("kb.item.left", EKeys.F5); fx.NativeMap("IA_B1Spell_QS", "left", EKeys.F5);
            Check.True(fx.PressKey(EKeys.F5), "快捷物先消费");
            Check.Equal((204, 3), fx.Native.Calls.Single(), "注入请求照常到指定槽；注入事件不被 AllowNative 拦");
            Check.Equal(0, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "同键原生 Started 被拦");
            Check.Equal(0, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Triggered), "同键原生 Triggered 被拦");
            Check.Equal(0, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Ongoing), "按住期间 Ongoing 被拦");
            fx.ReleaseKey(EKeys.F5);
            Check.Equal(0, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Completed), "松开后迟到的原生 Completed 只吞一次");
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "释放后新的按键放行 Started");
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Completed), "放行后对应 Completed 同样放行");
        });
        Registry.Add("N02", "同键原生“用当前物品”和法术被拦；别的物理键/别的动作正常", () =>
        {
            using var fx = new Fixture("N02"); fx.StandardLoad();
            fx.Bind("kb.item.left", EKeys.F5);
            fx.NativeMap("IA_B1UseItem", "use", EKeys.F5);
            fx.NativeMap("IA_B1Spell_SF", "other", EKeys.F6);
            fx.NativeMap("IA_B1UseItem_4", "direct", EKeys.F5);
            Check.True(fx.PressKey(EKeys.F5), "快捷键消费");
            Check.Equal(0, fx.PhysicalCount("IA_B1UseItem", ETriggerEvent.Started), "同键Q被拦");
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_SF", ETriggerEvent.Started), "另一物理键的原生法术照常");
            Check.Equal(1, fx.PhysicalCount("IA_B1UseItem_4", ETriggerEvent.Started), "原生指定槽动作不在避让范围");
            Check.Equal(1, fx.PhysicalCount("IA_B1Sprint_KB", ETriggerEvent.Started), "无关动作照常");
            fx.ReleaseKey(EKeys.F5);
            Check.Equal(0, fx.PhysicalCount("IA_B1UseItem", ETriggerEvent.Completed), "被拦Q的迟到结束也只吞一次");
            Check.Equal(1, fx.PhysicalCount("IA_B1UseItem", ETriggerEvent.Triggered), "再无旧记录后正常放行");
        });
        Registry.Add("N03", "手柄输入完全不受键盘快捷键避让影响", () =>
        {
            using var fx = new Fixture("N03"); fx.StandardLoad();
            fx.Bind("kb.item.left", EKeys.F5); fx.NativeMap("IA_B1Spell_QS", "QS", EKeys.F5);
            Check.True(fx.PressKey(EKeys.F5), "键盘快捷按下");
            BGW_EnhancedInputMgrV2.Device = b1.Plugins.GSInput.EGSInputType.Gamepad;
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "手柄设备下原生法术放行");
            BGW_EnhancedInputMgrV2.Device = b1.Plugins.GSInput.EGSInputType.KeyboardMouse;
            Check.Equal(0, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "回键盘设备仍拦同键原生");
            BGW_EnhancedInputMgrV2.Device = b1.Plugins.GSInput.EGSInputType.Gamepad;
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Completed), "手柄结束事件不被键盘记录吞");
        });
        Registry.Add("N04", "注入、Flush 及非原生触发原因始终放行；ConflictSingle 按原生冲突处理", () =>
        {
            using var fx1 = new Fixture("N04a"); fx1.StandardLoad();
            fx1.Bind("kb.item.left", EKeys.F5); fx1.NativeMap("IA_B1Spell_QS", "QS", EKeys.F5);
            Check.True(fx1.PressKey(EKeys.F5), "按下");
            Check.Equal(1, fx1.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started, b1.EInputActionTriggerReason.Inject), "Inject 不被避让钩子拦");
            Check.Equal(1, fx1.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started, b1.EInputActionTriggerReason.FlushPressedInput), "Flush 不被拦");
            fx1.ReleaseKey(EKeys.F5);
            Check.Equal(1, fx1.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Completed, b1.EInputActionTriggerReason.FlushPressedInput), "Flush 完成不被拦");
            fx1.Dispose();
            using var fx2 = new Fixture("N04b"); fx2.StandardLoad();
            fx2.Bind("kb.item.left", EKeys.F5); fx2.NativeMap("IA_B1Spell_QS", "QS", EKeys.F5);
            Check.True(fx2.PressKey(EKeys.F5), "按下2");
            Check.Equal(0, fx2.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started, b1.EInputActionTriggerReason.ConflictSingle), "ConflictSingle 同键被拦");
            fx2.ReleaseKey(EKeys.F5);
            Check.Equal(0, fx2.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Completed, b1.EInputActionTriggerReason.ConflictSingle), "迟到 ConflictSingle 完成也吞");
        });
        Registry.Add("N05", "原生自定义项明确清空后不回退旧映射；缺配置时才看生效映射", () =>
        {
            using var fx1 = new Fixture("N05a"); fx1.StandardLoad();
            fx1.Bind("kb.item.left", EKeys.F5);
            fx1.NativeMap("IA_B1Spell_QS", "QS", EKeys.F5);
            fx1.NativeFallbackMap("IA_B1Spell_QS", EKeys.F5);
            fx1.NativeClearCurrent("QS");
            Check.True(fx1.PressKey(EKeys.F5), "快捷仍按下");
            Check.Equal(1, fx1.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "已配置项清空后不能从旧映射回退拦截");
            fx1.Dispose();
            using var fx2 = new Fixture("N05b"); fx2.StandardLoad();
            fx2.Bind("kb.item.left", EKeys.F5);
            fx2.NativeFallbackMap("IA_B1Spell_QS", EKeys.F5);
            Check.True(fx2.PressKey(EKeys.F5), "快捷按下2");
            Check.Equal(0, fx2.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "自定义表缺项时按当前生效映射拦同键");
            Check.Equal(1, fx2.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started, b1.EInputActionTriggerReason.FlushPressedInput), "非原生路径仍放行");
        });
        Registry.Add("N06", "原生改到别的键就不拦旧键；快捷改到原键时拦新键", () =>
        {
            using var fx = new Fixture("N06"); fx.StandardLoad();
            fx.Bind("kb.item.left", EKeys.F5);
            fx.NativeMap("IA_B1Spell_QS", "QS", EKeys.F10);
            Check.True(fx.PressKey(EKeys.F5), "快捷在F5");
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "原生已改F10，F5不再拦");
            fx.ReleaseKey(EKeys.F5);
            fx.Rebind("kb.item.left", EKeys.F10);
            Check.True(fx.PressKey(EKeys.F10), "快捷改F10");
            Check.Equal(0, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "原生/F都在F10时拦");
        });
        Registry.Add("N07", "原生已清空或快捷已清空/松开时正常原生输入放行", () =>
        {
            using var fx = new Fixture("N07"); fx.StandardLoad();
            fx.NativeMap("IA_B1Spell_QS", "QS", EKeys.F5);
            // 没按快捷键：同键原生就是正常游戏输入。
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "没按快捷时原生照常");
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Completed), "配对结束照常");
            fx.Bind("kb.item.left", EKeys.F5);
            Check.True(fx.PressKey(EKeys.F5), "绑定后按键");
            fx.Unbind("kb.item.left");
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "动作清空后不再占键，原生照常");
        });
        Registry.Add("N08", "菜单/输入态下不拦原生；关闭闸后恢复避让", () =>
        {
            using var fx = new Fixture("N08"); fx.StandardLoad();
            fx.Bind("kb.item.left", EKeys.F5); fx.NativeMap("IA_B1Spell_QS", "QS", EKeys.F5);
            MenuGate.Off = true; MenuGate.OffReason = "设置菜单";
            Check.True(fx.PressKey(EKeys.F5), "快捷被闸消费但不使用");
            Check.Equal(0, fx.Processor.Events.Count, "闸下不注入");
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "闸下原生照常放行");
            MenuGate.Off = false; fx.ReleaseKey(EKeys.F5); fx.ReleaseAll();
            Check.True(fx.PressKey(EKeys.F5), "出闸重按");
            Check.Equal(0, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "出闸后同键原生再次被临时拦");
        });
        Registry.Add("N09", "没有快捷按下时原生Q使用当前选中格不受影响", () =>
        {
            using var fx = new Fixture("N09"); fx.StandardLoad(); fx.SelectedSlot = 1;
            Check.Equal(1, fx.PhysicalCount("IA_B1UseItem", ETriggerEvent.Started), "原生Q实例体照常到达");
            Check.Equal((202, 1), fx.Native.Calls.Single(), "原生Q用当前选中槽1/保命丹，不被快捷防重拦截");
        });
        Registry.Add("N10", "探针未提供/模块停用后，原生输入完全照常", () =>
        {
            using var fx = new Fixture("N10"); fx.StandardLoad();
            fx.Bind("kb.item.left", EKeys.F5); fx.NativeMap("IA_B1Spell_QS", "QS", EKeys.F5);
            QuickSlotAction.SetPressedBindingProbe(null);
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "未接绑定探针不擅自拦原生");
            fx.ReleaseAll();
            QuickSlotUsePatch.Stop();
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "停用后原生照常");
            Check.True(!QuickSlotAction.TryUse("kb.item.up"), "停用后快捷动作不消费");
        });
        Registry.Add("V01", "原生阶段报错物品或槽：指定请求宁可拒绝也不误用别的格/物", () =>
        {
            using var fx = new Fixture("V01"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            fx.ForceItem = 202;
            Check.True(fx.PressKey(EKeys.F6), "物品不符仍收尾");
            Check.Equal(3, fx.Processor.Events.Count, "物品不符仍三阶段收尾");
            Check.Equal(0, fx.Native.Calls.Count, "原生报保命丹而请求是回生丹，本次拒绝");
            fx.ForceItem = null; fx.ForcePosition = 1; fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "槽不符仍收尾");
            Check.Equal(6, fx.Processor.Events.Count, "槽不符仍三阶段收尾");
            Check.Equal(0, fx.Native.Calls.Count, "原生报槽1而请求是上槽0，本次拒绝");
            Check.Spoken();
            fx.ForcePosition = null; fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "正确阶段重按");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "仅正确物品+槽可进入一次");
            fx.CommitUse(201, 5, 4);
            Check.Spoken("回生丹剩余4");
        });
    }
}
