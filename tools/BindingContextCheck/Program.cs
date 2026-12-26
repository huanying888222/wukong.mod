using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using b1;
using b1.Plugins.GSInput;
using UnrealEngine.InputCore;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.BM;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.BindingContextCheck;

internal static class Program
{
    sealed class CaseResult
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Status { get; set; } = "PASS";
        public int Checks { get; set; }
        public int Passed { get; set; }
        public int Failed { get; set; }
        public List<string> Failures { get; set; } = new();
        public string? HarnessError { get; set; }
    }

    sealed class TraceItem
    {
        public string Case { get; set; } = "";
        public int Seq { get; set; }
        public string Text { get; set; } = "";
    }

    static readonly List<CaseResult> Results = new();
    static readonly List<string> Observations = new();
    static readonly List<TraceItem> Traces = new();
    static readonly List<string> FailureLines = new();
    static int Checks, Failures;
    static string CaseId = "";
    static string CaseTitle = "";
    static int CaseCheckStart, TraceSeq;
    static MemoryBindingStore Store = new();
    static bool TypeA = true;
    static string Mode = "core", ModRoot = "", ReportPath = "", SchedulePath = "", MatrixPath = "";

    static BindingDevice Device => BindingScene.InputDevice;

    static void Check(string tag, string what, bool ok, string? detail = null)
    {
        Checks++;
        string line = (ok ? "PASS " : "FAIL ") + CaseId + "." + tag + " | " + what
            + (string.IsNullOrEmpty(detail) ? "" : " | actual=" + detail);
        Observations.Add(line);
        Console.WriteLine(line);
        if (ok) return;
        Failures++;
        string fail = CaseId + "." + tag + " " + what + (string.IsNullOrEmpty(detail) ? "" : " actual=" + detail);
        FailureLines.Add(fail);
        Results[^1].Failures.Add(fail);
    }

    static void Eq<T>(string tag, string what, T expected, T actual)
        => Check(tag, what, EqualityComparer<T>.Default.Equals(expected, actual), actual?.ToString() ?? "<null>");

    static void Note(string text)
    {
        TraceSeq++;
        Traces.Add(new TraceItem { Case = CaseId, Seq = TraceSeq, Text = text });
    }

    static void RunCase(string id, string title, Action body)
    {
        CaseId = id;
        CaseTitle = title;
        CaseCheckStart = Checks;
        TraceSeq = 0;
        var r = new CaseResult { Id = id, Title = title };
        Results.Add(r);
        try { body(); }
        catch (Exception ex)
        {
            Checks++;
            Failures++;
            r.HarnessError = ex.GetType().Name + ": " + ex.Message;
            Console.WriteLine("ERROR " + id + " | HARNESS-EXCEPTION | " + r.HarnessError);
            FailureLines.Add(id + " HARNESS-EXCEPTION " + r.HarnessError);
            r.Failures.Add("HARNESS-EXCEPTION " + r.HarnessError);
        }
        r.Checks = Checks - CaseCheckStart;
        r.Failed = r.Failures.Count;
        r.Passed = r.Checks - r.Failed;
        r.Status = r.Failed == 0 ? "PASS" : "FAIL";
        Console.WriteLine("CASE " + id + " | " + title + " | checks=" + r.Checks + " passed=" + r.Passed
            + " failed=" + r.Failed + " | " + r.Status);
    }

    static void ResetScene()
    {
        A11yTolk.Reset();
        FailureLog.Reset();
        GameState.Reset();
        GameWindow.Foreground = true;
        BGW_EnhancedInputMgrV2.CurrentType = EGSInputType.KeyboardMouse;
        GSG.UIMgr = new UIMgrStub();
        ReviewMode.IsOpen = false;
        SettingsMenu.IsOpen = false;
        SettingsMenu.CanPreviewSound = false;
        PlayerAttrMenu.IsOpen = false;
        NavMenu.CurrentMode = NavMenu.Mode.Idle;
        ConfirmSpeaker.IsHandling = false;
        PadTableRuntime.IsReading = false;
        PadTableRuntime.IsEditorActive = false;
        PadTableRuntime.DownCount = PadTableRuntime.UpCount = 0;
        KeyCapture.IsActive = false;
        NativeKeySettings.Capturing = false;
        RouteFollower.IsFollowing = false;
        PageHelpAction.Stop();
        PageHelpAction.ModKeyLabel = (id, pad) => BindingScene.Label(id, pad);
        BindingScene.ResetDevice();
    }

    static void FreshCore()
    {
        ResetScene();
        ModBindingCore.Stop();
        Store = new MemoryBindingStore();
        ModBindingCore.ConfigureStore(Store);
        TypeA = true;
        ModBindingCore.SetGamepadTypeAProvider(() => TypeA);
        ModBindingCore.Start();
        foreach (var id in new[]{"kb.sound.preview","kb.sonar.waypoint"})
            foreach (var device in new[]{BindingDevice.Keyboard,BindingDevice.Gamepad})
                ModBindingCore.ClaimForDispatch(id,device);
    }

    static GSUIPage Top(int pageId, bool show = true, bool focus = true, bool editable = false)
    {
        var p = new GSUIPage
        {
            PageID = pageId, IsShowing = new BoolValue { Value = show },
            Focus = focus ? new FakeButton() : null, Editable = editable,
        };
        GSG.UIMgr!.Top = p;
        return p;
    }

    static void WorldHud()
    {
        GSG.UIMgr!.Top = new UIBattleMainCon
        {
            PageID = 1, IsShowing = new BoolValue { Value = true }, Focus = new FakeButton(),
        };
        GameState.IsBattleMainShowing = true;
    }

    static ModKeyChord K(string key, bool shift = false, bool ctrl = false, bool alt = false)
        => new ModKeyChord(key, shift ? BindingModifier.Yes : BindingModifier.No,
            ctrl ? BindingModifier.Yes : BindingModifier.No, alt ? BindingModifier.Yes : BindingModifier.No);

    static ModPadBinding P(string control, BindingGesture gesture = BindingGesture.Tap, params string[] mods)
        => ModPadBinding.Create(control, mods, gesture)!;

    static string Calls() => string.Join(" | ", A11yTolk.Calls);

    static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        for (int i = 0; i + 1 < args.Length; i += 2)
        {
            switch (args[i])
            {
                case "--mod-root": ModRoot = args[i + 1]; break;
                case "--report": ReportPath = args[i + 1]; break;
                case "--schedule": SchedulePath = args[i + 1]; break;
                case "--matrix": MatrixPath = args[i + 1]; break;
                case "--mode": Mode = args[i + 1]; break;
            }
        }
#if BINDING_CONTEXT_WIRED
        Mode = "wired";
