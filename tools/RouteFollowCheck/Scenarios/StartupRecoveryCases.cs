namespace WkAccess.RouteFollowCheck;

// E5 的前 14 项保持老师隔离复验的编号。这里预约的是修好后的请求，不能接受旧 A 的额外寻路。
internal static partial class StartupRecoveryCases
{
    const string Map = "/Game/00Main/Maps/BYS/BYS_persistentlevel";
    static FVector V(int x) => new(x, 0, 0);

    public static void Register(List<CaseDefinition> list)
    {
        void Add(int id, string title, Action<ReplayEngine> run, Action<ReplayEngine> check)
            => list.Add(new CaseDefinition
            {
                Id = $"E5.{id}", Group = "E5", Title = title, Kind = CaseKind.Normal,
                InputNote = title, UsesOfficialData = false,
                BuildFixture = () => id == 31 ? A_Inputs.RelayFixture(false) : ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = run, Check = check,
            });

        void Story(int id, string title, int increase, string mode = "空")
            => Add(id, title, e => RunStory(e, increase, mode), e => CheckStory(e, increase, mode));
        void Heading(int id, string title, string pawn)
            => Add(id, title, e => RunHeading(e, pawn), e => CheckHeading(e, pawn));
        void Start(int id, string title, Change change, bool fail = false)
            => Add(id, title, e => RunStart(e, change, fail), e => CheckStart(e, change));

        Story(1, "剧情后直接恢复，距离增加 110 米", 11000, "直接");
        Story(2, "剧情后空一拍再恢复，距离增加 110 米", 11000);
        Story(3, "剧情后角色销毁再恢复，距离增加 110 米", 11000, "销毁");
        Heading(4, "空角色问方向，恢复后再问", "空");
        Heading(5, "有效角色朝后问方向", "正常");
        Start(6, "A 寻路中停止再启 B，A 成功返回", Change.Restart);
        Start(7, "A 寻路中直接切 B，A 成功返回", Change.Switch);
        Start(8, "A 寻路中停止，A 失败返回", Change.Stop, true);
        Start(9, "A 寻路中直接切 B，A 失败返回", Change.Switch, true);
        Start(10, "A 寻路中停止再启 B，A 失败返回", Change.Restart, true);
        Start(11, "直接启动 B", Change.OnlyB);
        Start(12, "A 寻路中停止，成功返回后再启动 B", Change.Later);
        Start(13, "A 寻路中停止，失败返回后再启动 B", Change.Later, true);
        Start(14, "起步投递抛异常后重启", Change.Throw);
        Start(15, "A 寻路中正确发起人解锁", Change.Unlock);
        Start(16, "A 寻路中其他发起人解锁", Change.WrongOwner);
        Start(17, "同一发起人切换目标，旧请求失败", Change.SameOwner, true);
        Start(18, "A 未返回直接切 B，B 未返回直接切 C", Change.Triple);
        Start(19, "A 主目标失败不消耗 B 的备用点", Change.Backup, true);
        Start(20, "A 的备用寻路返回前切 B", Change.DuringBackup, true);
        Start(21, "旧 A 已停止，成功结果不能写回", Change.Stop);
        Heading(22, "角色已销毁问方向，恢复后再问", "销毁");
        Story(23, "连续缺两拍后恢复，距离增加 9999 厘米", 9999, "连续");
        Story(24, "连续缺两拍后恢复，距离增加 10000 厘米", 10000, "连续");
        Story(25, "连续缺两拍后恢复，距离增加 10001 厘米", 10001, "连续");
        Story(26, "等待角色时停止，恢复后不再寻路", 0, "停止");
        Story(27, "等待角色时切 B，旧剧情不决定 B 去留", 11000, "换目标");
        Story(28, "等待角色期间玩家手动重询", 0, "主动");
        Story(29, "缺角色后恢复时恰好到达", -5000, "到达");
        Story(30, "剧情前没有有效距离，延迟恢复后仍可导航", 11000, "无前距");
        Add(31, "接力第一段寻路中解除原锁定", RunRelayStop, CheckRelayStop);
        Heading(32, "有效角色在原点问方向", "原点");
    }

    enum Change { OnlyB, Stop, Restart, Switch, Later, Throw, Unlock, WrongOwner, SameOwner, Triple, Backup, DuringBackup }

