using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using UnrealEngine.InputCore;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.BM.UI;

namespace WkAccess.PageHelpCheck;

internal static class Program
{
    sealed class World
    {
        internal PageHelpSnapshot Current = PageHelpSnapshot.Unavailable;
        internal bool Throw;
    }

    static readonly World W = new();
    static readonly Dictionary<(string, bool), string?> ModKeys = new();
    static readonly List<string> Lines = new(), Failed = new();
    static readonly List<object> TraceEvents = new();
    static int Checks, Failures, Underlying, ProviderReads, Acquires, Releases, LastIndex;
    static string OutPath = "";
    static List<string> Speech => A11yTolk.Calls;

    static FKey K(string name) => new(name);
    static PageHelpOffer L(string key, string action, int priority = 10, string? id = null, bool available = true)
        => new() { Id = id ?? key + ":" + action, Kind = PageHelpKeyKind.Literal, Key = key, Action = action, Priority = priority, Available = available };
    static PageHelpOffer M(string id, string action, int priority = 10, bool available = true)
        => new() { Id = id, Kind = PageHelpKeyKind.ModAction, Key = id, Action = action, Priority = priority, Available = available };

    static PageHelpSnapshot Snap(PageHelpOffer[]? kb = null, PageHelpOffer[]? pad = null, string context = "EquipItem:list",
        bool eligible = true, bool isolate = false, object? owner = null, object? focus = null)
        => new()
        {
            Eligible = eligible, NeedsIsolation = isolate, Context = context,
            Owner = owner ?? new object(), Focus = focus ?? new object(),
            Keyboard = kb ?? Array.Empty<PageHelpOffer>(), Gamepad = pad ?? Array.Empty<PageHelpOffer>(),
        };

    static void Set(PageHelpSnapshot s) => W.Current = s;
    static int Reads() => ProviderReads;

    static void Fresh()
    {
        ModKeys.Clear(); A11yTolk.Reset(); FailureLog.Reset();
        W.Throw = false;
        Underlying = 0; ProviderReads = 0; Acquires = 0; Releases = 0; LastIndex = -1;
        PageHelpAction.Start(() => { ProviderReads++; if (W.Throw) throw new InvalidOperationException("world facts failure"); return W.Current; });
        PageHelpAction.ModKeyLabel = (id, pad) =>
        {
            LastIndex = pad ? 1 : 0;
            return ModKeys.TryGetValue((id, pad), out string? key) ? key : null;
        };
        PageHelpInput.Start();
    }

    /// <summary>Same entry as the eventual student-5 handler: resolve action → invoke TryOpen → consume when true.</summary>
    static bool PressHelpKey(string physical, bool gamepad = false)
    {
        FreshUnused();
        string? wanted = ModKeys.TryGetValue((PageHelpAction.ActionId, gamepad), out string? label) ? label : null;
        return wanted == physical && PageHelpAction.TryOpen(gamepad) || false;
    }
    static void FreshUnused() { }

    /// <summary>Keyboard entry after a binding handler chose to call TryOpen; release goes through actual adapter.</summary>
    static bool HelpDown(string physical, bool gamepad = false)
    {
        bool consumed = PageHelpAction.TryOpen(gamepad);
        if (!consumed) { Underlying++; return false; }
        return true;
    }

    /// <summary>Actual public keyboard event path: adapter first; false falls through to the unchanged action layer.</summary>
    static bool KeyDown(string name, bool shift = false, bool ctrl = false, bool alt = false)
    {
        if (PageHelpInput.TryHandleKeyDown(K(name), shift, ctrl, alt)) return true;
        Underlying++;
        return false;
    }
    static void KeyUp(string name)
    {
        if (PageHelpInput.TryHandleKeyUp(K(name))) return;
    }
    static bool PadDown(string name)
    {
        if (PageHelpInput.TryHandlePadDown(K(name))) return true;
        Underlying++;
        return false;
    }
    static void PadUp(string name)
    {
        if (PageHelpInput.TryHandlePadUp(K(name))) return;
    }

    static void Check(string id, string what, bool ok)
    {
        Checks++;
        if (!ok) Failed.Add(id + " " + what);
        string line = (ok ? "PASS " : "FAIL ") + id + " | " + what;
        Lines.Add(line);
        Console.WriteLine(line);
    }

    static bool One(string expected, int before = 0)
    {
        bool ok = Speech.Count == before + 1 && Speech[^1] == expected;
        if (!ok) Lines.Add("  EXPECT=" + expected + " ACTUAL=" + string.Join(" | ", Speech.Skip(before)) + " counts=" + before + "/" + Speech.Count + " all=" + string.Join(" | ", Speech));
        return ok;
    }

    static PageHelpOffer[] EquipKb => new[]
    {
        L("R", "卸下", 20), L("E", "更换", 10), L("Tab", "切换分类", 30), L("F", "查看详情", 40, "native:detail"),
    };
    static PageHelpOffer[] EquipPad => new[]
    {
        L("A", "确认更换", 10), L("Y", "查看详情", 20), L("B", "返回", 30),
    };

    static bool IsSingleRowFormat(string s)
        => !s.Contains('\n') && !s.Contains('\r') && !s.Contains('；') && s.Length <= 42 && s.Split(' ').Length >= 2;

