using System;
using b1.GSSvc;
using ResB1;
using WkAccess.A11y;
using WkAccess.A11yMod.Patches;
using WkAccess.BM;
using WkAccess.BM.UI;

namespace QuickItemResultCheck;

/// <summary>启停、重复初始化、旧通知和新回合去重边界。</summary>
internal static class LifecycleCases
{
    internal static void Register()
    {
        Registry.Add("T01", "配置应答流水号不符", () =>
        {
            using var f = new Fixture("T01");
            f.SetSlot(0,201);
            var x=f.SetRequest(0,201);
            x.CSMsgRes!.Head.Txnid++;
            f.Deliver(x);
            Check.Spoken();
        });

        Registry.Add("T02", "取消应答类型不符", () =>
        {
            using var f = new Fixture("T02");
            f.SetSlot(0,0);
            var x=f.UnsetRequest(new[]{0});
            x.CSMsgRes!.Head.Cmd=CsB1.CSMsgCmd.CsCmdActorSetShortCutRes;
            f.Deliver(x);
            Check.Spoken();
        });

        Registry.Add("T03", "零流水是通知", () =>
        {
            using var f = new Fixture("T03");
            f.SetSlot(0,201);
            f.Deliver(f.SetRequest(0,201,0));
            Check.Spoken();
        });

        Registry.Add("T04", "未读到取消目标行", () =>
        {
            using var f = new Fixture("T04");
            f.Deliver(f.UnsetRequest(new[]{2}));
            Check.Spoken();
        });

        Registry.Add("T05", "负数不算空槽", () =>
        {
            using var f = new Fixture("T05");
            f.SetSlot(2,-1);
            f.Deliver(f.UnsetRequest(new[]{2}));
            Check.Spoken();
        });

        Registry.Add("T06", "同槽两条矛盾记录", () =>
        {
            using var f = new Fixture("T06");
            f.SetSlot(0,201);
            f.Player.Actor.Wear.ShortcutsList.ValueList.Add(new ShortcutSlot{Position=0,ItemId=202});
            f.Deliver(f.SetRequest(0,201));
            Check.Spoken();
        });

        Registry.Add("T07", "原生配置回调内重启", () =>
        {
            using var f = new Fixture("T07");
            f.Rpc.Inside=()=>QuickItemResultPatch.Apply(f.Harmony);
            f.SetSuccess(0,201);
            Check.Spoken();
        });

        Registry.Add("T08", "背包回调内重启", () =>
        {
            using var f = new Fixture("T08");
            f.Blind(201).OriginalEffect=(_,_,_,_)=>QuickItemResultPatch.Apply(f.Harmony);
            f.Quantity(201,1,0);
            Check.Spoken();
        });

        Registry.Add("T09", "背包回调内更换存档对象", () =>
        {
            using var f = new Fixture("T09");
            f.Blind(201).OriginalEffect=(_,_,_,_)=>f.Player.DSRoleDataCS=new object();
            f.Quantity(201,1,0);
            Check.Spoken();
        });

        Registry.Add("T10", "同一扣减补齐名称", () =>
        {
            using var f = new Fixture("T10");
            GameDBRuntime.SetName(201,null);
            f.Quantity(201,1,0);
            GameDBRuntime.SetName(201,"回生丹");
            f.Quantity(201,1,0);
            Check.Spoken("回生丹剩余0");
        });

        Registry.Add("T11", "先到错包再到真包", () =>
        {
            using var f = new Fixture("T11");
            f.SetSlot(0,201);
            var x=f.SetRequest(0,201);
            x.CSMsgRes!.Head.Txnid++;
            f.Deliver(x);
            Check.Spoken();
            x.CSMsgRes.Head.Txnid--;
            f.Deliver(x);
            Check.Spoken("随身物品上，已配置回生丹。");
        });

        Registry.Add("T12", "取消多格要全部读到", () =>
        {
            using var f = new Fixture("T12");
            f.SetSlot(0,0);
            f.Deliver(f.UnsetRequest(new[]{0,1}));
            Check.Spoken();
        });

        Registry.Add("E01", "未挂载前游戏原方法照常执行但无新增播报", () =>
        {
            using var f = new Fixture("E01", apply: false);
            f.SetSlot(0, 201);
            f.Deliver(f.SetRequest(0, 201));
            var blind = f.Blind(201);
            blind.OnItemChange(ChangeReason.Server(OPReason.ItemUse), 5, 4);
            Check.Spoken();
            Check.Equal(1, blind.OriginalCalls, "未挂载时原背包回调仍只执行原方法一次");
        });

        Registry.Add("E02", "重复 Apply 不叠加后置播报", () =>
        {
            using var f = new Fixture("E02");
            QuickItemResultPatch.Apply(f.Harmony);
            f.SetSuccess(0, 201);
            QuickItemResultPatch.Apply(f.Harmony);
            f.SetSuccess(1, 202);
            f.Quantity(201, 5, 4);
            Check.Spoken("随身物品上，已配置回生丹。", "随身物品右，已配置保命丹。", "回生丹剩余4");
            Check.Equal(2, f.Rpc.Calls, "重复挂载不得重复调用/重复处理同一个原游戏 RPC 回包");
        });

        Registry.Add("E03", "Stop 后回包与背包通知都静默", () =>
        {
            using var f = new Fixture("E03");
            f.SetSuccess(0, 201);
            f.Quantity(201, 5, 4);
            QuickItemResultPatch.Stop();
            f.SetSlot(1, 202);
            f.Deliver(f.SetRequest(1, 202));
            var blind = f.Blind(201);
            int beforeCalls = blind.OriginalCalls;
            blind.OnItemChange(ChangeReason.Server(OPReason.ItemUse), 4, 3);
            Check.Spoken("随身物品上，已配置回生丹。", "回生丹剩余4");
            Check.Equal(beforeCalls + 1, blind.OriginalCalls, "Stop 不能影响游戏原回调执行");
        });

        Registry.Add("E04", "Stop 后重新 Apply 恢复且只响一次", () =>
        {
            using var f = new Fixture("E04");
            QuickItemResultPatch.Stop();
            QuickItemResultPatch.Stop(); // 重复停安全。
            QuickItemResultPatch.Apply(f.Harmony);
            f.SetSuccess(2, 203);
            f.Quantity(201, 2, 1);
            f.Quantity(201, 1, 0);
            Check.Spoken("随身物品下，已配置朝元膏。", "回生丹剩余1", "回生丹剩余0");
        });

        Registry.Add("E05", "停用窗口内的迟到旧通知不补报", () =>
        {
            using var f = new Fixture("E05");
            var blind = f.Blind(201);
            f.Quantity(201, 5, 4, blind: blind);
            QuickItemResultPatch.Stop();
            f.Quantity(201, 4, 3, blind: blind);
            f.SetSlot(3, 204);
            f.Deliver(f.SetRequest(3, 204));
            Check.Spoken("回生丹剩余4");
        });

        Registry.Add("E06", "重启新回合首条相同 5→4 不被旧回合记录吞掉", () =>
        {
            using var f = new Fixture("E06");
            f.Quantity(201, 5, 4);
            QuickItemResultPatch.Stop();
            QuickItemResultPatch.Apply(f.Harmony);
            f.Quantity(201, 5, 4);
            Check.Spoken("回生丹剩余4", "回生丹剩余4");
        });

        Registry.Add("E07", "启动时坏回包/玩家读取异常只静默不影响后续", () =>
        {
            using var f = new Fixture("E07");
            var bad = f.SetRequest(0, 201);
            bad.CSMsgReq = null!;
            f.Deliver(bad);
            f.SetSlot(0, 201);
            f.Deliver(f.SetRequest(0, 201));
            Check.Spoken("随身物品上，已配置回生丹。");
            Check.True(A11yLog.WarningLines.Count == 0, "单个坏回包不应产生未处理异常");
        });
    }
}
