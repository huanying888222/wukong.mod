using System;
using System.Linq;
using UnrealEngine.Engine;
using UnrealEngine.InputCore;
using UnrealEngine.Plugins.EnhancedInput;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Patches;
using WkAccess.BM;

namespace QuickSlotUseCheck;

/// <summary>接口返回值、重复启停、同步重入、异常收尾、换角色/读档/中途换槽。</summary>
internal static class LifecycleCases
{
    internal static void Register()
    {
        Registry.Add("L01", "统一接口返回约定：未挂载/未知ID不消费，合法ID各种已处理情况消费", () =>
        {
            using var fx = new Fixture("L01", applySlots: false); fx.StandardLoad();
            foreach (var id in QuickSlotAction.Slots.Select(s => s.Id))
                Check.True(!QuickSlotAction.TryUse(id), "未挂载合法ID不消费：" + id);
            Check.True(!QuickSlotAction.TryUse("kb.item.nope"), "未挂载未知ID不消费");
            Check.Equal(0, fx.Processor.Events.Count, "未挂载零副作用");
            // 同签名测试适配器/新装配重新挂载，不是生产默认键。
            Check.True(QuickSlotUsePatch.Apply(fx.Harmony), "临时重挂成功");
            Check.True(!QuickSlotAction.TryUse("kb.item.nope"), "在岗未知ID不消费");
            Check.True(!QuickSlotAction.TryUse("kb.item"), "少方向后缀不消费");
            Check.True(!QuickSlotAction.TryUse(""), "空ID不消费");
            Check.True(QuickSlotAction.TryUse("kb.item.up"), "在岗无绑定也可由统一接口调用，合法ID消费");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "直接合法ID用上槽");
            fx.SetCount(201, 0);
            Check.True(QuickSlotAction.TryUse("kb.item.up"), "真实零库存仍返回已消费");
            Check.Spoken("回生丹0");
            Check.Equal(1, fx.Native.Calls.Count, "零库存不追加原生使用");
            fx.Bag.ThrowOnRead = true;
            Check.True(QuickSlotAction.TryUse("kb.item.down"), "读取失败仍返回已消费");
            Check.Equal(1, fx.Native.Calls.Count, "读取失败不追加原生使用");
            Check.Spoken("回生丹0");
            QuickSlotUsePatch.Stop();
            Check.True(!QuickSlotAction.TryUse("kb.item.up"), "停用后合法ID返回false");
        });
        Registry.Add("L02", "重复 Apply 不叠加补丁/事件", () =>
        {
            using var fx = new Fixture("L02"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            Check.True(QuickSlotUsePatch.Apply(fx.Harmony), "第二次 Apply 成功");
            Check.True(QuickSlotUsePatch.Apply(fx.Harmony), "第三次 Apply 成功");
            Check.True(fx.PressKey(EKeys.F6), "按键");
            Check.Equal(3, fx.Processor.Events.Count, "重复初始化后仍一轮三阶段");
            Check.Equal(1, fx.Native.Calls.Count, "重复初始化后仅一次原生使用");
            Check.Equal(3, fx.BodyReached.Count, "前缀也只执行一次");
            fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "再按");
            Check.Equal(6, fx.Processor.Events.Count, "第二轮仍严格三阶段");
            Check.Equal(2, fx.Native.Calls.Count, "第二轮一次使用");
        });
        Registry.Add("L03", "Stop 后旧动作失效、原生照常，重新 Apply 恢复不叠旧回调", () =>
        {
            using var fx = new Fixture("L03"); fx.StandardLoad(); fx.Bind("kb.item.left", EKeys.F5);
            fx.NativeMap("IA_B1Spell_QS", "QS", EKeys.F5);
            QuickSlotUsePatch.Stop();
            Check.True(!QuickSlotAction.TryUse("kb.item.left"), "停用后合法ID返回false");
            Check.Equal(0, fx.Processor.Events.Count, "停用后无新注入");
            Check.Equal(1, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "停用后原生动作照常");
            Check.True(QuickSlotUsePatch.Apply(fx.Harmony), "同程序集重新 Apply 成功");
            fx.ReleaseAll();
            Check.True(fx.PressKey(EKeys.F5), "重挂后按键");
            Check.Equal(3, fx.Processor.Events.Count, "重挂后仅一轮");
            Check.Equal((204, 3), fx.Native.Calls.Single(), "重挂后仍指到左槽");
            Check.Equal(0, fx.PhysicalCount("IA_B1Spell_QS", ETriggerEvent.Started), "重挂后原生冲突避让恢复");
        });
        Registry.Add("L04", "同步注入的 Started 回调内卸载：后续阶段不能借旧对象完成使用", () =>
        {
            using var fx = new Fixture("L04"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            fx.OnPhase = (f, evt) => { if (evt == ETriggerEvent.Started) QuickSlotUsePatch.Stop(); };
            Check.True(fx.PressKey(EKeys.F6), "本次输入已进入处理");
            Check.Equal(3, fx.Processor.Events.Count, "收尾 Completed 仍成对送到");
            Check.Equal(0, fx.Native.Calls.Count, "卸载后旧请求的 Started/Triggered/Completed 全被拒绝");
            Check.Spoken();
            fx.OnPhase = null; fx.ReleaseKey(EKeys.F6);
            Check.True(!QuickSlotAction.TryUse("kb.item.up"), "仍停用");
            Check.True(QuickSlotUsePatch.Apply(fx.Harmony), "重新挂载");
            Check.True(fx.PressKey(EKeys.F6), "新轮按键");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "新轮只一次，未继承旧令牌");
            Check.Equal(6, fx.Processor.Events.Count, "新一轮仍一轮三阶段");
        });
        Registry.Add("L05", "Started 阶段抛异常：仍发 Completed、清理本次令牌、下次可正常用", () =>
        {
            using var fx = new Fixture("L05"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            fx.ThrowBeforeCastAt = ETriggerEvent.Started;
            Check.True(fx.PressKey(EKeys.F6), "异常不外漏给绑定层，输入已消费");
            Check.True(fx.Processor.Events.SequenceEqual(new[]
            {
                ("IA_B1UseItem_1", ETriggerEvent.Started), ("IA_B1UseItem_1", ETriggerEvent.Completed)
            }), "Started 异常后只由 finally 补 Completed，不继续 Triggered");
            Check.Equal(0, fx.Native.Calls.Count, "异常阶段不调用原生使用");
            Check.Spoken();
            fx.ThrowBeforeCastAt = null; fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "异常后重按");
            Check.Equal(5, fx.Processor.Events.Count, "正常重试新增三阶段");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "重试一次正确使用");
        });
        Registry.Add("L06", "Triggered 阶段已派发后抛异常：不重复扣、Completed 收尾、下轮恢复", () =>
        {
            using var fx = new Fixture("L06"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            fx.ThrowAfterCastAt = ETriggerEvent.Triggered;
            Check.True(fx.PressKey(EKeys.F6), "异常仍消费");
            Check.Equal(3, fx.Processor.Events.Count, "三阶段均已发");
            Check.Equal(1, fx.Native.Calls.Count, "Started 已成功进入一次，后续失败不重复");
            Check.Spoken();
            fx.ThrowAfterCastAt = null; fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "恢复后重按");
            Check.Equal(2, fx.Native.Calls.Count, "恢复只增加一次");
            Check.Equal(6, fx.Processor.Events.Count, "事件总数为两轮");
        });
        Registry.Add("L07", "Completed 阶段抛异常：令牌仍清理、已派发不重复、下次恢复", () =>
        {
            using var fx = new Fixture("L07"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            fx.ThrowBeforeCastAt = ETriggerEvent.Completed;
            Check.True(fx.PressKey(EKeys.F6), "异常仍消费");
            Check.Equal(3, fx.Processor.Events.Count, "三阶段都已发");
            Check.Equal(1, fx.Native.Calls.Count, "仅 Started 一次原生使用");
            fx.ThrowBeforeCastAt = null; fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "收尾异常后重按");
            Check.Equal(2, fx.Native.Calls.Count, "新轮仅一次");
            Check.Equal(6, fx.Processor.Events.Count, "新轮三阶段未叠旧事件");
        });
        Registry.Add("L08", "注入开始后换本机玩家：旧请求不沿用旧角色，新一轮才实时用新角色", () =>
        {
            using var fx = new Fixture("L08"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            fx.OnPhase = (f, evt) => { if (evt == ETriggerEvent.Started) f.SwitchPlayer(keepSlots: true, copyBag: true); };
            Check.True(fx.PressKey(EKeys.F6), "旧角色按键");
            Check.Equal(3, fx.Processor.Events.Count, "旧请求三阶段结束，不悬挂");
            Check.Equal(0, fx.Native.Calls.Count, "换人后旧请求所有 Cast 被拒，即使新角色同槽同物");
            Check.Spoken();
            Check.Equal(5, fx.Count(201), "新角色库存未变");
            fx.OnPhase = null; fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "新角色重新按");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "按新角色实时槽位使用");
            fx.CommitUse(201, 5, 4);
            Check.Spoken("回生丹剩余4");
        });
        Registry.Add("L09", "读档/换角色后的下一次按键只读新角色槽与库存", () =>
        {
            using var fx = new Fixture("L09"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "旧角色先用一次");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "旧角色上槽");
            fx.CommitUse(201, 5, 4);
            fx.ReleaseKey(EKeys.F6);
            fx.SwitchPlayer(keepSlots: false, copyBag: false);
            fx.SetSlot(0, 0); // 明确记录为空；缺整条槽记录按“读不到”静默，不猜空。
            Check.True(fx.PressKey(EKeys.F6), "新角色明确空槽按键");
            Check.Spoken("回生丹剩余4", "无物品");
            Check.Equal(1, fx.Native.Calls.Count, "新角色空槽不调用旧角色槽/库存");
            fx.ReleaseKey(EKeys.F6);
            fx.SetSlot(0, 202); fx.SetCount(202, 3);
            Check.True(fx.PressKey(EKeys.F6), "新角色配置后按键");
            Check.Equal(2, fx.Native.Calls.Count, "只新增一次原生使用");
            Check.Equal((202, 0), fx.Native.Calls[1], "用新角色上槽/保命丹");
            fx.CommitUse(202, 3, 2);
            Check.Spoken("回生丹剩余4", "无物品", "保命丹剩余2");
        });
        Registry.Add("L10", "同步注入中槽被替换：旧请求不消费新物品，不退回当前格", () =>
        {
            using var fx = new Fixture("L10"); fx.StandardLoad(); fx.Bind("kb.item.left", EKeys.F5);
            fx.OnPhase = (f, evt) => { if (evt == ETriggerEvent.Started) f.SetSlot(3, 203); };
            Check.True(fx.PressKey(EKeys.F5), "从槽3的避凶药发起");
            Check.Equal(3, fx.Processor.Events.Count, "三阶段照常收尾");
            Check.Equal(0, fx.Native.Calls.Count, "槽已换成朝元膏，旧请求不能改吃新物品");
            Check.Spoken();
            Check.Equal(6, fx.Count(204), "原避凶药未被扣");
            Check.Equal(3, fx.Count(203), "替换后的朝元膏未被旧请求扣");
            fx.OnPhase = null; fx.ReleaseKey(EKeys.F5);
            Check.True(fx.PressKey(EKeys.F5), "替换后重新按左");
            Check.Equal((203, 3), fx.Native.Calls.Single(), "新按下读取实时新槽/朝元膏");
            fx.CommitUse(203, 3, 2);
            Check.Spoken("朝元膏剩余2");
        });
        Registry.Add("L11", "同步注入中读档根(RoleData)更换：旧请求失效，重按用新根", () =>
        {
            using var fx = new Fixture("L11"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            fx.OnPhase = (f, evt) => { if (evt == ETriggerEvent.Started) f.Player.DSRoleDataCS = new object(); };
            Check.True(fx.PressKey(EKeys.F6), "旧存档根发起");
            Check.Equal(3, fx.Processor.Events.Count, "旧请求仍补齐三阶段");
            Check.Equal(0, fx.Native.Calls.Count, "根更换后旧请求不可结算");
            Check.Spoken();
            fx.OnPhase = null; fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "新根重按");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "新根只一次实时使用");
            fx.CommitUse(201, 5, 4);
            Check.Spoken("回生丹剩余4");
        });
        Registry.Add("L12", "同步注入中 World/关卡更换：旧世界请求失效，不串到新场景", () =>
        {
            using var fx = new Fixture("L12"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            fx.OnPhase = (f, evt) =>
            {
                if (evt != ETriggerEvent.Started) return;
                WkAccess.A11y.UE.WkUtils.World = new UWorld();
                GameState.CurrentLevelId++;
            };
            Check.True(fx.PressKey(EKeys.F6), "旧世界发起");
            Check.Equal(3, fx.Processor.Events.Count, "旧请求补齐");
            Check.Equal(0, fx.Native.Calls.Count, "跨世界/关卡旧请求拒绝");
            fx.OnPhase = null; fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "新世界重按");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "新世界正常一次");
        });
        Registry.Add("L13", "同步重入：原生 Started 回调再次调用统一接口，只消费不嵌套派发", () =>
        {
            using var fx = new Fixture("L13"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            bool? nested = null;
            fx.OnPhase = (f, evt) =>
            {
                if (evt == ETriggerEvent.Started) nested = QuickSlotAction.TryUse("kb.item.down");
            };
            Check.True(fx.PressKey(EKeys.F6), "外层按键");
            Check.Equal(true, nested, "内层重入仍返回已消费，不透传");
            Check.Equal(3, fx.Processor.Events.Count, "只发外层一组三阶段，无嵌套 Started");
            Check.Equal(1, fx.Native.Calls.Count, "只一次原生使用，不双扣");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "内层下键未派发");
            Check.Spoken();
            fx.OnPhase = null; fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "重入请求结束后重按");
            Check.Equal(2, fx.Native.Calls.Count, "恢复只新增一次");
            Check.Equal(6, fx.Processor.Events.Count, "恢复新增完整一组");
        });
        Registry.Add("L14", "异常后再次 Apply 不残留半套钩子，不叠旧前缀", () =>
        {
            using var fx = new Fixture("L14"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            fx.ThrowBeforeCastAt = ETriggerEvent.Started;
            Check.True(fx.PressKey(EKeys.F6), "异常按键");
            fx.ThrowBeforeCastAt = null;
            Check.True(QuickSlotUsePatch.Apply(fx.Harmony), "异常后重新 Apply");
            fx.ReleaseAll();
            Check.True(fx.PressKey(EKeys.F6), "重挂后按");
            Check.Equal(5, fx.Processor.Events.Count, "异常两次 + 正常三阶段，无额外重复");
            Check.Equal(1, fx.Native.Calls.Count, "只一次正常原生使用");
        });
        Registry.Add("L15", "连续一百轮按键/结算无累计重复、无状态泄漏", () =>
        {
            using var fx = new Fixture("L15"); fx.StandardLoad(); fx.SetCount(201, 200); fx.Bind("kb.item.up", EKeys.F6);
            for (int i = 0; i < 100; i++)
            {
                Check.True(fx.PressKey(EKeys.F6), "第" + (i + 1) + "轮按下");
                Check.Equal((201, 0), fx.Native.Calls[i], "第" + (i + 1) + "轮仍上槽");
                fx.CommitUse(201, 200 - i, 199 - i);
                fx.ReleaseKey(EKeys.F6);
            }
            Check.Equal(300, fx.Processor.Events.Count, "100轮恰好300个阶段事件");
            Check.Equal(100, fx.Native.Calls.Count, "100轮恰好100次原生使用");
            Check.Equal(100, A11yTolk.Spoken.Length, "100轮恰好100句实际余量");
            Check.Equal("回生丹剩余100", A11yTolk.Spoken[99].Text, "最后一句为实际余量");
            Check.Equal(100, fx.Count(201), "库存与次数一致");
        });
    }
}
