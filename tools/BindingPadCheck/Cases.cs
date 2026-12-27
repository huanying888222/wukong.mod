using UnrealEngine.InputCore;
using ArchiveB1;
using WkAccess.A11yMod;
using WkAccess.BM;
using WkAccess.BM.Navigation;

namespace WkAccess.A11y;

public static partial class Program
{
    static string OnlyRuns => string.Join("|", Calls.Where(c => c.StartsWith("run:", StringComparison.Ordinal) || c.StartsWith("native-run:", StringComparison.Ordinal)).Select(c => c.Split(':')[1]));
    static int CountCall(string prefix) => Calls.Count(c => c.StartsWith(prefix, StringComparison.Ordinal));
    static string? LastCall(string prefix) => Calls.LastOrDefault(c => c.StartsWith(prefix, StringComparison.Ordinal));

    // 前一次失败后不重置整个绑定/Wired 世界，只清调用账用于同一用例里的下一段。
    static void ClearLog() { Calls.Clear(); }

    static void AddCases(List<CaseDef> c)
    {
        c.Add(C("S01", "未改键 Y 短按在背包只走一次详情；无绑定的 A 不调用任何业务", () =>
        {
            Prepare(); GameState.IsBattleMainShowing = false;
            YTap(1000, 1050);
            Eq(OnlyRuns, "kb.speak.itemDesc", "S01.y", "默认 Y 只调用详情");
            Eq(CountCall("can:kb.speak.itemDesc:"), 1, "S01.can", "只问一次资格");
            Eq(CountCall("run:kb.speak.itemDesc:"), 1, "S01.run", "只执行一次");
        }));

        c.Add(C("B01", "方向短按 399/400/401/450/499 松开立即扫；500/501 不补扫", () =>
        {
            foreach (var d in new[]
            {
                (KLeft, "kb.scan.building", "kb.lock.landmark"),
                (KRight, "kb.scan.interact", "kb.lock.interact"),
                (KDown, "kb.scan.enemy", "kb.lock.enemy"),
                (KUp, "kb.speak.heading", "kb.menu.story"),
            })
            {
                foreach (int ms in new[] { 399, 400, 401, 450, 499 })
                {
                    Prepare();
                    Down(d.Item1, 1000); Up(d.Item1, 1000 + ms);
                    Eq(OnlyRuns, d.Item2, $"B01.{d.Item2}.{ms}", $"{ms}ms 松开立即走原短按功能一次");
                    Eq(CountCall("can:" + d.Item3 + ":"), 0, $"B01.{d.Item2}.{ms}.hold", "未到点不问长按资格");
                }
            }
        }));

        c.Add(C("B02", "方向长按 500/501 到点触发锁定且松开不补扫", () =>
        {
            foreach (int ms in new[] { 500, 501 })
            {
                Prepare();
                Down(KLeft, 1000);
                Tick(1500, 0, 0);
                Eq(OnlyRuns, "kb.lock.landmark", $"B02.{ms}.at", $"{ms}ms 到 500 先触发长按");
                ClearLog();
                Up(KLeft, 1000 + ms);
                Eq(OnlyRuns, "", $"B02.{ms}.up", "长按松开不补短扫");
            }
            Prepare(); Down(KLeft, 1000); Tick(1499, 0, 0);
            Eq(OnlyRuns, "", "B02.499", "499 不足长按"); Up(KLeft, 1400);
            Eq(OnlyRuns, "kb.scan.building", "B02.499up", "499 松开仍是短按");
        }));

        c.Add(C("NAV01", "长按上开剧情菜单，重复按下和松手不能把主线移到末条支线", () =>
        {
            Prepare();
            NavMenu.Events.Clear();
            OnActionRun = id => { if (id == "kb.menu.story") NavMenu.CurrentMode = NavMenu.Mode.Selecting; };
            Down(KUp, 1000); Tick(1500, 0, 0); Tick(1534, 0, 0);
            Down(KUp, 1550); Down(KUp, 1600); Up(KUp, 1650);
            Eq(OnlyRuns, "kb.menu.story", "NAV01.open", "只打开一次");
            Eq(string.Join(",", NavMenu.Events), "", "NAV01.focus", "没有多余的上一条");
            Tap(KUp, 1651, 1680);
            Eq(string.Join(",", NavMenu.Events), "OnUp", "NAV01.next", "真正下一次短按立即上一条");
        }));

        c.Add(C("NAV02", "菜单长按上退出，仍按住时不能重新开菜单，松手后可立即重开", () =>
        {
            Prepare();
            NavMenu.Events.Clear();
            NavMenu.CurrentMode = NavMenu.Mode.Selecting;
            Down(KUp, 1000);
            var fire = CaptureLongTimer("Up");
            At(1500); fire();
            Eq(string.Join(",", NavMenu.Events), "OnUpLongPress", "NAV02.exit", "只退出一次");
            NavMenu.CurrentMode = NavMenu.Mode.Idle;
            Down(KUp, 1510); Down(KUp, 1550); Tick(2010, 0, 0); Up(KUp, 2100);
            Eq(OnlyRuns, "", "NAV02.repeat", "按住不重开、不报方向");
            Down(KUp, 2101); Tick(2601, 0, 0); Up(KUp, 2602);
            Eq(OnlyRuns, "kb.menu.story", "NAV02.next", "松手后下一次长按正常打开");
        }));

        c.Add(C("NAV03", "手柄上键按住时从别处关菜单，旧长按和松手都不能作用于新页面", () =>
        {
            foreach (bool held in new[] { false, true })
            {
                Prepare();
                NavMenu.CurrentMode = NavMenu.Mode.Selecting;
                Down(KUp, 1000);
                var fire = CaptureLongTimer("Up");
                NavMenu.CurrentMode = NavMenu.Mode.Idle;
                if (held) { At(1500); fire(); }
                Up(KUp, held ? 1600 : 1200);
                Eq(string.Join(",", NavMenu.Events), "", "NAV03." + held, "没有迟到动作");
            }
        }));

        c.Add(C("NAV04", "剧情、传送确认按住时退出，不得补扫或触发长按锁定", () =>
        {
            foreach (var (key, name, mode) in new[] {
                (KDown, "Down", NavMenu.Mode.Selecting), (KRight, "Right", NavMenu.Mode.Selecting),
                (KLeft, "Left", NavMenu.Mode.TeleportConfirm), (KRight, "Right", NavMenu.Mode.TeleportConfirm) })
            {
                Prepare();
                NavMenu.CurrentMode = mode;
                Down(key, 1000);
                var fire = CaptureLongTimer(name);
                NavMenu.CurrentMode = NavMenu.Mode.Idle;
                Down(key, 1090); At(1500); fire(); Tick(1650, 0, 0); Up(key, 1700);
                Eq(OnlyRuns + string.Join(",", NavMenu.Events), "", "NAV04." + name, "没有补扫、传送或重挂锁定");
                Tap(key, 1710, 1750);
                Check(OnlyRuns.StartsWith("kb.scan."), "NAV04.fresh", "真正再按仍可扫描");
            }
        }));

        c.Add(C("NAV05", "全部数字键在切页时不能被新页面重复领取", () =>
        {
            foreach (var key in new[] { KUp, KDown, KLeft, KRight, KA, KB, KX, KY, KRB, KL3, KR3, KStart, KBack })
            {
                Prepare();
                Down(key, 1000);
                NavMenu.CurrentMode = NavMenu.Mode.Selecting;
                Tick(1100, 0, 0);
                ClearLog(); NavMenu.Events.Clear();
                Down(key, 1140); Down(key, 1150); Up(key, 1190);
                Eq(OnlyRuns + string.Join(",", NavMenu.Events), "", "NAV05." + key, "旧按住不成为新菜单操作");
            }
        }));

        c.Add(C("NAV06", "同模式重开菜单，旧操作全部失效", () =>
        {
            Prepare(); NavMenu.CurrentMode = NavMenu.Mode.Selecting;
            Down(KDown, 1100); NavMenu.CurrentMode = NavMenu.Mode.Idle;
            NavMenu.CurrentMode = NavMenu.Mode.Selecting; Up(KDown, 1150);
            Eq(string.Join(",", NavMenu.Events), "", "NAV06.focus", "没有翻页");
            Tap(KDown, 1170, 1180);
            Eq(string.Join(",", NavMenu.Events), "OnDown", "NAV06.next", "新按一次下翻");
            Prepare(); Down(KR3, 1200); NavMenu.CurrentMode = NavMenu.Mode.Selecting;
            NavMenu.CurrentMode = NavMenu.Mode.Idle; Tick(1800, 0, 0); Up(KR3, 1810);
            Eq(OnlyRuns, "", "NAV06.r3", "旧长按没有解锁");
        }));

        c.Add(C("NAV07", "两根扳机改绑长按，跨菜单后不重挂", () =>
        {
            foreach (bool right in new[] { true, false })
            {
                Prepare(right);
                Bind(right ? "kb.menu.history" : "kb.ui.help", right ? "RT:Hold" : "LT:Hold");
                byte lt = (byte)(right ? 0 : 255), rt = (byte)(right ? 255 : 0);
                Tick(900, 0, 0); Tick(1000, lt, rt);
                NavMenu.CurrentMode = NavMenu.Mode.Selecting; NavMenu.CurrentMode = NavMenu.Mode.Idle;
                Tick(1550, lt, rt); Tick(1600, 0, 0);
                Eq(OnlyRuns, "", "NAV07.stale", "扳机旧长按失效");
                Tick(1700, lt, rt); Tick(2200, lt, rt); Tick(2220, 0, 0);
                Eq(OnlyRuns, right ? "kb.menu.history" : "kb.ui.help", "NAV07.new", "松开再按仍正常");
            }
        }));

        c.Add(C("B03", "右双击窗口 399/400 立即询问一次，401 不询问并保留两次短按", () =>
        {
            foreach (int gap in new[] { 399, 400 })
            {
                Prepare(); NavMenu.IsInteractLocked = true;
                Tap(KRight, 1000, 1050); Tap(KRight, 1100, 1050 + gap);
                Eq(OnlyRuns, "kb.scan.interact|kb.teleport.interact", $"B03.{gap}", "第二次松开立即传送询问，替代第二次扫描");
                Eq(CountCall("can:kb.teleport.interact:"), 1, $"B03.{gap}.can", "只查一次询问资格");
                Eq(CountCall("run:kb.teleport.interact:"), 1, $"B03.{gap}.run", "只询问一次");
            }
            Prepare(); NavMenu.IsInteractLocked = true;
            Tap(KRight, 1000, 1050); Tap(KRight, 1100, 1451);
            Eq(OnlyRuns, "kb.scan.interact|kb.scan.interact", "B03.401", "401 毫秒未成双击，本下仍扫");
            Eq(CountCall("can:kb.teleport.interact:"), 0, "B03.401.can", "窗口外不问询问");
        }));

        c.Add(C("B04", "无对应锁双击不抢第二短按；资格拒绝后保留可用扫怪", () =>
        {
            Prepare(); GameState.IsBattleMainShowing = true; NavMenu.IsInteractLocked = true; Deny.Add("kb.teleport.interact");
            Tap(KRight, 1000, 1050); Tap(KRight, 1100, 1350);
            Eq(OnlyRuns, "kb.scan.interact|kb.scan.interact", "B04", "询问无资格后本次仍短扫");
            Eq(CountCall("can:kb.teleport.interact:"), 1, "B04.can", "双击先问资格一次");
            Eq(CountCall("run:kb.teleport.interact:"), 0, "B04.norun", "无资格不调 TryRun");
        }));

        c.Add(C("B05", "有效双击询问完成即清连按，第三下重新从短按计", () =>
        {
            Prepare(); NavMenu.IsInteractLocked = true;
            Tap(KRight, 1000, 1050); Tap(KRight, 1100, 1250); Tap(KRight, 1300, 1350);
            Eq(OnlyRuns, "kb.scan.interact|kb.teleport.interact|kb.scan.interact", "B05", "双击清账后第三下是新短按");
            Eq(CountCall("run:kb.teleport.interact:"), 1, "B05.once", "询问只一次");
        }));

        c.Add(C("B06", "状态布局二 X：第一下即时状态、第二下气力神力、第三下元气、第四下重计", () =>
        {
            Prepare(false);
            XTap(1000, 1050); XTap(1100, 1200); XTap(1250, 1400); XTap(1450, 1600);
            Eq(OnlyRuns, "kb.speak.status|kb.speak.staminaEnergy|kb.speak.vigorFabao|kb.speak.status", "B06", "X 四击节奏和第五批一致");
            Eq(CountCall("run:kb.speak.status:"), 2, "B06.tap", "第四下重新短按");
            Eq(CountCall("run:kb.speak.staminaEnergy:"), 1, "B06.double", "第二下双击");
            Eq(CountCall("run:kb.speak.vigorFabao:"), 1, "B06.triple", "第三下三连");
        }));

        c.Add(C("B07", "状态布局一 RB：400 内短按、401 不算短按；双击/三连仍按 500 释放间隔", () =>
        {
            Prepare(true);
            RBTap(1000, 1400); RBTap(1500, 1900); RBTap(2000, 2400);
            Eq(OnlyRuns, "kb.speak.status|kb.speak.staminaEnergy|kb.speak.vigorFabao", "B07.rb", "RB 三击仍用 500 窗口且每按不超400");
            Prepare(true); RBTap(1000, 1401);
            Eq(OnlyRuns, "", "B07.401", "类型一 RB 401 毫秒是疾奔不算短按");
            Prepare(true); RBTap(1000, 1050); RBTap(1200, 1300);
            Eq(OnlyRuns, "kb.speak.status|kb.speak.staminaEnergy", "B07.two", "两次 RB 各不超400，释放间隔250");
        }));

        c.Add(C("B08", "状态释放间隔边界：499/500 仍成双，501 重新从单击算", () =>
        {
            foreach (int gap in new[] { 499, 500 })
            {
                Prepare(false); XTap(1000, 1050); XTap(1200, 1050 + gap);
                Eq(OnlyRuns, "kb.speak.status|kb.speak.staminaEnergy", $"B08.{gap}", $"{gap} 毫秒释放间隔成双");
            }
            Prepare(false); XTap(1000, 1050); XTap(1200, 1551);
            Eq(OnlyRuns, "kb.speak.status|kb.speak.status", "B08.501", "501 毫秒是两次短按");
            Prepare(false); XTap(1000, 1050); XTap(1100, 1120); XTap(1140, 1180);
            Eq(OnlyRuns, "kb.speak.status|kb.speak.staminaEnergy|kb.speak.vigorFabao", "B08.triple", "50/60 间隔三连元气");
            Prepare(false); XTap(1000, 1050); XTap(1100, 1120); XTap(1580, 1621);
            Eq(OnlyRuns, "kb.speak.status|kb.speak.staminaEnergy|kb.speak.status", "B08.triple501", "第二段501 未成三连，本次按新短击");
        }));

        c.Add(C("B09", "布局二 X 交互保护：被守卫拒绝的单按不攒双击，解除后第一下只是状态", () =>
        {
            Prepare(false); Deny.Add("kb.speak.status");
            XTap(1000, 1050);
            Eq(OnlyRuns, "", "B09.guard", "交互保护下状态不执行");
            Eq(CountCall("can:kb.speak.status:"), 1, "B09.can", "仍只问资格一次");
            Deny.Remove("kb.speak.status"); ClearLog();
            XTap(1100, 1200);
            Eq(OnlyRuns, "kb.speak.status", "B09.next", "守卫解除后的下一按是单击而非误成双击");
        }));

        c.Add(C("B10", "L3 单按披挂属性；导航中按下到按下 499/500 才重询，501 不重询", () =>
        {
            Prepare(false); GameState.IsBattleMainShowing = false; RouteFollower.IsFollowing = false;
            Tap(KL3, 1000, 1050);
            Eq(OnlyRuns, "kb.ui.playerAttr", "B10.single", "背包 L3 单按打开属性一次");

            Prepare(false); GameState.IsBattleMainShowing = false; RouteFollower.IsFollowing = true;
            Tap(KL3, 1000, 1050); Tap(KL3, 1499, 1549);
            Eq(OnlyRuns, "kb.ui.playerAttr|kb.route.repath", "B10.499", "按下到按下499 重询且第二下不重复开属性");

            Prepare(false); GameState.IsBattleMainShowing = false; RouteFollower.IsFollowing = true;
            Tap(KL3, 2000, 2100); Tap(KL3, 2500, 2700);
            Eq(OnlyRuns, "kb.ui.playerAttr|kb.route.repath", "B10.500", "按住时长不同不影响500按下到按下闭区间");

            Prepare(false); GameState.IsBattleMainShowing = false; RouteFollower.IsFollowing = true;
            Tap(KL3, 3000, 3050); Tap(KL3, 3501, 3601);
            Eq(OnlyRuns, "kb.ui.playerAttr|kb.ui.playerAttr", "B10.501", "501 不成双，仍是属性单按");
        }));

        c.Add(C("B11", "R3 双击回中与长按解锁分清：399/400 回中、401 不回中、长按到点仅解锁", () =>
        {
            foreach (int gap in new[] { 399, 400 })
            {
                Prepare(); Tap(KR3, 1000, 1050); Tap(KR3, 1100, 1050 + gap);
                Eq(OnlyRuns, "kb.camera.recenter", $"B11.{gap}", "R3 双击只回中一次");
            }
            Prepare(); Tap(KR3, 1000, 1050); Tap(KR3, 1110, 1451);
            Eq(OnlyRuns, "", "B11.401", "R3 401 不回中，也不触发装备里的其他手势");
            Prepare(); Down(KR3, 2000); Tick(2499, 0, 0);
            Eq(OnlyRuns, "", "B11.499", "499 未到长按"); Tick(2500, 0, 0);
            Eq(OnlyRuns, "kb.lock.unlockAll", "B11.500", "500 到点解锁全部");
            Up(KR3, 2700);
            Eq(OnlyRuns, "kb.lock.unlockAll", "B11.up", "长按后的松开不补双击回中");
        }));

        c.Add(C("B12", "默认方向/面键/肩键/LT 的键位各归各动作：左扫建筑、上引导、下扫怪、LT 路标声呐", () =>
        {
            Prepare();
            Tap(KLeft, 1000, 1050); Tap(KUp, 1100, 1150); Tap(KDown, 1200, 1250);
            Eq(OnlyRuns, "kb.scan.building|kb.speak.heading|kb.scan.enemy", "B12.directions", "三向默认短按");
            ClearLog(); LT(1300, false); LT(1350, true); LT(1700, false);
            Eq(OnlyRuns, "kb.sonar.waypoint", "B12.lt", "LT 干净短按400ms世界路标声呐");
            ClearLog(); LT(1800, false); LT(1900, true); LT(2301, false);
            Eq(OnlyRuns, "", "B12.lt401", "LT 401 不触发声呐");
        }));

        c.Add(C("S02", "默认战斗/背包各常用动作真实按键映射：状态、详情、属性、回中互不串", () =>
        {
            Prepare(true); GameState.IsBattleMainShowing = false;
            YTap(1000, 1050); Tap(KL3, 1100, 1150);
            GameState.IsBattleMainShowing = true;
            Tap(KR3, 1200, 1250); Tap(KR3, 1300, 1350);
            Eq(OnlyRuns, "kb.speak.itemDesc|kb.ui.playerAttr|kb.camera.recenter", "S02", "Y→详情、L3→属性、R3双击→回中");
        }));

        // ── 原生默认路径仍由第四批 StanceGestureGate 计数、捕获、放行；新引擎不调用学生5端点。 ──
        foreach (int dir in new[] { 0, 1, 2 })
        {
            foreach (var pair in new[] { (199, 199), (200, 200), (201, 199), (199, 201) })
            {
                int d = dir; long g1 = pair.Item1, g2 = pair.Item2;
                string tag = d == 0 ? "left" : d == 1 ? "up" : "right";
                c.Add(C($"T{d}{g1}{g2}", $"默认三连 {tag} 原路径：间隔{g1}/{g2} 前两下即时，仅两段都≤200 才请求一次", () =>
                {
                    RunDefaultStanceTriple(d, g1, g2);
                }));
            }
        }

        c.Add(C("B13", "默认招云三连沿用原牌：前两下扫怪，第二/三下原牌只吞扫怪，不调用学生5新端点", () =>
        {
            Prepare();
            Tap(KDown, 1000, 1050);
            Eq(OnlyRuns, "kb.scan.enemy", "B13.1", "第一下即时扫怪");
            CloudMoveGate.Queue(false); ClearLog();
            Tap(KDown, 1100, 1200);
            Eq(OnlyRuns, "", "B13.2", "第二下持旧牌，跳过本次扫怪");
            CloudMoveGate.Queue(true); ClearLog();
            Tap(KDown, 1250, 1350);
            Eq(OnlyRuns, "", "B13.3", "第三下持旧牌，跳过扫怪");
            Eq(CountCall("native-run:kb.cloud.toggle:"), 0, "B13.newnative", "默认原生不走新桥");
            Eq(CloudMoveGate.ConsumeCalls, 3, "B13.consume", "三次松开各原消费一次，没有重复领牌");
            ClearLog(); Tap(KDown, 1450, 1500);
            Eq(OnlyRuns, "kb.scan.enemy", "B13.4", "原牌用完后第四下重新普通扫怪");
            Eq(CountCall("native-run:kb.cloud.toggle:"), 0, "B13.newnative2", "全过程未调用新原生桥");
        }));

        c.Add(C("B14", "改绑切立棍到 Y 三连：旧上方向不再请求；新键只问学生5一次 CanRun 后 TryRun 一次", () =>
        {
            Prepare();
            Bind("kb.stance.prop", "Y:Triple");
            StanceGestureGate.Stop(); // 学生5在最终合并时接管旧原生闸门的改绑旁路；离线不让第四批旧计数干扰。
            YTap(1000, 1050); YTap(1100, 1150); YTap(1200, 1250);
            Eq(OnlyRuns, "kb.stance.prop", "B14.new", "新键第三下只交新原生桥");
            Eq(CountCall("native-can:kb.stance.prop:"), 1, "B14.can", "先问一次资格");
            Eq(CountCall("native-run:kb.stance.prop:"), 1, "B14.run", "再执行一次");
            Eq(CountCall("run:kb.stance.prop:"), 0, "B14.ordinary", "原生动作不走普通业务");
            ClearLog();
            Tap(KUp, 2000, 2050); Tap(KUp, 2100, 2150); Tap(KUp, 2200, 2250);
            Eq(OnlyRuns, "kb.speak.heading|kb.speak.heading|kb.speak.heading", "B14.old", "旧上方向仍只引导，不再请求立棍");
        }));

        c.Add(C("B15", "清空与恢复默认切立棍：清空新键不起；恢复后新键不起，旧上三连回到原生旧路径", () =>
        {
            Prepare();
            Bind("kb.stance.prop", "Y:Triple");
            Check(ModBindingCore.ClearGamepadBinding("kb.stance.prop").Ok, "B15.clear", "清空单项");
            YTap(1000, 1050); YTap(1100, 1150); YTap(1200, 1250);
            Eq(OnlyRuns, "", "B15.clearY", "清空后 Y 三连无动作");
            Check(ModBindingCore.RestoreGamepadDefaults().Ok, "B15.restore", "恢复手柄默认");
            Eq(ModBindingCore.GetLabel("kb.stance.prop", true), "十字键上，连续短按三次", "B15.label", "恢复到我方默认");
            ClearLog(); YTap(1500, 1550); YTap(1600, 1650); YTap(1700, 1750);
            Eq(OnlyRuns, "", "B15.restoreY", "恢复后新键不再绑定");
            Eq(CountCall("native-run:"), 0, "B15.nonewnative", "清空/恢复都不发新桥调用");
        }));

        c.Add(C("B16", "改绑招云到 R3 三连：新键经学生5一次；旧下三连不再用新桥、默认扫怪保留", () =>
        {
            Prepare();
            Bind("kb.cloud.toggle", "R3:Triple");
            StanceGestureGate.Stop();
            ClearLog();
            Tap(KR3, 1000, 1050); Tap(KR3, 1100, 1150); Tap(KR3, 1200, 1250);
            Eq(OnlyRuns, "kb.camera.recenter|kb.cloud.toggle", "B16.new", "R3 旧双击回中保留，第三下才交新原生桥");
            Eq(CountCall("native-can:kb.cloud.toggle:"), 1, "B16.can", "先资格后执行");
            Eq(CountCall("run:kb.cloud.toggle:"), 0, "B16.ordinary", "不走普通业务");
            int puts = CloudMoveGate.ConsumeCalls;
            ClearLog(); for (int i = 0; i < 3; i++) Tap(KR3, 3000 + i * 600, 3050 + i * 600);
            ClearLog(); Tap(KDown, 5000, 5050); Tap(KDown, 5100, 5150); Tap(KDown, 5200, 5250);
            Eq(OnlyRuns, "kb.scan.enemy|kb.scan.enemy|kb.scan.enemy", "B16.old", "下键原绑定已让位，但下键每次短扫怪都还在");
            Eq(CloudMoveGate.ConsumeCalls, puts, "B16.noconsume", "云改绑后不再消费旧默认牌");
        }));

        c.Add(C("B17", "LB 不进入新表也不被接管；原按键处理函数不被调用", () =>
        {
            Prepare();
            var lb = new FKey("Gamepad_LeftShoulder");
            Eq(BindingPad.Button("LB", true, 1000, BindingContext.World), false, "B17.pad", "新引擎不认 LB");
            Eq(ModPadBinding.Create("LB", null, BindingGesture.Tap) == null, true, "B17.model", "目录模型拒绝 LB 主键");
            Eq(BindingInput.Pad(lb, true), false, "B17.input", "BindingInput 不消费 LB，原样放行");
            int lbRuns = Calls.Count(x => x.Contains("kb.lock", StringComparison.Ordinal) || x.StartsWith("can:", StringComparison.Ordinal));
            Eq(lbRuns, 0, "B17.none", "没有任何新动作被 LB 触发");
            foreach (var a in ModBindingCore.Actions)
                if (ModBindingCore.GetLabel(a.Id, true) is string label)
                    Check(!label.Contains("LB") && !label.Contains("肩键LB"), "B17.default", a.Id + " 默认不含 LB");
        }));

        c.Add(C("B18", "Y+A 组合两种松手顺序都只帮助一次，不串详情；组合成员尾沿不裸触发", () =>
        {
            Prepare(); GameState.IsBattleMainShowing = false;
            Bind("kb.ui.help", "A+Y:Tap");
            Down(KA, 1000); Down(KY, 1050); Up(KY, 1100); Up(KA, 1150);
            Eq(OnlyRuns, "kb.ui.help", "B18.yFirst", "先松主键 Y：帮助一次，A 尾沿不动作");
            ClearLog();
            Down(KA, 2000); Down(KY, 2050); Up(KA, 2100); Up(KY, 2150);
            Eq(OnlyRuns, "kb.ui.help", "B18.aFirst", "先松修饰 A：立即帮助一次，Y 尾沿不得当详情");
            Eq(CountCall("can:kb.ui.help:"), 1, "B18.once", "本次组合只问资格一次");
            ClearLog(); YTap(3000, 3050);
            Eq(OnlyRuns, "kb.speak.itemDesc", "B18.bare", "单按 Y 仍只读一次详情");
        }));

        c.Add(C("B19", "反向主键 Y+A 同样任一先松一次；修饰与主键都记在按下时", () =>
        {
            Prepare();
            Bind("kb.ui.help", "Y+A:Tap");
            Down(KY, 1000); Down(KA, 1050); Up(KA, 1100); Up(KY, 1150);
            Eq(OnlyRuns, "kb.ui.help", "B19.aFirst", "主键 A 先松立即帮助一次");
            ClearLog();
            Down(KY, 2000); Down(KA, 2050); Up(KY, 2100); Up(KA, 2150);
            Eq(OnlyRuns, "kb.ui.help", "B19.yFirst", "修饰 Y 先松也帮助一次，主键尾沿不双发");
            Eq(CountCall("run:kb.ui.help:"), 1, "B19.once", "仅一次业务");
        }));

        c.Add(C("B20", "双修饰组合三个键两种释放顺序都只结算一次；未成组合的裸键不串", () =>
        {
            Prepare();
            Bind("kb.menu.history", "A+RT+Y:Tap");
            Tick(900, 0, 0); Tick(1000, 0, 255);
            Down(KA, 1033); Down(KY, 1100); Up(KY, 1150); Up(KA, 1200);
            Tick(1250, 0, 0);
            Eq(OnlyRuns, "kb.menu.history", "B20.mainFirst", "RT 保持时先松 Y，历史只一次");
            ClearLog();
            Tick(1800, 0, 0); Tick(1900, 0, 255);
            Down(KA, 1933); Down(KY, 2000); Up(KA, 2050); Up(KY, 2100);
            Tick(2150, 0, 0);
            Eq(OnlyRuns, "kb.menu.history", "B20.modifierFirst", "先松 A 也一次，Y 尾沿不产生裸历史");
            Eq(CountCall("run:kb.menu.history:"), 1, "B20.once", "本次三键仅一次");
        }));

        c.Add(C("B21", "布局切换重查占用：布局二 RB 看似空闲也拒绝帮助 Tap 撞布局一默认状态键", () =>
        {
            Prepare(false);
            Check(ModPadBinding.TryParse("RB:Tap", out var candidate), "B21.parse", "候选绑定可解析");
            var r = ModBindingCore.SetGamepadBinding("kb.ui.help", candidate!);
            Eq(r.Ok, false, "B21.reject", "布局二尝试写 RB 被拒绝");
            Eq(r.Code, BindingResultCode.Conflict, "B21.code", "原因是占用");
            Eq(r.ConflictActionId, "kb.speak.status", "B21.owner", "提示占用功能为报自己状态");
            Eq(ModBindingCore.GetLabel("kb.ui.help", true), null, "B21.keep", "帮助旧值保持未绑定");
            TypeA = true; ModBindingCore.Reload();
            Tap(KRB, 1000, 1050); Tap(KX, 1200, 1250);
            Eq(OnlyRuns, "kb.speak.status", "B21.typeA", "切换到布局一后 RB 只触发状态，X 不再串状态或帮助");
        }));

        c.Add(C("B22", "显式绑定在换布局后仍保留并重查：帮助绑 B 双按，切布局后还是 B；状态键新位置不再重复", () =>
        {
            Prepare(false); Bind("kb.ui.help", "B:Double");
            TypeA = true; ModBindingCore.GetView("kb.ui.help", BindingDevice.Gamepad);
            Eq(ModBindingCore.GetLabel("kb.ui.help", true), "B键，连续短按两次", "B22.keep", "切换布局不改显式帮助");
            Tap(KRB, 1000, 1050);
            Eq(OnlyRuns, "kb.speak.status", "B22.rb", "布局一 RB 第一下状态");
            BTap(1200, 1250); BTap(1300, 1350);
            Eq(OnlyRuns, "kb.speak.status|kb.ui.help", "B22.b", "B 双击帮助仍一次，不夹旧状态");
        }));

        c.Add(C("B23", "LT 世界短按走新引擎；提示音子页按下沿只试听、不串路标；两档均保留世界 LT", () =>
        {
            foreach (bool typeA in new[] { false, true })
            {
                Prepare(typeA);
                Tick(900, 0, 0); LT(1000, true); LT(1400, false);
                Eq(OnlyRuns, "kb.sonar.waypoint", $"B23.{typeA}.world", "两档 LT 400 内世界短按只切路标声呐");
                Prepare(typeA);
                Tick(800, 0, 0);
                SettingsMenu.IsOpen = true; SettingsMenu.CanPreviewSound = true;
                SettingsMenu.IsSoundMenuActive = true; SettingsMenu.Preview = 0;
                LT(900, false); LT(1000, true); LT(1100, false);
                Eq(SettingsMenu.Preview, 1, $"B23.{typeA}.preview", "提示音页 LT 按下沿试听一次");
                Eq(OnlyRuns, "", $"B23.{typeA}.nosonar", "试听不串世界路标声呐");
            }
        }));

        c.Add(C("B24", "两档原组合静默：LT(二)/RT(一)加Y期间清账且不触发；松开后重新可双按", () =>
        {
            foreach (bool typeA in new[] { false, true })
            {
                Prepare(typeA); Bind("kb.ui.help", "Y:Double");
                Tick(900, 0, 0);
                if (typeA) RT(1000, true); else LT(1000, true);
                Down(KY, 1100);
                Tick(1110, typeA ? (byte)0 : (byte)255, typeA ? (byte)255 : (byte)0);
                Up(KY, 1150);
                ClearLog();
                Down(KY, 1200);
                Tick(1210, typeA ? (byte)0 : (byte)255, typeA ? (byte)255 : (byte)0);
                Up(KY, 1250);
                Eq(OnlyRuns, "", $"B24.{typeA}.held", "原组合闸门按住时两次 Y 均不触发 MOD");
                if (typeA) RT(1400, false); else LT(1400, false);
                ClearLog(); YTap(1600, 1650); YTap(1700, 1750);
                Eq(OnlyRuns, "kb.ui.help", $"B24.{typeA}.after", "闸门解除后双击帮助恢复且只一次");
            }
        }));

        c.Add(C("B25", "两档扳机都能作 MOD 原生长按/普通动作入口：RT 与 LT 按住到点各一次、松开不重放", () =>
        {
            Prepare(true); Bind("kb.menu.history", "RT:Hold");
            Tick(900, 0, 0); RT(1000, true); Tick(1499, 0, 255);
            Eq(OnlyRuns, "", "B25.rt499", "RT 499 未到");
            Tick(1500, 0, 255);
            Eq(OnlyRuns, "kb.menu.history", "B25.rt500", "RT 长按到点历史一次");
            RT(1600, false); Eq(OnlyRuns, "kb.menu.history", "B25.rtup", "RT 松开不补");
            Prepare(false); Bind("kb.ui.help", "LT:Hold");
            Tick(900, 0, 0); LT(1000, true); Tick(1500, 255, 0);
            Eq(OnlyRuns, "kb.ui.help", "B25.lt500", "LT 长按到点帮助一次");
            LT(1600, false); Eq(OnlyRuns, "kb.ui.help", "B25.ltup", "LT 松开不补");
        }));

        c.Add(C("B26", "持续动作接学生3：按下即 Press 不等到500，既有拍不 TryRun 二次；裸键松开走 Release 一次", () =>
        {
            Prepare(false); Continuous.Add("kb.speak.status");
            Down(KX, 1000);
            Eq(OnlyRuns, "", "B26.down", "持续动作按下不调用普通 TryRun");
            Eq(Calls.Any(x => x == "press:kb.speak.status:pad=true:control=X"), true, "B26.press", "按下立即转交 Press，主键 X");
            Tick(1200, 0, 0); Tick(1499, 0, 0); Tick(1500, 0, 0);
            Eq(CountCall("press:kb.speak.status:"), 1, "B26.pressonce", "既有拍不二次 Press");
            Eq(OnlyRuns, "", "B26.heartbeat", "500 到点也不当普通长按 TryRun");
            Up(KX, 1700);
            Eq(OnlyRuns, "", "B26.up", "松开不转普通短按");
            Eq(CountCall("release:pad=true:control=X"), 1, "B26.release", "松开按原主键 Release 一次");
            Eq(CountCall("press:kb.speak.status:"), 1, "B26.neveragain", "完整一轮只 Press 一次");
        }));

        c.Add(C("B27", "持续动作组合：先松修饰或先松主键都找回原主键只 Release 一次；尾沿不裸触发", () =>
        {
            Prepare(false); Continuous.Add("kb.speak.status");
            Bind("kb.speak.status", "RT+X:Tap"); // 同动作显式重绑到 RT+X；RT 在布局二不是原组合闸门。
            Tick(900, 0, 0);
            RT(1000, true); Down(KX, 1100);
            Eq(Calls.Any(x => x == "press:kb.speak.status:pad=true:control=X"), true, "B27.press", "组合主键 X 启动持续动作");
            RT(1200, false); // 先松修饰 RT
            Eq(CountCall("release:pad=true:control=X"), 1, "B27.modFirst", "先松 RT 仍释放原主键 X");
            Up(KX, 1250);
            Eq(CountCall("release:pad=true:control=X"), 1, "B27.modFirstLate", "迟到松 X 不二次释放");
            Eq(OnlyRuns, "", "B27.norun", "整个持续组合没有普通短按调用");

            ClearLog(); RT(2000, true); Down(KX, 2100); Up(KX, 2150); RT(2200, false);
            Eq(CountCall("release:pad=true:control=X"), 1, "B27.mainFirst", "先松主键也按原主键释放一次");
            Eq(CountCall("press:kb.speak.status:"), 1, "B27.secondPress", "第二轮只按一次");
        }));

        c.Add(C("B28", "持续动作取消：Reset、失焦、断连、清空、重绑都只取消一次；迟到松开无动作", () =>
        {
            Prepare(false); Continuous.Add("kb.speak.status");
            Down(KX, 1000);
            BindingInput.Reset();
            Eq(HoldCancelCalls, 1, "B28.reset.cancel", "Reset 转交 HoldCancel(true)");
            Eq(NativeResetCalls, 1, "B28.reset.native", "Reset 同时重置原生桥");
            Up(KX, 1200);
            Eq(CountCall("release:pad=true:control=X"), 0, "B28.reset.late", "Reset 后迟到 Release 不触发");

            Prepare(false); Continuous.Add("kb.speak.status");
            Tick(900, 0, 0); Down(KX, 1000); Tick(1100, 0, 0); // 先有“有手柄”基线
            StanceReplay.At(1200); XInputPoller.TickSimulated(false, 0, 0);
            Eq(CountCall("cancel:pad=true"), 1, "B28.disconnect.cancel", "断连取消持续动作一次");
            Up(KX, 1300);
            Eq(CountCall("release:pad=true:control=X"), 0, "B28.disconnect.late", "断连后迟到松开不释放");

            Prepare(false); Continuous.Add("kb.speak.status");
            Down(KX, 1000);
            Check(ModBindingCore.ClearGamepadBinding("kb.speak.status").Ok, "B28.clear", "按住时清空绑定");
            Tick(1100, 0, 0);
            Eq(CountCall("cancel:pad=true"), 1, "B28.clear.cancel", "改绑指纹变化立即 Cancel");
            Up(KX, 1200);
            Eq(CountCall("release:pad=true:control=X"), 0, "B28.clear.late", "清空后迟到松开不释放");
        }));

        c.Add(C("B29", "持续动作 Press 返回 false 不虚报启动、不补 Release；不是持续动作时仍可普通长按", () =>
        {
            Prepare(false); Continuous.Add("kb.speak.status"); PressAccept.Add("kb.menu.history");
            Down(KX, 1000);
            Eq(CountCall("press:kb.speak.status:"), 1, "B29.press", "仍尽力转交 Press 一次");
            Up(KX, 1100);
            Eq(CountCall("release:pad=true:control=X"), 0, "B29.norelease", "Press 未接收不补 Release");
            Eq(OnlyRuns, "", "B29.norun", "不把失败当普通状态短按");
            Prepare(); Continuous.Add("kb.ui.help"); Bind("kb.ui.help", "B:Hold");
            Down(KB, 1000); Tick(1500, 0, 0);
            Eq(Calls.Any(x => x == "press:kb.ui.help:pad=true:control=B"), true, "B29.holdAsContPressed", "即使绑定 Hold，IsContinuous 为真也走按下 Press");
            Up(KB, 1600); Eq(CountCall("release:pad=true:control=B"), 1, "B29.holdRelease", "松开仍 Release");
        }));

        c.Add(C("B30", "持续扳机通路：LT 标记持续动作时按下 Press、帧拍不二次、松开 Release；不串声呐", () =>
        {
            Prepare(false); Continuous.Add("kb.sonar.waypoint");
            Tick(900, 0, 0); LT(1000, true);
            Eq(Calls.Any(x => x == "press:kb.sonar.waypoint:pad=true:control=LT"), true, "B30.press", "扳机按下立即 Press");
            Tick(1200, 255, 0); Tick(1500, 255, 0);
            Eq(CountCall("press:kb.sonar.waypoint:"), 1, "B30.once", "既有 33ms 拍不二次 Press");
            LT(1600, false);
            Eq(CountCall("release:pad=true:control=LT"), 1, "B30.release", "扳机松开 Release 一次");
            Eq(OnlyRuns, "", "B30.norun", "持续模式不额外发普通声呐");
        }));

        c.Add(C("B31", "旧配置 pad.kb.* 启动即按真绑定分发；清空重启仍无效；恢复默认才回我方默认", () =>
        {
            PrepareWired(); GamepadScheme.IsTypeA = false;
            InitBindingRuntime(false, s => s.Values["pad.kb.ui.help"] = "A+Y:Tap");
            Eq(ModBindingCore.GetView("kb.ui.help", BindingDevice.Gamepad)!.State, BindingValueState.Explicit, "B31.state", "启动读到旧显式配置");
            Down(KA, 1000); Down(KY, 1050); Up(KY, 1100); Up(KA, 1150);
            Eq(OnlyRuns, "kb.ui.help", "B31.loaded", "旧配置组合真实生效一次");
            Check(ModBindingCore.ClearGamepadBinding("kb.ui.help").Ok, "B31.clear", "主动清空帮助");
            BindingInput.Stop(); // 模拟重新启动重建运行态；Store 值保留。
            GamepadScheme.IsTypeA = false; InitBindingRuntime(false, null, Store);
            Eq(ModBindingCore.GetView("kb.ui.help", BindingDevice.Gamepad)!.State, BindingValueState.Cleared, "B31.cleared", "重启后仍明确清空");
            Down(KA, 2000); Down(KY, 2050); Up(KY, 2100); Up(KA, 2150);
            Eq(OnlyRuns, "", "B31.clearafter", "清空重启后旧组合不再触发");
            Check(ModBindingCore.RestoreGamepadDefaults().Ok, "B31.restore", "恢复默认");
            Eq(ModBindingCore.GetLabel("kb.ui.help", true), null, "B31.helpnull", "帮助恢复后仍为空");
        }));

        c.Add(C("B32", "写盘失败不改有效绑定也不报成功；旧组合继续生效，新组合不生效", () =>
        {
            Prepare(); Bind("kb.ui.help", "A+Y:Tap");
            Check(ModPadBinding.TryParse("B:Double", out var other), "B32.parse", "候选可解析");
            Store.FailNextCommit = true;
            var r = ModBindingCore.SetGamepadBinding("kb.ui.help", other!);
            Eq(r.Ok, false, "B32.fail", "提交失败");
            Eq(r.Code, BindingResultCode.SaveFailed, "B32.code", "保存失败码");
            Eq(ModBindingCore.GetLabel("kb.ui.help", true), "A键加Y键，单次短按", "B32.old", "旧显式绑定保持");
            Down(KA, 1000); Down(KY, 1050); Up(KY, 1100); Up(KA, 1150);
            Eq(OnlyRuns, "kb.ui.help", "B32.oldworks", "旧组合仍有效");
            ClearLog(); BTap(2000, 2050); BTap(2100, 2150);
            Eq(OnlyRuns, "", "B32.newnot", "失败候选不生效");
        }));

        c.Add(C("B33", "资格先查一次再 TryRun 一次；CanRun=false 和回调异常都按已消费不回旧表不串动作", () =>
        {
            Prepare(); Bind("kb.ui.help", "B:Tap");
            Deny.Add("kb.ui.help"); BTap(1000, 1050);
            Eq(OnlyRuns, "", "B33.deny", "无资格不调用 TryRun");
            Eq(CountCall("can:kb.ui.help:"), 1, "B33.denyCan", "只问一次资格");
            Deny.Remove("kb.ui.help"); ClearLog(); BTap(1200, 1250);
            Eq(OnlyRuns, "kb.ui.help", "B33.allowed", "有资格才执行一次");
            Eq(CountCall("can:kb.ui.help:"), 1, "B33.can", "资格一次");
            Eq(CountCall("run:kb.ui.help:"), 1, "B33.run", "业务一次");
            OnActionRun = id => { if (id == "kb.ui.help") throw new InvalidOperationException("adapter boom"); };
            ClearLog(); BTap(1400, 1450);
            Eq(OnlyRuns, "kb.ui.help", "B33.thrown", "异常已尝试一次，按已消费");
            Eq(A11yLog.Warnings.Any(w => w.Contains("TryRun(kb.ui.help) 异常", StringComparison.Ordinal)), true, "B33.warn", "异常留稳定日志不静默");
            Eq(CountCall("run:kb.ui.help:"), 1, "B33.noSecond", "不落到第二个动作");
        }));

        c.Add(C("B34", "资格查询期间重入 Reset：本轮不得执行 TryRun；下一次按键仍可正常走一次", () =>
        {
            Prepare(); Bind("kb.ui.help", "B:Tap");
            OnActionCan = id => { if (id == "kb.ui.help") BindingPad.Reset(); };
            BTap(1000, 1050);
            Eq(CountCall("run:kb.ui.help:"), 0, "B34.noLateRun", "CanRun 内 Reset 后不再调用业务");
            Eq(CountCall("can:kb.ui.help:"), 1, "B34.queried", "本轮已消费一次查询");
            Eq(Calls.Contains("cancel:pad=true"), true, "B34.cancel", "Reset 清账");
            OnActionCan = null; ClearLog(); BTap(1200, 1250);
            Eq(OnlyRuns, "kb.ui.help", "B34.next", "重入取消不影响下一轮");
        }));

        c.Add(C("B35", "业务回调重入 Reset：本轮只执行一次，取消清账后下一轮能重新执行", () =>
        {
            Prepare(); Bind("kb.ui.help", "B:Tap");
            OnActionRun = id => { if (id == "kb.ui.help") BindingPad.Reset(); };
            BTap(1000, 1050);
            Eq(OnlyRuns, "kb.ui.help", "B35.once", "本轮业务只一次");
            Eq(Calls.Contains("cancel:pad=true"), true, "B35.cancel", "业务重入 Reset 已转交取消");
            OnActionRun = null; ClearLog(); BTap(1200, 1250);
            Eq(OnlyRuns, "kb.ui.help", "B35.next", "下一轮恢复正常一次");
        }));

        c.Add(C("B36", "第五批 OnGamepadButton/Heartbeat 兼容路径安装后转发到同一新引擎，旧计数不双发", () =>
        {
            Prepare(false);
            Check(!ModBindingCore.OnGamepadButton("X", true, 1000, BindingContext.World), "B36.downRet", "按下沿未消费返回 false");
            Check(ModBindingCore.OnGamepadButton("X", false, 1050, BindingContext.World), "B36.upRet", "短按松开由新引擎消费");
            Eq(OnlyRuns, "kb.speak.status", "B36.tap", "兼容入口一次状态");
            ClearLog();
            Tap(KX, 1100, 1150); Tap(KX, 1200, 1250);
            Eq(OnlyRuns, "kb.speak.staminaEnergy|kb.speak.vigorFabao", "B36.real", "兼容入口的第一次与真实入口后两下连续计成双/三连；同一引擎没有叠两套计数或额外状态");
            Prepare(); ClearLog();
            Check(!ModBindingCore.OnGamepadButton("R3", true, 3000, BindingContext.World), "B36.r3down", "R3按下");
            Check(ModBindingCore.OnGamepadHeartbeat(3500, BindingContext.World), "B36.hb", "兼容心跳到点消费");
            Eq(OnlyRuns, "kb.lock.unlockAll", "B36.hold", "兼容心跳一次解锁");
            Check(ModBindingCore.OnGamepadButton("R3", false, 3600, BindingContext.World), "B36.r3up", "长按尾沿消费");
            Eq(OnlyRuns, "kb.lock.unlockAll", "B36.noDouble", "没有旧核心第二次");
        }));

        c.Add(C("B37", "切页/失焦/断连清掉半截双击：跨 World→Inventory 不凑双，恢复后重新计", () =>
        {
            Prepare(); Bind("kb.ui.help", "B:Double");
            BTap(1000, 1050);
            GameState.IsBattleMainShowing = false; BTap(1100, 1150);
            Eq(OnlyRuns, "", "B37.cross", "跨世界/背包的第二下不凑旧世界第一下");
            BTap(1200, 1250);
            Eq(OnlyRuns, "kb.ui.help", "B37.complete", "同页的两下才成双击一次");

            Prepare(); Bind("kb.ui.help", "B:Double");
            BTap(1000, 1050); BindingInput.Reset(); BTap(1100, 1150);
            Eq(OnlyRuns, "", "B37.focus", "失焦 Reset 后第二下不从旧账成双");
            BTap(1200, 1250);
            Eq(OnlyRuns, "kb.ui.help", "B37.afterfocus", "恢复后重新计成双");

            Prepare(); Bind("kb.ui.help", "B:Double");
            Tick(900, 0, 0); BTap(1000, 1050);
            StanceReplay.At(1100); XInputPoller.TickSimulated(false, 0, 0);
            BTap(1200, 1250);
            Eq(OnlyRuns, "", "B37.dc", "断连清账后单按不成双");
        }));

        c.Add(C("B38", "长按清连按：状态键一次短按后下一次按到500毫秒中途长按触发，不补双/三连", () =>
        {
            Prepare(false); Bind("kb.ui.help", "X:Hold");
            XTap(1000, 1050);
            Eq(OnlyRuns, "kb.speak.status", "B38.first", "先有一次状态短击，留下连按账");
            ClearLog(); Down(KX, 1200); Tick(1700, 0, 0);
            Eq(OnlyRuns, "kb.ui.help", "B38.long", "同一 X 到500毫秒走其 Hold 帮助一次");
            Up(KX, 1800);
            Eq(OnlyRuns, "kb.ui.help", "B38.up", "长按松开不补气力神力,不串状态");
            ClearLog(); XTap(2000, 2050);
            Eq(OnlyRuns, "kb.speak.status", "B38.fresh", "长按清账后下一短击重新从状态开始");
        }));

        c.Add(C("B39", "只把扫怪短按移到 R3：R3 短扫；下键短不扫，长按锁怪/有效双击询问/R3自身长按回中仍保留", () =>
        {
            Prepare(); Bind("kb.scan.enemy", "R3:Tap");
            Tap(KR3, 1000, 1050);
            Eq(OnlyRuns, "kb.scan.enemy", "B39.newTap", "新键 R3 短按扫怪");
            ClearLog(); Tap(KDown, 1200, 1250);
            Eq(OnlyRuns, "", "B39.oldTap", "原下键短按不再扫怪");

            ClearLog(); Down(KDown, 2000);
            Tick(2500, 0, 0); Up(KDown, 2600);
            Eq(OnlyRuns, "kb.lock.enemy", "B39.downHold", "下键长按仍只锁怪一次，不扫怪");

            ClearLog(); NavMenu.EnemyLockUsable = true;
            Tap(KDown, 3000, 3050); Tap(KDown, 3100, 3150);
            Eq(OnlyRuns, "kb.teleport.enemy", "B39.downDouble", "下键有效双击只询问传送，不扫怪");
            NavMenu.EnemyLockUsable = false;

            ClearLog(); Down(KR3, 4000); Tick(4499, 0, 0);
            Eq(OnlyRuns, "", "B39.r3hold499", "R3 499 未到长按");
            Tick(4500, 0, 0); Up(KR3, 4600);
            Eq(OnlyRuns, "kb.lock.unlockAll", "B39.r3hold", "移动扫怪不带走 R3 自己原有长按解锁");
        }));

        c.Add(C("B40", "扫怪移键后默认三连招云原路径仍完整：下键三次不扫怪、原牌三次各消费一次、不调学生5", () =>
        {
            Prepare(); Bind("kb.scan.enemy", "R3:Tap");
            for (int i = 0; i < 3; i++)
            {
                if (i == 1) CloudMoveGate.Queue(false);
                if (i == 2) CloudMoveGate.Queue(true);
                Tap(KDown, 1000 + i * 250, 1050 + i * 250);
                Eq(OnlyRuns, "", $"B40.{i + 1}", "下键短按/连按不再走已移走的扫怪");
            }
            Eq(CloudMoveGate.ConsumeCalls, 3, "B40.consume", "旧原生仍逐下消费原牌一次");
            Eq(CountCall("native-run:kb.cloud.toggle:"), 0, "B40.newnative", "默认云仍走旧原生，不叠新桥");
            ClearLog(); Tap(KR3, 3000, 3050);
            Eq(OnlyRuns, "kb.scan.enemy", "B40.r3", "R3 仍只扫怪一次，不误招云");
        }));

        c.Add(C("B41", "默认四个方向长按都到500才执行各自归属：上剧情、下锁怪、左建筑、右交互", () =>
        {
            foreach (var t in new[]
            {
                (KUp, "kb.menu.story"), (KDown, "kb.lock.enemy"),
                (KLeft, "kb.lock.landmark"), (KRight, "kb.lock.interact"),
            })
            {
                Prepare();
                Down(t.Item1, 1000); Tick(1499, 0, 0);
                Eq(OnlyRuns, "", "B41." + t.Item2 + ".499", "499 未到");
                Tick(1500, 0, 0);
                Eq(OnlyRuns, t.Item2, "B41." + t.Item2 + ".500", "到点只执行自己的长按动作");
                Up(t.Item1, 1600);
                Eq(OnlyRuns, t.Item2, "B41." + t.Item2 + ".up", "松开不补扫");
            }
        }));

        c.Add(C("B42", "R3 双击与长按互不串：先短击一次再长按不把长按当双击；长按后立即短击从新开始", () =>
        {
            Prepare(); Tap(KR3, 1000, 1050);
            Down(KR3, 1100); Tick(1600, 0, 0);
            Eq(OnlyRuns, "kb.lock.unlockAll", "B42.long", "短击后紧接长按只解锁一次");
            Up(KR3, 1700);
            Eq(OnlyRuns, "kb.lock.unlockAll", "B42.nodouble", "长按没被前一短击凑成回中");
            ClearLog(); Tap(KR3, 1800, 1850);
            Eq(OnlyRuns, "", "B42.firstAgain", "长按后新短击只是待定第一下");
            Tap(KR3, 1900, 1950);
            Eq(OnlyRuns, "kb.camera.recenter", "B42.double", "新两下才回中一次");
        }));

        c.Add(C("B43", "换页清掉半截双击：跨 World→Inventory 不凑双，恢复后重新计", () =>
        {
            Prepare(); Bind("kb.ui.help", "B:Double");
            BTap(1000, 1050);
            GameState.IsBattleMainShowing = false;
            BTap(1100, 1150); // 换页时 Prepare 先清，世界那一下不带过去
            Eq(OnlyRuns, "", "B43.page", "换页后第一下不计旧账");
            BTap(1200, 1250);
            Eq(OnlyRuns, "kb.ui.help", "B43.next", "同页第二下才成双");
        }));

        c.Add(C("B44", "组合参与键在按下时记定：中途夹入未绑定第三键不改变已记的 Y+A，尾沿也不乱执行", () =>
        {
            Prepare(); Bind("kb.ui.help", "A+Y:Tap");
            Down(KA, 1000); Down(KY, 1050); Down(KB, 1080); Up(KY, 1150);
            Eq(OnlyRuns, "kb.ui.help", "B44.fire", "第三键 B 夹入后松 Y 仍按已记 A+Y 帮助一次");
            Up(KA, 1200); Up(KB, 1250);
            Eq(OnlyRuns, "kb.ui.help", "B44.tail", "A/B 尾沿不再产生任何动作");
            Eq(CountCall("run:kb.ui.help:"), 1, "B44.once", "仍仅一次");
        }));

        c.Add(C("B45", "扳机作修饰的连续组合：LT+B 两轮成双、三轮成三连；每轮先松 LT 再松 B 也保留计数", () =>
        {
            Prepare(true); Bind("kb.ui.help", "LT+B:Double");
            Tick(900, 0, 0);
            for (int i = 0; i < 4; i++)
            {
                long t = 1000 + i * 250;
                LT(t, true); Down(KB, t + 50); Up(KB, t + 100); LT(t + 150, false);
            }
            Eq(OnlyRuns, "kb.ui.help|kb.ui.help", "B45.double", "第一轮短按记数，第二轮成双，第三四轮循环各两次");
            Eq(CountCall("run:kb.ui.help:"), 2, "B45.twice", "四个短按只成两次帮助");
            Prepare(true); Bind("kb.ui.help", "LT+B:Triple");
            Tick(900, 0, 0);
            for (int i = 0; i < 3; i++)
            {
                long t = 1000 + i * 250;
                LT(t, true); Down(KB, t + 50); Up(KB, t + 100); LT(t + 150, false);
            }
            Eq(OnlyRuns, "kb.ui.help", "B45.triple", "第三轮仅三连帮助一次");
        }));

        c.Add(C("B46", "组合成员各自有裸键动作时，两种松手顺序仍只执行组合：修饰 A 裸历史不跟着双发；单按 A 仍可", () =>
        {
            Prepare(); Bind("kb.menu.history", "A:Tap"); Bind("kb.ui.help", "A+Y:Tap");
            Down(KA, 1000); Down(KY, 1050); Up(KY, 1100); Up(KA, 1150);
            Eq(OnlyRuns, "kb.ui.help", "B46.mainFirst", "先松主键 Y：只帮助，A 尾沿不触发裸历史");
            ClearLog();
            Down(KA, 2000); Down(KY, 2050); Up(KA, 2100); Up(KY, 2150);
            Eq(OnlyRuns, "kb.ui.help", "B46.modFirst", "先松修饰 A：只帮助，不双发 A 的裸历史也不串 Y");
            ClearLog(); Tap(KA, 3000, 3050);
            Eq(OnlyRuns, "kb.menu.history", "B46.bareA", "没有 Y 时单按 A 仍正常执行自己的历史动作");
        }));

        c.Add(C("B47", "旧盘若带入会撞布局一状态键的 RB 帮助，切换后真实按键最多执行一项（正常核心的写入校验另见 B21）", () =>
        {
            Prepare(false);
            Check(ModPadBinding.TryParse("RB:Tap", out var candidate), "B47.parse", "候选绑定可解析");
            var r = ModBindingCore.SetGamepadBinding("kb.ui.help", candidate!);
            if (r.Ok)
            {
                // 只有冲突校验被反向故障削弱时才会进入这里：模拟从旧盘/别布局带入的冲突项。
                TypeA = true; ModBindingCore.Reload(); ClearLog();
                Tap(KRB, 1000, 1050);
                Eq(OnlyRuns, "kb.speak.status", "B47.runtime", "同沿即使有历史冲突项也最多只触发一项");
            }
            else
            {
                Eq(r.ConflictActionId, "kb.speak.status", "B47.blocked", "正常路径直接拒绝，不出现双发配置");
            }
        }));

        c.Add(C("B48", "默认原路径方向混计：左、上、左相邻松开都≤200也不得凑成三连请求或切棍", () =>
        {
            PrepareWired(Stance.Heavy); InitBindingRuntime();
            WiredDown(0, 0); WiredUp(0, 100);
            WiredDown(1, 110); WiredUp(1, 210);
            WiredDown(0, 220); WiredUp(0, 320);
            Eq(NativeGame.Requests.Count, 0, "B48.req", "换方向不共享旧方向计数");
            Eq(NativeGame.RawOriginalEntries.Count, 0, "B48.body", "混方向无切棍原动作");
            Eq(StanceSpeech().Count, 0, "B48.tts", "无成功播报");
            Eq(Current, Stance.Heavy, "B48.state", "原棍式不变");
            Eq(OnlyRuns, "kb.scan.building|kb.speak.heading|kb.scan.building", "B48.taps", "三下原短按反馈仍各自即时");
        }));

        c.Add(C("B49", "201毫秒不得仍切棍：同样真实入口三下各隔201毫秒，只看最终原请求必须为0", () =>
        {
            PrepareWired(Stance.Heavy); InitBindingRuntime();
            WiredDown(0, 0); WiredUp(0, 100);
            WiredDown(0, 110); WiredUp(0, 301);
            WiredDown(0, 320); WiredUp(0, 502);
            Eq(NativeGame.Requests.Count, 0, "B49.req", "两段均201毫秒超过200闭区间，原请求必须0");
            Eq(NativeGame.RawOriginalEntries.Count, 0, "B49.body", "没有重放原逻辑");
            Eq(StanceSpeech().Count, 0, "B49.tts", "没有成功播报");
            Eq(Current, Stance.Heavy, "B49.state", "棍式保持原样");
        }));

        c.Add(C("A01", "修后同输入探针：预置 scan.enemy=R3:Tap，R3 短按走扫怪一次，旧下键短按无任何动作", () =>
        {
            PrepareWired(); GamepadScheme.IsTypeA = true;
            InitBindingRuntime(true, s => s.Values["pad.kb.scan.enemy"] = "R3:Tap");
            Tap(KR3, 1000, 1050);
            Eq(OnlyRuns, "kb.scan.enemy", "A01.r3", "R3 短按到扫怪端点一次");
            Eq(CountCall("can:kb.scan.enemy:"), 1, "A01.can", "先资格一次");
            Eq(CountCall("run:kb.scan.enemy:"), 1, "A01.run", "再执行一次");
            int r3Calls = Calls.Count;
            Tap(KDown, 1200, 1250);
            Eq(OnlyRuns, "kb.scan.enemy", "A01.down", "原下键短按不再执行扫怪，也未落到其他动作");
            Eq(Calls.Count, r3Calls, "A01.noFallback", "下键短按没有任何新增端点调用");
        }));
    }

