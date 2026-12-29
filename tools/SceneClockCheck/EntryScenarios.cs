using WkAccess.BM;
using static WkAccess.BM.SceneMonitor;

namespace WkAccess.SceneClockCheck;

internal static partial class Program
{
    static void EntryScenarios()
    {
        string[] gameplay = { "battleDamage", "attackAlert", "soundHint", "defeat", "defeatBanner" };
        void Closed(string stage)
        {
            Check(!GameState.IsInGame, stage + " 不得放行");
            Check(gameplay.All(n => Probe.Count(n) == 0), stage + " 不得订阅战斗数据");
            foreach (var name in new[] { "player", "PopupSpeaker.BeginGameplay", "CombatGate.Poll",
                     "RebirthPointLibrary.PollCollect", "RebirthPointLibrary.NotifySceneReady",
                     "EnemyTracker.EnsureNameTables", "controller" })
                Check(Probe.PollCount(name) == 0, stage + " 不得读取 " + name);
        }
        void EnteredOnce()
        {
            Check(GameState.IsInGame && Probe.PollCount("player") == 1, "只启用一次玩家模块");
            Check(gameplay.All(n => Probe.Count(n) == 1), "战斗订阅一次");
            Check(Probe.PollCount("RebirthPointLibrary.NotifySceneReady") == 1, "进场采集一次");
            Check(!GSG.GSPageOP!.TopPage.Watched, "确认后不再监听顶页");
        }
        Scenario("G01", "启动、标题、读档保留输入与加载提示，原有定时器不越界", () =>
        {
            ColdStart();
            FireActive(5000);
            FireActive(7000);
            Closed("标题");
            Check(Probe.PollCount("world") == 1, "基础订阅完成后不再反复取世界");
            Check(InputNames.All(n => Probe.Count(n) == 1) && Probe.Count("loadingAnnouncer") == 1 &&
                  Probe.Count("cg") == 1, "输入、加载提示、剧情仍可接线");
            Signals("OLPSRH");
            FireActive(990000);
            Closed("解除暂停但加载屏仍在");
            Signal('C');
            Closed("未进入游玩场景");
            Signal('G');
            EnteredOnce();
        });
        int i = 1;
        foreach (var order in new[] { "CPH", "CHP", "PCH", "PHC", "HCP", "HPC" })
            Scenario("G0" + (++i), "关屏、玩家、主界面乱序 " + order, () =>
            {
                ColdStart();
                BGUCharacterCS.Initialized = true; // 模拟仍能拿到的旧对象
                Signals("OLG");
                for (int j = 0; j < 2; j++)
                {
                    Signal(order[j]);
                    FireActive(5000 + 2000*j);
                    Closed(order.Substring(0,j+1));
                }
                Signal(order[2]);
                Signals("HPCRMH");
                EnteredOnce();
                Check(Probe.PollCount("controller") == 0, "普通读档不靠旧角色补通知");
            });
        Scenario("G08", "关屏先到、仍暂停，顶页晚于显示通知", () =>
        {
            ColdStart();
            Signals("OLGPSCH");
            Closed("加载暂停");
            Signals("MR");
            Closed("其他菜单在顶层");
            var top = GSG.GSPageOP!.TopPage;
            Check(top.Watched, "待主界面时已订顶页");
            top.Set(new UIBattleMainCon());
            EnteredOnce();
        });
        Scenario("G09", "换图不继承旧对象和就绪事实，退回标题也重置", () =>
        {
            ColdStart();
            Signals("OLGPCH");
            EnteredOnce();
            BGUCharacterCS.Initialized = true;
            Signals("WCHG");
            FireActive(6000);
            Check(!GameState.IsInGame && Probe.PollCount("controller") == 0, "旧角色和旧主界面不能重开");
            Check(Probe.PollCount("PopupSpeaker.EndGameplay") == 1 && Probe.PollCount("AttackAlertMonitor.Stop") == 1, "离场解绑");
            Check(Probe.PollCount("NavMenu.leave") == 1 && Probe.PollCount("WaypointSonar.clear") == 1, "离场解除导航与路标监听");
            Signals("OLGPC");
            Check(GameState.IsInGame && Probe.PollCount("player") == 2, "新地图事件齐全后重新启动");
            Signals("OLPTHCG");
            Check(!GameState.IsInGame && Probe.PollCount("player") == 2, "取消读档后不沿用之前的角色通知");
        });
        Scenario("G10", "同图传送可保留已初始化的角色，仍需确认关屏和角色状态", () =>
        {
            ColdStart();
            Signals("OLGPCHOLG");
            Check(!GameState.IsInGame && Probe.PollCount("controller") == 0, "开屏后停止");
            Signal('C');
            Check(!GameState.IsInGame, "角色尚未就绪");
            BGUCharacterCS.Initialized = true;
            Signal('H');
            Check(GameState.IsInGame && Probe.PollCount("player") == 2, "已有角色的完成标志有效");
        });
        Scenario("G11", "热接入核验当前状态，卸载后旧顶页回调无效", () =>
        {
            ColdStart(attach: true);
            BGWGameInstanceCS.Loading = 1;
            Signals("HG");
            Closed("仍在加载");
            BGWGameInstanceCS.Loading = 0;
            Signal('H');
            Check(!GameState.IsInGame, "仅有角色对象不够");
            BGUCharacterCS.Initialized = true;
            Signal('H');
            EnteredOnce();
            Signals("OMC");
            var top = GSG.GSPageOP!.TopPage;
            Stop();
            top.Set(new UIBattleMainCon());
            Check(!top.Watched && !GameState.IsInGame && Probe.PollCount("player") == 1, "卸载不再响应");
        });
    }
}
