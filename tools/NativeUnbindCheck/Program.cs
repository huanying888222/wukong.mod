using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Patches;

namespace NativeUnbindCheck;

internal record Def(string Id, string Name, string Key, EGSInputTab Tab, bool Locked = false, bool Disabled = false, int ChangeType = 0);

internal sealed class Device
{
    public FInputSettingTracker Tracker = null!;
    public UISettingInputKeyBoard Page = null!;
    public Dictionary<string, VISettingKeyConfigItem> Rows = new();
    public Dictionary<string, DSConfigReplaceKeyData> Configs = new();
    public Def[] Defs = Array.Empty<Def>();
}

internal sealed class Suite
{
    public readonly List<Result> Results = new();
    public int Passed => Results.Count(x => x.Ok);
    public int Failed => Results.Count - Passed;
    public void Check(string id, string title, bool ok, string detail = "")
    {
        Results.Add(new Result(id, title, ok, detail));
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {id} {title}" + (ok || detail.Length == 0 ? "" : " | " + detail));
    }
    public void Store(string key, bool actual, bool expected, string id, string title)
        => Check(id, title, actual == expected, $"期望 {expected}，实际 {actual}");
    public void Seq(string id, string title, string actual, string expected)
        => Check(id, title, actual == expected, $"期望 [{expected}]，实际 [{actual}]");
}

internal sealed record Result(string Id, string Title, bool Ok, string Detail);

internal static class Program
{
    static readonly string[] SourceNames =
    {
        "A11yMod/NativeKeyModel.cs", "A11yMod/NativeKeyText.cs", "A11yMod/NativeKeySettings.cs",
        "A11yMod/NativeKeyUnbound.cs", "A11yMod/Patches/NativeKeySettingsPatch.cs",
    };

