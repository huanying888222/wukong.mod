using System;
using System.Linq;
using UnrealEngine.InputCore;
using UnrealEngine.Plugins.EnhancedInput;
using WkAccess.A11yMod;
using WkAccess.BM;

namespace QuickSlotUseCheck;

/// <summary>四槽正向行为、库存边界、真实结算与不预报。所有成功句都来自第 10 项真实背包后置。</summary>
internal static class CoreCases
{
    static void OneUse(Fixture fx, string id, FKey key, int item, int position, int before, int after)
    {
        fx.Bind(id, key);
        Check.True(fx.PressKey(key), id + " 在岗且合法，必须消费输入");
        string action = "IA_B1UseItem_" + (position + 1);
        Check.True(fx.Processor.Events.SequenceEqual(new[]
        {
            (action, ETriggerEvent.Started), (action, ETriggerEvent.Triggered), (action, ETriggerEvent.Completed)
        }), "原生注入必须是 Started→Triggered→Completed：" + string.Join(",", fx.Processor.Events));
        Check.Equal(1, fx.Native.Calls.Count, "每个动作只进入一次原生使用");
        Check.Equal((item, position), fx.Native.Calls[0], "只使用指定物品和原生槽索引，不退当前选中格");
        Check.True(fx.BodyReached.All(e => e.Action == action && e.Reason == b1.EInputActionTriggerReason.Inject),
            "三个注入阶段都应到达原生实例体且不混入别的动作");
        Check.Spoken();
        Check.Equal(before, fx.Count(item), "派发请求本身不改背包，不预报成功");
        fx.CommitUse(item, before, after);
        Check.Spoken(fx.Name(item) + "剩余" + after);
        Check.Equal(1, fx.Native.Calls.Count, "真实余量通知不追加第二次原生使用");
    }