    static void Run()
    {
        // A. Explicit query and one-row browsing.
        Fresh(); Set(Snap(EquipKb, EquipPad)); int p0 = Reads(); int s0 = Speech.Count;
        bool opened = PageHelpAction.TryOpen(false);
        Check("H01-open-first-only", "首次查询只读当前最有用的一条 E 更换", opened && PageHelpAction.IsOpen && One("E 更换", s0) && Underlying == 0 && Reads() == p0 + 1);
        Check("H02-one-short-row", "首条是一行按键加动作，无整页/教程/序号", Speech.Count == 1 && IsSingleRowFormat(Speech[0]));
        Check("H03-no-eager-query", "打开前 ProviderReads=0 且无朗读；未查询零插话", p0 == 0 && s0 == 0);
        int before = Speech.Count; KeyDown("Down");
        Check("H04-next-one", "翻一次只说下一条 R 卸下", One("R 卸下", before) && Underlying == 0);
        before = Speech.Count; KeyDown("Down"); Check("H05-next-two", "再翻一次只说 Tab 切换分类", One("Tab 切换分类", before));
        before = Speech.Count; KeyDown("Down"); Check("H06-next-detail", "再翻一次只说 F 查看详情", One("F 查看详情", before));
        before = Speech.Count; KeyDown("Down"); Check("H07-tail-silent", "末条再向下不绕回、不出声", Speech.Count == before && PageHelpAction.IsOpen && Underlying == 0);
        before = Speech.Count; KeyDown("Up"); Check("H08-prev", "向上回到上一条", One("Tab 切换分类", before));
        before = Speech.Count; KeyDown("Home"); Check("H09-home", "Home 只读第一条", One("E 更换", before));
        before = Speech.Count; KeyDown("Up"); Check("H10-head-silent", "首条向上不绕回、不出声", Speech.Count == before && PageHelpAction.IsOpen);
        before = Speech.Count; KeyDown("End"); Check("H11-end", "End 只读末条", One("F 查看详情", before));
        int readsBefore = Reads(); _ = PageHelpAction.IsOpen;
        Check("H12-isopen-no-read-no-speech", "IsOpen 只读状态，无扫描、无播报", Reads() == readsBefore && Speech.Count == before + 1);
        before = Speech.Count; KeyDown("Escape");
        Check("H13-escape-closes-silent", "Esc 退出且不额外念教程，原状态复位", !PageHelpAction.IsOpen && Speech.Count == before && Underlying == 0);
        KeyUp("Escape"); Check("H14-release-consumed", "关闭键迟到的松开也被消费", Underlying == 0);
        int closedReads = Reads();
        Check("H15-no-query-after-close", "退出后不查、不播；退出校验后不再读取", closedReads == readsBefore + 1 && Speech.Count == before && Underlying == 0);
        KeyDown("Down"); Check("H16-next-input-resumes-underlying", "退出后的下一次按键回到原分发", Underlying == 1 && Speech.Count == before);
        Check("H15b-no-read-after-close", "退出后下一次普通输入回到原分发且不触发帮助读取", Reads() == closedReads);
        Fresh(); Set(Snap(EquipKb)); PageHelpAction.TryOpen(false); before = Speech.Count; KeyDown("BackSpace");
        Check("H17-backspace-closes", "退格退出帮助，不加播报", !PageHelpAction.IsOpen && Speech.Count == before && Underlying == 0);
        Fresh(); Set(Snap(EquipKb)); PageHelpAction.TryOpen(false); before = Speech.Count; KeyDown("E"); KeyDown("F1"); KeyDown("Enter");
        Check("H18-other-keys-swallowed", "帮助内非导航键被吞，不执行 E/F1/回车，不插话", Speech.Count == before && Underlying == 0 && PageHelpAction.IsOpen);
        before = Speech.Count; KeyDown("Down", shift: true); KeyDown("Right", ctrl: true);
        Check("H19-modified-keys-ignored", "帮助内带修饰键只吞下，不翻不切不执行", Speech.Count == before && PageHelpAction.IsOpen && Underlying == 0);
        Fresh(); Set(Snap(EquipKb)); PageHelpAction.TryOpen(false); before = Speech.Count; KeyDown("garbage-key");
        Check("H20-unknown-key-consumed", "帮助内未知键也返回已消费，不误触底层", Speech.Count == before && Underlying == 0);
        PageHelpAction.Close(); before = Speech.Count; Check("H21-close-idempotent-silent", "Close 静默且重复关闭无副作用", !PageHelpAction.IsOpen && Speech.Count == before && PageHelpAction.TryOpen(false) && One("E 更换", before));

        // B. Selection, dedupe, unavailable and no-data.
        Fresh(); Set(Snap(new[] { L("R", "卸下", 30), L("E", "更换", 10), L("Tab", "切换分类", 20) })); PageHelpAction.TryOpen(false);
        Check("H30-priority", "事实顺序打乱时按当前焦点优先级取第一条", One("E 更换"));
        Fresh(); Set(Snap(new[] { L("H", "隐藏项", 1, available: false), L("E", "更换", 10), L("D", "不可用", 15, available: false), L("R", "卸下", 20) }));
        PageHelpAction.TryOpen(false); before = Speech.Count;
        Check("H31-unavailable-hidden", "不可用/隐藏候选不会成为首条或翻阅项", One("E 更换") && Underlying == 0);
        KeyDown("Down"); Check("H32-unavailable-skipped", "翻到下一条直接跳过不可用候选", One("R 卸下", before));
        before = Speech.Count; KeyDown("Down"); Check("H33-only-available-tail", "可用项结束即末条", Speech.Count == before && PageHelpAction.IsOpen);
        Fresh(); Set(Snap(new[] { L("E", "更换", 10, "op:equip"), L("E", "更换", 11, "op:equip"), L("R", "卸下", 20, "op:remove") })); PageHelpAction.TryOpen(false); before = Speech.Count;
        KeyDown("Down");
        Check("H34-dedupe-op", "相同操作 ID 多提示去重且不推空序号", One("R 卸下", before));
        Fresh(); Set(Snap(new[] { L("E", "更换", 10, "op:one"), L("E", "更换", 20, "op:two") })); PageHelpAction.TryOpen(false); before = Speech.Count; KeyDown("Down");
        Check("H35-dedupe-line", "同键同文案的两个候选只读一次", Speech.Count == before && PageHelpAction.IsOpen);
        Fresh(); Set(Snap(Array.Empty<PageHelpOffer>())); before = Speech.Count; bool emptyOpened = PageHelpAction.TryOpen(false);
        Check("H36-empty-reliable-fallback", "页面可靠但没有可用提示时只说一句暂无可用操作", emptyOpened && One("暂无可用操作", before) && PageHelpAction.IsOpen && Underlying == 0);
        before = Speech.Count; KeyDown("Down"); KeyDown("Right");
        Check("H37-empty-view-switch", "空表翻阅无杂音；切设备仅说 Keyboard/手柄与暂无", Speech.Count == before + 1 && Speech[^1] == "手柄，暂无可用操作" && Underlying == 0);
        Fresh(); Set(Snap(eligible: false)); before = Speech.Count; bool rejected = PageHelpAction.TryOpen(false);
        Check("H38-ineligible-not-opened", "世界/非界面不消费帮助动作，不打开不播", !rejected && !PageHelpAction.IsOpen && Speech.Count == before && Reads() == 1);
        Fresh(); Set(Snap(new[] { L("E", "  更换。 ", 10), L("R", "\r\n卸下\r\n", 20) })); PageHelpAction.TryOpen(false);
        Check("H39-clean-whitespace", "空白和行尾标点清理为短句，不含换行", One("E 更换") && Speech.All(IsSingleRowFormat));

        // C. Same page/focus, modal, reuse and stale reply.
        Fresh(); var owner = new object(); var focus = new object();
        Set(Snap(EquipKb, EquipPad, owner: owner, focus: focus)); PageHelpAction.TryOpen(false); before = Speech.Count;
        Set(Snap(new[] { L("R", "卸下", 10) }, owner: owner, focus: focus, context: "EquipItem:list"));
        KeyDown("Home");
        Check("H50-availability-refresh", "同一焦点可用性变化后现场刷新，不读旧表", One("R 卸下", before));
        Set(Snap(new[] { L("R", "卸下", 10), L("F", "查看详情", 20) }, owner: owner, focus: focus));
        before = Speech.Count; KeyDown("Home"); Check("H51-live-list-updates", "同一焦点新增项随下一次翻阅可见", One("R 卸下", before));
        Set(Snap(new[] { L("R", "卸下", 10), L("Tab", "切换分类", 20) }, owner: owner, focus: focus));
        before = Speech.Count; KeyDown("Down"); Check("H52-same-widget-text-changes", "同控件文字变化也即时反映", One("Tab 切换分类", before));
        Set(Snap(EquipKb, owner: owner, focus: new object(), context: "EquipItem:list"));
        before = Speech.Count; KeyDown("Down"); KeyUp("Down");
        Check("H53-focus-loss-exits", "焦点失效消费这次按键并退出，不朗读旧表", !PageHelpAction.IsOpen && Speech.Count == before && Underlying == 0);
        KeyDown("Down"); Check("H54-after-focus-loss-underlying-resumes", "失效退出后的下一次输入正常回到底层", Underlying == 1 && Speech.Count == before);
        Fresh(); owner = new object(); focus = new object(); Set(Snap(EquipKb, owner: owner, focus: focus)); PageHelpAction.TryOpen(false); before = Speech.Count;
        Set(Snap(EquipKb, owner: owner, focus: new object(), context: "Confirm:overlay"));
        KeyDown("Up"); KeyUp("Up");
        Check("H55-modal-or-page-change-exits", "弹窗/切页导致 Scope 变化时退出，不串旧表不触发底层", !PageHelpAction.IsOpen && Speech.Count == before && Underlying == 0);
        Fresh(); owner = new object(); Set(Snap(EquipKb, owner: owner)); PageHelpAction.TryOpen(false); before = Speech.Count;
        Set(Snap(new[] { L("E", "更换", 10) }, owner: new object())); KeyDown("Escape"); KeyUp("Escape");
        Check("H56-page-instance-replaced", "同类型页面复用/重建不沿用旧表，退出且吞掉当次键", !PageHelpAction.IsOpen && Speech.Count == before && Underlying == 0);
        Fresh(); Set(Snap(EquipKb)); PageHelpAction.TryOpen(false); before = Speech.Count;
        PageHelpAction.Close(); KeyDown("Down"); KeyUp("Down");
        Check("H57-close-then-input-not-stale", "公开 Close 后不响应旧浏览键，下一次输入回原分发", Underlying == 1 && Speech.Count == before && !PageHelpAction.IsOpen);
        Fresh(); Set(Snap(EquipKb)); PageHelpAction.TryOpen(false); before = Speech.Count;
        W.Throw = true; KeyDown("Down"); KeyUp("Down");
        Check("H58-provider-failure-open", "打开中事实源异常则静默退出且不执行底层", !PageHelpAction.IsOpen && Speech.Count == before && Underlying == 0 && FailureLog.Reported.Any(x => x.StartsWith("facts:")));
        Fresh(); PageHelpAction.Start(() => throw new InvalidOperationException("boom")); before = Speech.Count; bool failOpen = PageHelpAction.TryOpen(false);
        Check("H59-provider-failure-initial", "首次事实源异常不打开、不念、不消费", !failOpen && !PageHelpAction.IsOpen && Speech.Count == before && FailureLog.Reported.Any(x => x.StartsWith("facts:")));
        Fresh(); Set(null!); before = Speech.Count; bool nullOpen = PageHelpAction.TryOpen(false);
        Check("H60-provider-null", "事实源返回 null 按不可用处理，无异常外泄", !nullOpen && !PageHelpAction.IsOpen && Speech.Count == before);

        // D. Live MOD binding query: unbound, change, clear, independent views.
        Fresh(); ModKeys[("kb.ui.help", false)] = "F9键";
        PageHelpAction.ModKeyLabel = (id, pad) => ModKeys.TryGetValue((id, pad), out string? key) ? key : null;
        Set(Snap(new[] { L("E", "更换", 20), M("kb.ui.help", "打开帮助", 10) }));
        PageHelpAction.TryOpen(false);
        Check("H70-mod-label-live", "MOD 动作通过注入查询取当前键，去掉展示后缀仍是一行", One("F9 打开帮助"));
        before = Speech.Count; KeyDown("Down"); Check("H71-mod-plus-native-order", "MOD 键与游戏键都从当前绑定来且各占一行", One("E 更换", before));
        Fresh(); ModKeys[("kb.ui.help", false)] = "F9"; ModKeys[("kb.ui.help", true)] = "Y键";
        Set(Snap(EquipKb, EquipPad)); PageHelpAction.TryOpen(false); before = Speech.Count; KeyDown("Right");
        Check("H72-switch-keyboard-to-pad", "键盘转手柄只播设备与当前一项，键来自手柄视图", One("手柄，A 确认更换", before));
        before = Speech.Count; PadDown("Gamepad_DPad_Down"); PadUp("Gamepad_DPad_Down");
        Check("H73-pad-down", "手柄十字键下翻一条且不串键盘键", One("Y 查看详情", before) && Underlying == 0);
        before = Speech.Count; PadDown("Gamepad_DPad_Up"); PadUp("Gamepad_DPad_Up");
        Check("H74-pad-up", "手柄十字键上回一条", One("A 确认更换", before));
        before = Speech.Count; PadDown("Gamepad_FaceButton_Bottom"); PadUp("Gamepad_FaceButton_Bottom");
        Check("H75-pad-other-consumed", "帮助内 A 被吞下，不确认底层条目", Speech.Count == before && Underlying == 0 && PageHelpAction.IsOpen);
        before = Speech.Count; PadDown("Gamepad_DPad_Left");
        Check("H76-switch-pad-to-keyboard", "手柄切回键盘只说设备与当前一项", One("键盘，E 更换", before));
        KeyUp("Gamepad_DPad_Left"); Check("H77-cross-device-release-consumed", "设备切换键松开被吞，不转成底层动作", Underlying == 0);
        Fresh(); ModKeys[("op:a", false)] = "F9"; ModKeys[("op:a", true)] = "Y";
        Set(Snap(new[] { M("op:a", "操作甲", 10) }, new[] { M("op:a", "手柄甲", 10) }));
        PageHelpAction.TryOpen(false); before = Speech.Count; KeyDown("Right"); int switchIndex = LastIndex;
        Check("H78-keyboard-switch-uses-pad-lookup", "键盘切换到手柄时 MOD 键按手柄查询", One("手柄，Y 手柄甲", before) && switchIndex == 1);
        Fresh(); ModKeys[("op:a", false)] = "F9"; ModKeys[("op:b", false)] = "F8"; ModKeys[("op:a", true)] = "Y";
        Set(Snap(new[] { M("op:a", "操作甲", 10), M("op:b", "操作乙", 20) }, new[] { M("op:a", "手柄甲", 10) }));
        PageHelpAction.TryOpen(false); Check("H80-initial-mod-key", "首次查询模块键 F9", One("F9 操作甲"));
        ModKeys[("op:a", false)] = "F7"; before = Speech.Count; KeyDown("Down"); KeyDown("Up");
        Check("H81-rebind-live", "打开期间学生5返回新键 F7，不念旧 F9", Speech.Count == before + 2 && Speech[^2] == "F8 操作乙" && Speech[^1] == "F7 操作甲");
        ModKeys[("op:a", false)] = null; before = Speech.Count; KeyDown("Up");
        Check("H82-clear-live", "绑定清空后旧键行立即消失，不念旧 F9 也不拿占位当键", Speech.Count == before && PageHelpAction.IsOpen);
        PageHelpAction.Close(); before = Speech.Count; PageHelpAction.TryOpen(false);
        Check("H83-reopen-skips-cleared", "清空后重新查询直接跳到此版本唯一有效项", One("F8 操作乙", before));
        ModKeys.Remove(("op:b", false)); before = Speech.Count; KeyDown("End");
        Check("H84-all-cleared", "全清空后不念上一个键", Speech.Count == before && PageHelpAction.IsOpen); PageHelpAction.Close();
        ModKeys.Clear(); Set(Snap(EquipKb, EquipPad)); before = Speech.Count; PageHelpAction.TryOpen(false);
        Check("H85-no-mod-binding", "学生5无有效绑定时只剩原生行，不造默认键", One("E 更换", before));
        Fresh(); ModKeys[("op:a", false)] = "F9"; Set(Snap(new[] { M("op:a", "操作甲", 0) }));
        PageHelpAction.ModKeyLabel = (id, pad) => "未绑定"; PageHelpAction.TryOpen(false);
        Check("H86-placeholder-not-a-key", "未绑定占位不被当成可播键", One("暂无可用操作"));
        Fresh(); Set(Snap(new[] { M("op:a", "操作甲", 0), M("op:b", "操作乙", 20) }));
        PageHelpAction.ModKeyLabel = (id, pad) => id == "op:a" ? throw new InvalidOperationException("lookup") : "F8"; PageHelpAction.TryOpen(false); before = Speech.Count; KeyDown("Down");
        Check("H87-lookup-exception-isolated", "单条绑定查询抛错只跳过该条，不影响帮助与其他条", One("F8 操作乙") && Speech.Count == before && FailureLog.Reported.Any(x => x.StartsWith("mod-key:")));
        Fresh(); Set(Snap(EquipKb, EquipPad)); PageHelpAction.TryOpen(false); before = Speech.Count; KeyDown("Right");
        Check("H88-pure-native-switch", "纯原生行切到游戏手柄视图取 A 而非键盘 E", One("手柄，A 确认更换", before));

        // E. Late releases and no underlying execution.
        Fresh(); ModKeys[("kb.ui.help", false)] = "F9"; Set(Snap(EquipKb, EquipPad));
        string? helpLabel = PageHelpAction.ModKeyLabel!(PageHelpAction.ActionId, false);
        bool consumedOpen = false;
        if (!PageHelpInput.TryHandleKeyDown(K("F9"), false, false, false))
        {
            if (helpLabel == "F9") consumedOpen = PageHelpAction.TryOpen(false);
            else Underlying++;
        }
        int sOpen = Speech.Count; KeyUp("F9");
        Check("H100-open-and-release", "由当前 F9 绑定打开：只播第一条；打开键松开不落回底层", consumedOpen && One("E 更换") && Underlying == 0 && sOpen == 1);
        int u = Underlying; before = Speech.Count;
        foreach (string key in new[] { "Down", "Down", "Down", "Down", "Up", "Home", "End", "Right", "Right", "Left", "Left", "F1", "E", "Enter", "Tab" })
        { KeyDown(key); KeyUp(key); }
        Check("H101-browsing-never-executes", "整轮浏览/翻页/切换/忽略 F1 E Enter Tab 均零底层执行", Underlying == u && PageHelpAction.IsOpen && Speech.Count == before + 10);
        int pending = Underlying; KeyDown("Escape"); KeyUp("Escape");
        Check("H102-close-release-late", "帮助内 Esc 关闭后松开仍被消费", !PageHelpAction.IsOpen && Underlying == pending);
        KeyDown("Enter"); Check("H103-normal-after-close", "关闭后的下一键恢复底层，不残留锁", Underlying == pending + 1);
        Fresh(); Set(Snap(EquipKb, EquipPad)); PageHelpAction.TryOpen(false);
        int u2 = Underlying; KeyDown("Down"); PageHelpAction.Close(); KeyUp("Down");
        Check("H104-api-close-release", "外部 Close 后，先前按下键的松开不误执行", Underlying == u2 && !PageHelpInput.HasHeld);
        PageHelpInput.Start(); Check("H105-input-start-clears-held", "重复初始化/清账后不留迟到 held", !PageHelpInput.HasHeld);
        Fresh(); Set(Snap(EquipKb, EquipPad)); PageHelpAction.TryOpen(true);
        int u3 = Underlying; PadDown("Gamepad_DPad_Down"); PadUp("Gamepad_DPad_Down"); PadDown("Gamepad_DPad_Down"); PadUp("Gamepad_DPad_Down");
        Check("H106-pad-browse-zero-underlying", "手柄翻阅不触发原生焦点/A/B 动作", Underlying == u3 && PageHelpAction.IsOpen);
        PadDown("Gamepad_DPad_Down"); // at tail, consumed
        PadDown("Gamepad_FaceButton_Right"); bool closedOnDown = !PageHelpAction.IsOpen; PadUp("Gamepad_FaceButton_Right");
        Check("H107-pad-b-close-release", "手柄 B 静默关闭，末条越界与关闭松开均不透传", closedOnDown && Underlying == u3);
        PadDown("Gamepad_DPad_Down"); Check("H108-pad-after-close-normal", "关闭后下一次手柄输入回归底层", Underlying == u3 + 1);
        Fresh(); ModKeys[("kb.ui.help", true)] = "Y"; Set(Snap(EquipKb, EquipPad)); bool gpOpened = PageHelpAction.TryOpen(true); PadUp("Gamepad_FaceButton_Top");
        Check("H109-gamepad-open-release", "手柄绑定打开后的迟到松开也消费，不触发 Y 详情", gpOpened && One("A 确认更换") && Underlying == 0);
        Fresh(); Set(Snap(EquipKb, EquipPad)); PageHelpAction.TryOpen(false); PageHelpAction.Close(); PadUp("Gamepad_DPad_Up");
        Check("H110-stray-release-not-consumed", "不曾由帮助按下的无关松开不改原处理", Underlying == 0);

        // F. Actual fixed MOD-layer catalog from our own input code.
        // AD659-06：手柄试听也走当前绑定查询；本专项注入新查询所需默认值，旧断言（LT 试听）原样保留。
        Fresh(); ModKeys[("kb.sound.preview", false)] = "V"; ModKeys[("kb.sound.preview", true)] = "LT"; ModKeys[("kb.menu.settings", false)] = "F3"; ModKeys[("kb.menu.confirm", false)] = "E"; ModKeys[("kb.menu.story", false)] = "F2"; ModKeys[("kb.ui.playerAttr", false)] = "L";
        var settingKb = PageHelpFixed.Build(PageHelpOverlay.Settings, false, true);
        Set(Snap(settingKb, PageHelpFixed.Build(PageHelpOverlay.Settings, true, true)));
        PageHelpAction.TryOpen(false); Check("H120-settings-preview-first", "F3 提示音行：首条是当前 V 试听当前提示音", One("V 试听当前提示音"));
        before = Speech.Count; KeyDown("Down"); Check("H121-settings-enter-not-e", "F3 菜单确认是回车，不照搬原生 E", One("回车 确认或查看说明", before));
        before = Speech.Count; KeyDown("Right"); Check("H122-settings-gamepad-preview", "F3 手柄视图当前一项是 LT 试听，对应现有 LT", One("手柄，LT 试听当前提示音", before));
        Check("H123-settings-actual-keys", "F3 表只由真实固定键/动态 MOD 键组成", settingKb.Any(x => x.Key == "退格" && x.Action == "返回上一级") && settingKb.Any(x => x.Key == "Esc" && x.Action == "关闭设置菜单") && !settingKb.Any(x => x.Key == "E"));
        Fresh(); ModKeys[("kb.menu.settings", false)] = "F3"; Set(Snap(PageHelpFixed.Build(PageHelpOverlay.Settings, false, false), PageHelpFixed.Build(PageHelpOverlay.Settings, true, false)));
        PageHelpAction.TryOpen(false); before = Speech.Count;
        Check("H124-no-preview-off-sound-row", "不在可试听项时帮助不宣传 V/LT 试听，首条为回车确认", One("回车 确认或查看说明") && PageHelpFixed.Build(PageHelpOverlay.Settings, false, false).All(x => x.Action != "试听当前提示音") && PageHelpFixed.Build(PageHelpOverlay.Settings, true, false).All(x => x.Action != "试听当前提示音"));
        Fresh(); Set(Snap(PageHelpFixed.Build(PageHelpOverlay.Review, false, false), PageHelpFixed.Build(PageHelpOverlay.Review, true, false)));
        PageHelpAction.TryOpen(false); Check("H125-review-first", "复查键盘首条是上一条，不把已打开的历史替换", One("↑ 上一条"));
        before = Speech.Count; for (int n = 0; n < 5; n++) KeyDown("Down");
        Check("H126-review-latest", "复查表按条翻阅能看到 End 最新一条，不把浏览键误作原操作", Speech.Count == before + 5 && Speech[^1] == "End 最新一条");
        before = Speech.Count; KeyDown("Right"); KeyDown("Down");
        Check("H127-review-pad-empty", "复查没有手柄操作时如实空表，不造手柄键", One("手柄，暂无可用操作", before) && Speech.Count == before + 1);
        before = Speech.Count; KeyDown("Left"); Check("H128-review-switch-back", "复查切回键盘显示当前第一条", One("键盘，↑ 上一条", before));
        Fresh(); ModKeys[("kb.menu.confirm", false)] = "E"; ModKeys[("kb.menu.story", false)] = "F2"; Set(Snap(PageHelpFixed.Build(PageHelpOverlay.StorySelect, false, false), PageHelpFixed.Build(PageHelpOverlay.StorySelect, true, false))); PageHelpAction.TryOpen(false);
        Check("H129-story-first", "F2 线路菜单首条是上一条", One("↑ 上一项"));
        before = Speech.Count; KeyDown("Down"); Check("H130-story-down", "F2 下一条", One("↓ 下一项", before));
        before = Speech.Count; KeyDown("Down"); Check("H131-story-teleport", "F2 帮助列出右键传送询问，逐条向下可听", One("→ 传送询问", before));
        before = Speech.Count; KeyDown("Down");
        Check("H132-story-confirm-dynamic", "F2 菜单确认取 kb.menu.confirm 当前 E，不捏造 Enter", One("E 确认", before));
        before = Speech.Count; KeyDown("Down"); Check("H132b-story-back", "F2 菜单退格返回逐条可听", One("退格 返回上一级", before));
        before = Speech.Count; KeyDown("Down"); Check("H133-story-exit-dynamic", "F2 退出取 kb.menu.story 当前 F2", One("F2 退出剧情菜单", before));
        Fresh(); ModKeys[("kb.menu.confirm", false)] = "G"; Set(Snap(PageHelpFixed.Build(PageHelpOverlay.StoryTeleportConfirm, false, false), PageHelpFixed.Build(PageHelpOverlay.StoryTeleportConfirm, true, false)));
        PageHelpAction.TryOpen(false); before = Speech.Count;
        Check("H134-story-confirm-rebound", "剧情菜单确认键改到 G 后帮助即报 G，非固定 E", One("← 选取消") && PageHelpFixed.Build(PageHelpOverlay.StoryTeleportConfirm, false, false).Any(x => x.Kind == PageHelpKeyKind.ModAction));
        before = Speech.Count; KeyDown("Down"); KeyDown("Down");
        Check("H135-story-confirm-new-binding", "改绑后的 E 不再列出，绑定查询返回的新 G 成为当前确认键", Speech.Count == before + 2 && Speech[^1] == "G 确认传送" && Speech.Skip(before).All(x => !x.StartsWith("E ", StringComparison.Ordinal)));
        Fresh(); ModKeys[("kb.ui.playerAttr", false)] = "L"; Set(Snap(PageHelpFixed.Build(PageHelpOverlay.PlayerAttributes, false, false), PageHelpFixed.Build(PageHelpOverlay.PlayerAttributes, true, false)));
        PageHelpAction.TryOpen(false); Check("H136-player-attr-first", "人物属性键盘首条是上用属性，不占 Y", One("↑ 上一项属性"));
        before = Speech.Count; KeyDown("End"); Check("H137-player-attr-close-key", "人物属性关闭取当前 L，不用硬编码", One("L 关闭人物属性", before));
        before = Speech.Count; KeyDown("Right"); PadDown("Gamepad_DPad_Down"); PadUp("Gamepad_DPad_Down"); PadDown("Gamepad_DPad_Down"); PadUp("Gamepad_DPad_Down");
        Check("H138-player-attr-l3", "人物属性手柄逐条保留 L3 关闭", Speech.Count == before + 3 && Speech[^1] == "L3 关闭人物属性" && Speech[before] == "手柄，十字键上 上一项属性");
        Fresh(); Set(Snap(null, PageHelpFixed.Build(PageHelpOverlay.StorySelect, true, false))); PageHelpAction.TryOpen(true);
        Check("H139-story-gamepad-first", "F2 手柄视图首条十字键上，保留原生手柄习惯", One("十字键上 上一项"));

        // G. Lifetime, partial mount and isolation ownership.
        Fresh(); var isoPage = new object(); bool allowIso = true; int acquiredOwner = 0, releasedOwner = 0;
        PageHelpAction.AcquireIsolation = o => { if (!allowIso) return false; acquiredOwner++; return ReferenceEquals(o, isoPage); };
        PageHelpAction.ReleaseIsolation = o => { if (ReferenceEquals(o, isoPage)) releasedOwner++; };
        Set(Snap(EquipKb, owner: isoPage, isolate: true)); before = Speech.Count; bool opIso = PageHelpAction.TryOpen(false);
        Check("H200-isolation-acquired", "原生页面打开前先取得该页输入隔离，再播第一条", opIso && acquiredOwner == 1 && releasedOwner == 0 && One("E 更换", before));
        PageHelpAction.Close(); PageHelpAction.Close(); Check("H201-isolation-released-once", "关闭只释放自己持有的隔离一次，不因重复关闭多放", releasedOwner == 1 && Speech.Count == before + 1);
        allowIso = false; PageHelpAction.Close(); before = Speech.Count; bool denied = PageHelpAction.TryOpen(false);
        Check("H202-isolation-denied", "部分挂载失败：隔离不可用则不开表、不播旧行、不释放；消费查询", denied && !PageHelpAction.IsOpen && Speech.Count == before + 1 && Speech[^1] == "暂无可用操作" && releasedOwner == 1 && FailureLog.Reported.Any(x => x.StartsWith("isolate:")));
        allowIso = true; PageHelpAction.TryOpen(false); before = Speech.Count; PageHelpAction.Stop();
        Check("H203-stop-releases-and-clears", "Stop 清理打开状态与自己的输入隔离，释放后不读不播", !PageHelpAction.IsOpen && releasedOwner == 2 && Speech.Count == before && Underlying == 0);
        before = Speech.Count; bool afterStop = PageHelpAction.TryOpen(false);
        Check("H204-after-stop-no-source", "卸载后事实源和入口都作废，迟到调用不打开", !afterStop && !PageHelpAction.IsOpen && Speech.Count == before);
        Fresh(); Set(Snap(EquipKb)); PageHelpAction.TryOpen(false); before = Speech.Count; PageHelpAction.TryOpen(false);
        Check("H205-repeat-open-idempotent", "重复 TryOpen 不叠加朗读/读取", Speech.Count == before && Reads() == 1 && PageHelpAction.IsOpen);
        A11yTolk.Throw = true; PageHelpAction.Close(); bool speakThrow = PageHelpAction.TryOpen(false); A11yTolk.Throw = false;
        Check("H206-speech-failure-still-safe", "读屏出口抛错被隔离，帮助状态与后续关闭仍一致", speakThrow && PageHelpAction.IsOpen && FailureLog.Reported.Any(x => x.StartsWith("speak:")));
        PageHelpAction.Close(); before = Speech.Count; Check("H207-silent-close-after-speech-error", "读屏失败后仍可正常关闭且不反复抛错", !PageHelpAction.IsOpen && Speech.Count == before);
        Fresh(); Set(Snap(EquipKb)); PageHelpAction.TryOpen(false); before = Speech.Count; PageHelpAction.Start(() => W.Current);
        Check("H208-repeat-init-resets", "重复初始化清掉旧打开状态而不叠加订阅/朗读", !PageHelpAction.IsOpen && Speech.Count == before && Underlying == 0);
        Check("H209-start-does-not-read", "初始化不追加读取，只有显式查询才读取", Reads() == 1);
        Fresh(); Set(Snap(EquipKb)); PageHelpAction.TryOpen(false); before = Speech.Count; PageHelpAction.Generation.ToString(); int g0 = PageHelpAction.Generation;
        PageHelpAction.Close(); int g1 = PageHelpAction.Generation; PageHelpAction.Handle("Down", false, false, false); int g2 = PageHelpAction.Generation;
        Check("H210-closed-handle-noop", "已关闭时 Handle 不读不播不消费", g1 > g0 && g2 == g1 && Speech.Count == before && Underlying == 0);

#if MIRROR_ADAPTER
        // W. Mirror-only same-signature student-5 substitute. These use the actual adapter file linked
        // from _mirror/wired and the production PageHelpInput facade at the inserted poller positions.
        Fresh(); PageHelpBindingMirror.Install();
        Set(Snap(EquipKb, EquipPad));
        bool wClosed = PageHelpInput.TryHandleKeyDown(K("F10"), false, false, false);
        bool wOpened = !wClosed && PageHelpBindingMirror.TryOpenKeyboard(K("F10"));
        KeyUp("F10");
        Check("W01-keyboard-entry-to-output", "镜像实际绑定替身：未开时 F10 到 TryOpen，播首条 E 更换，松开被吞，零底层执行", wOpened && One("E 更换") && Underlying == 0);
        before = Speech.Count; KeyDown("Down"); KeyUp("Down"); KeyDown("Right");
        Check("W02-keyboard-browse-and-switch", "过实际键盘适配入口后每次只出一条，并能切至手柄视图", Speech.Count == before + 2 && Speech[before] == "R 卸下" && Speech[before + 1] == "手柄，A 确认更换" && Underlying == 0);
        KeyUp("Right"); KeyDown("Escape"); KeyUp("Escape"); KeyDown("E");
        Check("W03-mirror-close-underlying-resumes", "镜像入口关闭后松开不穿透，下一次 E 恢复底层", Underlying == 1 && !PageHelpAction.IsOpen);
        Fresh(); PageHelpBindingMirror.Install(); Set(Snap(EquipKb, EquipPad));
        bool wPadClosed = PageHelpInput.TryHandlePadDown(K("Gamepad_Special_Left"));
        bool wPadOpened = !wPadClosed && PageHelpBindingMirror.TryOpenPad(K("Gamepad_Special_Left"));
        PadUp("Gamepad_Special_Left");
        Check("W04-gamepad-entry-to-output", "镜像手柄入口 Back 临时绑定到 TryOpen(true)，首读游戏手柄 A 确认更换", wPadOpened && One("A 确认更换") && Underlying == 0);
        before = Speech.Count; PadDown("Gamepad_DPad_Down"); PadUp("Gamepad_DPad_Down");
        Check("W05-gamepad-pad-browse", "镜像手柄事件沿翻至下一条 Y 查看详情且不执行原生 Y", One("Y 查看详情", before) && Underlying == 0);
        before = Speech.Count; PadDown("Gamepad_FaceButton_Right"); bool wPadClosedAfter = !PageHelpAction.IsOpen; PadUp("Gamepad_FaceButton_Right");
        Check("W06-gamepad-B-close-release", "镜像手柄 B 关闭后松开不误触底层", wPadClosedAfter && Underlying == 0 && Speech.Count == before);
        Fresh(); PageHelpBindingMirror.Install();
        Set(Snap(PageHelpFixed.Build(PageHelpOverlay.Settings, false, true), PageHelpFixed.Build(PageHelpOverlay.Settings, true, true)));
        PageHelpBindingMirror.TryOpenKeyboard(K("F10"));
        Check("W07-mirror-preview-binding", "镜像实际查询返回 V，F3 提示音行首条 V 试听当前提示音", One("V 试听当前提示音"));
        before = Speech.Count; KeyDown("Down");
        Check("W08-mirror-fixed-catalog", "镜像同一查询流中下一条是回车确认，E 不被误作 F3 菜单确认", One("回车 确认或查看说明", before));
#endif
    }

