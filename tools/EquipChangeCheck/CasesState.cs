namespace EquipChangeCheck;

internal static partial class Program
{
    static void RegisterStateCases()
    {
        Add("B01", "启动先取现有穿戴基线", "已有齐天4件，启动不补报；随后4→3只报失去4", p =>
        {
            DefineA();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, P(101), P(102), P(103), P(104));
            EquipChangeAnnouncer.Start();
            p.Eq("启动时不补报", "静默", Lab.Shown());
            Lab.Worn(player, P(101), P(102), P(103));
            Lab.UnWear(1104);
            p.Eq("启动后的真实变化", "失去齐天套装4件套效果", Lab.Shown());
        });

        Add("B02", "重启后重建基线，不拿旧角色/旧快照比较", "Start(A4)→Stop→状态变A2→Start→再触发2→1", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103), P(104));
            EquipChangeAnnouncer.Stop();
            Lab.Worn(player, P(101), P(102));
            EquipChangeAnnouncer.Start();
            p.Eq("重启不补报", "静默", Lab.Shown());
            Lab.Worn(player, P(101));
            Lab.UnWear(1102);
            p.Eq("以新基线报2→1", "失去齐天套装2件套效果", Lab.Shown());
        });

        Add("B03", "换图后焦点前观察建立新基线", "m1 齐天4件；到 m2 实际为3件，先 ObserveFocusBaseline，再穿回第4件", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103), P(104));
            WkAccess.BM.GameState.CurrentMapName = "m2";
            Lab.Worn(player, P(101), P(102), P(103));
            EquipChangeAnnouncer.ObserveFocusBaseline();
            p.Eq("换图基线不补报", "静默", Lab.Shown());
            Lab.Worn(player, P(101), P(102), P(103), P(104));
            Lab.Wear(1104);
            p.Eq("新图第一次真实变化", "触发齐天套装4件套效果", Lab.Shown());
        });

        Add("B04", "换图后首个成功应答只建新基线", "m1 齐天4件；m2 实际为齐天3件；无焦点前观察，直接收到卸下成功的延迟结果", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103), P(104));
            WkAccess.BM.GameState.CurrentMapName = "m2";
            Lab.Worn(player, P(101), P(102), P(103));
            Lab.UnWear(1104);
            p.Eq("跨图旧基线不补报", "静默", Lab.Shown());
            Lab.Worn(player, P(101), P(102), P(103), P(104));
            Lab.Wear(1104);
            p.Eq("之后按 m2 基线报4", "触发齐天套装4件套效果", Lab.Shown());
        });

        Add("B05", "启动时玩家未就绪，焦点前观察补取基线", "Start 无玩家；A1 出现并聚焦；再穿 A2", p =>
        {
            DefineA();
            GSG.GamePlayer = null;
            EquipChangeAnnouncer.Start();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, P(101));
            EquipChangeAnnouncer.ObserveFocusBaseline();
            p.Eq("补取基线不补报", "静默", Lab.Shown());
            Lab.Worn(player, P(101), P(102));
            Lab.Wear(1102);
            p.Eq("首次真实变化", "触发齐天套装2件套效果", Lab.Shown());
        });

        Add("B06", "没有任何观察时，首个成功只作保守基线", "Start 无玩家；A1→A2 已发生才收到本模组没见过基线的成功应答", p =>
        {
            DefineA();
            GSG.GamePlayer = null;
            EquipChangeAnnouncer.Start();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, P(101), P(102));
            Lab.Wear(1102);
            p.Eq("首个无基线成功不补报", "静默", Lab.Shown());
            Lab.Worn(player, P(101), P(102), P(103));
            Lab.Wear(1103);
            p.Eq("2→3不报", "静默", Lab.Shown());
            Lab.Worn(player, P(101), P(102), P(103), P(104));
            Lab.Wear(1104);
            p.Eq("之后真实3→4报4", "触发齐天套装4件套效果", Lab.Shown());
        });

        Add("B07", "换角色不把前角色档位当失去", "角色1齐天4件；换成角色2行者3件；随后行者3→4", p =>
        {
            DefineA();
            Begin(P(101), P(102), P(103), P(104));
            var other = Lab.NewPlayer(2);
            Lab.Worn(other, P(201), P(202), P(203));
            Lab.UnWear(1204); // 新角色的首个成功只建立新基线
            p.Eq("换角色不报旧套失去", "静默", Lab.Shown());
            Lab.Worn(other, P(201), P(202), P(203), P(204));
            Lab.Wear(1204);
            p.Eq("新角色真实变化", "触发行者套装4件套效果", Lab.Shown());
        });

        Add("B08", "读取失败不等于确实卸空", "基线齐天4件；EquipList=null 时收到卸下成功→静默；恢复可读且实际为空→报失去全部", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103), P(104));
            player.Actor!.Wear!.EquipList = null;
            Lab.UnWear(1104);
            p.Eq("读失败静默且不丢基线", "静默", Lab.Shown());
            p.True("留下读取失败日志", TestLog.Logs.Any(l => l.Contains("读取失败")));
            player.Actor!.Wear!.EquipList = new EquipListBox { ValueList = new() };
            Lab.UnWear(1104);
            p.Eq("恢复后确实是空", "失去齐天套装2件套效果；失去齐天套装4件套效果", Lab.Shown());
        });

        Add("B09", "生效套装配置缺失时不当成失去", "基线齐天4件；穿3件实际状态时套装配置表缺该套装→读取失败；恢复配置且实际空→才报失去", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103), P(104));
            Lab.Suits.Remove(10);
            Lab.Worn(player, P(101), P(102), P(103));
            Lab.Wear(1104);
            p.Eq("配置表读失败静默", "静默", Lab.Shown());
            Lab.Suit(10, "齐天套装", 2, 4);
            Lab.Worn(player);
            Lab.UnWear(1104);
            p.Eq("原基线保留后确实卸空", "失去齐天套装2件套效果；失去齐天套装4件套效果", Lab.Shown());
        });

        Add("B10", "套装计数抛异常时保留基线", "基线齐天4件；RoleAttrHelper 抛错的那次卸下应答静默；恢复后确实为空才报", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103), P(104));
            Lab.FailSuitCalc = true;
            Lab.Worn(player);
            Lab.UnWear(1104);
            p.Eq("计数抛错静默", "静默", Lab.Shown());
            Lab.FailSuitCalc = false;
            Lab.UnWear(1104);
            p.Eq("恢复后按原基线报失去", "失去齐天套装2件套效果；失去齐天套装4件套效果", Lab.Shown());
        });

        Add("B11", "Stop 后旧游戏线程回调失效", "齐天3件的旧 Wear(齐天4) 成功先排入游戏线程队列；随后 Stop 再 Start；真实穿回齐天4后，旧回调才真正执行", p =>
        {
            DefineA();
            var player = Begin(P(101), P(102), P(103));
            Lab.QueueWear(1104);
            EquipChangeAnnouncer.Stop();
            EquipChangeAnnouncer.Start();
            Lab.Worn(player, P(101), P(102), P(103), P(104));
            EquipChangeCheck.TestDispatch.Flush();
            p.Eq("旧回调不开口", "静默", Lab.Shown());
            Lab.Wear(1104);
            p.Eq("新轮自身正常", "触发齐天套装4件套效果", Lab.Shown());
        });

        Add("B12", "Stop 后新提交也静默", "Stop→实际齐天1→2→Wear 成功→静默；重新 Start 后按当前基线工作", p =>
        {
            DefineA();
            var player = Begin(P(101));
            EquipChangeAnnouncer.Stop();
            Lab.Worn(player, P(101), P(102));
            Lab.Wear(1102);
            p.Eq("停止后静默", "静默", Lab.Shown());
            EquipChangeAnnouncer.Start();
            Lab.Worn(player, P(101));
            Lab.UnWear(1102);
            p.Eq("重新启动后按新基线报失去2", "失去齐天套装2件套效果", Lab.Shown());
        });

        Add("B13", "重复 Start 不叠加、不吞真实变化", "齐天1件；连续 Start 两次；再穿第2件", p =>
        {
            DefineA();
            var player = Lab.NewPlayer(1);
            Lab.Worn(player, P(101));
            EquipChangeAnnouncer.Start();
            EquipChangeAnnouncer.Start();
            Lab.Worn(player, P(101), P(102));
            Lab.Wear(1102);
            p.Eq("整句", "触发齐天套装2件套效果", Lab.Shown());
            p.Eq("次数", "1", Lab.Speaks.Count.ToString());
        });
    }
}