    static void RunStart(ReplayEngine e, Change change, bool fail)
    {
        var a = e.NewOwner("A", "A");
        var b = change == Change.SameOwner ? a : e.NewOwner("B", "B");
        e.SetMap(Map);
        e.SetPlayer(0, 0, 0);
        void StartB()
        {
            e.ExpectPath("新 B", V(0), V(7000), V(0), V(7000));
            e.StartFollowTo("B", V(7000), b, change == Change.Backup ? V(7500) : null);
        }
        void WhileWaiting()
        {
            e.Observe("A 尚未返回");
            if (change is Change.Unlock or Change.WrongOwner)
            {
                e.StopIfOwner(change == Change.Unlock ? a : b);
                return;
            }
            if (change is Change.Stop or Change.Later or Change.Restart) e.Stop();
            if (change is Change.Stop or Change.Later) return;
            if (change == Change.DuringBackup)
            {
                e.BeforePathReturn = StartB;
                return;
            }
            if (change == Change.Triple)
            {
                e.BeforePathReturn = () =>
                {
                    e.ExpectPath("新 C", V(0), V(9000), V(0), V(9000));
                    e.StartFollowTo("C", V(9000), e.NewOwner("C", "C"));
                };
            }
            StartB();
        }

        if (change == Change.Throw)
        {
            e.FailNextDispatch = true;
            e.StartFollowTo("A", V(2000), a);
        }
        else if (change != Change.OnlyB)
        {
            if (fail) e.ExpectNullPath("旧 A 失败", V(0), V(2000));
            else e.ExpectPath("旧 A", V(0), V(2000), V(0), V(2000));
            if (change == Change.DuringBackup) e.ExpectPath("A 备用", V(0), V(2500), V(0), V(2500));
            e.BeforePathReturn = WhileWaiting;
            e.StartFollowTo("A", V(2000), a, change is Change.Backup or Change.DuringBackup ? V(2500) : null);
        }
        e.Observe("A 返回后");
        if (change is Change.OnlyB or Change.Throw or Change.Later) StartB();
        e.SetTime(10200);
        e.Tick();
        e.SetTime(10400);
        e.Tick();
    }

    static void RunRelayStop(ReplayEngine e)
    {
        var owner = e.NewOwner("A", "A");
        e.SetMap(Map);
        e.SetPlayer(0, 0, 0);
        e.ExpectPath("A 第一接力点", V(0), V(3000), V(0), V(3000));
        e.BeforePathReturn = () => e.StopIfOwner(owner);
        e.StartFollowTo("A", V(10000), owner);
        e.Tick();
    }

    static void RunHeading(ReplayEngine e, string pawn)
    {
        e.SetMap(Map);
        int start = pawn == "原点" ? 0 : 5000;
        e.SetPlayer(start, 0, 0);
        e.ExpectPath("起步", V(start), V(start + 5000), V(start), V(start + 5000));
        e.StartFollowTo("A", V(start + 5000), e.NewOwner("A", "A"));
        e.Tick();
        e.SetTime(10200);
        e.SetYaw(180);
        e.SetPawnMissing(pawn == "空", pawn == "销毁");
        e.SpeakHeadingGuide();
        e.SetTime(10400);
        e.SetPawnMissing(false, false);
        e.SpeakHeadingGuide();
    }

    static void RunStory(ReplayEngine e, int increase, string mode)
    {
        e.SetMap(Map);
        e.SetPlayer(5000, 0, 0);
        e.ExpectPath("起步", V(5000), V(10000), V(5000), V(10000));
        e.StartFollowTo("A", V(10000), e.NewOwner("A", "A"));
        if (mode != "无前距") e.Tick();
        e.SetCg(true);
        e.SetTime(10200);
        e.Tick();
        e.SetCg(false);
        if (mode != "直接")
        {
            e.SetPawnMissing(mode != "销毁", mode == "销毁");
            e.SetTime(10400);
            e.Tick();
            if (mode == "连续") { e.SetTime(10600); e.Tick(); }
            if (mode == "停止") e.Stop();
            if (mode == "主动") e.RequestRepath();
            if (mode == "换目标") e.StartFollowTo("B", V(7000), e.NewOwner("B", "B"));
        }
        int x = 5000 - increase;
        e.SetPawnMissing(false, false);
        e.SetTime(mode == "连续" ? 10800 : 10600);
        e.SetPlayer(x, 0, 0);
        if (mode == "换目标") e.ExpectPath("切 B", V(x), V(7000), V(x), V(7000));
        else if (mode != "停止" && (increase <= 10000 || mode == "无前距"))
            e.ExpectPath("恢复重询", V(x), V(10000), V(x), V(10000));
        e.Tick();
    }

}