    static void Trace(string input, Func<bool> act)
    {
        int s = Speech.Count, u = Underlying;
        bool consumed = act();
        TraceEvents.Add(new
        {
            input,
            consumed,
            output = string.Join(" | ", Speech.Skip(s)),
            speechDelta = Speech.Count - s,
            underlyingDelta = Underlying - u,
            openAfter = PageHelpAction.IsOpen,
        });
    }

    /// <summary>One fixed trace for before/after comparison; never counted as production assertions.</summary>
    static void BuildTrace()
    {
        Fresh(); Set(Snap(EquipKb, EquipPad));
        Trace("查询当前页面（键盘）", () => PageHelpAction.TryOpen(false));
        Trace("键盘 Down", () => KeyDown("Down"));
        Trace("键盘 Down 松开", () => { KeyUp("Down"); return Underlying == 0; });
        Trace("键盘 Down", () => KeyDown("Down"));
        Trace("键盘 Down 松开", () => { KeyUp("Down"); return Underlying == 0; });
        Trace("键盘 Right 切换设备", () => KeyDown("Right"));
        Trace("键盘 Right 松开", () => { KeyUp("Right"); return Underlying == 0; });
        Trace("键盘 Right 切回", () => KeyDown("Right"));
        Trace("键盘 Right 松开", () => { KeyUp("Right"); return Underlying == 0; });
        Trace("键盘 E（帮助内应吞下）", () => KeyDown("E"));
        Trace("键盘 E 松开", () => { KeyUp("E"); return Underlying == 0; });
        Trace("键盘 Esc 关闭", () => KeyDown("Escape"));
        Trace("键盘 Esc 松开", () => { KeyUp("Escape"); return Underlying == 0; });
        Trace("关闭后键盘 Down 回到原分发", () => KeyDown("Down"));
        Trace("关闭后键盘 Down 松开", () => { KeyUp("Down"); return Underlying == 1; });
    }

