using System;
using System.Linq;
using ResB1;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace QuickItemResultCheck;

/// <summary>07：随身物品配置成功/取消成功的回包核对。</summary>
internal static class BindingCases
{
    internal static void Register()
    {
        Registry.Add("A01", "上方向配置成功", () =>
        {
            using var f = new Fixture("A01");
            f.SetSlot(0, 201);
            f.Deliver(f.SetRequest(0, 201));
            Check.Spoken("随身物品上，已配置回生丹。");
            Check.Equal(true, A11yTolk.Spoken[0].Interrupt, "新提示应允许被打断");
        });

        Registry.Add("A02", "右方向配置成功", () =>
        {
            using var f = new Fixture("A02");
            f.SetSlot(1, 202);
            f.Deliver(f.SetRequest(1, 202));
            Check.Spoken("随身物品右，已配置保命丹。");
        });

        Registry.Add("A03", "下方向配置成功", () =>
        {
            using var f = new Fixture("A03");
            f.SetSlot(2, 203);
            f.Deliver(f.SetRequest(2, 203));
            Check.Spoken("随身物品下，已配置朝元膏。");
        });

        Registry.Add("A04", "左方向配置成功", () =>
        {
            using var f = new Fixture("A04");
            f.SetSlot(3, 204);
            f.Deliver(f.SetRequest(3, 204));
            Check.Spoken("随身物品左，已配置龙光倍力丸。");
        });

        Registry.Add("A05", "同槽改配读新物品", () =>
        {
            using var f = new Fixture("A05");
            f.SetSlot(1, 202);
            f.SetSlot(1, 204);
            f.Deliver(f.SetRequest(1, 204));
            Check.Spoken("随身物品右，已配置龙光倍力丸。");
        });

        Registry.Add("A06", "改配触发槽位交换仍读目标槽", () =>
        {
            using var f = new Fixture("A06");
            // 原 204 已在左槽，现把 204 配到上槽：实际状态是上槽 204、左槽回退为原上槽物品 201。
            f.SetSlot(0, 201);
            f.SetSlot(3, 204);
            f.SetSlot(0, 204);
            f.SetSlot(3, 201);
            f.Deliver(f.SetRequest(0, 204));
            Check.Spoken("随身物品上，已配置龙光倍力丸。");
        });

        Registry.Add("A07", "取消单个槽位成功", () =>
        {
            using var f = new Fixture("A07");
            f.SetSlot(2, 203);
            f.SetSlot(2, 0);
            f.Deliver(f.UnsetRequest(new[] { 2 }));
            Check.Spoken("已取消随身物品配置。");
            Check.Equal(true, A11yTolk.Spoken[0].Interrupt, "取消提示应允许被打断");
        });

        Registry.Add("A08", "取消全部多个槽位只报一次", () =>
        {
            using var f = new Fixture("A08");
            for (int p = 0; p < 4; p++) f.SetSlot(p, 201 + p);
            for (int p = 0; p < 4; p++) f.SetSlot(p, 0);
            f.Deliver(f.UnsetRequest(new[] { 0, 1, 2, 3 }));
            Check.Spoken("已取消随身物品配置。");
        });

        Registry.Add("A09", "取消全部前已无配置（空位置列表）不报成功", () =>
        {
            using var f = new Fixture("A09");
            // 真实 ResetAll 从 ShortcutsList 取位置：没有配置时请求为空，服务端仍会返回成功。
            f.Deliver(f.UnsetRequest(Array.Empty<int>()));
            Check.Spoken();
        });

        Registry.Add("A10", "配置失败回包静默", () =>
        {
            using var f = new Fixture("A10");
            f.SetSlot(0, 0);
            var task = f.SetRequest(0, 201);
            task.CSMsgRes!.Head.Ret = MsgErrCode.ErrClientCommInvalidParam;
            f.Deliver(task);
            // 即便此刻真实槽位早已是目标物品，失败回包也不能冒充本次成功。
            f.SetSlot(0, 201);
            var failedExisting = f.SetRequest(0, 201);
            failedExisting.CSMsgRes!.Head.Ret = MsgErrCode.ErrClientCommInvalidParam;
            f.Deliver(failedExisting);
            Check.Spoken();
        });

        Registry.Add("A11", "RPC 超时静默", () =>
        {
            using var f = new Fixture("A11");
            f.SetSlot(0, 201);
            var task = f.SetRequest(0, 201);
            task.CSMsgRes = null;
            f.Deliver(task, timeout: true);
            Check.Spoken();
        });

        Registry.Add("A12", "取消失败回包静默", () =>
        {
            using var f = new Fixture("A12");
            f.SetSlot(0, 0);
            var task = f.UnsetRequest(new[] { 0 });
            task.CSMsgRes!.Head.Ret = MsgErrCode.ErrClientCommInvalidParam;
            f.Deliver(task);
            Check.Spoken();
        });

        Registry.Add("A13", "回包成功但目标槽未指向请求物品", () =>
        {
            using var f = new Fixture("A13");
            f.SetSlot(1, 201);
            f.Deliver(f.SetRequest(1, 202));
            f.SetSlot(1, 0);
            f.Deliver(f.SetRequest(1, 202));
            Check.Spoken();
        });

        Registry.Add("A14", "回包成功但取消未实际清空", () =>
        {
            using var f = new Fixture("A14");
            f.SetSlot(0, 201);
            f.Deliver(f.UnsetRequest(new[] { 0 }));
            // 多槽取消中只清了一格也不算成功。
            f.SetSlot(0, 0);
            f.SetSlot(2, 203);
            f.Deliver(f.UnsetRequest(new[] { 0, 2 }));
            Check.Spoken();
        });

        Registry.Add("A15", "只浏览或放弃不发配置回包则无新提示", () =>
        {
            using var f = new Fixture("A15");
            f.SetSlot(0, 201);
            f.SetSlot(1, 202);
            // 只动浏览焦点：原有选格播报必须保持原句，本组结果不插话。
            QuickItemSelectAnnouncer.NotifySelected(1);
            Check.Spoken("第2格，保命丹");
            Check.Equal(0, A11yLog.InfoLines.Count(x => x.Contains("配置成功") || x.Contains("取消配置成功")), "浏览不得记作配置成功");
        });

        Registry.Add("A16", "同一回包重复通知只报一次", () =>
        {
            using var f = new Fixture("A16");
            f.SetSlot(2, 203);
            var task = f.SetRequest(2, 203);
            f.Deliver(task);
            f.Deliver(task);
            f.Deliver(task);
            Check.Spoken("随身物品下，已配置朝元膏。");
        });

        Registry.Add("A17", "新的成功配置事务同内容仍照报", () =>
        {
            using var f = new Fixture("A17");
            f.SetSlot(2, 203);
            f.Deliver(f.SetRequest(2, 203));
            f.Deliver(f.SetRequest(2, 203));
            Check.Spoken("随身物品下，已配置朝元膏。", "随身物品下，已配置朝元膏。");
        });

        Registry.Add("A18", "换存档后旧 RPC 实例回包失效", () =>
        {
            using var f = new Fixture("A18");
            f.SetSlot(0, 201);
            var oldRpc = f.Rpc;
            var oldTask = f.SetRequest(0, 201);
            f.SwitchSave();
            f.Deliver(oldTask, owner: oldRpc);
            Check.Spoken();
            f.SetSlot(0, 202);
            f.Deliver(f.SetRequest(0, 202));
            Check.Spoken("随身物品上，已配置保命丹。");
        });

        Registry.Add("A19", "非游戏内回包静默且重复投递不翻案", () =>
        {
            using var f = new Fixture("A19");
            f.SetSlot(0, 201);
            var task = f.SetRequest(0, 201);
            WkAccess.BM.GameState.IsInGame = false;
            f.Deliver(task);
            WkAccess.BM.GameState.IsInGame = true;
            f.Deliver(task);
            Check.Spoken();
        });

        Registry.Add("A20", "名称缺失不拼半句", () =>
        {
            using var f = new Fixture("A20");
            f.SetSlot(0, 202);
            GameDBRuntime.SetName(202, null);
            f.Deliver(f.SetRequest(0, 202));
            Check.Spoken();
            Check.True(A11yLog.WarningLines.Any(x => x.Contains("名称")), "名称缺失应留痕");
        });

        Registry.Add("A21", "非法槽位/物品/空结果对象静默", () =>
        {
            using var f = new Fixture("A21");
            f.SetSlot(4, 201);
            f.Deliver(f.SetRequest(4, 201));
            f.Deliver(f.SetRequest(0, 0));
            var noRes = f.SetRequest(0, 201);
            noRes.CSMsgRes!.ActorSetShortCut!.Res = null;
            f.Deliver(noRes);
            f.SetSlot(0, 0);
            var unsetNoRes = f.UnsetRequest(new[] { 0 });
            unsetNoRes.CSMsgRes!.ActorUnSetShortCut!.Res = null;
            f.Deliver(unsetNoRes);
            f.Deliver(f.UnsetRequest(new[] { 4 }));
            Check.Spoken();
        });

        Registry.Add("A22", "配置提示可被后续操作反馈打断", () =>
        {
            using var f = new Fixture("A22");
            f.SetSuccess(0, 201);
            QuickItemSelectAnnouncer.NotifySelected(0);
            Check.Spoken("随身物品上，已配置回生丹。", "第1格，回生丹");
            Check.Equal(true, A11yTolk.Spoken[0].Interrupt, "新提示应主动开口");
            Check.Equal(true, A11yTolk.Spoken[0].Interrupted, "下一条操作反馈应能打断新提示");
            Check.Equal(false, A11yTolk.Spoken[1].Interrupted, "后续操作反馈不应被新提示压住");
        });

        Registry.Add("A23", "取消提示可被后续操作反馈打断", () =>
        {
            using var f = new Fixture("A23");
            f.SetSlot(0, 201);
            f.SetSlot(0, 0);
            f.Deliver(f.UnsetRequest(new[] { 0 }));
            QuickItemSelectAnnouncer.NotifySelected(0);
            Check.Spoken("已取消随身物品配置。", "第1格，空");
            Check.Equal(true, A11yTolk.Spoken[0].Interrupt, "取消提示应主动开口");
            Check.Equal(true, A11yTolk.Spoken[0].Interrupted, "后续操作反馈应能打断取消提示");
        });

        // 四方向逐项覆盖改配、取消、失败、放弃/仅浏览、重复通知、换场景。
        string[] dirs = { "上", "右", "下", "左" };
        int[] ids = { 201, 202, 203, 204 };
        string[] names = { "回生丹", "保命丹", "朝元膏", "龙光倍力丸" };
        for (int p = 0; p < 4; p++)
        {
            int pos = p;
            string dir = dirs[p], name = names[p];
            int id = ids[p], oldId = ids[(p + 1) % 4];
            Registry.Add("A" + (24 + pos), dir + "方向改配成功", () =>
            {
                using var f = new Fixture("A" + (24 + pos));
                f.SetSlot(pos, oldId);
                f.SetSlot(pos, id);
                f.Deliver(f.SetRequest(pos, id));
                Check.Spoken("随身物品" + dir + "，已配置" + name + "。");
            });
            Registry.Add("A" + (28 + pos), dir + "方向取消成功", () =>
            {
                using var f = new Fixture("A" + (28 + pos));
                f.SetSlot(pos, id);
                f.SetSlot(pos, 0);
                f.Deliver(f.UnsetRequest(new[] { pos }));
                Check.Spoken("已取消随身物品配置。");
            });
            Registry.Add("A" + (32 + pos), dir + "方向配置失败静默", () =>
            {
                using var f = new Fixture("A" + (32 + pos));
                f.SetSlot(pos, 0);
                var task = f.SetRequest(pos, id);
                task.CSMsgRes!.Head.Ret = MsgErrCode.ErrClientCommInvalidParam;
                f.Deliver(task);
                Check.Spoken();
            });
            Registry.Add("A" + (36 + pos), dir + "方向只看不确认（放弃）无结果", () =>
            {
                using var f = new Fixture("A" + (36 + pos));
                f.SetSlot(pos, id);
                QuickItemSelectAnnouncer.NotifySelected(pos);
                Check.Spoken("第" + (pos + 1) + "格，" + name);
                Check.Equal(0, A11yLog.InfoLines.Count(x => x.Contains("配置成功")), "只看不点不得报配置成功");
            });
            Registry.Add("A" + (40 + pos), dir + "方向重复成功回包只报一次", () =>
            {
                using var f = new Fixture("A" + (40 + pos));
                f.SetSlot(pos, id);
                var task = f.SetRequest(pos, id);
                f.Deliver(task);
                f.Deliver(task);
                Check.Spoken("随身物品" + dir + "，已配置" + name + "。");
            });
            Registry.Add("A" + (44 + pos), dir + "方向换场景旧回包失效新回包正常", () =>
            {
                using var f = new Fixture("A" + (44 + pos));
                f.SetSlot(pos, id);
                var oldRpc = f.Rpc;
                var oldTask = f.SetRequest(pos, id);
                f.SwitchSave();
                f.Deliver(oldTask, owner: oldRpc);
                Check.Spoken();
                f.SetSlot(pos, id);
                f.Deliver(f.SetRequest(pos, id));
                Check.Spoken("随身物品" + dir + "，已配置" + name + "。");
            });
        }
    }
}
