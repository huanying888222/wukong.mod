using WkAccess.BM.Features.Page;
using System.Text;
using System.Text.Json;
using System.Reflection;
using System.Threading;
using WkAccess.A11yMod.Features.Page;
using WkAccess.BM.UI;

namespace PageBoundaryCheck;

/// <summary>
/// Page 组边界检查：直接链接本组正式源码（引导弹窗 Reader/Policy/Presenter/门面、
/// 物品归属策略、行囊网格定位、商店格子判重、设置数值行策略、亮度滑块检测器、修行入口去重），
/// 用替身补游戏侧类型，验证页面族的判断规则没有被悄悄改掉。
/// </summary>
public static partial class Program
{
    static readonly List<string> Steps = new();
    static void Trace(string value) => Steps.Add(value);

    sealed class ScenarioDef
    {
        public string Id { get; init; } = "";
        public string Title { get; init; } = "";
        public string Expected { get; init; } = "";
        public Action? Run { get; init; }
        public string? Handoff { get; init; }
    }

    sealed class ScenarioResult
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string[] Actual { get; set; } = Array.Empty<string>();
        public string Status { get; set; } = "";
        public string Failure { get; set; } = "";
        public string Expected { get; set; } = "";
        public string Handoff { get; set; } = "";
    }

    static readonly Action<string> _guideHandler = text => TestLog.Announcements.Add(text);
    static int _sliderEnters;

    static readonly ScenarioDef[] Scenarios =
    {
        new() { Id = "P01", Title = "引导内容先空后真（空文/占位不播，正文写完读一次）",
            Expected = "空内容与占位文本均 0 次；写入真文本后 Announce 1 次，文本=标题甲。正文乙，SpeechHistory 1 次。",
            Run = P01 },
        new() { Id = "P02", Title = "多个入口同触发先过滤",
            Expected = "激活 + 两次正文通知 + 再激活：同一显示周期只 Announce 1 次；同周期文本变化后再 Announce 1 次。",
            Run = P02 },
        new() { Id = "P03", Title = "同文关闭重开与关闭后迟到旧回调",
            Expected = "关页清基准；关页后的旧页正文回调不播、也不占新页同文；新页激活后同文再播 1 次。",
            Run = P03 },
        new() { Id = "P04", Title = "停止后旧回调不得发布，重启后可再播",
            Expected = "Stop 后激活/正文更新 0 次；Start 后新页同文 Announce 1 次。",
            Run = P04 },
        new() { Id = "P05", Title = "行囊列表快速甲乙甲：索引/行列/列数",
            Expected = "索引 0→1→0 时分别得到 1行1格→1行2格→1行1格；列数改为 3 时第 2 项为 1行2格，共3格。",
            Run = P05 },
        new() { Id = "P06", Title = "空槽与退页：定位不到返回 null，找到仍报位置",
            Expected = "空格子仍可按条目定位；条目不在列表、页面已退出或无对应 DataStore 时返回 null。",
            Run = P06 },
        new() { Id = "P07", Title = "物品/装备/精魄归属优先级",
            Expected = "精魄优先于装备（DSEquipSlot 内精魄）、装备先于物品、未知类型无描述表命中为 None；类型命中不依赖描述表。",
            Run = P07 },
        new() { Id = "P08", Title = "未注册条目与描述表兜底",
            Expected = "未知类型由物品描述表兜底为 BagItem；空类型名 None；DSShortcutItem 类型命中 BagItem。",
            Run = P08 },
        new() { Id = "P09", Title = "商店同名不同格不被当重复",
            Expected = "同物品 ID、不同商品条目/不同行列都允许播；回到旧格按新基准判断。",
            Run = P09 },
        new() { Id = "P10", Title = "商店切分类清基线、空格重复聚焦",
            Expected = "位置未知基线只比物品 ID+商品条目；空格不同行列可再播；Forget 后同格再播。",
            Run = P10 },
        new() { Id = "P11", Title = "修行页入口循环去重与离页复位",
            Expected = "同入口同文本第二次吞掉；文本变化/non-entry 不吞；顶层切到别的页面后旧文本不再被吞。",
            Run = P11 },
        new() { Id = "P12", Title = "设置数值行：值变化过滤与滑条松手",
            Expected = "UiInit/空值/同对象/页面不在/空名/key 均不念；正常值给出文本；滑条仅非空且变化时念。",
            Run = P12 },
        new() { Id = "P13", Title = "剧情中关闭页面与关闭后旧回调",
            Expected = "别的页关闭不影响引导防重；引导关闭后旧页迟到回调不发布；随后同文新页激活仍播一次。",
            Run = P13 },
        new() { Id = "P14", Title = "同实例重复启用、停两遍后再启",
            Expected = "连续 Start 两次只按当前文本播 1 次；连续 Stop 两次后激活 0 次；再 Start 后同文可再播。",
            Run = P14 },
        new() { Id = "P15", Title = "新页面不继承上一页去重/滑块状态",
            Expected = "顶层换页后旧入口文本重新可播；焦点恢复正常/隐藏滑块后，再进入滑块视图仍只播一次。",
            Run = P15 },
        new() { Id = "P16", Title = "商店旧 200ms 任务在关店/Stop 后失效（需公共接线联验）",
            Expected = "关闭重开/Stop 后旧任务一次都不输出；新店稳定后只读 30 一次；焦点先确认时不重读。",
            Handoff = "需公共接线与真实 Timer/游戏线程联验。本工具未直接编译 ShopAnnouncer（依赖过大）。" },
        new() { Id = "P17", Title = "登录公告 A 已排队后的停止/重启与 B 存档标记",
            Expected = "先放 A 不播也不清 B；B 存档标记只读一次；健康提示不念；模拟拒绝投递后可再试。",
            Run = P17 },
        new() { Id = "P18", Title = "天赋详情等待中/已投递未执行时停止重启（需公共接线联验）",
            Expected = "模块输出与公共接线送达分别核对；停止后旧任务不借新轮复活。",
            Handoff = "由老师用 SubscriptionCheck 联验，本组只提交输入顺序与预期。" },
        new() { Id = "P19", Title = "行囊二级分类：首次只建基线，切换才播，名称兜底",
            Expected = "None/同值跳过；基线未建时首个有效值只记基线；之后变化播报；名称为空退回“分类N”。",
            Run = P19 },
        new() { Id = "P20", Title = "行囊分类名后的吞首格子窗口",
            Expected = "只吞行囊物品格一次；商店格子/非物品格不消费；离开行囊页或超过 600ms 作废。",
            Run = P20 },
        new() { Id = "P21", Title = "正文先到，显示列表晚一拍", Expected = "甲、乙各发布一次，激活查空不清重", Run = P21 },
        new() { Id = "P22", Title = "甲已关闭后迟到", Expected = "旧正文和旧空文都不影响乙", Run = P22 },
        new() { Id = "P23", Title = "旧回调跨轮", Expected = "两次停止并重启后旧页不复活", Run = P23 },
        new() { Id = "P24", Title = "两个引导页重叠", Expected = "乙激活接管，甲的迟到更新无效", Run = P24 },
        new() { Id = "P25", Title = "遮挡与同实例重开", Expected = "遮挡不漏，关页迟到不播，重新激活同文再播", Run = P25 },
        new() { Id = "P26", Title = "列表焦点与未注册条目", Expected = "甲乙甲的位置、ID、名称、详情同步，退页清空", Run = P26 },
        new() { Id = "P27", Title = "装备、精魄及空格", Expected = "从装备转精魄再转空格，无旧名称与详情", Run = P27 },
        new() { Id = "P28", Title = "材料延后填充与隐藏", Expected = "空列表不读，填充后现场读，隐藏的旧成本不复用", Run = P28 },
        new() { Id = "P29", Title = "售罄与购买限制", Expected = "售罄、限购、材料不足分开，可购买不加提示", Run = P29 },
        new() { Id = "P30", Title = "分类订阅真实入口", Expected = "重复绑定一次响应，无待吞格子不查询，退订后旧页不再触发", Run = P30 },
        new() { Id = "P31", Title = "首格窗口精确边界", Expected = "未触发不读页面和时钟，600ms 仍吞一次，601ms 作废", Run = P31 },
        new() { Id = "P32", Title = "同文新实例与旧焦点", Expected = "新旧同文各读一次，旧实例不能改变复查或再次抢读", Run = P32 },
        new() { Id = "P33", Title = "天赋页切换、迟到销毁与重启", Expected = "甲乙各一次，迟到的甲不能拆掉乙，停止重启后丙一次", Run = P33 },
    };

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }

        try { return Run(args); }
        catch (Exception ex)
        {
            Console.Error.WriteLine("工具或证据失败 " + ex.Message);
            return 4;
        }
    }

    static int Run(string[] args)
    {
        var ids = Enumerable.Range(1, 33).Select(i => $"P{i:00}");
        if (!Scenarios.Select(x => x.Id).SequenceEqual(ids) ||
            Scenarios.Any(x => (x.Run == null) == (x.Handoff == null) ||
                (x.Handoff != null) != (x.Id is "P16" or "P18")))
            throw new InvalidDataException("用例编号、执行体或交接清单异常");
        if (args.Length != 0 && (args.Length != 2 || args[0] != "--scenario"))
            throw new ArgumentException("用法 run.bat [--scenario P01]");
        string? only = null;
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "--scenario") only = args[i + 1];

        if (only != null && !Scenarios.Any(x => x.Id == only && x.Run != null))
            throw new ArgumentException("场景不存在或只能由 SubscriptionCheck 联验 " + only);
        var inputs = VerifyBuild();
        var results = new List<ScenarioResult>();
        foreach (var def in Scenarios)
        {
            if (only != null && def.Id != only) continue;
            Steps.Clear();
            var result = new ScenarioResult
            {
                Id = def.Id, Title = def.Title, Expected = def.Expected, Handoff = def.Handoff ?? "",
            };
            if (def.Handoff != null)
            {
                result.Status = "handoff";
            }
            else
            {
                try
                {
                    ResetAll();
                    def.Run!();
                    if (Steps.Count == 0) throw new InvalidDataException("用例没有执行有效断言 " + def.Id);
                    result.Status = "pass";
                }
                catch (Exception ex) when (ex is not InvalidDataException)
                {
                    result.Status = "fail";
                    result.Failure = ex is NeedFailure ? ex.Message : ex.GetType().Name + ": " + ex.Message;
                }
            }
            if (def.Handoff == null)
            {
                Trace("发布 " + string.Join(" → ", TestLog.Announcements));
                Trace("复查 " + string.Join(" → ", TestLog.History));
                Trace("主动播报 " + string.Join(" → ", TestLog.Speaks));
            }
            result.Actual = Steps.ToArray();
            results.Add(result);
        }

        foreach (var r in results)
        {
            string mark = r.Status switch { "pass" => "通过", "handoff" => "未执行（交接联验）", _ => "失败" };
            Console.WriteLine($"{r.Id} {r.Title}：{mark}");
            if (r.Failure.Length > 0) Console.WriteLine("    失败原因：" + r.Failure);
            if (r.Handoff.Length > 0) Console.WriteLine("    交接：" + r.Handoff);
        }

        int passed = results.Count(r => r.Status == "pass");
        int failed = results.Count(r => r.Status == "fail");
        int handoff = results.Count(r => r.Status == "handoff");
        if (passed + failed != (only == null ? 31 : 1))
            throw new InvalidDataException("自动场景执行数不足");
        int exit = failed > 0 ? 3 : 0;
        if (!inputs.SequenceEqual(VerifyBuild())) throw new InvalidDataException("执行期间输入变化");
        Console.WriteLine();
        Console.WriteLine($"自动场景：{passed} 通过，{failed} 失败；交接联验：{handoff}；退出码 {exit}");
        WriteReport(results, exit, inputs);
        return exit;
    }

    static void ResetAll()
    {
        PageComposition.Install();
        PageGuidePopboxPresenter.Connect();
        BagItemTracker.Clear();
        BagSubTabAnnouncer.Unbind();
        PageRules.Current.Shop.Forget();
        TestLog.Reset();
        GSG.UIMgr = new UIManager();
        LoginNoticeAnnouncer.Stop();
        FThreading.ThrowOnRunOnGameThread = false;
        _sliderEnters = 0;
        SliderPageDetector.NotifySliderHidden();
        SliderPageDetector.OnSliderEnter -= OnSliderEnter;
        SliderPageDetector.OnSliderEnter += OnSliderEnter;
        TalentEntryDedup.Reset();

        // 与 ModMain 同口径：先摘再订；再 Start 复位呈现层状态。
        GuidePopboxSpeaker.OnAnnounce -= _guideHandler;
        GuidePopboxSpeaker.OnAnnounce += _guideHandler;
        GuidePopboxSpeaker.Stop();
        GuidePopboxSpeaker.Start();
    }

    static void OnSliderEnter() => _sliderEnters++;

    static UIGuidePopbox ShowGuide(string? title, string? guide, string? input)
    {
        var page = new UIGuidePopbox(title, guide, input);
        GSG.UIMgr!.Show(page);
        return page;
    }

    static void ActivateGuide() => GuidePopboxSpeaker.NotifyPageActivated(EnPageID.GuidePopbox);
    static void CloseGuide() => GuidePopboxSpeaker.NotifyPageClosed(EnPageID.GuidePopbox);
    static void UpdateGuide(UIGuidePopbox page) => GuidePopboxSpeaker.NotifyPageContentUpdated(page);

    static void Need(bool condition, string message, [System.Runtime.CompilerServices.CallerArgumentExpression("condition")] string expression = "")
    {
        if (!condition) throw new NeedFailure(message);
        Trace("通过 " + expression);
    }

    sealed class NeedFailure : Exception
    {
        public NeedFailure(string message) : base(message) { }
    }

    static int CountAnnouncements(string? text = null)
        => text == null ? TestLog.Announcements.Count : TestLog.Announcements.Count(x => x == text);

    // ───────────────────────── 引导弹窗 ─────────────────────────

    static void P01()
    {
        var page = ShowGuide(null, null, null);
        ActivateGuide();
        Need(CountAnnouncements() == 0, "空内容不应播报");

        page.TxtTitle = "标题";
        page.TxtGuide = "引导文本本本本";
        UpdateGuide(page);
        Need(CountAnnouncements() == 0, "占位文本不应播报");

        page.TxtTitle = "标题甲";
        page.TxtGuide = "正文乙";
        UpdateGuide(page);
        Need(CountAnnouncements() == 1, $"应播报 1 次，实际 {CountAnnouncements()} 次");
        Need(TestLog.Announcements[0] == "标题甲。正文乙", "拼句不符：" + TestLog.Announcements[0]);
        Need(TestLog.History.Count == 1, "复查记录应 1 次");
    }

    static void P02()
    {
        var page = ShowGuide("标题丙", "正文丁", null);
        ActivateGuide();
        UpdateGuide(page);
        UpdateGuide(page);
        ActivateGuide();
        Need(CountAnnouncements() == 1, $"同内容多入口应只 1 次，实际 {CountAnnouncements()} 次");

        page.TxtGuide = "正文戊";
        UpdateGuide(page);
        Need(CountAnnouncements() == 2, "同显示周期文本变化应再播 1 次");
        Need(TestLog.Announcements[1] == "标题丙。正文戊", "变化后的拼句不符");
    }

    static void P03()
    {
        var first = ShowGuide("同文标题", "同文正文", null);
        ActivateGuide();
        Need(CountAnnouncements() == 1, "首次应播 1 次");

        CloseGuide();
        GSG.UIMgr!.Close(first);
        UpdateGuide(first);
        Need(CountAnnouncements() == 1, "关页后旧页迟到回调不应发布");

        var second = ShowGuide("同文标题", "同文正文", null);
        ActivateGuide();
        Need(CountAnnouncements() == 2, "同文新页应再播 1 次");
        UpdateGuide(second);
        Need(CountAnnouncements() == 2, "新页同文重复通知应防重");
    }

    static void P04()
    {
        var page = ShowGuide("旧回调标题", "旧回调正文", null);
        ActivateGuide();
        Need(CountAnnouncements() == 1, "停止前应播 1 次");

        GuidePopboxSpeaker.Stop();
        page.TxtTitle = "停止后新文";
        UpdateGuide(page);
        ActivateGuide();
        Need(CountAnnouncements() == 1, "停止后旧回调/激活不应发布");

        GSG.UIMgr!.Close(page);
        GuidePopboxSpeaker.Start();
        ShowGuide("停止后新文", "重启后正文", null);
        ActivateGuide();
        Need(CountAnnouncements() == 2, "重启后应再次播报");
        Need(TestLog.Announcements[1] == "停止后新文。重启后正文", "重启后的文本不符");
    }

    // ───────────────────────── 行囊 / 物品 ─────────────────────────

    static void CheckPosition(FakeEntryWidget w, int row, int col, int cols)
    {
        var loc = BagGridLocator.LocateFocusedIn(w, "DSBagMain");
        Need(loc != null, "应定位到格子");
        Need(loc!.Value.Row == row && loc.Value.Col == col && loc.Value.Cols == cols,
            $"位置应为 {row}行{col}格/共{cols}格，实际 {loc.Value.Row}行{loc.Value.Col}格/共{loc.Value.Cols}格");
    }

    static void P05()
    {
        var page = new FakeBagPage();
        var a = new FakeEntry();
        var b = new FakeEntry();
        var c = new FakeEntry();
        page.TileView.Items.AddRange(new object[] { a, b, c });
        GSG.UIMgr!.Show(page);
        var w = new FakeEntryWidget { CurEntryItemObj = a };

        CheckPosition(w, 1, 1, 4);
        w.CurEntryItemObj = b;
        CheckPosition(w, 1, 2, 4);
        w.CurEntryItemObj = a;
        CheckPosition(w, 1, 1, 4);

        page.TileView.Columns = 3;
        w.CurEntryItemObj = b;
        CheckPosition(w, 1, 2, 3);
    }

    static void P06()
    {
        var page = new FakeBagPage();
        var empty = new FakeEntry();
        var item = new FakeEntry();
        page.TileView.Items.AddRange(new object[] { empty, item });
        GSG.UIMgr!.Show(page);
        var w = new FakeEntryWidget { CurEntryItemObj = empty };

        var emptyLoc = BagGridLocator.LocateFocused(w);
        Need(emptyLoc is { Row: 1, Col: 1, Cols: 4 }, "空格子也应报告位置");

        var notInList = new FakeEntry();
        w.CurEntryItemObj = notInList;
        Need(BagGridLocator.LocateFocused(w) == null, "条目不在列表时应返回 null");

        GSG.UIMgr!.Close(page);
        w.CurEntryItemObj = item;
        Need(BagGridLocator.LocateFocused(w) == null, "退页后应返回 null");
    }

    static void P07()
    {
        Need(PageRules.Current.Items.Classify("DSEquipSlot", () => false, () => true, () => true)
             == PageItemFocusKind.SoulSkill, "槽位内含精魄应优先归精魄");
        Need(PageRules.Current.Items.Classify("DSEquipSlot", () => true, () => true, () => false)
             == PageItemFocusKind.Equip, "已装备描述命中且无精魄时应归装备");
        Need(PageRules.Current.Items.Classify("DSRoleSoulSkill", () => true, () => false, () => false)
             == PageItemFocusKind.SoulSkill, "DSRoleSoulSkill 类型直接归精魄");
        Need(PageRules.Current.Items.Classify("DSRoleItem", () => false, () => false, () => false)
             == PageItemFocusKind.BagItem, "DSRoleItem 类型直接归物品");
        Need(PageRules.Current.Items.Classify("Unknown", () => false, () => false, () => false)
             == PageItemFocusKind.None, "未知类型且无描述命中应归 None");

        int equipCalls = 0, soulCalls = 0, itemCalls = 0;
        PageRules.Current.Items.Classify("DSRoleSoulSkill",
            () => { equipCalls++; return true; },
            () => { soulCalls++; return true; },
            () => { itemCalls++; return true; });
        Need(equipCalls == 0 && soulCalls == 0 && itemCalls == 0, "类型名命中精魄时不应再查描述表");
    }

    static void P08()
    {
        Need(PageRules.Current.Items.Classify("Unknown", () => false, () => false, () => true)
             == PageItemFocusKind.BagItem, "未知类型由物品描述表兜底");
        Need(PageRules.Current.Items.Classify("", () => true, () => true, () => true)
             == PageItemFocusKind.None, "空类型名应为 None");
        Need(PageRules.Current.Items.Classify("DSShortcutItem", () => false, () => false, () => false)
             == PageItemFocusKind.BagItem, "DSShortcutItem 类型直接归物品");
        Need(PageRules.Current.Items.Classify("Unknown", () => true, () => false, () => false)
             == PageItemFocusKind.Equip, "未知类型由装备描述表兜底");
    }

    // ───────────────────────── 商店 ─────────────────────────

    static void P09()
    {
        var p = new PageShopCellPolicy();
        p.Remember(1001, 7001, 2, 1);
        Need(p.SameCellAsLast(1001, 7001, 2, 1), "同一格应判重");
        Need(!p.SameCellAsLast(1001, 7002, 2, 2), "同物品不同商品条目/不同格不应判重");
        p.Remember(1001, 7002, 2, 2);
        Need(!p.SameCellAsLast(1001, 7001, 2, 1), "换回旧格也不应判重");
        Need(!p.SameCellAsLast(1001, 7002, 2, 3), "同条目不同行列不应判重");
        Need(p.SameCellAsLast(1001, 7002, 2, 2), "记住的新格应判重");
    }

    static void P10()
    {
        var p = new PageShopCellPolicy();
        p.Remember(1001, 7001, -1, -1);
        Need(p.SameCellAsLast(1001, 7001, 3, 4), "位置未知基线应只比物品+商品条目");

        p.Remember(0, 0, 1, 1);
        Need(p.SameCellAsLast(0, 0, 1, 1), "同一空格应判重");
        Need(!p.SameCellAsLast(0, 0, 1, 2), "不同空格应允许再播");

        p.Forget();
        Need(!p.SameCellAsLast(0, 0, 1, 1), "Forget 后同格应再播");
    }

    // ───────────────────────── 天赋 / 设置 ─────────────────────────

    static void P11()
    {
        GSG.UIMgr!.Clear();
        GSG.UIMgr.Show(new UITalentMain());
        TalentEntryDedup.Reset();

        Need(!TalentEntryDedup.ShouldEat("BI_AbilityIcon_C", "神通"), "首次同入口不应被吞");
        Need(TalentEntryDedup.ShouldEat("BI_AbilityIcon_C", "神通"), "同入口同文本第二次应被吞");
        Need(!TalentEntryDedup.ShouldEat("BI_AbilityIcon_C", "根基"), "入口文本变化不应被吞");
        Need(!TalentEntryDedup.ShouldEat("BI_Other", "神通"), "非入口控件不应被吞并应清基准");
        Need(!TalentEntryDedup.ShouldEat("BI_AbilityIcon_C", "神通"), "清基准后同文本不应被吞");

        GSG.UIMgr.Show(new OtherPage());
        Need(!TalentEntryDedup.ShouldEat("BI_AbilityIcon_C", "神通"), "离开修行页不应被吞");
        GSG.UIMgr.Show(new UITalentMain());
        Need(!TalentEntryDedup.ShouldEat("BI_AbilityIcon_C", "神通"), "换页后基准应已复位");
    }

    static void P12()
    {
        Need(PageRules.Current.Settings.ClassifyRow("BI_SettingSliderItem_C") == PageSettingsRowKind.Slider, "滑条行识别");
        Need(PageRules.Current.Settings.ClassifyRow("BI_SettingFixedItem_C") == PageSettingsRowKind.Fixed, "切换行识别");
        Need(PageRules.Current.Settings.ClassifyRow("BI_SettingMenuItem_C") == PageSettingsRowKind.Menu, "下拉行识别");
        Need(PageRules.Current.Settings.ClassifyRow("BI_Other") == PageSettingsRowKind.None, "其它控件不应识别");

        int resolve = 0;
        var ok = PageRules.Current.Settings.EvaluateValueChange(
            false, false, false,
            () => { resolve++; return "音量"; },
            s => s == "KEY",
            () => true);
        Need(ok.Announce && ok.Text == "音量", "正常值变化应念");
        Need(resolve == 1, "名字应只解析一次");

        Need(!PageRules.Current.Settings.EvaluateValueChange(true, false, false,
            () => { resolve++; return "音量"; }, s => s == "KEY", () => true).Announce, "UiInit 不应念");
        Need(resolve == 1, "UiInit 不应解析名字");
        Need(!PageRules.Current.Settings.EvaluateValueChange(false, true, false,
            () => "音量", s => false, () => true).Announce, "空值不应念");
        Need(!PageRules.Current.Settings.EvaluateValueChange(false, false, true,
            () => "音量", s => false, () => true).Announce, "同对象引用不应念");
        Need(!PageRules.Current.Settings.EvaluateValueChange(false, false, false,
            () => "KEY", s => s == "KEY", () => true).Announce, "本地化 key 不应念");
        Need(!PageRules.Current.Settings.EvaluateValueChange(false, false, false,
            () => "", s => false, () => true).Announce, "空名不应念");
        Need(!PageRules.Current.Settings.EvaluateValueChange(false, false, false,
            () => "音量", s => false, () => false).Announce, "设置页不在前台不应念");

        Need(!PageRules.Current.Settings.ShouldSpeakSliderRelease(PageSettingsRowKind.Slider, "50", "50"), "值没变不应念");
        Need(PageRules.Current.Settings.ShouldSpeakSliderRelease(PageSettingsRowKind.Slider, "50", "40"), "值变化应念");
        Need(!PageRules.Current.Settings.ShouldSpeakSliderRelease(PageSettingsRowKind.Slider, null, "40"), "空值不应念");
        Need(!PageRules.Current.Settings.ShouldSpeakSliderRelease(PageSettingsRowKind.Fixed, "50", "40"), "非滑条行不应走松手");
    }

    static void P13()
    {
        var page = ShowGuide("剧情标题", "剧情正文", null);
        ActivateGuide();
        Need(CountAnnouncements() == 1, "首次应播 1 次");

        GuidePopboxSpeaker.NotifyPageClosed(EnPageID.Defeated);
        UpdateGuide(page);
        Need(CountAnnouncements() == 1, "别的页关闭不应影响引导防重");

        CloseGuide();
        UpdateGuide(page);
        Need(CountAnnouncements() == 1, "引导关闭后旧页迟到回调不应发布");

        GSG.UIMgr!.Close(page);
        ShowGuide("剧情标题", "剧情正文", null);
        ActivateGuide();
        Need(CountAnnouncements() == 2, "关闭后同文新页应再播 1 次");
    }

    static void P14()
    {
        var page = ShowGuide("启停标题", "启停正文", null);
        GuidePopboxSpeaker.Start();
        GuidePopboxSpeaker.Start();
        ActivateGuide();
        Need(CountAnnouncements() == 1, "重复 Start 后同内容应只播 1 次");

        GuidePopboxSpeaker.Stop();
        GuidePopboxSpeaker.Stop();
        ActivateGuide();
        Need(CountAnnouncements() == 1, "连续 Stop 两遍后不应发布");

        GuidePopboxSpeaker.Start();
        ActivateGuide();
        Need(CountAnnouncements() == 2, "再 Start 后同文应能再播");
        Need(TestLog.Announcements[1] == "启停标题。启停正文", "重启后文本不符");
    }

    static void P15()
    {
        GSG.UIMgr!.Clear();
        GSG.UIMgr.Show(new UITalentMain());
        TalentEntryDedup.Reset();
        Need(!TalentEntryDedup.ShouldEat("BI_AbilityIcon_C", "神通"), "首次不应吞");
        Need(TalentEntryDedup.ShouldEat("BI_AbilityIcon_C", "神通"), "同文本应吞");

        GSG.UIMgr.Show(new OtherPage());
        Need(!TalentEntryDedup.ShouldEat("BI_AbilityIcon_C", "神通"), "换页后旧文本不应再被吞");
        GSG.UIMgr.Clear();

        SliderPageDetector.NotifySliderHidden();
        _sliderEnters = 0;
        SliderPageDetector.NotifySliderShown();
        SliderPageDetector.NotifySliderShown();
        Need(_sliderEnters == 1, $"同一次进入滑块视图应只触发 1 次，实际 {_sliderEnters}");
        SliderPageDetector.NotifyFocusNormal();
        SliderPageDetector.NotifySliderShown();
        Need(_sliderEnters == 2, "焦点恢复正常后重新进入应再触发 1 次");
        SliderPageDetector.NotifySliderHidden();
    }

    // ───────────────────────── 登录公告 ─────────────────────────

    static void WaitUntil(Func<bool> condition, int timeoutMs, string what)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new NeedFailure("等待超时：" + what);
            Thread.Sleep(10);
        }
    }

    static void P17()
    {
        const BindingFlags nf = BindingFlags.NonPublic | BindingFlags.Static;
        var timerField = typeof(LoginNoticeAnnouncer).GetField("_timer", nf)!;
        var decide = typeof(LoginNoticeAnnouncer).GetMethod("Decide", nf)!;

        // 健康提示屏：定时器应结束且不播报。
        var health = new FakeLoginPage();
        health.DataStore.NoticeList.Set(new List<string> { "HealthAdvice", "Logo" });
        TestLog.CurrentPage = health;
        LoginNoticeAnnouncer.Start();
        LoginNoticeAnnouncer.NotifyPageActivated(EnPageID.LoginNotice);
        WaitUntil(() => timerField.GetValue(null) == null, 2500, "健康提示定时器结束");
        Need(TestLog.Speaks.Count == 0, "健康提示不应播报");

        // A 已排队 → 停止两遍 → 启动 → 打开 B → 重复启动；先放旧的 A。
        var a = new FakeLoginPage();
        a.DataStore.NoticeList.Set(new List<string> { "HealthAdvice", "Logo" });
        TestLog.CurrentPage = a;
        LoginNoticeAnnouncer.Start();
        LoginNoticeAnnouncer.NotifyPageActivated(EnPageID.LoginNotice);
        var timerA = (System.Threading.Timer?)timerField.GetValue(null);
        Need(timerA != null, "A 应已排队");

        LoginNoticeAnnouncer.Stop();
        LoginNoticeAnnouncer.Stop();
        LoginNoticeAnnouncer.Start();
        var b = new FakeLoginPage();
        b.DataStore.NoticeList.Set(new List<string> { "ArchiveMark" });
        TestLog.CurrentPage = b;
        LoginNoticeAnnouncer.NotifyPageActivated(EnPageID.LoginNotice);
        var timerB = (System.Threading.Timer?)timerField.GetValue(null);
        Need(timerB != null && !ReferenceEquals(timerA, timerB), "B 应另起任务，且不复用已停的 A");
        LoginNoticeAnnouncer.Start();
        Need(ReferenceEquals(timerField.GetValue(null), timerB), "同轮重复 Start 应保留有效任务");

        decide.Invoke(null, new object?[] { timerA });   // 模拟已投递的旧 A 回调先执行
        Need(TestLog.Speaks.Count == 0, "旧 A 不得播报");
        Need(ReferenceEquals(timerField.GetValue(null), timerB), "旧 A 不得清掉 B 的任务");

        WaitUntil(() => TestLog.Speaks.Count == 1, 3000, "B 存档标记播报");
        Thread.Sleep(120);
        Need(TestLog.Speaks.Count == 1, $"B 应只播 1 次，实际 {TestLog.Speaks.Count} 次");
        Need(TestLog.Speaks[0] == "登录公告页面，按e键确认。", "B 播报文本不符：" + TestLog.Speaks[0]);
        Need(b.DataStore.NoticeList.Reads == 1, $"B 存档标记只应读 1 次，实际 {b.DataStore.NoticeList.Reads} 次");

        // 模拟游戏线程投递被拒：任务应被清理，随后可再试。
        FThreading.ThrowOnRunOnGameThread = true;
        var c = new FakeLoginPage();
        c.DataStore.NoticeList.Set(new List<string> { "ArchiveMark" });
        TestLog.CurrentPage = c;
        LoginNoticeAnnouncer.NotifyPageActivated(EnPageID.LoginNotice);
        Need(timerField.GetValue(null) != null, "拒绝前应已起任务");
        WaitUntil(() => timerField.GetValue(null) == null, 2500, "投递被拒后任务清理");
        Need(TestLog.Speaks.Count == 1, "投递被拒时不应播报");

        FThreading.ThrowOnRunOnGameThread = false;
        LoginNoticeAnnouncer.NotifyPageActivated(EnPageID.LoginNotice);
        WaitUntil(() => TestLog.Speaks.Count == 2, 3000, "拒绝后可再试并播报");
        Need(TestLog.Speaks[1] == "登录公告页面，按e键确认。", "重试播报文本不符");

        LoginNoticeAnnouncer.Stop();
        FThreading.ThrowOnRunOnGameThread = false;
    }

    static void WriteReport(List<ScenarioResult> results, int exit, SortedDictionary<string, string> inputs)
    {
        try
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            string dir = Path.Combine(FindRepoRoot(), "tools", "PageBoundaryCheck", "reports", stamp + "-" + suffix);
            Directory.CreateDirectory(dir);

            var sb = new StringBuilder();
            sb.AppendLine("Page 组边界检查报告");
            sb.AppendLine("检查时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("仓库根目录：" + FindRepoRoot());
            sb.AppendLine("总结果：" + (exit == 0 ? "自动场景全部通过" : "存在失败场景") + "（退出码 " + exit + "）");
            sb.AppendLine("自动通过：" + results.Count(r => r.Status == "pass")
                          + "；失败：" + results.Count(r => r.Status == "fail")
                          + "；交接联验：" + results.Count(r => r.Status == "handoff"));
            sb.AppendLine();
            sb.AppendLine("测试对象（真实正式源码，未复制逻辑）：");
            foreach (var pair in inputs)
                sb.AppendLine("  " + pair.Key + "  SHA256=" + pair.Value);
            sb.AppendLine();
            foreach (var r in results)
            {
                sb.AppendLine($"[{r.Status}] {r.Id} {r.Title}");
                sb.AppendLine("  预期：" + r.Expected);
                foreach (var line in r.Actual) sb.AppendLine("  " + line);
                if (r.Failure.Length > 0) sb.AppendLine("  失败原因：" + r.Failure);
                if (r.Handoff.Length > 0) sb.AppendLine("  交接：" + r.Handoff);
                sb.AppendLine();
            }
            sb.AppendLine("P16、P18 由 SubscriptionCheck 的 S10、S05/S07/S08 单独验证。P17 使用真实定时器。");
            sb.AppendLine("本工具不启动游戏、不部署、不修改正式源码。");
            var report = Path.Combine(dir, "PageBoundaryCheck-报告.txt");

            var json = JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(Path.Combine(dir, "results.json"), json, new UTF8Encoding(false));
            if (!inputs.SequenceEqual(VerifyBuild())) throw new IOException("报告已过期");
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(true));
            Console.WriteLine("报告：" + dir);
        }
        catch (Exception ex)
        {
            throw new IOException("写报告失败 " + ex.Message, ex);
        }
    }

    // ───────────────────────── 行囊二级分类 ─────────────────────────

    static void P19()
    {
        var p = new PageBagSubTabPolicy();
        p.SetBaseline(null);
        Need(p.OnTabChanged(0) == PageBagTabDecision.Skip, "EBagTab.None 应跳过");
        Need(p.OnTabChanged(1) == PageBagTabDecision.Baseline, "基线未建时首个有效值只建基线");
        Need(p.OnTabChanged(1) == PageBagTabDecision.Skip, "同值应跳过");
        Need(p.OnTabChanged(2) == PageBagTabDecision.Announce, "基线建立后切换应播报");
        Need(p.OnTabChanged(2) == PageBagTabDecision.Skip, "同值应跳过");
        Need(PageRules.Current.Tabs.ResolveName(null, 2) == "分类2", "名称读不到应退回分类N");
        Need(PageRules.Current.Tabs.ResolveName("药品", 2) == "药品", "有名称应原样使用");
        p.SetBaseline(3);
        Need(p.OnTabChanged(3) == PageBagTabDecision.Skip, "按当前值重建基线后同值跳过");
        p.Reset();
        Need(p.OnTabChanged(4) == PageBagTabDecision.Baseline, "复位后首个值重新只建基线");
    }

    static void P20()
    {
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0);
        var p = new PageBagFocusEatPolicy();

        Need(!p.ShouldEat("BI_InventoryItem_C", () => true, () => t0), "未布防不应吞");
        p.Arm(t0);
        Need(p.ShouldEat("BI_InventoryItem_C", () => true, () => t0.AddMilliseconds(100)), "行囊物品格应吞一次");
        Need(!p.ShouldEat("BI_InventoryItem_C", () => true, () => t0.AddMilliseconds(110)), "单次消费后不再吞");

        p.Arm(t0);
        Need(!p.ShouldEat("BI_InventoryItem_Shop_C", () => true, () => t0.AddMilliseconds(100)), "商店格子不应吞");
        Need(p.ShouldEat("BI_InventoryItem_C", () => true, () => t0.AddMilliseconds(200)), "商店格子不消费窗口");

        p.Arm(t0);
        Need(!p.ShouldEat("BI_InventoryItem_C", () => false, () => t0.AddMilliseconds(100)), "离开行囊页不应吞");
        Need(!p.ShouldEat("BI_InventoryItem_C", () => true, () => t0.AddMilliseconds(200)), "离开行囊页后窗口作废");

        p.Arm(t0);
        Need(!p.ShouldEat("BI_InventoryItem_C", () => true, () => t0.AddMilliseconds(601)), "超过 600ms 不应吞");
        Need(!p.ShouldEat("BI_InventoryItem_C", () => true, () => t0.AddMilliseconds(610)), "超时后窗口作废");

        p.Arm(t0);
        Need(!p.ShouldEat("BI_Other_C", () => true, () => t0.AddMilliseconds(50)), "非物品格不应吞");
        Need(p.ShouldEat("BI_InventoryItem_C", () => true, () => t0.AddMilliseconds(100)), "非物品格不消费窗口");
    }

    static SortedDictionary<string, string> VerifyBuild()
    {
        string root = FindRepoRoot();
        string tool = Path.Combine(root, "tools", "PageBoundaryCheck");
        string manifest = Path.Combine(AppContext.BaseDirectory, "build-inputs.json");
        var expected = JsonSerializer.Deserialize<SortedDictionary<string, string>>(File.ReadAllText(manifest))
            ?? throw new InvalidDataException("未找到输入清单");
        var files = Directory.EnumerateFiles(tool, "*.cs").Concat(new[] {
            Path.Combine(tool, "PageBoundaryCheck.csproj"), Path.Combine(tool, "run.py"),
            Path.Combine(tool, "run.bat") });
        var xml = System.Xml.Linq.XDocument.Load(Path.Combine(tool, "PageBoundaryCheck.csproj"));
        var linked = xml.Descendants("Compile").Select(e =>
            Path.GetFullPath(Path.Combine(tool, (string)e.Attribute("Include")!))).ToArray();
        var actual = new SortedDictionary<string, string>();
        foreach (var path in files.Concat(linked))
            actual.Add(Path.GetRelativePath(root, path).Replace('\\', '/'), Sha256(path));
        actual.Add("assembly", Sha256(typeof(Program).Assembly.Location));
        if (!actual.SequenceEqual(expected)) throw new InvalidDataException("输入或 DLL 已变化，请重新运行 run.bat");
        return actual;
    }

    static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, @"tools\PageBoundaryCheck\PageBoundaryCheck.csproj")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("没有找到对应的项目目录");
    }

    static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = System.Security.Cryptography.SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream));
    }
}