#endif
        try
        {
            RunAll();
            if (!string.IsNullOrEmpty(MatrixPath)) WriteMatrix();
        }
        catch (Exception ex)
        {
            Checks++;
            Failures++;
            Observations.Add("HARNESS " + ex.GetType().Name + ": " + ex.Message);
            FailureLines.Add("HARNESS " + ex.GetType().Name + ": " + ex.Message);
            Console.WriteLine("HARNESS-EXCEPTION " + ex);
        }
        int exit = Failures == 0 ? 0 : 1;
        var report = new
        {
            schema = "binding-context-check-v1",
            mode = Mode,
            wired = Mode == "wired",
            modRoot = ModRoot,
            checks = Checks,
            passed = Checks - Failures,
            failed = Failures,
            exitCode = exit,
            failureLines = FailureLines,
            cases = Results,
            traces = Traces,
            observations = Observations,
            sourceSha256 = HashLinkedSources(),
            catalog = "Production defaults for kb.sound.preview and kb.sonar.waypoint; tests claim both devices.",
        };
        try
        {
            string? dir = Path.GetDirectoryName(ReportPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string json = JsonSerializer.Serialize(report, new JsonSerializerOptions
            {
                WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            });
            if (!string.IsNullOrEmpty(ReportPath)) File.WriteAllText(ReportPath, json, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Console.WriteLine("REPORT-WRITE-ERROR " + ex.GetType().Name + ": " + ex.Message);
            exit = 4;
        }
        Console.WriteLine("SUMMARY mode=" + Mode + " checks=" + Checks + " passed=" + (Checks - Failures)
            + " failed=" + Failures + " exit=" + exit);
        return exit;
    }

    static Dictionary<string, string> HashLinkedSources()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(ModRoot)) return result;
        foreach (string rel in new[]
                 {
                     "A11yMod/BindingScene.cs", "A11yMod/BindingKeyText.cs", "A11yMod/BindingPrompts.cs",
                     "A11yMod/ModBindingModel.cs", "A11yMod/ModBindingCore.cs", "A11yMod/ModBindingRuntime.cs",
                     "A11yMod/BindingInput.cs", "A11yMod/PageHelpAction.cs",
                 })
        {
            string p = Path.Combine(ModRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(p)) continue;
            using var sha = SHA256.Create();
            result[rel] = Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(p))).ToLowerInvariant();
        }
        return result;
    }

    static string MaskText(BindingContext m, bool pad)
    {
        BindingContext W = BindingContext.World;
        BindingContext UI = BindingContext.Inventory | BindingContext.EquipMain | BindingContext.BagMain
            | BindingContext.Shop | BindingContext.Craft | BindingContext.Shenhou | BindingContext.Collection
            | BindingContext.Settlement | BindingContext.NativeSettings | BindingContext.OtherNativeUi;
        BindingContext E = W | UI | BindingContext.StoryMenu | BindingContext.ModSettings
            | BindingContext.SoundPreviewReady | BindingContext.Review | BindingContext.Help | BindingContext.PlayerAttrMenu;
        if (m == BindingContext.None) return pad ? "不适用：该ID未声明手柄入口" : "不适用：该ID未声明键盘入口";
        if (m == W) return "世界（战斗主界面；非录入、确认、只读表、菜单）";
        if (m == (W | UI)) return "世界 + 全部已识别原生界面";
        if (m == UI) return "全部已识别原生界面（披挂/行囊/商店/强化铸造/申猴/设置/影神图游记/结算/其他已识别原生页）";
        if (m == E) return "所有非阻挡页面（世界、全部原生界面、F3设置、复查、帮助、披挂属性菜单、剧情选择菜单）";
        if (m == (E & ~W)) return "全部可查询页面（已识别原生界面、F3设置、复查、帮助、披挂属性菜单、剧情选择菜单；不含纯世界HUD）";
        if (m == (BindingContext.EquipMain | BindingContext.PlayerAttrMenu)) return "仅披挂主槽/更换页及披挂属性菜单";
        if (m == (W | BindingContext.StoryMenu)) return "世界 + 剧情站点选择菜单";
        if (m == (W | BindingContext.ModSettings | BindingContext.SoundPreviewReady | BindingContext.Review))
            return "世界 + F3设置（含其声音子页）+ 复查";
        if (m == (W | BindingContext.Review | BindingContext.NativeSettings)) return "世界 + 复查 + 原生设置页";
        if (m == BindingContext.SoundPreviewReady) return "仅F3设置→无障碍提示音里有试听动作的条目";
        return "0x" + ((int)m).ToString("X8");
    }

    static string PriorityText(BindingContext m)
    {
        if (m == BindingContext.None) return "不适用：保留该设备原入口，无自定义动作可抢";
        if (m == BindingContext.SoundPreviewReady) return "录入/确认/只读表 > 菜单固定方向、确认、返回 > 本试听动作";
        if ((m & BindingContext.World) != 0 && (m & (BindingContext.Inventory | BindingContext.PlayerAttrMenu)) == 0)
            return "录入/确认/只读表/Mod菜单与弹层 > 世界动作；固定菜单键不被世界键改写";
        return "录入/确认/只读表/弹层 > 菜单固定方向、确认、返回、翻页 > 本动作";
    }

    static string ConflictText(BindingContext m)
    {
        if (m == BindingContext.None) return "无：该设备不支持，不参与占用";
        if (m == BindingContext.SoundPreviewReady) return "仅与覆盖F3设置可试听态的同设备功能相撞；与纯世界或纯原生界面动作互斥";
        if (m == (BindingContext.World | BindingContext.Inventory | BindingContext.EquipMain | BindingContext.BagMain
            | BindingContext.Shop | BindingContext.Craft | BindingContext.Shenhou | BindingContext.Collection
            | BindingContext.Settlement | BindingContext.NativeSettings | BindingContext.OtherNativeUi
            | BindingContext.StoryMenu | BindingContext.ModSettings | BindingContext.SoundPreviewReady
            | BindingContext.Review | BindingContext.Help | BindingContext.PlayerAttrMenu))
            return "与所有同设备实动作默认共享至少一页；仅与显式清空/未绑定不冲突";
        if ((m & BindingContext.World) != 0 && (m & (BindingContext.Inventory | BindingContext.Review | BindingContext.ModSettings)) == 0)
            return "仅与同设备中覆盖世界页（含全页面）的动作可能冲突；与纯原生界面/纯设置试听动作可复用";
        return "同设备其他动作只要与本行页面集合有交集即冲突；可用Overlaps(id,other,pad)查";
    }

    static void WriteMatrix()
    {
        var lines = new List<string>
        {
            "动作ID\t设备\t页面条件\t上下文位图\t固定操作优先级\t互斥范围",
        };
        var rows = File.ReadAllLines(SchedulePath, Encoding.UTF8).Where(x => x.Length > 0).Skip(1);
        foreach (string line in rows)
        {
            string id = line.Split('\t')[0];
            foreach (bool pad in new[] { false, true })
            {
                var m = BindingScene.PageMask(id, pad);
                lines.Add(string.Join("\t", id, pad ? "手柄" : "键盘", MaskText(m, pad),
                    "0x" + ((int)m).ToString("X8"), PriorityText(m), ConflictText(m)));
            }
        }
        string? dir = Path.GetDirectoryName(MatrixPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllLines(MatrixPath, lines, new UTF8Encoding(false));
    }

    static void RunAll()
    {
        RunLegacyFallbackCase();

        RunSceneCases();
        RunNativePageCases();
        RunDeviceRouteCase();
        RunOverlapCases();
        RunLabelCases();
        RunPromptCases();
        RunHelpCases();
        RunMatrixCoverage();
#if BINDING_CONTEXT_WIRED
        RunWiredCases();
#endif
    }

    static void RunLegacyFallbackCase()
    {
        RunCase("L00", "旧键表只在设备尚未迁入核心时作兼容兜底", () =>
        {
            FreshCore();
            Eq("count", "合入试听后常规动作目录46条", 46, ModBindingCore.Actions.Count);
            string? kb = BindingKeyText.Label("kb.sound.preview", false);
            string? pad = BindingKeyText.Label("kb.sound.preview", true);
            string? sonarKb = BindingKeyText.Label("kb.sonar.waypoint", false);
            string? sonarPad = BindingKeyText.Label("kb.sonar.waypoint", true);
            Eq("sound-kb", "试听未迁入核心时临时沿用旧固定V", "V键", kb);
            Eq("sound-pad", "试听未迁入核心时临时沿用旧固定LT", "LT扳机，单次短按", pad);
            Eq("sonar-kb", "路标声呐尚未迁入键盘核心时只回退固定退格", "退格键", sonarKb);
            Eq("sonar-pad", "路标声呐手柄早已在核心，取核心默认LT", "LT扳机，单次短按", sonarPad);
            Note($"legacy-only sound kb='{kb}' pad='{pad}' sonar kb='{sonarKb}' pad='{sonarPad}'");
        });
    }

    static void RunSceneCases()
    {
        RunCase("S01", "世界HUD/前台/游戏内与输入设备判据", () =>
        {
            FreshCore(); WorldHud();
            Eq("world", "战斗主界面HUD且前台在游戏内 → 仅World", BindingContext.World, BindingScene.Current());
            BGW_EnhancedInputMgrV2.CurrentType = EGSInputType.Gamepad;
            BindingScene.ResetDevice();
            Eq("device-query", "尚未收到本轮事件时向游戏查询最近设备", BindingDevice.Gamepad, Device);
            BindingScene.Observe(false);
            Eq("device-event-kb", "事件入口记下真实键盘输入后覆盖旧游戏查询", BindingDevice.Keyboard, Device);
            BindingScene.Observe(true);
            Eq("device-event-pad", "事件入口记下真实手柄输入", BindingDevice.Gamepad, Device);
            BGW_EnhancedInputMgrV2.CurrentType = EGSInputType.KeyboardMouse;
            BindingScene.Observe(true);
            Check("device-event-wins", "当前内容由最近实际事件决定，不被游戏稍后慢更新覆盖", BindingScene.IsGamepadActive);
            BindingScene.ResetDevice();
            Eq("device-reset", "重置后可重新查询游戏", BindingDevice.Keyboard, Device);
            GameWindow.Foreground = false;
            Eq("lost", "窗口失焦 → None", BindingContext.None, BindingScene.Current());
            GameWindow.Foreground = true; GameState.IsInGame = false;
            Eq("outgame", "主菜单/加载不在游戏内 → None", BindingContext.None, BindingScene.Current());
        });

        RunCase("S02", "世界页许可：世界动作两侧允许，原生界面专属动作拒绝", () =>
        {
            FreshCore(); WorldHud();
            BindingContext c = BindingScene.Current();
            foreach (string id in new[]
                     {
                         "kb.scan.interact", "kb.scan.interactBack", "kb.scan.building", "kb.scan.buildingBack",
                         "kb.scan.enemy", "kb.scan.enemyBack", "kb.speak.heading", "kb.speak.nextnode",
                         "kb.speak.status", "kb.speak.staminaEnergy", "kb.speak.vigorFabao", "kb.speak.vitals",
                         "kb.speak.coords", "kb.fps.realtime", "kb.beacon.toggle", "kb.route.repath",
                         "kb.menu.story", "kb.menu.descriptionExport", "kb.item.wheelUp", "kb.item.wheelDown",
                         "kb.camera.recenter", "kb.world.lock", "kb.lock.teleport", "kb.item.left", "kb.item.up",
                         "kb.item.right", "kb.item.down", "kb.sonar.waypoint", "kb.menu.history",
                     })
            {
                Check("kb." + id, "世界动作允许 " + id, BindingScene.Allows(id, false, c));
                Check("pad." + id, "手柄可另绑该ID，世界页同样许可 " + id,
                    id.StartsWith("kb.item.", StringComparison.Ordinal) || BindingScene.Allows(id, true, c));
            }
            foreach (string id in new[] { "kb.speak.itemDesc", "kb.ui.playerAttr", "kb.sound.preview", "kb.ui.help" })
            {
                Check("deny-kb." + id, "世界纯HUD不允许界面专属动作 " + id, !BindingScene.Allows(id, false, c));
                Check("deny-pad." + id, "手柄同样不跨页 " + id, !BindingScene.Allows(id, true, c));
            }
        });

        RunCase("S03", "未知页、隐藏页、焦点/文本录入与改键态均不得冒充行囊", () =>
        {
            FreshCore(); var unknown = new UIModernUnknown { PageID = 4242, IsShowing = new BoolValue { Value = true }, Focus = new FakeButton() };
            GSG.UIMgr!.Top = unknown;
            Eq("unknown", "未知页面ID且未知类型 → None", BindingContext.None, BindingScene.Current());
            Check("unknown-no-inventory", "未知页不当背包/不当任何界面", !BindingScene.Allows("kb.speak.itemDesc", false, BindingScene.Current())
                && !BindingScene.Allows("kb.ui.playerAttr", false, BindingScene.Current()) && !BindingScene.Allows("kb.speak.fps", false, BindingScene.Current()));
            Top((int)EnPageID.BagMain);
            BindingContext bag = BindingScene.Current();
            Check("known-bag", "真实行囊页被细分", (bag & (BindingContext.Inventory | BindingContext.BagMain)) == (BindingContext.Inventory | BindingContext.BagMain));

            var hidden = Top((int)EnPageID.BagMain, show: false); GameState.IsBattleMainShowing = false;
            Eq("hidden", "页面IsShowing=false且无HUD → None", BindingContext.None, BindingScene.Current());
            GameState.IsBattleMainShowing = true;
            Eq("hidden-world", "隐藏页下方HUD在台 → 只允许世界，不保留旧背包", BindingContext.World, BindingScene.Current());
            Check("hidden-old-page-dead", "隐藏后旧背包动作不得执行", !BindingScene.Allows("kb.speak.itemDesc", false, BindingScene.Current()));
            hidden.IsShowing.Value = true; hidden.Focus = null;
            Eq("no-focus", "已知页焦点缺失/换页过渡 → None", BindingContext.None, BindingScene.Current());
            hidden.Focus = new FakeButton(); hidden.Editable = true;
            Eq("editable", "当前页有可编辑文本框 → None，优先挡住按键", BindingContext.None, BindingScene.Current());
            hidden.Editable = false; hidden.ThrowFocus = true;
            Eq("focus-throw", "读取焦点异常按失焦处理 → None", BindingContext.None, BindingScene.Current());
            hidden.ThrowFocus = false;

            foreach (string flag in new[] { "core-capture", "key-capture", "native-key-capture", "pad-editor" })
            {
                FreshCore(); Top((int)EnPageID.BagMain);
                if (flag == "core-capture") ModBindingCore.BeginCapture("kb.item.left", BindingDevice.Keyboard);
                if (flag == "key-capture") KeyCapture.IsActive = true;
                if (flag == "native-key-capture") NativeKeySettings.Capturing = true;
                if (flag == "pad-editor") PadTableRuntime.IsEditorActive = true;
                Eq(flag, "录入态 " + flag + " 优先返回None", BindingContext.None, BindingScene.Current());
                Check("deny." + flag, "录入态不许可任何主动功能", !BindingScene.Allows("kb.speak.itemDesc", false, BindingContext.None)
                    && !BindingScene.Allows("kb.ui.help", false, BindingContext.None));
            }
        });

        RunCase("S04", "确认框/只读表优先挡住主动功能；帮助、复查、F3、属性菜单、剧情菜单分型", () =>
        {
            FreshCore(); WorldHud();
            GameState.SetPageOpen((int)EnPageID.Confirm, true);
            Eq("confirm-visible", "可见确认页 → ConfirmPage", BindingContext.ConfirmPage, BindingScene.Current());
            Check("confirm-deny", "确认中世界/界面/帮助/帧率均不得抢占", !BindingScene.Allows("kb.scan.enemy", false, BindingContext.ConfirmPage)
                && !BindingScene.Allows("kb.speak.itemDesc", false, BindingContext.ConfirmPage)
                && !BindingScene.Allows("kb.speak.fps", false, BindingContext.ConfirmPage)
                && !BindingScene.Allows("kb.ui.help", true, BindingContext.ConfirmPage));
            GameState.SetPageOpen((int)EnPageID.Confirm, false);
            ConfirmSpeaker.IsHandling = true;
            Eq("confirm-handling", "ConfirmSpeaker正在处理 → ConfirmPage", BindingContext.ConfirmPage, BindingScene.Current());
            ConfirmSpeaker.IsHandling = false;

            FreshCore(); WorldHud(); PadTableRuntime.IsReading = true;
            Eq("readonly", "只读表 → ReadOnlyTable", BindingContext.ReadOnlyTable, BindingScene.Current());
            Check("readonly-deny", "只读表中主动功能全部拒绝", !BindingScene.Allows("kb.speak.fps", false, BindingContext.ReadOnlyTable)
                && !BindingScene.Allows("kb.speak.itemDesc", false, BindingContext.ReadOnlyTable));
            PadTableRuntime.IsReading = false;

            FreshCore(); WorldHud();
            PageHelpAction.Start(() => new PageHelpSnapshot
            {
                Eligible = true, Context = "help-open", Keyboard = new[] { new PageHelpOffer { Id = "x", Kind = PageHelpKeyKind.Literal, Key = "E", Action = "更换" } },
            });
            PageHelpAction.ModKeyLabel = (id, pad) => BindingScene.Label(id, pad);
            Check("help-open", "真实PageHelpAction可打开", PageHelpAction.TryOpen(false));
            Eq("help-context", "帮助打开 → Help", BindingContext.Help, BindingScene.Current());
            Check("help-block-world", "帮助内不许可世界扫描/详情", !BindingScene.Allows("kb.scan.enemy", false, BindingContext.Help)
                && !BindingScene.Allows("kb.speak.itemDesc", false, BindingContext.Help));
            Check("help-allow-all", "帮助/帧率/解锁全部在帮助层按矩阵保留", BindingScene.Allows("kb.speak.fps", false, BindingContext.Help)
                && BindingScene.Allows("kb.ui.help", false, BindingContext.Help));
            PageHelpAction.Close();

            FreshCore(); ReviewMode.IsOpen = true;
            BindingContext review = BindingScene.Current();
            Eq("review", "复查打开 → Review", BindingContext.Review, review);
            Check("review-allow", "复查内历史/设置/帧率允许", BindingScene.Allows("kb.menu.history", false, review)
                && BindingScene.Allows("kb.menu.settings", false, review) && BindingScene.Allows("kb.speak.fps", false, review));
            Check("review-deny", "复查内世界扫描/详情/物品槽拒绝", !BindingScene.Allows("kb.scan.enemy", false, review)
                && !BindingScene.Allows("kb.speak.itemDesc", false, review) && !BindingScene.Allows("kb.item.left", false, review));

            FreshCore(); SettingsMenu.IsOpen = true; SettingsMenu.CanPreviewSound = false;
            BindingContext ms = BindingScene.Current();
            Check("settings", "F3打开非试听行 → ModSettings且无预览位", ms == BindingContext.ModSettings);
            Check("settings-no-preview", "非可试听行不许可试听，常规设置/帧率仍许可", !BindingScene.Allows("kb.sound.preview", false, ms)
                && !BindingScene.Allows("kb.sound.preview", true, ms) && BindingScene.Allows("kb.menu.settings", false, ms)
                && BindingScene.Allows("kb.speak.fps", false, ms));
            SettingsMenu.CanPreviewSound = true; ms = BindingScene.Current();
            Check("settings-preview", "可试听行同时给SoundPreviewReady位", (ms & BindingContext.SoundPreviewReady) != 0
                && (ms & BindingContext.ModSettings) != 0);
            Check("preview-allow", "可试听时键盘/手柄试听均许可", BindingScene.Allows("kb.sound.preview", false, ms)
                && BindingScene.Allows("kb.sound.preview", true, ms));

            FreshCore(); PlayerAttrMenu.IsOpen = true;
            BindingContext pa = BindingScene.Current();
            Check("attr", "属性菜单 → PlayerAttrMenu", pa == BindingContext.PlayerAttrMenu);
            Check("attr-allow", "属性菜单内本功能与帧率许可，世界/详情拒绝", BindingScene.Allows("kb.ui.playerAttr", false, pa)
                && BindingScene.Allows("kb.speak.fps", true, pa) && !BindingScene.Allows("kb.scan.enemy", false, pa)
                && !BindingScene.Allows("kb.speak.itemDesc", false, pa));

            FreshCore(); WorldHud(); NavMenu.CurrentMode = NavMenu.Mode.Selecting;
            BindingContext st = BindingScene.Current();
            Check("story", "剧情站点选择 → StoryMenu", st == BindingContext.StoryMenu);
            Check("story-allow", "剧情菜单内剧情键/帮助/帧率许可，世界扫描拒绝", BindingScene.Allows("kb.menu.story", false, st)
                && BindingScene.Allows("kb.ui.help", true, st) && !BindingScene.Allows("kb.scan.enemy", false, st)
                && !BindingScene.Allows("kb.speak.itemDesc", false, st));
            NavMenu.CurrentMode = NavMenu.Mode.TeleportConfirm;
            Eq("story-confirm", "剧情传送确认是确认框，单独分型", BindingContext.ConfirmPage, BindingScene.Current());
            Check("story-confirm-deny", "传送确认中不得世界动作/剧情键抢答", !BindingScene.Allows("kb.scan.enemy", false, BindingContext.ConfirmPage)
                && !BindingScene.Allows("kb.menu.story", false, BindingContext.ConfirmPage));
        });
    }

    static void RunNativePageCase(string id, string title, (EnPageID Page, BindingContext Family)[] pages)
    {
        RunCase(id, title, () =>
        {
            foreach (var row in pages)
            {
                FreshCore(); var page = Top((int)row.Page);
                BindingContext actual = BindingScene.Current();
                BindingContext expected = BindingContext.Inventory | row.Family;
                Check(row.Page + ".ctx", row.Page + " 精确上下文=" + expected, actual == expected, actual.ToString());
                Check(row.Page + ".desc", row.Page + " 允许念物品描述", BindingScene.Allows("kb.speak.itemDesc", false, actual)
                    && BindingScene.Allows("kb.speak.itemDesc", true, actual));
                Check(row.Page + ".fps", row.Page + " 保留帧率", BindingScene.Allows("kb.speak.fps", false, actual));
                Check(row.Page + ".world", row.Page + " 不许可世界扫描/锁/传送", !BindingScene.Allows("kb.scan.enemy", false, actual)
                    && !BindingScene.Allows("kb.speak.heading", true, actual) && !BindingScene.Allows("kb.world.lock", false, actual)
                    && !BindingScene.Allows("kb.lock.teleport", false, actual));
                bool attr = BindingScene.Allows("kb.ui.playerAttr", false, actual);
                Check(row.Page + ".attr", row.Page + " 属性菜单只在披挂页许可", attr == (row.Page == EnPageID.EquipMain));
                bool coords = BindingScene.Allows("kb.speak.coords", false, actual);
                Check(row.Page + ".coords", row.Page + " 坐标允许原生界面", coords);
                bool history = BindingScene.Allows("kb.menu.history", false, actual);
                Check(row.Page + ".history", row.Page + " 复查快捷只在核心矩阵的原生设置族许可", history == (row.Family == BindingContext.NativeSettings));
                Check(row.Page + ".preview", row.Page + " 原生页不得触发F3提示音试听", !BindingScene.Allows("kb.sound.preview", false, actual));
                // 翻到另一个页面必须是新的实时结果，不允许缓存上一页。
                Top((int)EnPageID.BagMain);
                Check(row.Page + ".nocache", row.Page + " 切到行囊后即时改变", BindingScene.Current() == (BindingContext.Inventory | BindingContext.BagMain));
            }
        });
    }

    static void RunNativePageCases()
    {
        RunNativePageCase("S05a", "披挂主槽/更换页、行囊、商店、强化铸造", new[]
        {
            (EnPageID.EquipMain, BindingContext.EquipMain),
            (EnPageID.BagMain, BindingContext.BagMain),
            (EnPageID.Shop, BindingContext.Shop), (EnPageID.EquipShop, BindingContext.Shop),
            (EnPageID.WeaponBuild, BindingContext.Craft), (EnPageID.RoleWeaponBuild, BindingContext.Craft),
            (EnPageID.EquipBuild, BindingContext.Craft), (EnPageID.SoulSkillStrength, BindingContext.Craft),
            (EnPageID.Alchemy, BindingContext.Craft), (EnPageID.MedicineRecipe, BindingContext.Craft),
        });
        RunNativePageCase("S05b", "申猴及其葫芦酒品泡制、设置及子页、影神图/游记、结算", new[]
        {
            (EnPageID.NpcInteract, BindingContext.Shenhou), (EnPageID.HuluStrength, BindingContext.Shenhou),
            (EnPageID.WineStrength, BindingContext.Shenhou), (EnPageID.SoakingMain, BindingContext.Shenhou),
            (EnPageID.Setting, BindingContext.NativeSettings), (EnPageID.InitSetting, BindingContext.NativeSettings),
            (EnPageID.SettingInputKeyBoard, BindingContext.NativeSettings), (EnPageID.SettingScreenDetail, BindingContext.NativeSettings),
            (EnPageID.BrightnessSetting, BindingContext.NativeSettings), (EnPageID.HDRSetting, BindingContext.NativeSettings),
            (EnPageID.CollectionMain, BindingContext.Collection), (EnPageID.TravelNotesMain, BindingContext.Collection),
            (EnPageID.ChapterAward, BindingContext.Settlement), (EnPageID.BossRushSettlement, BindingContext.Settlement),
            (EnPageID.BossIterationsAward, BindingContext.Settlement),
        });
        RunNativePageCase("S05c", "其他已识别原生界面仍按UI分型，未知弹层不在白名单", new[]
        {
            (EnPageID.RoleMain, BindingContext.OtherNativeUi), (EnPageID.ShrineMain, BindingContext.OtherNativeUi),
            (EnPageID.TalentMain, BindingContext.OtherNativeUi), (EnPageID.LearnTalent, BindingContext.OtherNativeUi),
            (EnPageID.LearnLegacyTalent, BindingContext.OtherNativeUi), (EnPageID.Map, BindingContext.OtherNativeUi),
            (EnPageID.SoulSkillCollect, BindingContext.OtherNativeUi), (EnPageID.Farm, BindingContext.OtherNativeUi),
            (EnPageID.EditionAward, BindingContext.OtherNativeUi), (EnPageID.BossReChallengeMain, BindingContext.OtherNativeUi),
            (EnPageID.BossIterationsMain, BindingContext.OtherNativeUi),
        });

        RunCase("S05d", "非交互页面与装备双视图焦点变化", () =>
        {
            foreach (int blocked in new[] { (int)EnPageID.Story, (int)EnPageID.Death, (int)EnPageID.Confirm })
            {
                FreshCore();
                if (blocked == (int)EnPageID.Confirm) { GameState.SetPageOpen(blocked, true); WorldHud(); }
                else Top(blocked);
                BindingContext c = BindingScene.Current();
                Check("blocked." + blocked, "过场/死亡不落在原生菜单白名单，确认另分型", blocked == (int)EnPageID.Confirm ? c == BindingContext.ConfirmPage : c == BindingContext.None);
                Check("blocked-deny." + blocked, "阻挡页不允许主动功能", !BindingScene.Allows("kb.scan.enemy", false, c)
                    && !BindingScene.Allows("kb.speak.itemDesc", false, c));
            }
            FreshCore();
            var main = Top((int)EnPageID.EquipMain); var focusA = main.Focus;
            BindingContext a = BindingScene.Current();
            main.Focus = new FakeButton();
            BindingContext b = BindingScene.Current();
            Check("equip-focus-change", "披挂主槽与更换页同属EquipMain，焦点改变仍当页且许可一致", a == b
                && a == (BindingContext.Inventory | BindingContext.EquipMain) && !ReferenceEquals(focusA, main.Focus));
            Note("equip main focus object changed -> context=" + b + " playerAttr=" + BindingScene.Allows("kb.ui.playerAttr", false, b));
        });
    }

    static void RunDeviceRouteCase()
    {
        RunCase("S06", "导航限定标记与两设备独立；当前设备不改变页面判断", () =>
        {
            FreshCore(); WorldHud(); RouteFollower.IsFollowing = true;
            BindingContext c = BindingScene.Current();
            Check("navbit", "导航中 World|Navigating", c == (BindingContext.World | BindingContext.Navigating));
            Check("nav-route", "导航中路线刷新（导航仍由动作层核对在导航才执行）", BindingScene.Allows("kb.route.repath", false, c)
                && BindingScene.Allows("kb.route.repath", true, c));
            BindingScene.Observe(false); BindingContext k = BindingScene.Current();
            BindingScene.Observe(true); BindingContext p = BindingScene.Current();
            Check("device-neutral", "同一页面不因最近输入设备改为手柄而变型", k == p && p == c);
            RouteFollower.IsFollowing = false;
            Check("nav-clear", "导航结束移除Navigating位", BindingScene.Current() == BindingContext.World);
        });
    }

    static void RunOverlapCases()
    {
        RunCase("O01", "同场景真冲突：世界扫描彼此重叠，与当前打开哪页无关", () =>
        {
            FreshCore();
            Check("kb-same-world", "两个世界扫描键盘重叠", BindingScene.Overlaps("kb.scan.enemy", "kb.scan.building", false));
            Check("pad-same-world", "两个短按扫描手柄重叠", BindingScene.Overlaps("kb.scan.interact", "kb.scan.building", true));
            Check("kb-status-scan", "世界状态播报与扫描键盘可同场景", BindingScene.Overlaps("kb.speak.status", "kb.scan.enemy", false));
            Check("pad-status-scan", "手柄状态短按与扫怪可同场景", BindingScene.Overlaps("kb.speak.status", "kb.scan.interact", true));
            // 打开装备页时仍要报告世界动作互斥：不能拿当前 Allows 当 Overlaps。
            Top((int)EnPageID.EquipMain);
            Check("not-current-dependent", "正在披挂页不使世界动作变互斥为否", BindingScene.Overlaps("kb.scan.enemy", "kb.scan.building", false)
                && BindingScene.Overlaps("kb.scan.enemy", "kb.scan.building", true));
            Symbol("overlap-world", BindingScene.Overlaps("kb.scan.enemy", "kb.scan.building", false));
        });

        RunCase("O02", "真正互斥：世界动作与原生界面动作可同键复用", () =>
        {
            FreshCore();
            Check("scan-desc-kb", "扫描怪物(仅世界)与念物品描述(仅原生界面)键盘互斥", !BindingScene.Overlaps("kb.scan.enemy", "kb.speak.itemDesc", false));
            Check("scan-desc-pad", "同一对动作手柄也互斥", !BindingScene.Overlaps("kb.scan.enemy", "kb.speak.itemDesc", true));
            Check("scan-history", "世界扫描与世界/复查/设置页的历史入口可同时发生→重叠", BindingScene.Overlaps("kb.scan.enemy", "kb.menu.history", false));
            Check("story-desc", "剧情菜单键(世界/剧情菜单)与纯界面详情不重叠", !BindingScene.Overlaps("kb.menu.story", "kb.speak.itemDesc", false));
            Check("attr-desc", "披挂属性菜单(披挂/属性)与全原生界面详情在披挂页可相撞", BindingScene.Overlaps("kb.ui.playerAttr", "kb.speak.itemDesc", false));
            Check("attr-history", "属性菜单与历史入口没有共同页面", !BindingScene.Overlaps("kb.ui.playerAttr", "kb.menu.history", true));
        });

        RunCase("O03", "设备差异与不支持/未知ID", () =>
        {
            FreshCore();
            Check("route-kb-ui", "键盘路线刷新仅世界，与纯界面详情不重叠", !BindingScene.Overlaps("kb.route.repath", "kb.speak.itemDesc", false));
            Check("route-pad-ui", "手柄路线刷新旧路允许原生界面，与详情在界面重叠", BindingScene.Overlaps("kb.route.repath", "kb.speak.itemDesc", true));
            Check("slot-kb-world", "键盘快捷槽仅世界，与扫描重叠", BindingScene.Overlaps("kb.item.left", "kb.scan.enemy", false));
            Check("slot-pad-unsupported", "手柄无快捷槽动作，不存在可占用场景", !BindingScene.Overlaps("kb.item.left", "kb.scan.enemy", true));
            Check("padonly-kb-none", "手柄专属锁定不登记键盘绑定，不占键盘键", !BindingScene.Overlaps("kb.lock.landmark", "kb.scan.enemy", false)
                && BindingScene.Overlaps("kb.lock.landmark", "kb.scan.enemy", true));
            Check("unknown", "任一侧未知ID不重叠", !BindingScene.Overlaps("kb.no.such.action", "kb.scan.enemy", false));
            Check("self", "支持设备自身有可用页面，自重叠为真", BindingScene.Overlaps("kb.scan.enemy", "kb.scan.enemy", false)
                && BindingScene.Overlaps("kb.sound.preview", "kb.sound.preview", true));
        });

        RunCase("O04", "试听与固定键同义分辨：只在提示音可试听态相撞，不跟路标/扫描混名", () =>
        {
            FreshCore();
            Check("preview-settings-kb", "试听与F3设置开关在可试听设置态重叠（键盘）", BindingScene.Overlaps("kb.sound.preview", "kb.menu.settings", false));
            Check("preview-settings-pad", "试听与F3设置开关在可试听设置态重叠（手柄）", BindingScene.Overlaps("kb.sound.preview", "kb.menu.settings", true));
            Check("preview-scan", "试听与扫怪不共享页面", !BindingScene.Overlaps("kb.sound.preview", "kb.scan.enemy", false)
                && !BindingScene.Overlaps("kb.sound.preview", "kb.scan.enemy", true));
            Check("preview-attr", "试听与披挂属性菜单无共同页面", !BindingScene.Overlaps("kb.sound.preview", "kb.ui.playerAttr", false));
            Check("preview-fps", "试听与全页面帧率在提示音子页可相撞", BindingScene.Overlaps("kb.sound.preview", "kb.speak.fps", false)
                && BindingScene.Overlaps("kb.sound.preview", "kb.speak.fps", true));
            Check("waypoint-scan", "世界退格路标与扫描同在世界页可相撞，菜单返回不属该动作", BindingScene.Overlaps("kb.sonar.waypoint", "kb.scan.enemy", false)
                && BindingScene.Overlaps("kb.sonar.waypoint", "kb.scan.enemy", true));
            Check("help-world-disjoint", "页面帮助在纯战斗HUD无事实可查，不与纯世界扫描占同一用键场景", !BindingScene.Overlaps("kb.ui.help", "kb.scan.enemy", false)
                && !BindingScene.Overlaps("kb.ui.help", "kb.scan.enemy", true));
            Check("help-attr-overlap", "帮助在披挂页可查，与披挂属性菜单在披挂页相撞", BindingScene.Overlaps("kb.ui.help", "kb.ui.playerAttr", false)
                && BindingScene.Overlaps("kb.ui.help", "kb.ui.playerAttr", true));
        });

        RunCase("O05", "固定返回/退出保护策略", () =>
        {
            FreshCore(); var scan = ModBindingCore.Actions.Single(a => a.Id == "kb.scan.enemy");
            var esc = BindingScene.ReservedConflict(scan, K("Escape"));
            var back = BindingScene.ReservedConflict(scan, K("BackSpace"));
            var plain = BindingScene.ReservedConflict(scan, K("I"));
            Check("escape", "Esc由固定退出占用，普通动作不得占用", esc != null && esc.Id == BindingScene.ReservedExitId);
            Check("backspace", "退格由界面固定返回占用，普通动作不得占用", back != null && back.Id == BindingScene.ReservedBackId);
            Check("plain", "普通候选键不伪报固定占用", plain == null);
            var sonar = ModBindingCore.Actions.Single(a => a.Id == "kb.sonar.waypoint");
            Check("sonar-backspace", "世界退格专属功能kb.sonar.waypoint不被固定返回误拒", BindingScene.ReservedConflict(sonar, K("BackSpace")) == null);
            Check("escape-mod", "带修饰的Esc仍按同物理键保护", BindingScene.ReservedConflict(scan, K("Escape", ctrl: true))?.Id == BindingScene.ReservedExitId);
            Check("backspace-sonar-mod", "路标功能可配修饰退格也走同一规则", BindingScene.ReservedConflict(sonar, K("BackSpace", shift: true)) == null);
            Note("reserved scan: " + esc?.Name + " / " + back?.Name + "; sonar BackSpace allowed=" + (BindingScene.ReservedConflict(sonar, K("BackSpace")) == null));
        });
    }

    static void Symbol(string kind, bool value) => Note(kind + "=" + (value ? "true" : "false"));

    static void RunLabelCases()
    {
        RunCase("L01", "Label取核心有效值：设备/布局分开，紧凑键名可念", () =>
        {
            FreshCore();
            string? kb = BindingScene.Label("kb.scan.enemy", false);
            string? core = ModBindingCore.GetLabel("kb.scan.enemy", false);
            Check("equals-core", "BindingScene.Label与ModBindingCore.GetLabel逐字一致", kb == core && kb == "I键");
            Eq("short-kb", "键盘短句键名只去展示后缀", "I", BindingKeyText.Short("kb.scan.enemy", false));
            Eq("short-shift", "带修饰的新键完整保留修饰关系", "Shift+U", BindingKeyText.Short("kb.scan.buildingBack", false));
            TypeA = true;
            Eq("status-a", "布局一状态键取核心RB默认", "RB键，单次短按", BindingScene.Label("kb.speak.status", true));
            TypeA = false;
            Eq("status-b", "布局二状态键取核心X默认", "X键，单次短按", BindingScene.Label("kb.speak.status", true));
            Check("device-apart", "切换手柄布局不改键盘标签", BindingScene.Label("kb.speak.status", false) == "H键");
            Eq("short-pad", "手柄短名称不把方向内部名念出来", "十字键右", BindingKeyText.Short("kb.scan.interact", true));
            Check("unbound-null", "默认未绑定的帮助两设备返回null", BindingScene.Label("kb.ui.help", false) == null
                && BindingScene.Label("kb.ui.help", true) == null && BindingKeyText.Short("kb.ui.help", false) == null);
            Check("unknown-null", "未知动作null", BindingScene.Label("kb.no.such", false) == null);
            Note($"scan kb='{kb}' short='{BindingKeyText.Short("kb.scan.enemy", false)}' statusA='{core}' statusB='{BindingScene.Label("kb.speak.status", true)}'");
        });

        RunCase("L02", "键盘改绑生效/失败读旧值/清空不读旧键/恢复默认", () =>
        {
            FreshCore(); ModBindingCore.ClaimForDispatch("kb.scan.enemy", BindingDevice.Keyboard);
            string padBefore = BindingScene.Label("kb.scan.enemy", true) ?? "";
            var set = ModBindingCore.SetKeyboardBinding("kb.scan.enemy", K("G"));
            Check("rebind-ok", "合法空闲G保存成功", set.Ok, set.Code.ToString());
            Check("rebind-label", "提醒层即时读G键，旧KeyTable的I键仍在也不采用", BindingScene.Label("kb.scan.enemy", false) == "G键"
                && BindingKeyText.Short("kb.scan.enemy", false) == "G" && KeyTable.Get("kb.scan.enemy")?.Label == "I键");
            Note("keyboard rebind → " + BindingScene.Label("kb.scan.enemy", false));
            Store.FailNext = true;
            var failed = ModBindingCore.SetKeyboardBinding("kb.scan.enemy", K("K"));
            Check("save-fail", "写盘失败报告SaveFailed", failed.Code == BindingResultCode.SaveFailed && !failed.Ok);
            Eq("save-fail-old", "保存失败仍读旧有效值G", "G键", BindingScene.Label("kb.scan.enemy", false));
            Check("save-fail-other", "保存失败不改该动作另一设备", BindingScene.Label("kb.scan.enemy", true) == padBefore);
            var set2 = ModBindingCore.SetKeyboardBinding("kb.scan.enemy", K("K"));
            Check("retry", "重试成功读K", set2.Ok && BindingScene.Label("kb.scan.enemy", false) == "K键");
            var clear = ModBindingCore.ClearKeyboardBinding("kb.scan.enemy");
            Check("clear-ok", "清空成功", clear.Ok);
            Check("clear-null", "清空后Label/Short均null，不重新念KeyTable里还留的I键", BindingScene.Label("kb.scan.enemy", false) == null
                && BindingKeyText.Short("kb.scan.enemy", false) == null && KeyTable.Get("kb.scan.enemy")?.Label == "I键");
            Check("clear-pad-untouched", "清空键盘不动手柄默认", BindingScene.Label("kb.scan.enemy", true) == padBefore);
            var restore = ModBindingCore.RestoreKeyboardDefaults();
            Check("restore", "恢复键盘默认读回I，未改的手柄仍原样", restore.Ok && BindingScene.Label("kb.scan.enemy", false) == "I键"
                && BindingScene.Label("kb.scan.enemy", true) == padBefore);
        });

        RunCase("L03", "手柄标签独立：改绑/清空/恢复绝不串键盘名", () =>
        {
            FreshCore(); ModBindingCore.ClaimForDispatch("kb.scan.enemy", BindingDevice.Gamepad);
            string? kbBefore = BindingScene.Label("kb.scan.enemy", false);
            var set = ModBindingCore.SetGamepadBinding("kb.scan.enemy", P("Y"));
            Check("pad-rebind", "手柄扫怪改到Y单按成功", set.Ok, set.Code.ToString());
            Check("pad-label", "手柄念Y，不把键盘I串进来", BindingScene.Label("kb.scan.enemy", true) == "Y键，单次短按"
                && BindingKeyText.Short("kb.scan.enemy", true) == "Y" && BindingScene.Label("kb.scan.enemy", false) == kbBefore && kbBefore == "I键");
            Note("gamepad rebind → label='" + BindingScene.Label("kb.scan.enemy", true) + "' short='" + BindingKeyText.Short("kb.scan.enemy", true) + "'");
            var hold = ModBindingCore.SetGamepadBinding("kb.scan.enemy", P("RB", BindingGesture.Hold));
            Check("pad-hold", "改长按手势标签保留手势且短句不丢长按", hold.Ok && BindingScene.Label("kb.scan.enemy", true) == "RB键，长按500毫秒"
                && BindingKeyText.Short("kb.scan.enemy", true) == "RB，长按500毫秒");
            var clear = ModBindingCore.ClearGamepadBinding("kb.scan.enemy");
            Check("pad-clear", "清空手柄Label null，键盘默认I不受影响", clear.Ok && BindingScene.Label("kb.scan.enemy", true) == null
                && BindingScene.Label("kb.scan.enemy", false) == "I键");
            var restore = ModBindingCore.RestoreGamepadDefaults();
            Check("pad-restore", "只恢复手柄回十字键下短按，键盘仍未动", restore.Ok
                && BindingScene.Label("kb.scan.enemy", true) == "十字键下，单次短按" && BindingScene.Label("kb.scan.enemy", false) == "I键");
        });

        RunCase("L04", "两条补查动作：试听V/LT可分别改绑、清空和恢复（测试内存模拟）", () =>
        {
            FreshCore();
            Check("preview-defaults", "试听模拟注册后的默认V与LT", BindingScene.Label("kb.sound.preview", false) == "V键"
                && BindingScene.Label("kb.sound.preview", true) == "LT扳机，单次短按"
                && BindingKeyText.Short("kb.sound.preview", false) == "V" && BindingKeyText.Short("kb.sound.preview", true) == "LT");
            var kb = ModBindingCore.SetKeyboardBinding("kb.sound.preview", K("F9"));
            var pad = ModBindingCore.SetGamepadBinding("kb.sound.preview", P("Y"));
            Check("preview-rebind", "试听键盘F9/手柄Y分别保存", kb.Ok && pad.Ok, kb.Message + " / " + pad.Message);
            Check("preview-new-label", "帮助/提醒查询同一份新绑定", BindingScene.Label("kb.sound.preview", false) == "F9键"
                && BindingScene.Label("kb.sound.preview", true) == "Y键，单次短按"
                && BindingKeyText.Short("kb.sound.preview", false) == "F9" && BindingKeyText.Short("kb.sound.preview", true) == "Y");
            Note("sound hint after rebind → " + BindingPrompts.SoundPreviewEnterHint());
            Check("preview-hint-rebind", "业务首次提示念F9与Y，不再念V/LT", BindingPrompts.SoundPreviewEnterHint().Contains("按 F9 或手柄 Y 试听", StringComparison.Ordinal)
                && !BindingPrompts.SoundPreviewEnterHint().Contains(" V ", StringComparison.Ordinal)
                && !BindingPrompts.SoundPreviewEnterHint().Contains(" LT ", StringComparison.Ordinal));
            Check("preview-clear-kb", "只清试听键盘：手柄Y保留", ModBindingCore.ClearKeyboardBinding("kb.sound.preview").Ok
                && BindingScene.Label("kb.sound.preview", false) == null && BindingScene.Label("kb.sound.preview", true) == "Y键，单次短按");
            Check("preview-hint-kb-clear", "句子里不念清掉的F9/V，只念手柄Y", BindingPrompts.SoundPreviewEnterHint().Contains("按手柄 Y 试听", StringComparison.Ordinal)
                && !BindingPrompts.SoundPreviewEnterHint().Contains("F9", StringComparison.Ordinal) && !BindingPrompts.SoundPreviewEnterHint().Contains("V", StringComparison.Ordinal));
            Check("preview-clear-pad", "再清手柄：两路均null", ModBindingCore.ClearGamepadBinding("kb.sound.preview").Ok
                && BindingScene.Label("kb.sound.preview", true) == null);
            Check("preview-hint-none", "两路清空只说明未绑定，不念旧V/LT", BindingPrompts.SoundPreviewEnterHint().Contains("试听键未绑定", StringComparison.Ordinal)
                && !BindingPrompts.SoundPreviewEnterHint().Contains("LT", StringComparison.Ordinal) && !BindingPrompts.SoundPreviewEnterHint().Contains("F9", StringComparison.Ordinal));
            Check("preview-restore", "分别恢复默认回V/LT", ModBindingCore.RestoreKeyboardDefaults().Ok && ModBindingCore.RestoreGamepadDefaults().Ok
                && BindingScene.Label("kb.sound.preview", false) == "V键" && BindingScene.Label("kb.sound.preview", true) == "LT扳机，单次短按");
        });

        RunCase("L05", "路标声呐键盘退格世界键：改绑后用途说明随新键，菜单返回不受影响", () =>
        {
            FreshCore();
            Check("sonar-defaults", "模拟迁入键盘后默认退格与LT", BindingScene.Label("kb.sonar.waypoint", false) == "退格键"
                && BindingKeyText.Short("kb.sonar.waypoint", false) == "退格" && BindingScene.Label("kb.sonar.waypoint", true) == "LT扳机，单次短按");
            ModBindingCore.ClaimForDispatch("kb.sonar.waypoint", BindingDevice.Gamepad);
            var kb = ModBindingCore.SetKeyboardBinding("kb.sonar.waypoint", K("F6"));
            var pad = ModBindingCore.SetGamepadBinding("kb.sonar.waypoint", P("RT"));
            Check("sonar-rebind", "路标世界键键盘F6/手柄RT保存", kb.Ok && pad.Ok, kb.Message + " / " + pad.Message);
            string d1 = BindingPrompts.MarkerDescription();
            Check("marker-new", "用途说明现查F6/RT，不再念退格/LT", d1.Contains("战斗中主界面可用F6或短按手柄RT临时启停。", StringComparison.Ordinal)
                && !d1.Contains("退格", StringComparison.Ordinal) && !d1.Contains("LT", StringComparison.Ordinal));
            Note("marker description after rebind → " + d1);
            Check("sonar-clear-kb", "清键盘F6后只保留手柄RT", ModBindingCore.ClearKeyboardBinding("kb.sonar.waypoint").Ok
                && BindingPrompts.MarkerDescription().Contains("可用短按手柄RT临时启停。", StringComparison.Ordinal)
                && !BindingPrompts.MarkerDescription().Contains("F6", StringComparison.Ordinal) && !BindingPrompts.MarkerDescription().Contains("退格", StringComparison.Ordinal));
            Check("sonar-clear-pad", "再清RT后只说明未绑定", ModBindingCore.ClearGamepadBinding("kb.sonar.waypoint").Ok
                && BindingPrompts.MarkerDescription().Contains("暂未绑定临时启停键。", StringComparison.Ordinal)
                && !BindingPrompts.MarkerDescription().Contains("RT", StringComparison.Ordinal) && !BindingPrompts.MarkerDescription().Contains("退格", StringComparison.Ordinal));
        });
    }

    static void RunPromptCases()
    {
        RunCase("P01", "默认业务提醒逐字保持：扫怪/扫描/设置/无锁/导出/试听/路标", () =>
        {
            FreshCore();
            Eq("lock-kb", "默认键盘锁怪缺扫描提示", "先按 I 扫一个怪", BindingPrompts.LockWithoutScan(false));
            Eq("lock-pad", "默认手柄锁怪不冒用I", "请先短按选择目标", BindingPrompts.LockWithoutScan(true));
            Eq("scan-any", "默认三扫描键按U、I、O顺序", "先按 U、I、O 扫一个目标", BindingPrompts.ScanAnyTarget());
            Eq("building", "默认缺建筑扫描提示", "先按 U 扫一个建筑", BindingPrompts.MissingBuildingTarget());
            Eq("interact", "默认缺交互物扫描提示", "先按 O 扫一个可交互物", BindingPrompts.MissingInteractTarget());
            Eq("settings", "默认设置关闭复查提醒", "复查记录开着，先按 F3 关掉复查再开设置菜单", BindingPrompts.SettingsWhileReviewOpen());
            Eq("no-lock", "默认传送无锁提示用核心Label", "没有锁定的目标，先按回车键锁定", BindingPrompts.NoLockForTeleport());
            Eq("export", "默认口述导出说明", "开启，注意：日志可能透露剧情进度，只保存在本机。按 F8键或在设置菜单选择“导出口述测试记录”，仅在本机打包成 ZIP 保存到桌面。",
                BindingPrompts.ExportEnablePrompt("导出口述测试记录"));
            Eq("sound", "默认试听首提示逐字保持V与LT", "，按 V 或手柄 LT 试听，在音量项按回车或手柄 A 听用途说明。", BindingPrompts.SoundPreviewEnterHint());
            Eq("marker", "默认路标说明同时念退格与LT并能区分菜单返回",
                "把刚扫到的目标挂上路标声呐后，按目标方位和随距离变化的节拍持续提示，并按距离改变响度。战斗中主界面可用退格或短按手柄LT临时启停。关闭总开关会停止这一路并清除临时开关和锚点，不改变扫描提示音或其他声道。",
                BindingPrompts.MarkerDescription());
            Note("defaults spoken: " + string.Join(" || ", new[]
            {
                BindingPrompts.LockWithoutScan(false), BindingPrompts.LockWithoutScan(true), BindingPrompts.ScanAnyTarget(),
                BindingPrompts.MissingBuildingTarget(), BindingPrompts.MissingInteractTarget(),
                BindingPrompts.SettingsWhileReviewOpen(), BindingPrompts.NoLockForTeleport(),
                BindingPrompts.ExportEnablePrompt("导出口述测试记录"), BindingPrompts.SoundPreviewEnterHint(),
                BindingPrompts.MarkerDescription(),
            }));
        });

        RunCase("P02", "三个扫描键分别改绑/清空，扫怪/建筑/交互提醒只念仍在用的新键", () =>
        {
            FreshCore();
            foreach (string id in new[] { "kb.scan.building", "kb.scan.enemy", "kb.scan.interact" })
                ModBindingCore.ClaimForDispatch(id, BindingDevice.Keyboard);
            Check("set", "三扫描分别G/K/L", ModBindingCore.SetKeyboardBinding("kb.scan.building", K("G")).Ok
                && ModBindingCore.SetKeyboardBinding("kb.scan.enemy", K("K")).Ok
                && ModBindingCore.SetKeyboardBinding("kb.scan.interact", K("L")).Ok);
            Eq("any-new", "三键全改后三扫描提醒按新键", "先按 G、K、L 扫一个目标", BindingPrompts.ScanAnyTarget());
            Eq("lock-new", "扫怪键改K后锁怪提示K", "先按 K 扫一个怪", BindingPrompts.LockWithoutScan(false));
            Eq("building-new", "建筑扫描改G后锁建筑提示G", "先按 G 扫一个建筑", BindingPrompts.MissingBuildingTarget());
            Eq("interact-new", "交互扫描改L后锁交互提示L", "先按 L 扫一个可交互物", BindingPrompts.MissingInteractTarget());
            Note("scan prompts: " + string.Join(" || ", BindingPrompts.ScanAnyTarget(), BindingPrompts.LockWithoutScan(false),
                BindingPrompts.MissingBuildingTarget(), BindingPrompts.MissingInteractTarget()));
            ModBindingCore.ClearKeyboardBinding("kb.scan.building");
            Eq("clear-building", "清建筑G后提醒不含G", "先按 K、L 扫一个目标", BindingPrompts.ScanAnyTarget());
            Eq("clear-building-hint", "缺建筑只告诉做什么，不念旧U/G", "先扫一个建筑", BindingPrompts.MissingBuildingTarget());
            ModBindingCore.ClearKeyboardBinding("kb.scan.enemy");
            Eq("clear-enemy-lock", "清扫怪后锁怪不念I/K", "先扫描一个怪", BindingPrompts.LockWithoutScan(false));
            Eq("clear-enemy-any", "清扫怪后只列剩余L", "先按 L 扫一个目标", BindingPrompts.ScanAnyTarget());
            ModBindingCore.ClearKeyboardBinding("kb.scan.interact");
            Eq("clear-all-any", "全清三扫描只说先扫描一个目标", "先扫描一个目标", BindingPrompts.ScanAnyTarget());
            Eq("clear-interact", "清交互只说先扫一个可交互物", "先扫一个可交互物", BindingPrompts.MissingInteractTarget());
            Check("no-stale", "清空后的三句没有旧U/I/O或刚G/K/L", new[] { BindingPrompts.ScanAnyTarget(), BindingPrompts.LockWithoutScan(false), BindingPrompts.MissingInteractTarget() }
                .All(s => !s.Contains(" I ", StringComparison.Ordinal) && !s.Contains(" U ", StringComparison.Ordinal) && !s.Contains(" O ", StringComparison.Ordinal) && !s.Contains("G", StringComparison.Ordinal) && !s.Contains("K", StringComparison.Ordinal) && !s.Contains("L", StringComparison.Ordinal)));
        });

        RunCase("P03", "F3提醒/传送缺锁提醒随绑定改清恢复，不污染固定确认提示", () =>
        {
            FreshCore();
            ModBindingCore.ClaimForDispatch("kb.menu.settings", BindingDevice.Keyboard);
            ModBindingCore.ClaimForDispatch("kb.world.lock", BindingDevice.Keyboard);
            Check("settings-set", "F3菜单改F7", ModBindingCore.SetKeyboardBinding("kb.menu.settings", K("F7")).Ok);
            Eq("settings-new", "复查开着提醒念F7", "复查记录开着，先按 F7 关掉复查再开设置菜单", BindingPrompts.SettingsWhileReviewOpen());
            ModBindingCore.ClearKeyboardBinding("kb.menu.settings");
            Eq("settings-clear", "F3清空后只请先关复查，不念旧F3", "复查记录开着，请先关闭复查再开设置菜单", BindingPrompts.SettingsWhileReviewOpen());
            Check("settings-restore", "恢复回F3", ModBindingCore.RestoreKeyboardDefaults().Ok
                && BindingPrompts.SettingsWhileReviewOpen().Contains("先按 F3 ", StringComparison.Ordinal));
            Check("worldlock-set", "世界锁定改F", ModBindingCore.SetKeyboardBinding("kb.world.lock", K("F")).Ok);
            Eq("nolock-new", "传送缺锁提醒念F键", "没有锁定的目标，先按F键锁定", BindingPrompts.NoLockForTeleport());
            ModBindingCore.ClearKeyboardBinding("kb.world.lock");
            Eq("nolock-clear", "清空后只说先锁定一个目标，不念回车/F", "没有锁定的目标，请先锁定一个目标", BindingPrompts.NoLockForTeleport());
            Check("fixed-confirm", "这些提醒不改固定菜单确认/返回规则，传送询问文案不归提醒层", BindingPrompts.NoLockForTeleport().Contains("先锁定", StringComparison.Ordinal));
            Note("settings/teleport: " + BindingPrompts.SettingsWhileReviewOpen() + " || " + BindingPrompts.NoLockForTeleport());
        });

        RunCase("P04", "口述导出说明读新键、清空不念F8旧值、恢复默认再读回", () =>
        {
            FreshCore();
            ModBindingCore.ClaimForDispatch("kb.menu.descriptionExport", BindingDevice.Keyboard);
            Check("set-export", "导出口述键改F10", ModBindingCore.SetKeyboardBinding("kb.menu.descriptionExport", K("F10")).Ok);
            string p1 = BindingPrompts.ExportEnablePrompt("导出口述测试记录");
            Check("export-new", "开启提醒读F10且不念旧F8", p1.Contains("按 F10键或", StringComparison.Ordinal)
                && !p1.Contains("F8", StringComparison.Ordinal), p1);
            ModBindingCore.ClearKeyboardBinding("kb.menu.descriptionExport");
            string p2 = BindingPrompts.ExportEnablePrompt("导出口述测试记录");
            Check("export-clear", "清空后只保留设置菜单入口，不念F10/F8", !p2.Contains("F10", StringComparison.Ordinal) && !p2.Contains("F8", StringComparison.Ordinal)
                && p2.Contains("在设置菜单选择“导出口述测试记录”", StringComparison.Ordinal));
            Check("export-restore", "恢复默认F8", ModBindingCore.RestoreKeyboardDefaults().Ok
                && BindingPrompts.ExportEnablePrompt("导出口述测试记录").Contains("按 F8键或", StringComparison.Ordinal));
            Note("export prompts: " + p1 + " || " + p2);
        });
    }

    static PageHelpSnapshot HelpSnapshot() => new PageHelpSnapshot
    {
        Eligible = true, Context = "equip-test",
        Keyboard = new[]
        {
            new PageHelpOffer { Id = "op.scan", Kind = PageHelpKeyKind.ModAction, Key = "kb.scan.enemy", Action = "扫描怪物", Priority = 10 },
            new PageHelpOffer { Id = "op.attr", Kind = PageHelpKeyKind.ModAction, Key = "kb.ui.playerAttr", Action = "属性菜单", Priority = 20 },
        },
        Gamepad = new[]
        {
            new PageHelpOffer { Id = "op.scan", Kind = PageHelpKeyKind.ModAction, Key = "kb.scan.enemy", Action = "扫描怪物", Priority = 10 },
            new PageHelpOffer { Id = "op.attr", Kind = PageHelpKeyKind.ModAction, Key = "kb.ui.playerAttr", Action = "属性菜单", Priority = 20 },
        },
    };

    static void OpenHelpSource()
    {
        PageHelpAction.Start(HelpSnapshot);
        PageHelpAction.ModKeyLabel = (id, pad) => BindingScene.Label(id, pad);
    }

    static void RunHelpCases()
    {
        RunCase("H01", "帮助只读首条；MOD行按最新绑定分设备取键，不念旧表", () =>
        {
            FreshCore();
            ModBindingCore.ClaimForDispatch("kb.scan.enemy", BindingDevice.Keyboard);
            ModBindingCore.ClaimForDispatch("kb.scan.enemy", BindingDevice.Gamepad);
            Check("rebind-both", "帮助背景中扫怪改键盘G/手柄Y", ModBindingCore.SetKeyboardBinding("kb.scan.enemy", K("G")).Ok
                && ModBindingCore.SetGamepadBinding("kb.scan.enemy", P("Y")).Ok);
            OpenHelpSource();
            A11yTolk.Reset();
            bool opened = PageHelpAction.TryOpen(false);
            Check("first-only", "首次打开只念一条，不是整页", opened && A11yTolk.Calls.Count == 1 && A11yTolk.Calls[0] == "G 扫描怪物", Calls());
            Check("not-old", "帮助首条不含旧I键", !Calls().Contains("I ", StringComparison.Ordinal));
            Note("open keyboard → " + Calls());
            A11yTolk.Reset();
            PageHelpAction.Handle("Down", false, false, false);
            Check("one-row-step", "下翻一次只念第二条", A11yTolk.Calls.Count == 1 && A11yTolk.Calls[0] == "L 属性菜单", Calls());
            Note("Down → " + Calls());
            A11yTolk.Reset();
            PageHelpAction.Handle("Right", false, false, false);
            Check("switch-pad", "右切到手柄视图按当前手柄绑定Y，不抄G/键盘名", A11yTolk.Calls.Count == 1
                && A11yTolk.Calls[0].StartsWith("手柄，Y键，单次短按 扫描怪物", StringComparison.Ordinal), Calls());
            Note("Right → " + Calls());
            PageHelpAction.Close();
        });

        RunCase("H02", "帮助实时刷新：清空旧绑定行消失，不念已清空旧键", () =>
        {
            FreshCore();
            ModBindingCore.ClaimForDispatch("kb.scan.enemy", BindingDevice.Keyboard);
            ModBindingCore.SetKeyboardBinding("kb.scan.enemy", K("G"));
            OpenHelpSource(); PageHelpAction.TryOpen(false);
            ModBindingCore.ClearKeyboardBinding("kb.scan.enemy");
            A11yTolk.Reset();
            PageHelpAction.Handle("Home", false, false, false);
            Check("cleared-refresh", "清空后同页刷新首条跳过被清空动作，直接念下一条L", A11yTolk.Calls.Count == 1
                && A11yTolk.Calls[0] == "L 属性菜单" && !A11yTolk.Calls[0].Contains("G", StringComparison.Ordinal)
                && !A11yTolk.Calls[0].Contains("I ", StringComparison.Ordinal), Calls());
            Note("Home after clear → " + Calls());
            PageHelpAction.Close();
        });

        RunCase("H03", "帮助内主动选择的设备不被最新输入或翻页键覆盖", () =>
        {
            FreshCore();
            ModBindingCore.ClaimForDispatch("kb.scan.enemy", BindingDevice.Keyboard);
            ModBindingCore.ClaimForDispatch("kb.scan.enemy", BindingDevice.Gamepad);
            ModBindingCore.SetKeyboardBinding("kb.scan.enemy", K("G"));
            ModBindingCore.SetGamepadBinding("kb.scan.enemy", P("Y"));
            OpenHelpSource(); PageHelpAction.TryOpen(false); // 主动以键盘打开
            BindingScene.Observe(true); // 最近一次原始设备变成手柄
            A11yTolk.Reset();
            PageHelpAction.Handle("Down", false, false, false);
            Check("selected-not-overwritten", "在帮助内按的是下翻键，所选键盘视图不被当前手柄状态覆盖", A11yTolk.Calls.Count == 1
                && A11yTolk.Calls[0] == "L 属性菜单", Calls());
            A11yTolk.Reset(); PageHelpAction.Handle("Right", false, false, false);
            Check("manual-switch", "主动右切才改到手柄视图", A11yTolk.Calls.Count == 1 && A11yTolk.Calls[0].StartsWith("手柄，Y键，单次短按", StringComparison.Ordinal));
            BindingScene.Observe(false);
            A11yTolk.Reset(); PageHelpAction.Handle("Home", false, false, false);
            Check("manual-view-sticks", "最新输入变回键盘后，帮助内主动选的手柄视图仍保持", A11yTolk.Calls.Count == 1
                && A11yTolk.Calls[0].StartsWith("Y键，单次短按", StringComparison.Ordinal), Calls());
            PageHelpAction.Close();
            BindingScene.Observe(false);
            A11yTolk.Reset(); PageHelpAction.TryOpen(true);
            Check("open-by-gamepad", "以手柄打开读手柄首条，不串键盘G", A11yTolk.Calls.Count == 1
                && A11yTolk.Calls[0].StartsWith("Y键，单次短按 扫描怪物", StringComparison.Ordinal), Calls());
            PageHelpAction.Close();
        });

        RunCase("H04", "固定菜单返回不随世界退格/设置等可改键变化", () =>
        {
            FreshCore();
            ModBindingCore.ClaimForDispatch("kb.sonar.waypoint", BindingDevice.Gamepad);
            ModBindingCore.ClaimForDispatch("kb.menu.settings", BindingDevice.Keyboard);
            ModBindingCore.ClaimForDispatch("kb.menu.story", BindingDevice.Keyboard);
            Check("rebind", "世界路标退格F6、设置F7、剧情菜单F9", ModBindingCore.SetKeyboardBinding("kb.sonar.waypoint", K("F6")).Ok
                && ModBindingCore.SetKeyboardBinding("kb.menu.settings", K("F7")).Ok
                && ModBindingCore.SetKeyboardBinding("kb.menu.story", K("F9")).Ok);
            var settings = PageHelpFixed.Build(PageHelpOverlay.Settings, false, true);
            var review = PageHelpFixed.Build(PageHelpOverlay.Review, false, false);
            var story = PageHelpFixed.Build(PageHelpOverlay.StorySelect, false, false);
            var confirm = PageHelpFixed.Build(PageHelpOverlay.StoryTeleportConfirm, false, false);
            Check("settings-backspace-literal", "F3设置的退格返回仍是固定字面量，不是F6", settings.Any(x => x.Kind == PageHelpKeyKind.Literal && x.Key == "退格" && x.Action == "返回上一级")
                && !settings.Any(x => x.Key == "F6" && x.Action == "返回上一级"));
            Check("settings-open-key-dynamic", "设置开关提示本身随绑定F7", settings.Any(x => x.Kind == PageHelpKeyKind.ModAction && x.Key == "kb.menu.settings" && x.Action == "关闭设置菜单")
                && BindingScene.Label("kb.menu.settings", false) == "F7键");
            Check("review-backspace-fixed", "复查里退格关闭仍是固定退格，不是F6", review.Any(x => x.Kind == PageHelpKeyKind.Literal && x.Key == "退格" && x.Action == "关闭复查" && x.Key != "F6"));
            Check("story-backspace-fixed", "剧情选择退格返回仍固定，退出键才随绑定F9", story.Any(x => x.Kind == PageHelpKeyKind.Literal && x.Key == "退格" && x.Action == "返回上一级")
                && story.Any(x => x.Kind == PageHelpKeyKind.ModAction && x.Key == "kb.menu.story" && x.Action == "退出剧情菜单")
                && !story.Any(x => x.Key == "F6" || x.Key == "F9" && x.Action == "返回上一级"));
            Check("confirm-backspace-fixed", "传送确认的退格取消仍是固定退格", confirm.Any(x => x.Kind == PageHelpKeyKind.Literal && x.Key == "退格" && x.Action == "取消传送"));
            // 同一组字面量用真实帮助输出读一次，确保最终念出的也是固定退格。
            OpenHelpSource();
            PageHelpAction.Start(() => new PageHelpSnapshot
            {
                Eligible = true, Context = "fixed-settings", Keyboard = settings, Gamepad = PageHelpFixed.Build(PageHelpOverlay.Settings, true, true),
            });
            PageHelpAction.ModKeyLabel = (id, pad) => BindingScene.Label(id, pad);
            PageHelpAction.TryOpen(false);
            var lines = new List<string>();
            for (int i = 0; i < settings.Length; i++) { A11yTolk.Reset(); PageHelpAction.Handle(i == 0 ? "Home" : "Down", false, false, false); if (A11yTolk.Calls.Count > 0) lines.Add(A11yTolk.Calls[0]); }
            Check("spoken-fixed-backspace", "真实逐条朗读里固定返回仍说退格，不出现F6/F9", lines.Any(x => x == "退格 返回上一级") && lines.Any(x => x == "退格 关闭设置菜单" || x.Contains("返回上一级", StringComparison.Ordinal))
                && !lines.Any(x => x.Contains("F6", StringComparison.Ordinal)));
            PageHelpAction.Close();
            Note("fixed menu lines: " + string.Join(" | ", lines));
        });
    }

    static void RunMatrixCoverage()
    {
        RunCase("M01", "《本批动作分工.tsv》54行全部有设备/页面规则，拒绝态不泄漏", () =>
        {
            FreshCore();
            string[] rows = File.ReadAllLines(SchedulePath, Encoding.UTF8).Where(x => x.Length > 0).ToArray();
            var ids = rows.Skip(1).Select(x => x.Split('\t')[0]).ToArray();
            Eq("rows", "分工表54行", 54, ids.Length);
            var probes = new[]
            {
                BindingContext.World, BindingContext.Inventory | BindingContext.EquipMain,
                BindingContext.Inventory | BindingContext.BagMain, BindingContext.Inventory | BindingContext.Shop,
                BindingContext.Inventory | BindingContext.Craft, BindingContext.Inventory | BindingContext.Shenhou,
                BindingContext.Inventory | BindingContext.Collection, BindingContext.Inventory | BindingContext.Settlement,
                BindingContext.Inventory | BindingContext.NativeSettings, BindingContext.Inventory | BindingContext.OtherNativeUi,
                BindingContext.ModSettings | BindingContext.SoundPreviewReady, BindingContext.Review,
                BindingContext.Help, BindingContext.PlayerAttrMenu, BindingContext.StoryMenu,
            };
            int kbRows = 0, padRows = 0;
            foreach (string id in ids)
            {
                bool kb = probes.Any(c => BindingScene.Allows(id, false, c));
                bool pad = probes.Any(c => BindingScene.Allows(id, true, c));
                Check("row." + id, "分工动作已进入场景矩阵 " + id, kb || pad, $"kb={kb} pad={pad}");
                if (kb) { kbRows++; Check("self-kb." + id, "键盘自重叠成立 " + id, BindingScene.Overlaps(id, id, false)); }
                if (pad) { padRows++; Check("self-pad." + id, "手柄自重叠成立 " + id, BindingScene.Overlaps(id, id, true)); }
                Check("none-kb." + id, "None页永远拒绝键盘 " + id, !BindingScene.Allows(id, false, BindingContext.None));
                Check("none-pad." + id, "None页永远拒绝手柄 " + id, !BindingScene.Allows(id, true, BindingContext.None));
            }
            Eq("kb-supported", "可键盘动作覆盖计数（含四槽）", 44, kbRows);
            Eq("pad-supported", "可手柄动作覆盖计数（含帮助/补查/默认空的持续键）", 50, padRows);
            Check("invalid-deny", "设备不支持项不得假许可", !BindingScene.Allows("kb.item.left", true, BindingContext.World)
                && !BindingScene.Allows("kb.lock.landmark", false, BindingContext.World));
            Note($"matrix rows=54 keyboardSupported={kbRows} gamepadSupported={padRows}");
        });
    }

#if BINDING_CONTEXT_WIRED
    static void RunWiredCases()
    {
        RunCase("W01", "完整接线核心：同页占用/互斥复用/固定返回保护都走真实FindConflict", () =>
        {
            FreshCore();
            ModBindingCore.ClaimForDispatch("kb.scan.enemy", BindingDevice.Keyboard);
            ModBindingCore.ClaimForDispatch("kb.scan.building", BindingDevice.Keyboard);
            ModBindingCore.ClaimForDispatch("kb.ui.playerAttr", BindingDevice.Keyboard);
            var same = ModBindingCore.SetKeyboardBinding("kb.scan.building", K("I"));
            Check("same-page-conflict", "把扫建筑绑到扫怪默认I：同世界页冲突并念占用项", same.Code == BindingResultCode.Conflict
                && same.ConflictActionId == "kb.scan.enemy" && same.ConflictActionName == "扫描怪物", same.Message);
            Eq("same-keeps-old", "冲突保留扫建筑原U", "U键", BindingScene.Label("kb.scan.building", false));
            var reuse = ModBindingCore.SetKeyboardBinding("kb.scan.building", K("N"));
            Check("exclusive-reuse", "扫建筑(仅世界)与念物品描述(N，仅原生界面)真互斥可共用N", reuse.Ok, reuse.Message);
            Eq("reuse-label", "共用后扫建筑读N", "N键", BindingScene.Label("kb.scan.building", false));
            var esc = ModBindingCore.SetKeyboardBinding("kb.scan.enemy", K("Escape"));
            Check("reserved-escape", "Esc固定退出不可占用", esc.Code == BindingResultCode.Conflict && esc.ConflictActionId == BindingScene.ReservedExitId, esc.Message);
            var back = ModBindingCore.SetKeyboardBinding("kb.scan.enemy", K("BackSpace"));
            Check("reserved-backspace", "普通动作不可占用退格固定返回/路标专属", back.Code == BindingResultCode.Conflict && back.ConflictActionId == BindingScene.ReservedBackId, back.Message);
            var sonar = ModBindingCore.SetKeyboardBinding("kb.sonar.waypoint", K("BackSpace"));
            Check("sonar-owns-backspace", "kb.sonar.waypoint仍可拥有世界退格", sonar.Ok, sonar.Message);
            var attr = ModBindingCore.SetKeyboardBinding("kb.ui.playerAttr", K("I"));
            Check("attr-vs-scan-disjoint", "披挂属性(披挂/属性页)与世界扫怪不共享页面可共用I", attr.Ok, attr.Message);
            var pad = ModBindingCore.SetGamepadBinding("kb.ui.help", P("L3"));
            Check("gamepad-conflict", "手柄帮助绑L3短按与披挂属性默认L3同页冲突", pad.Code == BindingResultCode.Conflict
                && pad.ConflictActionId == "kb.ui.playerAttr", pad.Message);
            var padOk = ModBindingCore.SetGamepadBinding("kb.ui.help", P("B"));
            Check("gamepad-free-reuse", "手柄帮助可绑空闲B单按，不误判所有动作冲突", padOk.Ok, padOk.Message);
            Note("core conflicts: same=" + same.Message + " || reuse=" + reuse.Message + " || fixed=" + esc.Message + " / " + back.Message);
        });

        RunCase("W02", "完整接线运行时：真实DispatchKeyboard/OnGamepadButton按当前页拦截与放行", () =>
        {
            FreshCore(); WorldHud();
            ModBindingCore.ClaimForDispatch("kb.scan.enemy", BindingDevice.Keyboard);
            ModBindingCore.ClaimForDispatch("kb.ui.playerAttr", BindingDevice.Keyboard);
            ModBindingCore.ClaimForDispatch("kb.scan.enemy", BindingDevice.Gamepad);
            int scanKb = 0, attrKb = 0, scanPad = 0;
            ModBindingCore.SetHandler("kb.scan.enemy", pad => { if (pad) scanPad++; else scanKb++; return true; });
            ModBindingCore.SetHandler("kb.ui.playerAttr", pad => { if (!pad) attrKb++; return true; });
            BindingContext world = BindingScene.Current();
            bool w1 = ModBindingCore.DispatchKeyboard("I", false, false, false, world);
            Check("kb-world", "世界按I：Allowed→真实分发一次", w1 && scanKb == 1);
            BindingContext equip = BindingContext.Inventory | BindingContext.EquipMain;
            Top((int)EnPageID.EquipMain); equip = BindingScene.Current();
            bool w2 = ModBindingCore.DispatchKeyboard("I", false, false, false, equip);
            Check("kb-not-cross-page", "披挂页按同I：世界扫描不跨页补发", !w2 && scanKb == 1);
            bool a1 = ModBindingCore.DispatchKeyboard("L", false, false, false, equip);
            Top((int)EnPageID.BagMain); BindingContext bag = BindingScene.Current();
            bool a2 = ModBindingCore.DispatchKeyboard("L", false, false, false, bag);
            Check("kb-allow-equip-only", "属性菜单L只在披挂页分发，在行囊页拒绝", a1 && attrKb == 1 && !a2 && attrKb == 1);
            ModBindingCore.ResetPadEdges();
            WorldHud(); BindingContext world2 = BindingScene.Current();
            bool pDown = ModBindingCore.OnGamepadButton("Down", true, 100, world2);
            bool pUp = ModBindingCore.OnGamepadButton("Down", false, 200, world2);
            Check("pad-world", "世界手柄短按下：松开设有效短按回调一次", !pDown && pUp && scanPad == 1);
            Top((int)EnPageID.EquipMain); BindingContext eq2 = BindingScene.Current(); ModBindingCore.ResetPadEdges();
            ModBindingCore.OnGamepadButton("Down", true, 300, eq2);
            bool pUi = ModBindingCore.OnGamepadButton("Down", false, 400, eq2);
            Check("pad-not-cross-page", "披挂页同手柄短按被Allows拦住，回调不增加", !pUi && scanPad == 1);
            Note($"dispatch kbWorld={w1} kbEquip={w2} attrEquip={a1} attrBag={a2} padWorld={pUp} padEquip={pUi}; calls scanKb={scanKb} attrKb={attrKb} scanPad={scanPad}");
        });

        RunCase("W03", "完整接线BindingInput：真实键盘入口替换Context、更新设备、帮助回调取核心新键", () =>
        {
            FreshCore(); WorldHud();
            ModBindingCore.ClaimForDispatch("kb.scan.enemy", BindingDevice.Keyboard);
            ModBindingCore.ClaimForDispatch("kb.menu.settings", BindingDevice.Keyboard);
            ModBindingCore.ClaimForDispatch("kb.ui.help", BindingDevice.Keyboard);
            int hits = 0, legacyHits = 0;
            ModBindingCore.SetHandler("kb.scan.enemy", pad => { hits++; return true; });
            ModBindingCore.SetHandler("kb.menu.settings", pad => { legacyHits++; return true; });
            Check("bind", "绑定扫怪G、设置F7、帮助F5", ModBindingCore.SetKeyboardBinding("kb.scan.enemy", K("G")).Ok
                && ModBindingCore.SetKeyboardBinding("kb.menu.settings", K("F7")).Ok
                && ModBindingCore.SetKeyboardBinding("kb.ui.help", K("F5")).Ok);
            PageHelpAction.Start(HelpSnapshot); // BindingInput.Start会接上真实 ModKeyLabel=BindingScene.Label
            BindingInput.Start();
            try
            {
                BGW_EnhancedInputMgrV2.CurrentType = EGSInputType.Gamepad;
                BindingScene.ResetDevice();
                bool k = BindingInput.KeyDown(new FKey("G"), false, false, false);
                BindingInput.KeyUp(new FKey("G"));
                Check("kb-entry", "真实BindingInput.KeyDown经Current→Dispatch→回调一次", k && hits == 1);
                Eq("observe-kb", "真实键盘入口更新最近输入为键盘", BindingDevice.Keyboard, BindingScene.InputDevice);
                Top((int)EnPageID.EquipMain);
                bool kUi = BindingInput.KeyDown(new FKey("G"), false, false, false);
                BindingInput.KeyUp(new FKey("G"));
                Check("context-precise", "真实BindingInput.Context在披挂页拒绝世界扫描（旧粗Context会误放）", !kUi && hits == 1);
                // 纯战斗HUD没有可查询页面：帮助从真实披挂页进入，才应消费并读首条。
                Top((int)EnPageID.EquipMain); BindingScene.ResetDevice(); A11yTolk.Reset();
                bool h = BindingInput.KeyDown(new FKey("F5"), false, false, false);
                Check("help-dynamic-entry", "披挂页真实入口按帮助当前F5打开，首条取核心新G而非旧I", h && PageHelpAction.IsOpen
                    && A11yTolk.Calls.Count == 1 && A11yTolk.Calls[0] == "G 扫描怪物", Calls());
                BindingInput.KeyUp(new FKey("F5"));
                BindingInput.KeyDown(new FKey("Down"), false, false, false); BindingInput.KeyUp(new FKey("Down"));
                Check("help-one-row-entry", "帮助内下翻经入参消费且只念下一条", A11yTolk.Calls.Count == 2 && A11yTolk.Calls[1] == "L 属性菜单", Calls());
                PageHelpAction.Handle("Escape", false, false, false);
                BindingInput.Reset();
                // 这行的Context来自真实BindingScene：披挂页旧设置键F7不应作为世界动作执行。
                hits = 0; legacyHits = 0;
                WorldHud(); BindingInput.KeyDown(new FKey("F7"), false, false, false); BindingInput.KeyUp(new FKey("F7"));
                Check("settings-world", "世界按新F7经核心回调一次", legacyHits == 1);
                Top((int)EnPageID.BagMain); legacyHits = 0;
                BindingInput.KeyDown(new FKey("F7"), false, false, false); BindingInput.KeyUp(new FKey("F7"));
                Check("settings-cross-page", "行囊页F7不再作为设置快捷动作", legacyHits == 0);
                Note("BindingInput entry events: G world hit=" + (k ? 1 : 0) + ", G equip blocked=" + !kUi + ", F5 help → " + string.Join(" | ", A11yTolk.Calls));
            }
            finally { BindingInput.Stop(); }
        });
    }
#endif
}