    internal static void Register()
    {
        Registry.Add("D01", "左→槽3，四阶段顺序与一次真实结算", () =>
        {
            using var fx = new Fixture("D01"); fx.StandardLoad();
            OneUse(fx, "kb.item.left", EKeys.F5, 204, 3, 6, 5);
        });
        Registry.Add("D02", "上→槽0，回生丹剩余4", () =>
        {
            using var fx = new Fixture("D02"); fx.StandardLoad();
            OneUse(fx, "kb.item.up", EKeys.F6, 201, 0, 5, 4);
        });
        Registry.Add("D03", "右→槽1，不按列表位置误用", () =>
        {
            using var fx = new Fixture("D03"); fx.StandardLoad();
            OneUse(fx, "kb.item.right", EKeys.F7, 202, 1, 4, 3);
        });
        Registry.Add("D04", "下→槽2，动作号3而非4", () =>
        {
            using var fx = new Fixture("D04"); fx.StandardLoad();
            OneUse(fx, "kb.item.down", EKeys.F9, 203, 2, 3, 2);
        });
        Registry.Add("D05", "四方向快速连续换槽，各用各格", () =>
        {
            using var fx = new Fixture("D05"); fx.StandardLoad();
            fx.Bind("kb.item.left", EKeys.F5); fx.Bind("kb.item.up", EKeys.F6);
            fx.Bind("kb.item.right", EKeys.F7); fx.Bind("kb.item.down", EKeys.F9);
            Check.True(fx.PressKey(EKeys.F5), "左消费");
            fx.CommitUse(204, 6, 5);
            Check.True(fx.PressKey(EKeys.F6), "上消费");
            fx.CommitUse(201, 5, 4);
            Check.True(fx.PressKey(EKeys.F7), "右消费");
            fx.CommitUse(202, 4, 3);
            Check.True(fx.PressKey(EKeys.F9), "下消费");
            fx.CommitUse(203, 3, 2);
            Check.True(fx.Native.Calls.SequenceEqual(new[] { (204, 3), (201, 0), (202, 1), (203, 2) }), "四次原生调用槽物顺序");
            Check.Equal(12, fx.Processor.Events.Count, "四次按键共12个阶段事件，无多余");
            Check.Spoken("避凶药剩余5", "回生丹剩余4", "保命丹剩余3", "朝元膏剩余2");
        });
        Registry.Add("D06", "相同物品在不同格，以槽索引分开", () =>
        {
            using var fx = new Fixture("D06"); fx.StandardLoad();
            fx.SetSlot(0, 201); fx.SetSlot(3, 201); fx.SetCount(201, 10);
            fx.Bind("kb.item.left", EKeys.F5); fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F5), "左");
            Check.Equal((201, 3), fx.Native.Calls.Single(), "左是槽3");
            fx.CommitUse(201, 10, 9);
            fx.ReleaseKey(EKeys.F5);
            Check.True(fx.PressKey(EKeys.F6), "上");
            Check.Equal((201, 0), fx.Native.Calls[1], "上是槽0，同物品不混槽");
            fx.CommitUse(201, 9, 8);
            Check.Spoken("回生丹剩余9", "回生丹剩余8");
        });
        Registry.Add("D07", "当前选中格与目标格不同，不退吃选中格", () =>
        {
            using var fx = new Fixture("D07"); fx.StandardLoad();
            fx.SelectedSlot = 2;
            fx.Bind("kb.item.left", EKeys.F5); fx.Bind("kb.item.right", EKeys.F7);
            Check.True(fx.PressKey(EKeys.F5), "左");
            Check.Equal((204, 3), fx.Native.Calls.Single(), "当前选中槽2，左只能请求槽3/204");
            fx.CommitUse(204, 6, 5);
            fx.ReleaseKey(EKeys.F5);
            Check.True(fx.PressKey(EKeys.F7), "右");
            Check.Equal((202, 1), fx.Native.Calls[1], "右只能请求槽1/202");
            fx.CommitUse(202, 4, 3);
        });
        Registry.Add("D08", "统一动作ID与槽索引固定表", () =>
        {
            Check.True(QuickSlotAction.Slots.SequenceEqual(new[]
            {
                ("kb.item.left", "左", 3), ("kb.item.up", "上", 0),
                ("kb.item.right", "右", 1), ("kb.item.down", "下", 2)
            }), "方向/稳定ID/原生槽一一对应");
            using var fx = new Fixture("D08"); fx.StandardLoad();
            // 替身没有绑定任何动作，默认不分配键，不是占用 Shift+1..4。
            Check.True(!fx.PressKey(EKeys.F5), "默认绑定为空，按F5不被消费");
            fx.ReleaseAll();
            Check.True(!fx.PressKey(EKeys.One), "默认没有占用数字1");
            fx.ReleaseAll();
            Check.True(!fx.PressKey(EKeys.NumPadOne), "默认没有占用小键盘1");
            Check.Equal(0, fx.Processor.Events.Count, "默认绑定为空，按未绑定的数字键不注入");
            Check.Spoken();
        });
        Registry.Add("D09", "空槽有记录 ItemId=0：无物品，不调用原生", () =>
        {
            using var fx = new Fixture("D09"); fx.StandardLoad(); fx.SetSlot(0, 0);
            fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "空槽已消费");
            Check.Equal(0, fx.Processor.Events.Count, "空槽不发原生输入");
            Check.Equal(0, fx.Native.Calls.Count, "空槽不调用原生使用");
            Check.Spoken("无物品");
            Check.Equal(5, fx.Count(201), "空槽不碰其他物品库存");
        });
        Registry.Add("D10", "缺少槽记录属于读不到：静默，不猜空槽也不退当前格", () =>
        {
            using var fx = new Fixture("D10"); fx.StandardLoad(); fx.RemoveSlot(0);
            fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "无记录空格已消费");
            Check.Equal(0, fx.Processor.Events.Count, "不注入");
            Check.Equal(0, fx.Native.Calls.Count, "不退到当前选中格");
            Check.Spoken();
        });
        Registry.Add("D11", "真实库存为零：回生丹0，不请求原生", () =>
        {
            using var fx = new Fixture("D11"); fx.StandardLoad(); fx.SetCount(201, 0);
            fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "零库存已消费");
            Check.Equal(0, fx.Processor.Events.Count, "零库存不发原生输入");
            Check.Equal(0, fx.Native.Calls.Count, "零库存不调用原生使用");
            Check.Spoken("回生丹0");
            Check.Equal(0, fx.Count(201), "未伪造扣减");
        });
        Registry.Add("D12", "本机玩家读不到：静默不是零库存", () =>
        {
            using var fx = new Fixture("D12"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            GSG.GamePlayer = null;
            Check.True(fx.PressKey(EKeys.F6), "有绑定仍消费");
            Check.Equal(0, fx.Processor.Events.Count, "玩家读不到不发原生输入");
            Check.Spoken();
        });
        Registry.Add("D13", "槽位数据歧义读不到：静默不是空槽", () =>
        {
            using var fx = new Fixture("D13"); fx.StandardLoad(); fx.SetSlot(0, 202, allowDuplicate: true);
            fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "读失败仍消费");
            Check.Equal(0, fx.Processor.Events.Count, "歧义槽不调用原生");
            Check.Spoken();
        });
        Registry.Add("D14", "背包读取抛异常：静默不报零", () =>
        {
            using var fx = new Fixture("D14"); fx.StandardLoad(); fx.Bag.ThrowOnRead = true;
            fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "读取失败仍消费");
            Check.Equal(0, fx.Processor.Events.Count, "读取失败不发原生输入");
            Check.Spoken();
        });
        Registry.Add("D15", "库存非法负数：静默，不当零也不请求", () =>
        {
            using var fx = new Fixture("D15"); fx.StandardLoad(); fx.SetCount(201, -3);
            fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "非法读数仍消费");
            Check.Equal(0, fx.Processor.Events.Count, "非法库存不调用原生");
            Check.Spoken();
        });
        Registry.Add("D16", "物品描述缺失导致余量读不到：静默", () =>
        {
            using var fx = new Fixture("D16"); fx.StandardLoad(); fx.SetSlot(0, 999); fx.SetCount(999, 5);
            fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "无描述仍消费");
            Check.Equal(0, fx.Processor.Events.Count, "描述缺失不请求原生");
            Check.Spoken();
        });
        Registry.Add("D17", "真实零但名称读不到：不出半句", () =>
        {
            using var fx = new Fixture("D17"); fx.StandardLoad(); fx.SetCount(201, 0); GameDBRuntime.SetName(201, null);
            fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "零库存已处理");
            Check.Equal(0, fx.Processor.Events.Count, "不调用原生");
            Check.Spoken();
        });
        Registry.Add("D18", "冷却或禁用被原生拒绝：不预报，下次仍可独立使用", () =>
        {
            using var fx = new Fixture("D18"); fx.StandardLoad(); fx.RejectNative = true;
            fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "被拒绝也应已消费");
            Check.Equal(3, fx.Processor.Events.Count, "仍只发一轮三阶段");
            Check.Equal(0, fx.Native.Calls.Count, "原生拒绝时未进入使用");
            Check.Spoken();
            Check.Equal(5, fx.Count(201), "不预报扣减");
            fx.RejectNative = false; fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "再次按");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "恢复后独立使用一次");
            fx.CommitUse(201, 5, 4);
            Check.Spoken("回生丹剩余4");
        });
        Registry.Add("D19", "当前不存在指定原生动作：不退回Q，不兜当前格", () =>
        {
            using var fx = new Fixture("D19"); fx.StandardLoad();
            fx.Processor.Actions.Remove("IA_B1UseItem_2");
            fx.Bind("kb.item.right", EKeys.F7);
            Check.True(fx.PressKey(EKeys.F7), "仍消费");
            Check.Equal(0, fx.Processor.Events.Count, "缺动作不发任何事件");
            Check.Equal(0, fx.Native.Calls.Count, "不退当前格");
            Check.Spoken();
            fx.Processor.Actions.Add("IA_B1UseItem_2"); fx.ReleaseKey(EKeys.F7);
            Check.True(fx.PressKey(EKeys.F7), "动作恢复后");
            Check.Equal((202, 1), fx.Native.Calls.Single(), "精确用右槽");
        });
        Registry.Add("D20", "最后一颗成功用掉：由第10项读剩余0", () =>
        {
            using var fx = new Fixture("D20"); fx.StandardLoad(); fx.SetCount(201, 1);
            fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "最后一颗消费");
            Check.Equal((201, 0), fx.Native.Calls.Single(), "原生请求一次");
            fx.CommitUse(201, 1, 0);
            Check.Spoken("回生丹剩余0");
        });
        Registry.Add("D21", "真实背包通知去重，第二次按键才是新一次朗读", () =>
        {
            using var fx = new Fixture("D21"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "第一按");
            fx.CommitUse(201, 5, 4);
            fx.Observe(201, 5, 4, mutate: false);
            fx.Observe(201, 5, 4, mutate: false);
            Check.Spoken("回生丹剩余4");
            Check.Equal(1, fx.Native.Calls.Count, "重复回调不重复使用");
            fx.ReleaseKey(EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "第二按");
            Check.Equal(2, fx.Native.Calls.Count, "新按下才第二次原生请求");
            fx.CommitUse(201, 4, 3);
            Check.Spoken("回生丹剩余4", "回生丹剩余3");
        });
        Registry.Add("D22", "请求/技能/HUD数字不算成功；仅实际扣减朗读", () =>
        {
            using var fx = new Fixture("D22"); fx.StandardLoad(); fx.Bind("kb.item.up", EKeys.F6);
            Check.True(fx.PressKey(EKeys.F6), "按下");
            Check.Equal(1, fx.Native.Calls.Count, "仅一次原生使用请求");
            Check.Spoken();
            fx.Observe(201, 5, 4, ChangeReason.Server(ResB1.OPReason.ShopSellItem));
            Check.Spoken();
            fx.SetCount(201, 5);
            fx.CommitUse(201, 5, 4);
            Check.Spoken("回生丹剩余4");
            Check.Equal(1, fx.Native.Calls.Count, "结算未追加原生请求");
        });
    }
}