    static Suite S = null!;
    static Harmony _harmony = null!;
    static Device _last = null!;

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string? modRoot = null, reportDir = null, assembly = null;
        bool before = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--mod-root": modRoot = args[++i]; break;
                case "--report-dir": reportDir = args[++i]; break;
                case "--assembly": assembly = args[++i]; break;
                case "--before": before = true; break;
                default: throw new ArgumentException("unknown argument " + args[i]);
            }
        }
        if (modRoot == null || assembly == null) throw new ArgumentException("--mod-root and --assembly required");
        modRoot = Path.GetFullPath(modRoot);
        reportDir ??= Path.Combine(Path.GetDirectoryName(Path.GetFullPath(assembly))!, "report");
        reportDir = Path.GetFullPath(reportDir);
        var beforeHashes = HashSources(modRoot);
        var assemblyHash = HashFile(assembly);
        Directory.CreateDirectory(reportDir ?? Path.GetTempPath());

        if (before)
            return RunBaseline(modRoot, assembly, assemblyHash, beforeHashes, reportDir);

        S = new Suite();
        _harmony = new Harmony("wk.native-unbind.check");
        Console.WriteLine("== NativeUnbindCheck after: 真实生产文件 + Harmony 挂载 ==");
        NativeKeySettingsPatch.Apply(_harmony);
        S.Check("S01-mount", "全部真实 Harmony 挂点成功挂载且无错误", NativeKeySettingsPatch.Mounted && A11yLog.Errors.Count == 0,
            string.Join(" / ", A11yLog.Errors));

        RunCoreChecks();

        NativeKeySettings.Stop();
        _harmony.UnpatchAll(_harmony.Id);
        S.Check("S99-unmount", "真实补丁全部卸下、错误为 0", A11yLog.Errors.Count == 0, string.Join(" / ", A11yLog.Errors));
        var afterHashes = HashSources(modRoot);
        bool same = beforeHashes.Count == afterHashes.Count && beforeHashes.All(x => afterHashes.TryGetValue(x.Key, out var v) && v == x.Value);
        S.Check("S98-source-stable", "执行前后五份链接生产源 SHA-256 逐份一致", same);
        var report = BuildReport("after", reportDir!, modRoot, assembly, assemblyHash, beforeHashes, afterHashes);
        WriteReport(report, reportDir!);
        Console.WriteLine($"SUMMARY passed={S.Passed} failed={S.Failed} exit={(S.Failed == 0 ? 0 : 3)} report={reportDir}");
        return S.Failed == 0 ? 0 : 3;
    }

    static Dictionary<string, string> HashSources(string root)
        => SourceNames.ToDictionary(n => n, n => HashFile(Path.Combine(root, n.Replace('/', Path.DirectorySeparatorChar))), StringComparer.Ordinal);

    static string HashFile(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    static Dictionary<string, object?> BuildReport(string mode, string dir, string root, string asm, string asmHash,
        Dictionary<string, string> before, Dictionary<string, string> after)
    {
        object? results = S == null ? null : S.Results;
        return new Dictionary<string, object?>
        {
            ["mode"] = mode, ["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            ["modRoot"] = root, ["assembly"] = asm, ["assemblySha256"] = asmHash,
            ["sourcesBefore"] = before, ["sourcesAfter"] = after, ["results"] = results,
            ["passed"] = S?.Passed ?? 0, ["failed"] = S?.Failed ?? 0,
        };
    }

    static void WriteReport(Dictionary<string, object?> report, string dir)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions
        { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), new UTF8Encoding(false));
    }

    static Device Boot(int tab, params Def[] defs)
    {
        NativeKeySettings.Stop();
        NativeKeySettings.Arm();
        FThreading.Defer = false;
        FThreading.Pending.Clear();
        GameWindow.Foreground = true;
        MonotonicClock.Now = 1000;
        A11yTolk.Said.Clear(); A11yTolk.Interrupts.Clear();
        A11yLog.Errors.Clear(); A11yLog.Warnings.Clear(); A11yLog.Infos.Clear();
        Probe.Events.Clear();
        VISettingKeyConfigItem.All.Clear();
        GenASettingInputKeyBoard.Page = null;
        KeyTable.Bindings.Clear();
        VISettingKeyConfigItem.FactoryTracker = new FInputSettingTracker();
        var d = new Device { Tracker = new FInputSettingTracker(), Defs = defs };
        VISettingKeyConfigItem.FactoryTracker = d.Tracker;
        d.Page = new UISettingInputKeyBoard();
        d.Page.DataStore.WorkingTab.Value = tab;
        foreach (var def in defs)
        {
            d.Tracker.KeyboardSetting.Add(def.Id, def.Key, def.Tab, def.Locked, def.Disabled, def.ChangeType);
            var cfg = MakeConfig(def);
            d.Configs[def.Id] = cfg;
            var row = new VISettingKeyConfigItem(new UUserWidget(), new GSUIView(), cfg);
            row.UpdateKey();
            row.GetRootUserWidget().Visible = (int)def.Tab == tab;
            d.Rows[def.Id] = row;
        }
        d.Page.Show();
        ClearObs();
        _last = d;
        return d;
    }

    static DSConfigReplaceKeyData MakeConfig(Def def)
    {
        var cfg = new DSConfigReplaceKeyData
        {
            MappableName = new FName(def.Id),
            KeyConfig = new FCustomizedKeyConfig
            {
                InputTab = def.Tab, ChangeType = def.ChangeType,
                UnlockCondition = def.Locked ? ECustomizedKeyUnlockCondition.Locked : ECustomizedKeyUnlockCondition.Always,
            },
        };
        cfg.ConfigName.Value = def.Name;
        cfg.ConfigDisableState.Value = def.Disabled;
        return cfg;
    }

    static void ClearObs()
    {
        A11yTolk.Said.Clear(); A11yTolk.Interrupts.Clear();
        A11yLog.Errors.Clear(); A11yLog.Warnings.Clear(); A11yLog.Infos.Clear();
        Probe.Events.Clear();
    }

    static void NextInput()
    {
        MonotonicClock.Now += 250;
        ClearObs();
    }

    static Device Reopen(Device d, int tab)
    {
        d.Page.Destroy();
        VISettingKeyConfigItem.All.Clear();
        var p = new UISettingInputKeyBoard();
        p.DataStore.WorkingTab.Value = tab;
        var rows = new Dictionary<string, VISettingKeyConfigItem>();
        foreach (var def in d.Defs)
        {
            var row = new VISettingKeyConfigItem(new UUserWidget(), new GSUIView(), d.Configs[def.Id]);
            row.UpdateKey();
            row.GetRootUserWidget().Visible = (int)def.Tab == tab;
            rows[def.Id] = row;
        }
        p.Show();
        d.Page = p;
        d.Rows = rows;
        MonotonicClock.Now += 250;
        ClearObs();
        return d;
    }

    static VISettingKeyConfigItem Focus(Device d, string id)
    {
        MonotonicClock.Now += 250;
        ClearObs();
        var row = d.Rows[id];
        row.Focus();
        // 真实引擎随后走既有 BUI_Button 焦点钩子；显式重放第二条入口，验证去重。
        NativeKeySettings.OnFocus(row.GetBUIButton());
        return row;
    }

    static bool Press(string key, bool release = true)
    {
        var k = new FKey(key);
        bool consumed = NativeKeySettings.SuppressModKey(k);
        if (!consumed) Probe.Add($"mod.fallthrough:{key}");
        if (release) NativeKeySettings.ReleaseKey(k);
        return consumed;
    }

    static bool TypeKey(VISettingKeyConfigItem row, string key, bool release = true)
    {
        var k = new FKey(key);
        bool consumed = NativeKeySettings.SuppressModKey(k);
        if (!consumed) Probe.Add($"mod.fallthrough:{key}");
        row.Send(k);
        if (release) NativeKeySettings.ReleaseKey(k);
        return consumed;
    }

    static string Map(Device d) => d.Tracker.KeyboardSetting.SnapshotForLog();
    static string Speeches() => string.Join(" || ", A11yTolk.Said);

    static void RunCoreChecks()
    {
        const EGSInputTab C = EGSInputTab.Comm, B = EGSInputTab.Battle, Sy = EGSInputTab.System;
        var walkDef = new Def("walk", "行走", "SpaceBar", C);
        var rollDef = new Def("roll", "翻滚", "SpaceBar", C);
        var attackDef = new Def("attack", "轻攻击", "LeftMouseButton", B);

        {
            var d = Boot(0, walkDef, new Def("roll","翻滚","F6",C));
            var view = Focus(d,"walk");
            view.ConfigDStore = d.Rows["roll"].ConfigDStore;
            ClearObs();
            Press("Delete");
            S.Check("J07","原生控件复用且尚未重新聚焦时拒绝清空旧项",
                Map(d)=="roll=F6,walk=SpaceBar",Map(d));
        }
        {
            var d = Boot(0, walkDef, new Def("roll","翻滚","F6",C));
            var view = Focus(d,"walk");
            view.ConfigDStore = d.Rows["roll"].ConfigDStore;
            NextInput(); Focus(d,"walk"); ClearObs();
            Press("Delete");
            S.Check("J08","原生控件复用后再次聚焦，只清新动作",
                Map(d)=="roll=None,walk=SpaceBar",Map(d));
        }
        {
            var d = Boot(0, walkDef, new Def("roll","翻滚","F6",C));
            var view = Focus(d,"walk");
            FThreading.Defer = true; Press("Delete");
            view.ConfigDStore = d.Rows["roll"].ConfigDStore;
            NativeKeySettings.OnFocus(view.GetBUIButton());
            FThreading.Drain(); FThreading.Defer = false;
            S.Check("J09","排队期间同一行换动作，旧 Delete 不清任何一项",
                Map(d)=="roll=F6,walk=SpaceBar",Map(d));
            NextInput(); Press("Delete");
            S.Check("J10","由按钮入口确认新焦点后只清当前项",Map(d)=="roll=None,walk=SpaceBar",Map(d));
        }
        // 焦点与原文案：仍是真实原生行时才接管，普通控件、未挂载和后台均不接管。
        {
            var d = Boot(0, walkDef, attackDef);
            var row = d.Rows["walk"];
            row.Focus();
            NativeKeySettings.OnFocus(row.GetBUIButton());
            S.Seq("S02-focus", "原生行焦点只读一次真实绑定", Speeches(), "行走，空格键。");
            S.Check("S03-focus-interrupt", "沿用既有直连读屏出口且用抢断语义", A11yTolk.Interrupts.Count == 1 && A11yTolk.Interrupts[0]);
        }
        // 页面外 Delete：不得吞掉，也不能改绑定或发声。
        {
            var d = Boot(0, walkDef);
            d.Page.Hide();
            ClearObs();
            bool consumed = Press("Delete");
            S.Check("S10-outside-hidden", "原生页隐藏后 Delete 不归本功能、映射与读屏不变",
                !consumed && Map(d) == "walk=SpaceBar" && A11yTolk.Said.Count == 0 && Probe.Events.Any(x => x == "mod.fallthrough:Delete"),
                $"consumed={consumed} mapping={Map(d)} said=[{Speeches()}]");
        }
        {
            var d = Boot(0, walkDef);
            Focus(d, "walk");
            GameWindow.Foreground = false;
            ClearObs();
            bool consumed = Press("Delete");
            S.Check("S11-outside-background", "后台窗口不触发也不吞 Delete", !consumed && Map(d) == "walk=SpaceBar" && A11yTolk.Said.Count == 0);
            GameWindow.Foreground = true;
        }
        {
            var d = Boot(0, walkDef);
            ClearObs();
            bool consumed = Press("Delete");
            S.Check("S12-outside-no-row-focus", "页已显示但未停在原生可改行时 Delete 不归本功能",
                !consumed && Map(d) == "walk=SpaceBar" && A11yTolk.Said.Count == 0);
        }
        {
            var d = Boot(0, walkDef);
            Focus(d, "walk");
            NextInput();
            bool other = Press("B");
            S.Check("S13-other-key", "原生页内非 Delete 的普通键不被本适配吞掉", !other && A11yTolk.Said.Count == 0);
            NextInput();
            NativeKeySettings.Stop();
            ClearObs();
            bool consumed = Press("Delete");
            S.Check("S14-outside-after-stop", "卸载状态 Delete 回到既有路径，不吞不读不改", !consumed && Map(d) == "walk=SpaceBar" && A11yTolk.Said.Count == 0);
        }

        // 主流程：只清当前行，视觉与读屏一致，未保存不落盘。
        {
            var d = Boot(0, walkDef, rollDef, attackDef);
            var walk = d.Rows["walk"];
            S.Check("S20-before-conflict", "清除前两个 LeftAlt 冲突是真实的原生冲突", d.Tracker.KeyboardSetting.CheckAllKeysHasConflict());
            Focus(d, "walk");
            S.Seq("S21-before-clear-speech", "清空前焦点读原键与真实冲突", Speeches(), "行走，空格键，与翻滚冲突。");
            ClearObs();
            bool consumed = Press("Delete");
            S.Check("S22-clear-exact-one", "Delete 只清当前行的原生绑定且不抢先保存",
                consumed && Map(d) == "attack=LeftMouseButton,roll=SpaceBar,walk=None" && walk.Key.Name == "None"
                && d.Tracker.KeyboardSetting.Saves == 0
                && d.Tracker.KeyboardSetting.UserMappableKeyDic()[new FName("walk")].Name == "SpaceBar",
                $"mapping={Map(d)} saves={d.Tracker.KeyboardSetting.Saves} userWalk={d.Tracker.KeyboardSetting.UserMappableKeyDic()[new FName("walk")].Name} said=[{Speeches()}]");
            S.Seq("S23-clear-speech", "清空后只读当前行未绑定", Speeches(), "行走，未绑定。");
            S.Check("S24-clear-visual", "清空后真实 DisplayedKey 与界面文本/键帽同步",
                walk.DisplayedKey.Name == "None" && walk.TxtKeyName.Text == "未绑定" && !walk.ImgKeyIcon.IsVisible()
                && walk.TxtKeyName.Visibility == UnrealEngine.SlateCore.ESlateVisibility.HitTestInvisible);
            S.Check("S25-whitelist-closed", "原生 ReplaceKey 返回后 None 白名单范围已关闭", !d.Tracker.KeyboardSetting.IsInWhiteList(new FKey("None")));
            S.Check("S26-clear-reads-once", "清空后重设同焦点不出现原键旧提示或重复未绑定", A11yTolk.Said.Count == 1);
            S.Check("S27-no-premature-save", "清空动作本身不增 Saves、不写 Applied/Saved", d.Tracker.KeyboardSetting.Saves == 0
                && !d.Tracker.KeyboardSetting.SavedSettings.Any() && !d.Tracker.KeyboardSetting.AppliedMapping.ContainsKey(new FName("walk")));
            int enter = Probe.Events.IndexOf("ReplaceKey.enter:walk=None");
            int accepted = Probe.Events.IndexOf("ReplaceKey.accept:walk=None");
            int stat = Probe.Events.IndexOf("UpdateKeyStat");
            int redrawWalk = Probe.Events.IndexOf("UpdateKey:walk:None");
            int redrawRoll = Probe.Events.IndexOf("UpdateKey:roll:SpaceBar");
            int redrawAttack = Probe.Events.IndexOf("UpdateKey:attack:LeftMouseButton");
            int focusAgain = Probe.Events.IndexOf("button.focus:walk:ManualSet");
            int spoke = Probe.Events.IndexOf("speak:行走，未绑定。:interrupt=True");
            S.Check("S28-event-order", "清空事件顺序：原生替换→统计/所有行刷新→回焦→读句",
                enter >= 0 && enter < accepted && accepted < stat && stat < redrawWalk && redrawWalk < redrawRoll
                && redrawRoll < redrawAttack && redrawAttack < focusAgain && focusAgain < spoke, string.Join(">", Probe.Events));
            S.Check("S29-native-result-ok", "原生接受替换并只写当前行，其余行绑定/显示未变",
                d.Rows["roll"].Key.Name == "SpaceBar" && d.Rows["attack"].Key.Name == "LeftMouseButton"
                && d.Rows["walk"].Key.Name == "None");
        }
        {
            var d = Boot(0, walkDef, rollDef);
            Focus(d, "walk"); ClearObs();
            Press("Delete");
            S.Check("S30-conflict-cleared", "清掉一方冲突键后原生全会话判断恢复无冲突", !d.Tracker.KeyboardSetting.CheckAllKeysHasConflict());
            S.Check("S31-none-no-conflict-both", "None 在原生两个冲突重载中均不计冲突",
                d.Tracker.KeyboardSetting.GetConflictType(new FName("None")) == EConflictType.NoConflict
                && d.Tracker.KeyboardSetting.GetConflictType(new FName("None"), C) == EConflictType.NoConflict);
            S.Check("S32-none-not-shared-key", "None 不计入共享物理键数量", d.Tracker.KeyboardSetting.GetMappableKeyNum(new FName("None")) == 0);
            NextInput(); Focus(d, "roll"); ClearObs();
            Press("Delete");
            S.Check("S33-two-none-ok", "第二项也清空后多个 None 之间不报冲突", Map(d) == "roll=None,walk=None" && !d.Tracker.KeyboardSetting.CheckAllKeysHasConflict(),
                $"mapping={Map(d)} checkAll={d.Tracker.KeyboardSetting.CheckAllKeysHasConflict()}");
            S.Seq("S34-second-speech", "第二行清空只读本行未绑定", Speeches(), "翻滚，未绑定。");
            S.Check("S35-both-visual", "两个未绑定行都显示未绑定且旧键帽隐藏",
                d.Rows["walk"].TxtKeyName.Text == "未绑定" && d.Rows["roll"].TxtKeyName.Text == "未绑定"
                && !d.Rows["walk"].ImgKeyIcon.IsVisible() && !d.Rows["roll"].ImgKeyIcon.IsVisible());
        }
        {
            // 同名不同 id、同一动作多个视图、相邻行都不能按名称/索引误清。
            var d = Boot(0, new Def("sameA", "同名动作", "SpaceBar", C), new Def("sameB", "同名动作", "B", C), new Def("near", "相邻动作", "V", C));
            var aliasCfg = d.Configs["sameA"];
            var alias = new VISettingKeyConfigItem(new UUserWidget(), new GSUIView(), aliasCfg);
            alias.UpdateKey();
            alias.GetRootUserWidget().Visible = true;
            S.Check("S40-alias-registered", "同一动作多列视图都登记且读同一原生绑定", alias.Id == "sameA" && NativeKeySettings.DescribeWidget(alias.GetBUIButton()) == "同名动作，空格键。");
            Focus(d, "sameB"); ClearObs();
            Press("Delete");
            S.Check("S41-same-name-targets-id", "同名不同行只清焦点行的 id，同名邻行与原键保持不变",
                d.Rows["sameB"].Key.Name == "None" && d.Rows["sameA"].Key.Name == "SpaceBar" && d.Rows["near"].Key.Name == "V");
            S.Seq("S42-same-name-speech", "同名时朗读只能依据当前行状态", Speeches(), "同名动作，未绑定。");
            NextInput();
            Focus(d, "sameA"); ClearObs();
            Press("Delete");
            S.Check("S43-alias-multi-column-sync", "清同一动作时两列都刷新成未绑定，邻行不动",
                d.Rows["sameA"].Key.Name == "None" && alias.Key.Name == "None" && d.Rows["near"].Key.Name == "V"
                && d.Rows["sameA"].TxtKeyName.Text == "未绑定" && alias.TxtKeyName.Text == "未绑定"
                && !d.Rows["sameA"].ImgKeyIcon.IsVisible() && !alias.ImgKeyIcon.IsVisible());
            S.Seq("S44-alias-speech", "同一动作两列也只读一次", Speeches(), "同名动作，未绑定。");
        }
        {
            var d = Boot(0, walkDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs(); Press("Delete");
            NextInput();
            bool consumed = Press("Delete");
            S.Check("S50-already-empty", "已空再按 Delete 不再调用原生替换，只重读未绑定",
                consumed && walk.Key.Name == "None" && !Probe.Events.Any(x => x.StartsWith("ReplaceKey."))
                && A11yTolk.Said.SequenceEqual(new[] { "行走，未绑定。" }));
            NextInput();
            Probe.Events.Clear();
            bool held1 = Press("Delete", release: false);
            bool held2 = NativeKeySettings.SuppressModKey(new FKey("Delete"));
            bool held3 = NativeKeySettings.SuppressModKey(new FKey("Delete"));
            S.Check("S51-held-edge", "按住 Delete 的重复按下沿被吞掉，不重复写入或重复朗读",
                held1 && held2 && held3 && A11yTolk.Said.Count == 1 && !Probe.Events.Any(x => x.StartsWith("ReplaceKey.")));
            NativeKeySettings.ReleaseKey(new FKey("Delete"));
            NextInput();
            bool afterRelease = Press("Delete");
            S.Check("S52-release-resumes", "松开后再次按 Delete 恢复反馈", afterRelease && A11yTolk.Said.SequenceEqual(new[] { "行走，未绑定。" }));
        }
        {
            var d = Boot(0, walkDef);
            Focus(d, "walk"); ClearObs();
            GameWindow.Foreground = false; ClearObs();
            Press("Delete");
            S.Check("S53-background-no-clear", "前台闸阻止后台按键改绑定", Map(d) == "walk=SpaceBar" && A11yTolk.Said.Count == 0);
            GameWindow.Foreground = true;
        }
        {
            var d = Boot(0, walkDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs();
            Press("Delete", release: false);
            ClearObs(); MonotonicClock.Now += 2001;
            bool again = Press("Delete");
            S.Check("S54-stale-held-recovers", "丢失 KeyUp 超过陈旧窗口后下一次 Delete 恢复为新的清空/反馈，不永久吞键",
                again && walk.Key.Name == "None" && A11yTolk.Said.SequenceEqual(new[] { "行走，未绑定。" })
                && !Probe.Events.Any(x => x.StartsWith("ReplaceKey.")));
        }
        {
            var d = Boot(0, walkDef);
            Focus(d, "walk"); ClearObs();
            Press("Delete", release: false);
            ClearObs(); GameWindow.Foreground = false;
            bool swallowed = NativeKeySettings.SuppressModKey(new FKey("Delete"));
            GameWindow.Foreground = true; NativeKeySettings.ReleaseKey(new FKey("Delete"));
            S.Check("S55-focus-loss-held-recovers", "失焦后的第一次按键先清按住账，后台不吞、不发声",
                !swallowed && Map(d) == "walk=None" && A11yTolk.Said.Count == 0);
        }
        {
            var d = Boot(0, walkDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs();
            Press("Delete", release: false);
            d.Page.Hide(); d.Page.Show();
            MonotonicClock.Now += 250; ClearObs();
            bool again = Press("Delete");
            S.Check("S56-hide-releases-held", "原生页隐藏时也清理按住账，再显示后 Delete 不会永久静默",
                again && walk.Key.Name == "None" && A11yTolk.Said.SequenceEqual(new[] { "行走，未绑定。" }));
        }

        // 限制与不可清空。
        {
            var d = Boot(0, new Def("locked", "锁定操作", "F7", C, Locked: true));
            Focus(d, "locked");
            S.Seq("S60-locked-focus", "锁定行焦点读尚未解锁", Speeches(), "锁定操作，尚未解锁。");
            NextInput();
            bool consumed = Press("Delete");
            S.Check("S61-locked-refuse", "锁定行 Delete 只解释，不改原生绑定", consumed && d.Rows["locked"].Key.Name == "F7"
                && !Probe.Events.Any(x => x.StartsWith("ReplaceKey.")) && A11yTolk.Said.SequenceEqual(new[] { "锁定操作，尚未解锁。" }));
        }
        {
            var d = Boot(0, new Def("fixed", "固定操作", "F6", C, Disabled: true));
            var r = Focus(d, "fixed");
            S.Seq("S62-disabled-focus", "禁用行焦点读不可修改", Speeches(), "固定操作，F6键，不可修改。");
            NextInput();
            bool consumed = Press("Delete");
            S.Check("S63-disabled-refuse", "禁用行 Delete 不得调用 ReplaceKey 或清空", consumed && r.Key.Name == "F6"
                && !Probe.Events.Any(x => x.StartsWith("ReplaceKey.")) && A11yTolk.Said.SequenceEqual(new[] { "固定操作，F6键，不可修改。" })
                && r.TxtKeyName.Text == "" && r.ImgKeyIcon.IsVisible(),
                $"key={r.Key.Name} text=[{r.TxtKeyName.Text}] iconVisible={r.ImgKeyIcon.IsVisible()} replaceWasCalled={Probe.Events.Any(x => x.StartsWith("ReplaceKey."))} said=[{Speeches()}]");
        }
        {
            var d = Boot(0, new Def("hard", "不可清空操作", "V", C, ChangeType: 1));
            var r = Focus(d, "hard");
            ClearObs();
            bool consumed = Press("Delete");
            S.Check("S64-change-type-refuse", "ChangeType=1 的不可清空项不进入原生替换，独立说明不可清空", consumed && r.Key.Name == "V"
                && !Probe.Events.Any(x => x.StartsWith("ReplaceKey.")) && A11yTolk.Said.SequenceEqual(new[] { "不可清空操作，不可清空。" }));
        }
        {
            var d = Boot(0, walkDef);
            var r = Focus(d, "walk"); ClearObs();
            r.GetRootUserWidget().Visible = false;
            Press("Delete");
            S.Check("S65-hidden-root-refuse", "行根不可见时 stale 焦点不能清空", r.Key.Name == "SpaceBar"
                && !Probe.Events.Any(x => x.StartsWith("ReplaceKey.")) && A11yTolk.Said.Count == 0);
        }
        {
            var d = Boot(0, walkDef);
            var r = Focus(d, "walk"); ClearObs();
            r.GetBUIButton().Visible = false;
            Press("Delete");
            S.Check("S66-hidden-button-refuse", "行按钮不可见时 stale 焦点不能清空", r.Key.Name == "SpaceBar"
                && !Probe.Events.Any(x => x.StartsWith("ReplaceKey.")) && A11yTolk.Said.Count == 0);
        }
        {
            var d = Boot(0, walkDef, attackDef);
            var walk = Focus(d, "walk"); ClearObs();
            d.Page.DataStore.WorkingTab.Value = 1;
            Press("Delete");
            S.Check("S67-wrong-tab-stale-refuse", "焦点行不属于当前分类时拒绝越过分类清空", walk.Key.Name == "SpaceBar"
                && attackDef.Tab == B && !Probe.Events.Any(x => x.StartsWith("ReplaceKey.")));
        }

        // 分类切换、延迟投递、弹窗、遮挡与卸载：旧焦点和迟到回调不得清到别行或新轮。
        {
            var d = Boot(0, walkDef, attackDef);
            var walk = d.Rows["walk"]; var attack = d.Rows["attack"];
            Focus(d, "walk"); ClearObs();
            d.Page.SwitchTab(1);
            S.Seq("S70-switch-reads-new-row", "换分类后立刻读新分类首行的真实键，不加分类指引", Speeches(), "轻攻击，鼠标左键。");
            S.Check("S71-switch-no-old-action", "换分类本身不改任何绑定", walk.Key.Name == "SpaceBar" && attack.Key.Name == "LeftMouseButton");
            NextInput(); ClearObs(); Press("Delete");
            S.Check("S72-switch-clear-new-focus", "换分类后 Delete 只清新焦点行", attack.Key.Name == "None" && walk.Key.Name == "SpaceBar");
        }
        {
            var d = Boot(0, walkDef, attackDef);
            var walk = d.Rows["walk"]; var attack = d.Rows["attack"];
            Focus(d, "walk"); ClearObs();
            FThreading.Defer = true;
            bool consumed = Press("Delete");
            S.Check("S73-queued-not-yet", "游戏线程投递未执行前原生映射尚未改变", consumed && walk.Key.Name == "SpaceBar");
            d.Page.SwitchTab(1);
            FThreading.Drain();
            FThreading.Defer = false;
            S.Check("S74-queued-switch-safe", "排队清空跨分类切换不落到旧行也不落到新行", walk.Key.Name == "SpaceBar" && attack.Key.Name == "LeftMouseButton");
            S.Check("S75-queued-switch-no-stale-speech", "失效投递不出未绑定或清空失败", !A11yTolk.Said.Contains("行走，未绑定。") && !A11yTolk.Said.Contains("清空失败，请重新尝试。"));
        }
        {
            var d = Boot(0, walkDef, rollDef);
            var walk = d.Rows["walk"]; var roll = d.Rows["roll"];
            Focus(d, "walk"); ClearObs();
            FThreading.Defer = true; Press("Delete");
            MonotonicClock.Now += 250; ClearObs(); roll.Focus();
            FThreading.Drain(); FThreading.Defer = false;
            S.Check("S76-queued-focus-change-safe", "排队后换行不误清新焦点行或原行", walk.Key.Name == "SpaceBar" && roll.Key.Name == "SpaceBar");
            S.Seq("S77-focus-change-speech", "排队失效时仅保留新行正常焦点读句", Speeches(), "翻滚，空格键，与行走冲突。");
        }
        {
            var d = Boot(0, walkDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs();
            FThreading.Defer = true; Press("Delete");
            d.Page.Hide(); FThreading.Drain(); FThreading.Defer = false;
            S.Check("S78-queued-hide-safe", "排队后原生页隐藏，迟到回调不改绑定、不发声", walk.Key.Name == "SpaceBar" && A11yTolk.Said.Count == 0);
        }
        {
            var d = Boot(0, walkDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs();
            FThreading.Defer = true; Press("Delete");
            NativeKeySettings.Stop(); NativeKeySettings.Arm(); FThreading.Drain(); FThreading.Defer = false;
            S.Check("S79-queued-reload-safe", "旧轮迟到回调不能借 Stop/Arm 的新轮活过来", walk.Key.Name == "SpaceBar" && A11yTolk.Said.Count == 0);
        }
        {
            var d = Boot(0, walkDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs();
            d.Page.Conflict();
            bool consumedOpen = Press("Delete");
            S.Check("S80-dialog-open", "原生冲突/恢复确认弹出期间 Delete 不清背后行", !consumedOpen && walk.Key.Name == "SpaceBar" && A11yTolk.Said.Count == 0);
            NativeKeySettings.NotifyDialogClosed();
            NextInput();
            bool consumedClosed = Press("Delete");
            S.Check("S81-dialog-closed-resumes", "确认窗关闭后 Delete 正常清空当前行", consumedClosed && walk.Key.Name == "None" && A11yTolk.Said.SequenceEqual(new[] { "行走，未绑定。" }));
        }
        {
            var d = Boot(0, walkDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs();
            d.Page.DataStore.IsShowBlock.Value = true;
            bool consumed = Press("Delete");
            S.Check("S82-block-overlay", "原生 blocking 状态时 Delete 不归本功能", !consumed && walk.Key.Name == "SpaceBar" && A11yTolk.Said.Count == 0);
            d.Page.DataStore.IsShowBlock.Value = false;
            NextInput(); bool again = Press("Delete");
            S.Check("S83-block-cleared", "遮挡解除后正常清空", again && walk.Key.Name == "None");
        }

        // 录入捕获：Delete 是候选新键，不是清空；捕获期间不让 MOD 动作抢键。
        {
            var d = Boot(0, walkDef, attackDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs();
            walk.Activate();
            ClearObs();
            bool consumed = TypeKey(walk, "Delete", release: false);
            bool repeat = NativeKeySettings.SuppressModKey(new FKey("Delete"));
            NativeKeySettings.ReleaseKey(new FKey("Delete"));
            walk.UpdateKey();
            S.Check("S84-capture-delete-is-key", "捕获录入时 Delete 被交给原生当作新键，绝不清空",
                consumed && repeat && walk.Key.Name == "Delete" && !Probe.Events.Any(x => x.StartsWith("ReplaceKey."))
                && walk.DisplayedKey.Name == "Delete" && walk.ImgKeyIcon.IsVisible() && walk.TxtKeyName.Text == "");
            S.Check("S85-capture-held-until-release", "捕获接受 Delete 后按住到松开仍不让 MOD 抢键",
                A11yTolk.Said.Count == 0 && Probe.Events.Any(x => x == "ReplaceKey.enter:walk=None") == false);
            NextInput();
            bool fallthrough = Press("Delete");
            S.Check("S86-capture-release-normalizes", "松开后回到列表态，Delete 才具有清空语义",
                fallthrough && walk.Key.Name == "None" && A11yTolk.Said.SequenceEqual(new[] { "行走，未绑定。" }));
        }
        {
            var d = Boot(0, walkDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs();
            walk.Activate();
            ClearObs();
            bool swallowed = Press("B", release: false);
            bool stillCaptured = walk.DataStore.StartChange.Value;
            bool other = NativeKeySettings.SuppressModKey(new FKey("Escape"));
            NativeKeySettings.ReleaseKey(new FKey("B")); NativeKeySettings.ReleaseKey(new FKey("Escape"));
            S.Check("S87-capture-mod-keys-held", "原生录入捕获态所有按键先经适配吞给游戏，MOD 快捷键不抢键", swallowed && other && stillCaptured && walk.Key.Name == "SpaceBar");
            d.Page.Hide(); ClearObs();
            S.Check("S88-hide-cancels-capture", "原生页隐藏时取消录入捕获并释放临时状态",
                !walk.DataStore.StartChange.Value && !NativeKeySettings.Capturing);
        }
        {
            var d = Boot(0, walkDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs(); walk.Activate(); ClearObs();
            d.Tracker.KeyboardSetting.RejectKey = true;
            bool consumed = TypeKey(walk, "Delete");
            S.Check("S89-capture-native-reject-stays", "录入时原生拒绝新键仍保持捕获，不转成清空也不退出",
                consumed && walk.DataStore.StartChange.Value && walk.Key.Name == "SpaceBar" && NativeKeySettings.Capturing && A11yTolk.Said.Count == 0,
                $"consumed={consumed} start={walk.DataStore.StartChange.Value} key={walk.Key.Name} capturing={NativeKeySettings.Capturing} said={Speeches()}");
            d.Tracker.KeyboardSetting.RejectKey = false;
            NextInput(); bool consumed2 = TypeKey(walk, "V");
            S.Check("S90-capture-next-key-works", "拒绝后继续捕获可成功重绑新键 V", consumed2 && walk.Key.Name == "V" && !walk.DataStore.StartChange.Value && !NativeKeySettings.Capturing);
        }
        {
            var d = Boot(0, walkDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs(); walk.Activate(); ClearObs();
            d.Tracker.KeyboardSetting.ThrowKey = true;
            bool consumed = NativeKeySettings.SuppressModKey(new FKey("Delete"));
            bool threw = false;
            try { walk.Send(new FKey("Delete")); }
            catch (InvalidOperationException) { threw = true; }
            NativeKeySettings.ReleaseKey(new FKey("Delete"));
            d.Tracker.KeyboardSetting.ThrowKey = false;
            S.Check("S91-capture-exception-restores", "原生录入抛错时结束捕获、保留旧绑定并只报修改失败",
                consumed && threw && walk.Key.Name == "SpaceBar" && !walk.DataStore.StartChange.Value
                && !NativeKeySettings.Capturing && A11yTolk.Said.SequenceEqual(new[] { "修改失败，请重新选择按键。" })
                && !d.Tracker.KeyboardSetting.IsInWhiteList(new FKey("None")) && A11yLog.Errors.Count == 0);
        }

        // 游戏拒绝、抛错、部分写入、刷新失败：绑定、显示、白名单范围都要恢复。
        {
            var d = Boot(0, walkDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs();
            d.Tracker.KeyboardSetting.RejectKey = true;
            bool consumed = Press("Delete");
            S.Check("S92-native-reject-clear", "原生 ReplaceKey 拒绝时保持原绑定与显示，只读此操作无法清空",
                consumed && walk.Key.Name == "SpaceBar" && walk.DisplayedKey.Name == "SpaceBar" && walk.TxtKeyName.Text == ""
                && walk.ImgKeyIcon.IsVisible() && A11yTolk.Said.SequenceEqual(new[] { "此操作无法清空按键。" })
                && Probe.Events.Contains("ReplaceKey.reject") && d.Tracker.KeyboardSetting.Saves == 0);
            S.Check("S93-reject-whitelist-closed", "原生拒绝后 None 白名单范围也已关闭", !d.Tracker.KeyboardSetting.IsInWhiteList(new FKey("None")));
            d.Tracker.KeyboardSetting.RejectKey = false;
        }
        {
            var d = Boot(0, walkDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs();
            d.Tracker.KeyboardSetting.ThrowKey = true;
            bool consumed = Press("Delete");
            S.Check("S94-native-throw-before-change", "原生清空调用抛错时恢复旧绑定、范围关闭并报失败",
                consumed && walk.Key.Name == "SpaceBar" && walk.DisplayedKey.Name == "SpaceBar" && walk.TxtKeyName.Text == ""
                && walk.ImgKeyIcon.IsVisible() && A11yTolk.Said.SequenceEqual(new[] { "清空失败，请重新尝试。" })
                && !d.Tracker.KeyboardSetting.IsInWhiteList(new FKey("None")) && A11yLog.Errors.Count == 0,
                $"key={walk.Key.Name} whitelistNone={d.Tracker.KeyboardSetting.IsInWhiteList(new FKey("None"))} said=[{Speeches()}]");
            S.Check("S95-throw-scope-released", "异常路径 also 收回了临时空值范围并写有诊断", A11yLog.Warnings.Count > 0);
            d.Tracker.KeyboardSetting.ThrowKey = false;
        }
        {
            var d = Boot(0, walkDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs();
            d.Tracker.KeyboardSetting.ThrowAfterChange = true;
            Press("Delete");
            S.Check("S96-native-throw-after-change", "原生先写成 None 再抛错时补偿回旧绑定，显示和读屏一致",
                walk.Key.Name == "SpaceBar" && walk.DisplayedKey.Name == "SpaceBar" && walk.TxtKeyName.Text == ""
                && walk.ImgKeyIcon.IsVisible() && A11yTolk.Said.SequenceEqual(new[] { "清空失败，请重新尝试。" })
                && !d.Tracker.KeyboardSetting.IsInWhiteList(new FKey("None")));
            d.Tracker.KeyboardSetting.ThrowAfterChange = false;
        }
        {
            var d = Boot(0, walkDef, rollDef);
            var walk = d.Rows["walk"]; var roll = d.Rows["roll"];
            Focus(d, "walk"); ClearObs();
            d.Tracker.KeyboardSetting.ThrowUpdate = true;
            Press("Delete");
            S.Check("S97-refresh-throw-rolls-back", "清空后界面刷新抛错时补偿原生映射并关闭范围，不误报成功",
                walk.Key.Name == "SpaceBar" && roll.Key.Name == "SpaceBar" && walk.DisplayedKey.Name == "SpaceBar"
                && walk.TxtKeyName.Text == "" && walk.ImgKeyIcon.IsVisible()
                && A11yTolk.Said.SequenceEqual(new[] { "清空失败，请重新尝试。" })
                && !d.Tracker.KeyboardSetting.IsInWhiteList(new FKey("None")) && A11yLog.Errors.Count == 0);
            d.Tracker.KeyboardSetting.ThrowUpdate = false;
            NextInput(); walk.UpdateKey();
            S.Check("S98-refresh-recovers", "异常过后下一次原生刷新恢复正常显示", walk.DisplayedKey.Name == "SpaceBar" && walk.ImgKeyIcon.IsVisible());
        }

        // 保存、再进、重绑、取消、恢复默认、真冲突共存。
        {
            var d = Boot(0, walkDef, rollDef, attackDef);
            var walk = d.Rows["walk"]; var roll = d.Rows["roll"];
            Focus(d, "walk"); ClearObs(); Press("Delete");
            S.Check("S100-save-request-accepted", "清空后原生保存入口接受无冲突的 None", d.Tracker.KeyboardSetting.ConfirmReplace() && d.Tracker.KeyboardSetting.Saves == 1);
            S.Check("S101-save-persists-none", "保存写入的是显式 None 而非缺省覆盖，Applied/Saved/User 同步",
                d.Tracker.KeyboardSetting.AppliedMapping[new FName("walk")].Name == "None"
                && d.Tracker.KeyboardSetting.SavedSettings.Any(x => x.Id == "walk" && x.Key == "None")
                && d.Tracker.KeyboardSetting.UserMappableKeyDic()[new FName("walk")].Name == "None");
            Reopen(d, 0);
            var reopened = d.Rows["walk"];
            reopened.Focus(); NativeKeySettings.OnFocus(reopened.GetBUIButton());
            S.Check("S102-reopen-saved-none", "保存后重进：原生映射仍 None，读屏只读未绑定并显示",
                reopened.Key.Name == "None" && reopened.DisplayedKey.Name == "None" && reopened.TxtKeyName.Text == "未绑定"
                && !reopened.ImgKeyIcon.IsVisible() && Speeches() == "行走，未绑定。",
                $"key={reopened.Key.Name} displayed={reopened.DisplayedKey.Name} text=[{reopened.TxtKeyName.Text}] visible={reopened.ImgKeyIcon.IsVisible()} said=[{Speeches()}] warnings=[{string.Join(";",A11yLog.Warnings)}]");
            NextInput(); reopened.Activate(); ClearObs();
            bool consumed = TypeKey(reopened, "V"); reopened.UpdateKey();
            S.Check("S103-rebind-after-clear", "清空保存后再进可重新绑定新键 V，界面恢复键帽与原文案",
                consumed && reopened.Key.Name == "V" && reopened.DisplayedKey.Name == "V" && reopened.ImgKeyIcon.IsVisible()
                && reopened.TxtKeyName.Text == "" && !reopened.DataStore.StartChange.Value);
            S.Check("S104-rebind-not-saved-by-adaptor", "本适配不替代原生保存，重绑后仍待 ConfirmReplace", d.Tracker.KeyboardSetting.Saves == 1);
            S.Check("S105-rebind-save-ok", "重绑新键沿用原生保存并持久化", d.Tracker.KeyboardSetting.ConfirmReplace()
                && d.Tracker.KeyboardSetting.SavedSettings.Any(x => x.Id == "walk" && x.Key == "V") && d.Tracker.KeyboardSetting.Saves == 2);
            Reopen(d, 0);
            var third = d.Rows["walk"];
            third.Focus(); NativeKeySettings.OnFocus(third.GetBUIButton());
            S.Check("S106-rebind-reopen-readable", "重绑保存后再次进入读到 V 且显示正常键帽",
                third.Key.Name == "V" && third.DisplayedKey.Name == "V" && third.ImgKeyIcon.IsVisible()
                && third.TxtKeyName.Text == "" && Speeches() == "行走，V键。");
        }
        {
            var d = Boot(0, walkDef, rollDef);
            var walk = d.Rows["walk"]; var roll = d.Rows["roll"];
            Focus(d, "walk"); ClearObs(); Press("Delete");
            S.Check("S110-pre-cancel", "取消前原生当前映射是未保存 None", walk.Key.Name == "None" && d.Tracker.KeyboardSetting.Saves == 0);
            ClearObs();
            d.Tracker.KeyboardSetting.ResumeToUser();
            foreach (var r in d.Rows.Values) r.UpdateKey();
            S.Check("S111-cancel-restores", "原生取消把当前映射恢复原按键，界面重新显示键帽原文案",
                walk.Key.Name == "SpaceBar" && roll.Key.Name == "SpaceBar" && walk.DisplayedKey.Name == "SpaceBar"
                && walk.ImgKeyIcon.IsVisible() && walk.TxtKeyName.Text == ""
                && roll.ImgKeyIcon.IsVisible() && roll.TxtKeyName.Text == "" && d.Tracker.KeyboardSetting.Saves == 0);
            S.Check("S112-cancel-silent-no-save", "取消过程不产生本适配的未绑定或保存提示，不写 Saved", A11yTolk.Said.Count == 0
                && !d.Tracker.KeyboardSetting.SavedSettings.Any());
            Reopen(d, 0);
            var again = d.Rows["walk"];
            again.Focus(); NativeKeySettings.OnFocus(again.GetBUIButton());
            S.Check("S113-cancel-reopen", "清空→取消→再进：仍读原按键且无未绑定残留", again.Key.Name == "SpaceBar"
                && again.DisplayedKey.Name == "SpaceBar" && again.ImgKeyIcon.IsVisible() && again.TxtKeyName.Text == ""
                && Speeches() == "行走，空格键，与翻滚冲突。");
        }
        {
            var d = Boot(0, walkDef, rollDef);
            var walk = d.Rows["walk"];
            Focus(d, "walk"); ClearObs(); Press("Delete");
            ClearObs();
            d.Tracker.KeyboardSetting.ResumeToDefault();
            foreach (var r in d.Rows.Values) r.UpdateKey();
            S.Check("S114-restore-defaults", "清空后恢复默认：原默认键回来，界面不再是未绑定",
                walk.Key.Name == "SpaceBar" && walk.DisplayedKey.Name == "SpaceBar" && walk.ImgKeyIcon.IsVisible()
                && walk.TxtKeyName.Text == "" && Speeches() == "");
            Reopen(d, 0); var reopenedDefault = d.Rows["walk"]; reopenedDefault.Focus();
            S.Seq("S115-restore-defaults-reopen-read", "恢复默认重进读回原键与原冲突", Speeches(), "行走，空格键，与翻滚冲突。");
        }
        {
            var d = Boot(0, walkDef, rollDef, attackDef, new Def("spell", "法术", "V", B));
            Focus(d, "walk"); ClearObs(); Press("Delete");
            NextInput(); Focus(d, "roll"); ClearObs(); Press("Delete");
            S.Check("S116-multi-none-no-conflict", "两项清空后两个 None 与其它非空项共存无冲突", !d.Tracker.KeyboardSetting.CheckAllKeysHasConflict());
            S.Check("S117-real-keys-count-beside-none", "多个 None 存在时原生真实键计数保持",
                d.Tracker.KeyboardSetting.GetMappableKeyNum(new FName("LeftMouseButton")) == 1
                && d.Tracker.KeyboardSetting.GetMappableKeyNum(new FName("V")) == 1);
            d.Tracker.KeyboardSetting.Replace(new FName("attack"), new FKey("B"));
            d.Tracker.KeyboardSetting.Replace(new FName("spell"), new FKey("B"));
            S.Check("S118-real-conflict-beside-none", "多个 None 存在时真实 B 冲突没有被空键规则漏掉", d.Tracker.KeyboardSetting.CheckAllKeysHasConflict(),
                $"checkAll={d.Tracker.KeyboardSetting.CheckAllKeysHasConflict()} mapping={Map(d)}");
            bool saved = d.Tracker.KeyboardSetting.ConfirmReplace();
            S.Check("S119-real-conflict-blocks-save", "真实冲突仍阻止保存；空项不豁免实际冲突",
                !saved && d.Tracker.KeyboardSetting.Saves == 0 && d.Rows["attack"].Key.Name == "B" && d.Rows["spell"].Key.Name == "B"
                && !d.Tracker.KeyboardSetting.IsInWhiteList(new FKey("None")));
            d.Tracker.KeyboardSetting.Replace(new FName("spell"), new FKey("V"));
            S.Check("S120-conflict-clear-resolves", "把第二项改回非冲突键后，多个空项可正常保存",
                !d.Tracker.KeyboardSetting.CheckAllKeysHasConflict() && d.Tracker.KeyboardSetting.ConfirmReplace()
                && d.Tracker.KeyboardSetting.Saves == 1);
        }
        {
            var d = Boot(0,
                new Def("walk", "行走", "SpaceBar", C), new Def("roll", "翻滚", "SpaceBar", C),
                new Def("commB", "通用B", "B", C), new Def("sysB", "系统B", "B", Sy));
            Focus(d, "walk"); ClearObs(); Press("Delete");
            NextInput(); Focus(d, "roll"); ClearObs(); Press("Delete");
            S.Check("S121-cross-domain-no-false-conflict", "通用与系统共用 B 是原游戏允许的跨域，不因存在 None 被误报",
                d.Tracker.KeyboardSetting.GetConflictType(new FName("B"), C) == EConflictType.NoConflict
                && d.Tracker.KeyboardSetting.GetConflictType(new FName("B"), Sy) == EConflictType.NoConflict
                && !d.Tracker.KeyboardSetting.CheckAllKeysHasConflict());
            S.Check("S122-real-key-count-preserved", "有 None 时真实物理键共享数仍按原生统计", d.Tracker.KeyboardSetting.GetMappableKeyNum(new FName("B")) == 2);
            d.Tracker.KeyboardSetting.Replace(new FName("sysB"), new FKey("F6"));
            var sysMerge = new FName("sysB");
            // 仅内存中修改该行配置到通用域，验证同一域内的真实冲突仍检出。
            d.Tracker.KeyboardSetting.Configs[sysMerge] = new FCustomizedKeyConfig { InputTab = C };
            d.Tracker.KeyboardSetting.Replace(sysMerge, new FKey("B"));
            S.Check("S123-same-domain-conflict-with-none", "同类域的真实重复键与多个 None 共存时仍被检出并阻止保存",
                d.Tracker.KeyboardSetting.CheckAllKeysHasConflict() && !d.Tracker.KeyboardSetting.ConfirmReplace());
        }

        // 原生名称本地化与不可用兜底：仅变更文案，不改变锁定/禁用限制。
        {
            ClearObs();
            WkAccess.BM.UI.B1WidgetResolvers.Names["FUStUIWordDesc.788.Content"] = "互动";
            S.Check("S124-nativetext-localized", "本地化索引先解为动作名", NativeKeyText.Resolve("FUStUIWordDesc.788.Content", 788) == "互动");
            S.Check("S125-nativetext-word-fallback", "索引未解时用原生 UIWord 兜底", NativeKeyText.Resolve("FUStUIWordDesc.missing.Content", 788) == "互动");
            S.Check("S126-nativetext-unresolved", "解不出的索引绝不照念", NativeKeyText.Resolve("FUStUIWordDesc.missing.Content", 999) == "名称暂不可用");
            S.Check("S127-nativetext-raw-localized", "已是人话的动作名保留", NativeKeyText.Resolve("闪避", 788) == "闪避");
            WkAccess.BM.UI.B1WidgetResolvers.Names.Clear();
        }
    }

    static int RunBaseline(string root, string asm, string asmHash, Dictionary<string, string> hashes, string? reportDir)
    {
        // 同一设备/输入：按基线没有任何新增挂点或适配入口，键盘层只把 Delete 交给既有路径。
        S = new Suite();
        Console.WriteLine("== NativeUnbindCheck baseline: 未挂载/未接线的修前等价回放 ==");
        var d = Boot(0, new Def("walk", "行走", "SpaceBar", EGSInputTab.Comm), new Def("roll", "翻滚", "SpaceBar", EGSInputTab.Comm));
        NativeKeySettings.Stop();
        ClearObs();
        d.Rows["walk"].Focus();
        string focusSpeech = Speeches();
        bool consumed = Press("Delete");
        string mapping = Map(d);
        int saves = d.Tracker.KeyboardSetting.Saves;
        bool wroteNone = d.Tracker.KeyboardSetting.SavedSettings.Any(x => x.Key == "None") || d.Tracker.KeyboardSetting.AppliedMapping.Values.Any(v => v.Name == "None");
        S.Check("B01-before-focus", "修前没有本组焦点接管，不应出现新格式的动作/未绑定读句", focusSpeech.Length == 0, focusSpeech);
        S.Check("B02-before-delete", "同一 Delete 输入在修前：不归新增入口、绑定不变、未显示未绑定、不落盘、无读句",
            !consumed && mapping == "roll=SpaceBar,walk=SpaceBar" && saves == 0 && !wroteNone
            && d.Rows["walk"].TxtKeyName.Text == "" && d.Rows["walk"].ImgKeyIcon.IsVisible() && A11yTolk.Said.Count == 0, mapping + " said=" + Speeches());
        var report = BuildReport("baseline-unmounted", reportDir!, root, asm, asmHash, hashes, hashes);
        if (reportDir != null) WriteReport(report, reportDir);
        Console.WriteLine($"SUMMARY baseline passed={S.Passed} failed={S.Failed} consumed={consumed} mapping={mapping} speech={Speeches()}");
        return S.Failed == 0 ? 0 : 3;
    }
}

internal static class TrackerTestAccess
{
    // 只供测试观察 UserMappableKeyDic；生产不改它，也不依赖这个私有字段。
    public static Dictionary<FName, FName> UserMappableKeyDic(this FInputSettingTracker.FKeyboardTracker t)
        => (Dictionary<FName, FName>)AccessTools.Property(t.GetType(), "UserMappableKeyDic")!.GetValue(t)!;
}
