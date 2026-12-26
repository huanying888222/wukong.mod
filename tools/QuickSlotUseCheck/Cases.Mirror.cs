#if MIRROR_ADAPTER
using UnrealEngine.InputCore;
using UnrealEngine.Plugins.EnhancedInput;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Patches;
using WkAccess.A11yMod.TestAdapters;
using WkAccess.BM;
#endif

namespace QuickSlotUseCheck;

internal static class MirrorCases
{
    internal static void Register()
    {
#if MIRROR_ADAPTER
        Registry.Add("M01", "镜像真实键盘入口：KeyboardPoller→KeyTable→适配器→TryUse→本次使用→第10项", () =>
        {
            using var fx = new Fixture("M01", mirrorPipeline: true); fx.StandardLoad();
            Check.True(QuickSlotMirrorAdapter.Installed, "镜像临时绑定适配器已装");
            Check.True(KeyboardPoller.Subscribed, "实际 KeyboardPoller 已订游戏事件");
            fx.DownKey(EKeys.F5);
            Check.True(fx.Processor.Events.SequenceEqual(new[]
            {
                ("IA_B1UseItem_4", ETriggerEvent.Started),
                ("IA_B1UseItem_4", ETriggerEvent.Triggered),
                ("IA_B1UseItem_4", ETriggerEvent.Completed)
            }), "F5 的旧键表回调按左→槽3→动作4发完整三阶段");
            Check.Equal((204, 3), fx.Native.Calls.Single(), "实际键盘路径一次指定槽使用");
            Check.Spoken();
            fx.UpKey(EKeys.F5);
            fx.CommitUse(204, 6, 5);
            Check.Spoken("避凶药剩余5");
            Check.Equal(1, fx.Native.Calls.Count, "实际通知不重放原生请求");
        });
        Registry.Add("M02", "镜像四个临时键各自走实际轮询/键表到正确槽", () =>
        {
            using var fx = new Fixture("M02", mirrorPipeline: true); fx.StandardLoad();
            var keys = new[] { EKeys.F5, EKeys.F6, EKeys.F7, EKeys.F9 };
            for (int i = 0; i < keys.Length; i++)
            {
                fx.DownKey(keys[i]);
                fx.UpKey(keys[i]);
            }
            Check.True(fx.Native.Calls.SequenceEqual(new[] { (204, 3), (201, 0), (202, 1), (203, 2) }), "实际按键路径四槽逐一到指定格");
            Check.Equal(12, fx.Processor.Events.Count, "实际路径四键共12阶段");
            fx.CommitUse(204, 6, 5); fx.CommitUse(201, 5, 4); fx.CommitUse(202, 4, 3); fx.CommitUse(203, 3, 2);
            Check.Spoken("避凶药剩余5", "回生丹剩余4", "保命丹剩余3", "朝元膏剩余2");
        });
        Registry.Add("M03", "镜像实际 KeyboardPoller 按住重复过滤：不二次使用，松开重按才用", () =>
        {
            using var fx = new Fixture("M03", mirrorPipeline: true); fx.StandardLoad();
            fx.DownKey(EKeys.F6);
            for (int i = 0; i < 6; i++) fx.DownKey(EKeys.F6);
            Check.Equal(3, fx.Processor.Events.Count, "按住重发不追加事件");
            Check.Equal(1, fx.Native.Calls.Count, "按住重发只原生一次");
            fx.UpKey(EKeys.F6);
            fx.CommitUse(201, 5, 4);
            fx.DownKey(EKeys.F6);
            Check.Equal(6, fx.Processor.Events.Count, "松开后重按第二轮");
            Check.Equal(2, fx.Native.Calls.Count, "松开后重按第二次使用");
            fx.UpKey(EKeys.F6);
            fx.CommitUse(201, 4, 3);
            Check.Spoken("回生丹剩余4", "回生丹剩余3");
        });
        Registry.Add("M04", "镜像临时改绑：实际旧键失效、新键走完整链路", () =>
        {
            using var fx = new Fixture("M04", mirrorPipeline: true); fx.StandardLoad();
            fx.DownKey(EKeys.F6); fx.UpKey(EKeys.F6);
            Check.Equal((201, 0), fx.Native.Calls.Single(), "改绑前F6用上槽");
            Check.True(QuickSlotMirrorAdapter.SetTemporaryKey("kb.item.up", EKeys.F10), "临时改F10");
            fx.DownKey(EKeys.F6); fx.UpKey(EKeys.F6);
            Check.Equal(3, fx.Processor.Events.Count, "旧键不产生新事件");
            Check.Equal(1, fx.Native.Calls.Count, "旧键不追加使用");
            fx.DownKey(EKeys.F10); fx.UpKey(EKeys.F10);
            Check.Equal(6, fx.Processor.Events.Count, "新键第二轮三阶段");
            Check.Equal((201, 0), fx.Native.Calls[1], "改绑不改槽");
            fx.CommitUse(201, 5, 4); fx.CommitUse(201, 4, 3);
            Check.Spoken("回生丹剩余4", "回生丹剩余3");
        });
        Registry.Add("M05", "镜像临时清空：实际旧键回调不再调用动作；重新绑定后恢复", () =>
        {
            using var fx = new Fixture("M05", mirrorPipeline: true); fx.StandardLoad();
            fx.DownKey(EKeys.F6); fx.UpKey(EKeys.F6);
            Check.Equal(1, fx.Native.Calls.Count, "清空前可用");
            Check.True(QuickSlotMirrorAdapter.ClearTemporaryBinding("kb.item.up"), "清空临时动作");
            fx.DownKey(EKeys.F6); fx.UpKey(EKeys.F6);
            Check.Equal(3, fx.Processor.Events.Count, "清空后旧键不发事件");
            Check.Equal(1, fx.Native.Calls.Count, "清空后旧键不追加原生使用");
            fx.DownKey(EKeys.F11); fx.UpKey(EKeys.F11);
            Check.Equal(3, fx.Processor.Events.Count, "清空后任意新键也不触发");
            Check.True(QuickSlotMirrorAdapter.SetTemporaryKey("kb.item.up", EKeys.F11), "清空后临时重绑F11");
            fx.DownKey(EKeys.F11); fx.UpKey(EKeys.F11);
            Check.Equal(6, fx.Processor.Events.Count, "重绑后新键完整三阶段");
            Check.Equal(2, fx.Native.Calls.Count, "重绑后正常第二次使用");
        });
        Registry.Add("M06", "镜像实际入口在菜单闸下不使用；出闸重按正常", () =>
        {
            using var fx = new Fixture("M06", mirrorPipeline: true); fx.StandardLoad();
            MenuGate.Off = true; MenuGate.OffReason = "mod 设置菜单开着";
            fx.DownKey(EKeys.F6); fx.UpKey(EKeys.F6);
            Check.Equal(0, fx.Processor.Events.Count, "实际按键经闸静默");
            Check.Equal(0, fx.Native.Calls.Count, "菜单中不使用");
            Check.Spoken();
            MenuGate.Off = false;
            fx.DownKey(EKeys.F6); fx.UpKey(EKeys.F6);
            Check.Equal(3, fx.Processor.Events.Count, "出闸实际按键正常三阶段");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "出闸用上槽");
        });
        Registry.Add("M07", "镜像实际按键临时避让同键原生法术，松开后正常放行", () =>
        {
            using var fx = new Fixture("M07", mirrorPipeline: true); fx.StandardLoad();
            fx.NativeMap("IA_B1Spell_QS", "QS", EKeys.F5);
            fx.DownKey(EKeys.F5);
            Check.Equal((204, 3), fx.Native.Calls.Single(), "镜像按键注入仍到自己槽");
            Check.Equal(0, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "镜像适配器提供的按下键使同键原生被拦");
            fx.UpKey(EKeys.F5);
            Check.Equal(0, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Completed), "实际按下沿适配器清除记录后，迟到完成仍只吞一次");
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "松开后新原生按键放行");
        });
        Registry.Add("M08", "镜像 Stop 后实际键盘回调不消费不注入；原生照常；重挂恢复", () =>
        {
            using var fx = new Fixture("M08", mirrorPipeline: true); fx.StandardLoad();
            fx.NativeMap("IA_B1Spell_QS", "QS", EKeys.F5);
            QuickSlotUsePatch.Stop();
            fx.DownKey(EKeys.F6); fx.UpKey(EKeys.F6);
            Check.Equal(0, fx.Processor.Events.Count, "停用后实际按键无新事件");
            Check.Equal(0, fx.Native.Calls.Count, "停用后实际按键不调用原生");
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "停用后原生不拦");
            Check.True(QuickSlotUsePatch.Apply(fx.Harmony), "镜像组件重挂");
            KeyTable.Init(); // 下一次完整 Init 同样先重建键表。
            QuickSlotMirrorAdapter.Install(); // 与镜像 Init 相同：补丁 Apply 后再装临时分发/探针。
            fx.DownKey(EKeys.F6); fx.UpKey(EKeys.F6);
            Check.Equal(3, fx.Processor.Events.Count, "重挂后实际按键正常");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "重挂后一次正确槽");
        });
        Registry.Add("M09", "镜像临时目录只注册四条且不可进玩家既有改键页，不占Shift+数字", () =>
        {
            using var fx = new Fixture("M09", mirrorPipeline: true); fx.StandardLoad();
            Check.Equal(4, KeyTable.Entries.Count, "镜像临时表只有四条");
            Check.True(KeyTable.Entries.Select(e => e.Id).SequenceEqual(new[]
                { "kb.item.left", "kb.item.up", "kb.item.right", "kb.item.down" }), "四个约定稳定ID");
            Check.True(KeyTable.Entries.All(e => !e.PlayerEditable), "临时验证项不展示给玩家当产品默认");
            Check.True(KeyTable.Entries.All(e => e.Key.Equals(EKeys.F5) || e.Key.Equals(EKeys.F6)
                || e.Key.Equals(EKeys.F7) || e.Key.Equals(EKeys.F9)), "仅临时F5/F6/F7/F9，未占Shift+数字");
            Check.True(KeyTable.Match(EKeys.One, true, false, false) == null, "Shift+1未注册");
        });
#endif
    }
}