    static void RunDefaultStanceTriple(int dir, long gap1, long gap2)
    {
        PrepareWired(OtherStance[dir]);
        InitBindingRuntime();
        bool trigger = gap1 <= 200 && gap2 <= 200;
        long r1 = 100, r2 = r1 + gap1, r3 = r2 + gap2;
        string scan = dir == 0 ? "kb.scan.building" : dir == 1 ? "kb.speak.heading" : "kb.scan.interact";
        string code = $"T{dir}.{gap1}.{gap2}";

        WiredTap(dir, 0, r1);
        Eq(OnlyRuns, scan, code + ".1", "第一下原扫描/引导即时，且新桥未接默认棍式");
        Eq(NativeGame.Requests.Count, 0, code + ".req1", "第一下未请求");
        Eq(StanceSpeech().Count, 0, code + ".tts1", "第一下不播");

        WiredTap(dir, r1 + 10, r2);
        Eq(OnlyRuns, scan + "|" + scan, code + ".2", "第二下原反馈仍即时且未调用新桥");
        Eq(NativeGame.Requests.Count, 0, code + ".req2", "第二下未请求");
        Eq(StanceGestureGate.Ledger.Count, gap1 <= 200 ? 2 : 1, code + ".cnt2", "旧方向计数保留原规则");

        ClearLog();
        WiredTap(dir, r2 + 10, r3);
        Eq(OnlyRuns, scan, code + ".3", "第三下仍先走原扫描/引导，不改默认路径调用学生5");
        if (trigger)
        {
            Eq(NativeGame.Requests.Count, 1, code + ".req3", "满足两段窗口才请求一次");
            Eq(NativeGame.Requests[0], dir == 0 ? "left→劈棍" : dir == 1 ? "up→立棍" : "right→戳棍", code + ".which", "目标正确");
            Eq(NativeGame.RawOriginalEntries.Count, 1, code + ".body", "原逻辑体只进一次");
            Eq(string.Join(",", StanceSpeech()), StanceWords[dir], code + ".tts3", "成功事件才播一次");
            Eq(Current, DirStances[dir], code + ".state", "棍式实际切成目标");
            Eq(StanceGestureGate.Ledger.Count, 0, code + ".cnt3", "请求后旧计数清零");
        }
        else
        {
            Eq(NativeGame.Requests.Count, 0, code + ".req3", "任一间隔>200 不请求");
            Eq(NativeGame.RawOriginalEntries.Count, 0, code + ".body", "窗口外原逻辑体不进");
            Eq(StanceSpeech().Count, 0, code + ".tts3", "无请求无播报");
            Eq(Current, OtherStance[dir], code + ".state", "棍式状态不变");
        }
    }

    static CaseDef C(string id, string title, Action run) => new CaseDef { Id = id, Title = title, Run = run };
}
