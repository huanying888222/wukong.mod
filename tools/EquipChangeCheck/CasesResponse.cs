namespace EquipChangeCheck;

internal static partial class Program
{
    static void RegisterResponseCases()
    {
        Add("C01", "重复穿戴成功应答不重复播", "齐天1→2 成功后，同一 Wear(1102) 成功再回一次", p =>
        {
            DefineA();
            var player = Begin(P(101));
            Lab.Worn(player, P(101), P(102));
            Lab.Wear(1102);
            Lab.Wear(1102);
            p.Eq("整句", "触发齐天套装2件套效果", Lab.Shown());
            p.Eq("次数", "1", Lab.Speaks.Count.ToString());
        });

        Add("C02", "重复卸下成功应答不重复播", "齐天2→1 成功后，同一 UnWear(1102) 成功再回一次", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102));
            Lab.Worn(player, P(101));
            Lab.UnWear(1102);
            Lab.UnWear(1102);
            p.Eq("整句", "失去齐天套装2件套效果", Lab.Shown());
            p.Eq("次数", "1", Lab.Speaks.Count.ToString());
        });

        Add("C03", "失败应答不报且不改变基线", "齐天1→2 实际已变，先回 success=false；再回同请求 success=true", p =>
        {
            DefineA();
            var player = Begin(P(101));
            Lab.Worn(player, P(101), P(102));
            EquipChangeAnnouncer.SubmitNativeResult(false, false, WkAccess.BM.UI.EquipChangeOperation.Wear, 1102);
            EquipChangeCheck.TestDispatch.Flush();
            p.Eq("失败应答静默", "静默", Lab.Shown());
            Lab.Wear(1102);
            p.Eq("真正成功后报", "触发齐天套装2件套效果", Lab.Shown());
        });

        Add("C04", "超时应答不报", "齐天1→2 超时 timedOut=true；随后正常 success=true", p =>
        {
            DefineA();
            var player = Begin(P(101));
            Lab.Worn(player, P(101), P(102));
            EquipChangeAnnouncer.SubmitNativeResult(true, true, WkAccess.BM.UI.EquipChangeOperation.Wear, 1102);
            EquipChangeCheck.TestDispatch.Flush();
            p.Eq("超时静默", "静默", Lab.Shown());
            Lab.Wear(1102);
            p.Eq("之后正常报", "触发齐天套装2件套效果", Lab.Shown());
        });

        Add("C05", "取消无结算回调不报", "齐天1件时发起穿第2件但取消（无回调、状态不变）；随后真正成功穿戴", p =>
        {
            DefineA();
            var player = Begin(P(101));
            EquipChangeCheck.TestDispatch.Flush();
            p.Eq("取消静默", "静默", Lab.Shown());
            Lab.Worn(player, P(101), P(102));
            Lab.Wear(1102);
            p.Eq("后来真实成功", "触发齐天套装2件套效果", Lab.Shown());
        });

        Add("C06", "延迟旧穿戴应答不报中间档位", "基线齐天3+行者1；最终齐天3+行者2；先处理旧 Wear(齐天4)，后处理 Wear(行者2)", p =>
        {
            DefineA();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, P(101), P(102), P(103), P(201));
            EquipChangeAnnouncer.Start();
            Lab.Worn(player, P(101), P(102), P(103), P(201), P(202));
            Lab.Wear(1104);
            p.Eq("旧应答静默（当前未穿齐天4）", "静默", Lab.Shown());
            Lab.Wear(1202);
            p.Eq("只报最终新进行者2", "触发行者套装2件套效果", Lab.Shown());
            p.Eq("次数", "1", Lab.Speaks.Count.ToString());
        });

        Add("C07", "延迟旧卸下应答不报中间失去", "基线齐天4；卸下后已重新穿上同 UID；旧 UnWear(1104) 成功这时才到", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103), P(104));
            Lab.UnWear(1104);
            Lab.Wear(1104);
            p.Eq("整句", "静默", Lab.Shown());
        });

        Add("C08", "乱序结算只反映最终真实穿戴", "基线齐天3+行者1；最终齐天3+行者2；Wear(齐天4 旧)先排、Wear(行者2 新)后排队再执行", p =>
        {
            DefineA();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, P(101), P(102), P(103), P(201));
            EquipChangeAnnouncer.Start();
            Lab.Worn(player, P(101), P(102), P(103), P(201), P(202));
            Lab.QueueWear(1104);
            Lab.QueueWear(1202);
            EquipChangeCheck.TestDispatch.Flush();
            p.Eq("整句", "触发行者套装2件套效果", Lab.Shown());
            p.Eq("次数", "1", Lab.Speaks.Count.ToString());
        });

        Add("C09", "快速连续穿戴每档只报新增", "齐天1→2 成功、2→3 成功、3→4 成功连发；再补来重复的旧齐天2应答", p =>
        {
            DefineA();
            var player = Begin(P(101));
            Lab.Worn(player, P(101), P(102));
            Lab.Wear(1102);
            Lab.Worn(player, P(101), P(102), P(103));
            Lab.Wear(1103);
            Lab.Worn(player, P(101), P(102), P(103), P(104));
            Lab.Wear(1104);
            Lab.Wear(1102);
            p.Eq("整句序列", "触发齐天套装2件套效果 | 触发齐天套装4件套效果", Lab.Shown());
            p.Eq("次数", "2", Lab.Speaks.Count.ToString());
        });

        Add("C10", "成功但穿戴/档位没变不报", "齐天2件时收到已穿实例(1102)的 Wear 成功", p =>
        {
            DefineA();
            Begin(P(101), P(102));
            Lab.Wear(1102);
            p.Eq("整句", "静默", Lab.Shown());
        });

        Add("C11", "成功请求 UID 与真实穿戴不匹配", "齐天2件时收到 Wear(未知 UID 9999) 成功；实际未新增", p =>
        {
            DefineA();
            Begin(P(101), P(102));
            Lab.Wear(9999);
            p.Eq("整句", "静默", Lab.Shown());
        });

        Add("C12", "操作类型与结果不符不报", "基线齐天4；实际已空；先错误回 Wear(1104) 成功，再正确回 UnWear(1104) 成功", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103), P(104));
            Lab.Worn(player);
            Lab.Wear(1104);
            p.Eq("Wear 成功与当前不在身上不符", "静默", Lab.Shown());
            Lab.UnWear(1104);
            p.Eq("UnWear 成功才报失去全部", "失去齐天套装2件套效果；失去齐天套装4件套效果", Lab.Shown());
        });
    }
}