    static void Main(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--out") OutPath = args[i + 1];
        string root = Environment.GetEnvironmentVariable("PAGEHELP_SOURCE_ROOT") ?? "";
        var linked = new Dictionary<string, string>();
        foreach (string rel in new[] { "BM/UI/PageHelpModels.cs", "A11yMod/PageHelpAction.cs", "A11yMod/PageHelpInput.cs", "A11yMod/PageHelpFixed.cs" })
        {
            string p = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            linked[rel] = File.Exists(p) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant() : "missing";
        }
#if MIRROR_ADAPTER
        string adapter = Path.Combine(root, "A11yMod", "PageHelpBindingMirror.cs");
        linked["MIRROR-ONLY/A11yMod/PageHelpBindingMirror.cs"] = File.Exists(adapter) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(adapter))).ToLowerInvariant() : "missing";
#endif
        try { Run(); }
        catch (Exception ex)
        {
            Checks++;
            Failures++;
            string line = "FAIL HARNESS-EXCEPTION | " + ex.GetType().Name + ": " + ex.Message;
            Failed.Add(line); Lines.Add(line); Console.WriteLine(line); Console.WriteLine(ex.StackTrace);
        }
        try { BuildTrace(); }
        catch (Exception ex) { Lines.Add("TRACE-EXCEPTION " + ex.GetType().Name); }
        var result = new
        {
            schema = "pagehelpcheck-v1",
            checks = Checks, passed = Checks - Failed.Count, failed = Failed.Count, exitCode = Failed.Count == 0 ? 0 : 1,
            productionSha256 = linked,
            failureIds = Failed,
            traceForBeforeAfter = TraceEvents,
            observations = Lines,
        };
        string json = JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        if (OutPath.Length > 0)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(OutPath))!);
            File.WriteAllText(OutPath, json + Environment.NewLine, new System.Text.UTF8Encoding(false));
        }
        Console.WriteLine($"SUMMARY passed={Checks - Failed.Count} failed={Failed.Count} exit={(Failed.Count == 0 ? 0 : 1)}");
        Environment.ExitCode = Failed.Count == 0 ? 0 : 1;
    }
}
