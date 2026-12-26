using System;
using b1;
using ResB1;
using UnrealEngine.Engine;
using WkAccess.A11y;
using WkAccess.BM;
using WkAccess.BM.UI;

namespace QuickItemResultCheck;

/// <summary>10：实际使用扣减后的名称＋剩余＋数量。</summary>
internal static class UsageCases
{
    internal static void Register()
    {
        Registry.Add("B01", "原生使用 5→4 读实际余量", () =>
        {
            using var f = new Fixture("B01");
            f.Quantity(201, 5, 4);
            Check.Spoken("回生丹剩余4");
            Check.Equal(true, A11yTolk.Spoken[0].Interrupt, "使用结果应允许被操作反馈打断");
        });

        Registry.Add("B02", "最后一颗 1→0 仍报剩余零", () =>
        {
            using var f = new Fixture("B02");
            f.Quantity(201, 1, 0);
            Check.Spoken("回生丹剩余0");
        });

        Registry.Add("B03", "连续使用 5→4→3 两次都读", () =>
        {
            using var f = new Fixture("B03");
            f.Quantity(201, 5, 4);
            f.Quantity(201, 4, 3);
            Check.Spoken("回生丹剩余4", "回生丹剩余3");
        });

        Registry.Add("B04", "用尽后补货 0→1 再 1→0 仍报", () =>
        {
            using var f = new Fixture("B04");
            f.Quantity(201, 1, 0);
            f.Quantity(201, 0, 1, ChangeReason.Server(OPReason.ShopBuyItem));
            f.Quantity(201, 1, 0);
            Check.Spoken("回生丹剩余0", "回生丹剩余0");
        });

        Registry.Add("B05", "补回多颗 0→5 后再用到零", () =>
        {
            using var f = new Fixture("B05");
            f.Quantity(201, 1, 0);
            f.Quantity(201, 0, 5, ChangeReason.Server(OPReason.TaskAward));
            f.Quantity(201, 5, 4);
            f.Quantity(201, 4, 3);
            Check.Spoken("回生丹剩余0", "回生丹剩余4", "回生丹剩余3");
        });

        Registry.Add("B06", "补货本身不报使用结果", () =>
        {
            using var f = new Fixture("B06");
            f.Quantity(201, 0, 1, ChangeReason.Server(OPReason.ShopBuyItem));
            f.Quantity(201, 1, 5, ChangeReason.Server(OPReason.TaskAward));
            Check.Spoken();
        });

        Registry.Add("B07", "跨物品交错扣减互不吞并", () =>
        {
            using var f = new Fixture("B07");
            f.Quantity(201, 5, 4);
            f.Quantity(202, 3, 2);
            f.Quantity(201, 4, 3);
            // 迟到的旧通知：实际余量已是 3，旧 After=4 不得回放。
            f.Blind(201).OnItemChange(ChangeReason.Server(OPReason.ItemUse), 5, 4);
            f.Quantity(202, 2, 1);
            Check.Spoken("回生丹剩余4", "保命丹剩余2", "回生丹剩余3", "保命丹剩余1");
        });

        Registry.Add("B08", "数量不变不报", () =>
        {
            using var f = new Fixture("B08");
            f.Quantity(201, 4, 4);
            f.Quantity(201, 0, 0, ChangeReason.Server(OPReason.PlayerCostItem));
            Check.Spoken();
        });

        Registry.Add("B09", "异常数量（负数/零编号/背包无物品）不报", () =>
        {
            using var f = new Fixture("B09");
            f.Quantity(201, -1, -2);
            f.Quantity(201, 2, -1);
            f.Quantity(0, 2, 1, blind: f.NewBlind(f.State, 0));
            f.Quantity(9999, 2, 1, blind: f.NewBlind(f.State, 9999));
            Check.Spoken();
        });

        Registry.Add("B10", "读取失败不得猜成剩余零", () =>
        {
            using var f = new Fixture("B10");
            f.Bag.ThrowOnRead = true;
            f.Quantity(201, 1, 0);
            Check.Spoken();
            Check.Equal(false, A11yTolk.Spoken.Any(x => x.Text.Contains("剩余")), "读取异常不能播报剩余数量");
            f.Bag.ThrowOnRead = false;
            f.Quantity(201, 1, 0);
            Check.Spoken("回生丹剩余0");
        });

        Registry.Add("B11", "回调新值与背包实际余量不一致不报", () =>
        {
            using var f = new Fixture("B11");
            f.SetCount(201, 5);
            f.Blind(201).OnItemChange(ChangeReason.Server(OPReason.ItemUse), 5, 4);
            Check.Spoken();
            // 背包随后真的到 4，同一数值的通知此时才符合实际，只读一次。
            f.SetCount(201, 4);
            f.Blind(201).OnItemChange(ChangeReason.Server(OPReason.ItemUse), 5, 4);
            Check.Spoken("回生丹剩余4");
        });

        Registry.Add("B12", "重复通知只读一次", () =>
        {
            using var f = new Fixture("B12");
            f.Quantity(201, 5, 4);
            f.Quantity(201, 5, 4);
            f.Quantity(201, 5, 4);
            Check.Spoken("回生丹剩余4");
        });

        Registry.Add("B13", "同一次扣减的两条原生原因重复通知只读一次", () =>
        {
            using var f = new Fixture("B13");
            f.Quantity(201, 2, 1, ChangeReason.Server(OPReason.ItemUse));
            f.Quantity(201, 2, 1, ChangeReason.Server(OPReason.PlayerCostItem));
            Check.Spoken("回生丹剩余1");
        });

        Registry.Add("B14", "RecoverHp 属于可用耗材", () =>
        {
            using var f = new Fixture("B14");
            f.Quantity(202, 5, 4);
            Check.Spoken("保命丹剩余4");
        });

        Registry.Add("B15", "RecoverMp 属于可用耗材", () =>
        {
            using var f = new Fixture("B15");
            f.Quantity(203, 3, 2);
            Check.Spoken("朝元膏剩余2");
        });

        Registry.Add("B16", "PlayerCostItem 原生使用原因可报", () =>
        {
            using var f = new Fixture("B16");
            f.Quantity(204, 3, 2, ChangeReason.Server(OPReason.PlayerCostItem));
            Check.Spoken("龙光倍力丸剩余2");
        });

        Registry.Add("B17", "所有非使用扣减原因均静默", () =>
        {
            using var f = new Fixture("B17");
            var reasons = new[]
            {
                OPReason.ShopSellItem, OPReason.BagCommDrop, OPReason.Alchemy, OPReason.TaskFinish,
                OPReason.BuildWeapon, OPReason.BagDropCollectionAward, OPReason.SetShortcuts,
                OPReason.WineSetting, OPReason.GainEditionAward, OPReason.None, OPReason.GmInit
            };
            int n = 80;
            foreach (var reason in reasons)
            {
                f.Quantity(201, n, n - 1, ChangeReason.Server(reason));
                n--;
            }
            Check.Spoken();
        });

        Registry.Add("B18", "初始化 UiInit 即使数量下降也不报", () =>
        {
            using var f = new Fixture("B18");
            f.Quantity(201, 5, 4, ChangeReason.UiInit);
            Check.Spoken();
        });

        Registry.Add("B19", "客户端本地原因不属于服务端原生使用", () =>
        {
            using var f = new Fixture("B19");
            f.Quantity(201, 5, 4, ChangeReason.Client("ItemUse"));
            Check.Spoken();
        });

        Registry.Add("B20", "非消耗品/酒品/未定耗材不报", () =>
        {
            using var f = new Fixture("B20");
            f.Quantity(301, 5, 4);
            f.Quantity(401, 5, 4);
            f.Quantity(207, 5, 4);
            f.Quantity(208, 5, 4);
            f.Quantity(209, 5, 4);
            Check.Spoken();
        });

        Registry.Add("B21", "非当前受控 Pawn 的通知不报", () =>
        {
            using var f = new Fixture("B21");
            f.State.IsDestroyed = true;
            f.Quantity(201, 5, 4);
            f.State.IsDestroyed = false;
            f.State.Pawn = null;
            f.Quantity(201, 5, 4);
            f.State.Pawn = f.ControlledPawn;
            f.ControlledPawn.IsDestroyed = true;
            f.Quantity(201, 5, 4);
            f.ControlledPawn.IsDestroyed = false;
            Check.Spoken();
        });

        Registry.Add("B22", "其他玩家的背包事件不报", () =>
        {
            using var f = new Fixture("B22");
            var otherPawn = new APawn();
            var otherState = new APlayerState { Pawn = otherPawn };
            var otherBlind = f.NewBlind(otherState, 201);
            // 即使本机碰巧有同数量，非本机 PlayerState 仍必须拒绝。
            f.SetCount(201, 4);
            otherBlind.OnItemChange(ChangeReason.Server(OPReason.ItemUse), 5, 4);
            Check.Spoken();
        });

        Registry.Add("B23", "没有当前玩家对象不报且不伪造零", () =>
        {
            using var f = new Fixture("B23");
            GSG.GamePlayer = null;
            f.Blind(201).OnItemChange(ChangeReason.Server(OPReason.ItemUse), 1, 0);
            Check.Spoken();
        });

        Registry.Add("B24", "换存档后相同扣减是新一次使用", () =>
        {
            using var f = new Fixture("B24");
            f.Quantity(201, 5, 4);
            f.SwitchSave();
            f.SetCount(201, 4);
            f.Quantity(201, 5, 4);
            Check.Spoken("回生丹剩余4", "回生丹剩余4");
        });

        Registry.Add("B25", "换存档后的旧盲对象回调失效", () =>
        {
            using var f = new Fixture("B25");
            var oldBlind = f.Blind(201);
            oldBlind.OnItemChange(ChangeReason.Server(OPReason.ItemUse), 5, 4); // 当时实际 5，不符。
            f.SetCount(201, 4);
            oldBlind.OnItemChange(ChangeReason.Server(OPReason.ItemUse), 5, 4);
            Check.Spoken("回生丹剩余4");
            f.SwitchSave();
            f.SetCount(201, 4);
            oldBlind.OnItemChange(ChangeReason.Server(OPReason.ItemUse), 5, 4);
            Check.Spoken("回生丹剩余4");
            f.Quantity(201, 5, 4);
            Check.Spoken("回生丹剩余4", "回生丹剩余4");
        });

        Registry.Add("B26", "换场景/世界后去重记录清空", () =>
        {
            using var f = new Fixture("B26");
            f.Quantity(201, 5, 4);
            f.World = new UWorld();
            WkAccess.A11y.UE.WkUtils.World = f.World;
            GameState.CurrentLevelId++;
            f.Quantity(201, 5, 4);
            Check.Spoken("回生丹剩余4", "回生丹剩余4");
        });

        Registry.Add("B27", "同名不同物品各自播报不被文本时间去重吞并", () =>
        {
            using var f = new Fixture("B27");
            GameDBRuntime.Add(210, "回生丹", ItemType.Consume, ConsumeType.Elixir);
            f.Quantity(201, 2, 1);
            f.Quantity(210, 3, 2);
            Check.Spoken("回生丹剩余1", "回生丹剩余2");
        });

        Registry.Add("B28", "使用结果可被下一句操作反馈打断且不改变选格原句", () =>
        {
            using var f = new Fixture("B28");
            f.SetSlot(0, 201);
            f.Quantity(201, 5, 4);
            QuickItemSelectAnnouncer.NotifySelected(0);
            Check.Spoken("回生丹剩余4", "第1格，回生丹");
            Check.Equal(true, A11yTolk.Spoken[0].Interrupt, "使用结果应主动开口");
            Check.Equal(true, A11yTolk.Spoken[0].Interrupted, "后续操作反馈应能打断使用结果");
            Check.Equal(false, A11yTolk.Spoken[1].Interrupted, "后续操作反馈不应被使用结果压住");
        });

        Registry.Add("B29", "仅切换选中格不触发使用结果", () =>
        {
            using var f = new Fixture("B29");
            f.SetSlot(0, 201);
            f.SetSlot(1, 202);
            f.SetCount(201, 5);
            f.SetCount(202, 3);
            QuickItemSelectAnnouncer.NotifySelected(0);
            QuickItemSelectAnnouncer.NotifySelected(1);
            Check.Spoken("第1格，回生丹", "第2格，保命丹");
        });

        Registry.Add("B30", "名称缺失时不报无名或剩余", () =>
        {
            using var f = new Fixture("B30");
            GameDBRuntime.SetName(201, null);
            f.Quantity(201, 1, 0);
            Check.Spoken();
            Check.True(A11yLog.WarningLines.Any(x => x.Contains("名称")), "名称缺失应留痕");
        });

        // 离线没有键鼠/手柄设备，也不调用 XInput。两条原生原因各走一次完整行为链，
        // 证明结果只依赖背包实际扣减，不依赖哪个键或请求入口；真实设备映射另列实机。
        Registry.Add("B31", "键鼠路线模拟：ItemUse 原生扣减", () =>
        {
            using var f = new Fixture("B31");
            f.Quantity(205, 3, 2, ChangeReason.Server(OPReason.ItemUse));
            Check.Spoken("聚珍伏虎丸剩余2");
        });

        Registry.Add("B32", "手柄路线模拟：PlayerCostItem 原生扣减", () =>
        {
            using var f = new Fixture("B32");
            f.Quantity(206, 2, 1, ChangeReason.Server(OPReason.PlayerCostItem));
            Check.Spoken("参势丸剩余1");
        });
    }
}
