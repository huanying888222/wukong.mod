using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;
using WkAccess.BM;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;

internal static class Program
{
    sealed class CheckFailed : Exception
    {
        public CheckFailed(string message) : base(message) { }
    }

    static string _case = "bootstrap";
    static int _passed;
    static string _tempRoot = "";
    static APawn _player = new() { Name = "测试玩家" };

    static int Main(string[] args)
    {
        try
        {
            if (args.Contains("--behavior-snapshot", StringComparer.Ordinal))
            {
                BehaviorSnapshot.Run();
                return 0;
            }
            if (!Audit("BEFORE", out var sourceError))
            {
                Console.WriteLine("SOURCE_FAIL " + sourceError);
                return 4;
            }
            _tempRoot = Path.Combine(Path.GetTempPath(), "ScanRadiusCheck-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            CSharpModBase.Common.ModDir = _tempRoot;
            var cfg = Path.GetFullPath(WkConfig.FilePath);
            if (!cfg.StartsWith(Path.GetFullPath(_tempRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new Exception("测试配置路径未落在独立临时目录：" + cfg);
            Console.WriteLine($"INFO config={cfg}");
            Console.WriteLine($"INFO oldBehaviorSnapshot=evidence/before-old-behavior.txt (see run.bat baseline step)");

            MapAssets.Reset();
            WkUtils.ControlledPawn = _player;
            MapBoundsProvider.InvalidateMapCache();
            SettingsRun();
            EnemyRun();
            InteractRun();
            BuildingRun();
            MapRun();
            TeleportRun();
            CrossCuttingRun();

            if (!Audit("AFTER", out sourceError))
            {
                Console.WriteLine("SOURCE_FAIL_AFTER " + sourceError);
                return 4;
            }
            Console.WriteLine($"RESULT passed={_passed} failed=0 exit=0");
            return 0;
        }
        catch (CheckFailed ex)
        {
            Console.WriteLine($"FAIL {_case}: {ex.Message}");
            Console.WriteLine($"RESULT passed={_passed} failed=1 exit=3 (first failure {_case})");
            return 3;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ERROR {_case}: {ex.GetType().Name}: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
            Console.WriteLine($"RESULT passed={_passed} failed=1 exit=4 (tool error {_case})");
            return 4;
        }
        finally
        {
            try { if (_tempRoot != "" && Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); } catch { }
        }
    }

    // ── 断言/输出 ────────────────────────────────────────────────

    static void Case(string id, string description, Action body)
    {
        _case = id;
        body();
        _passed++;
        Console.WriteLine($"PASS {id} {description}");
    }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new CheckFailed(message);
    }

    static void Eq<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new CheckFailed($"{what}：期望 [{expected}] 实际 [{actual}]");
    }

    static void Near(double expected, double actual, string what, double epsilon = 1e-7)
    {
        if (double.IsNaN(actual) || Math.Abs(expected - actual) > epsilon)
            throw new CheckFailed($"{what}：期望 {expected.ToString("R", CultureInfo.InvariantCulture)} 实际 {actual.ToString("R", CultureInfo.InvariantCulture)}");
    }

    static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
    static string F1(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

    // ── 独立临时配置/真实 SettingsRegistry 提取方法回放 ─────────────

    static void DeleteConfig()
    {
        if (File.Exists(WkConfig.FilePath)) File.Delete(WkConfig.FilePath);
    }

    static void WriteRawConfig(string json)
    {
        DeleteConfig();
        Directory.CreateDirectory(Path.GetDirectoryName(WkConfig.FilePath)!);
        File.WriteAllText(WkConfig.FilePath, json, new UTF8Encoding(false));
    }

    static SettingGroup MakeNavGroup()
    {
        // 正式导航辅助组在本底稿里已有 11 条；本检查只补同样数量的占位条目来验证“追加在组尾”，
        // 占位的旧条目不参与本检查断言，也不会进入正式工程。
        SettingsRegistry.ResetGroupsForCheck();
        var nav = SettingsRegistry.AddGroupForCheck("导航辅助");
        for (int i = 0; i < 11; i++)
            nav.Items.Add(new SettingDef { Key = "check.legacy." + i, Name = "旧导航条目" + (i + 1), Kind = SettingKind.Action });
        ScanRadiusSettings.Register(nav);
        return nav;
    }

    static SettingGroup ReloadFromDisk()
    {
        var nav = MakeNavGroup();             // Build：Register 复位默认，追加三个
        WkConfig.Load();                      // 从独立临时目录读真实 WkConfig
        foreach (var d in nav.Items) SettingsRegistry.ApplyLoadedForCheck(d);   // 真实 ApplyLoaded
        return nav;
    }

    static SettingDef Item(SettingGroup nav, string key) => nav.Items.Single(d => d.Key == key);
    static SettingDef Enemy(SettingGroup nav) => Item(nav, ScanRadiusSettings.EnemyKey);
    static SettingDef Interact(SettingGroup nav) => Item(nav, ScanRadiusSettings.InteractKey);
    static SettingDef Building(SettingGroup nav) => Item(nav, ScanRadiusSettings.BuildingKey);

    static string Render(SettingGroup nav, SettingDef d)
    {
        SettingsMenuTextReplay.SelectItem(0, nav.Items.IndexOf(d));
        return SettingsMenuTextReplay.Render();     // 正式 CurrentText 精确抽取
    }

    static string MenuExpected(SettingGroup nav, SettingDef d, string value)
        => $"{d.Name}，{value} {nav.Items.IndexOf(d) + 1}/{nav.Items.Count}";

    static string LastSpeech()
    {
        Check(Sim.Speech.Count > 0, "预期有一次读屏输出，实际没有");
        return Sim.Speech[^1].Text;
    }

    static void Press(SettingGroup nav, SettingDef d, int expectedIndex, string expectedSpeech, string expectedValue)
    {
        Sim.Speech.Clear();
        SettingsRegistry.CycleNext(d);
        Eq(expectedSpeech, LastSpeech(), $"CycleNext {d.Key} 读句");
        Eq(1, Sim.Speech.Count, $"CycleNext {d.Key} 只读一次");
        Eq(expectedIndex, SettingsRegistry.ReadCycle(d), $"CycleNext {d.Key} 当前档位");
        Eq(expectedIndex, WkConfig.TryGetInt(d.Key, int.MinValue), $"CycleNext {d.Key} 落盘档位");
        Eq(expectedValue, SettingsRegistry.ValueText(d), $"ValueText {d.Key}");
        Eq(MenuExpected(nav, d, expectedValue), Render(nav, d), $"F3 浏览读句 {d.Key}");
    }

    static readonly double[] EnemyValues = { 30, 60, 100, 150, 200, 300 };
    static readonly double[] InteractValues = { 50, 100, 150, 200, 300 };
    static readonly double[] BuildingFixed = { 100, 150, 200, 300, 400, 500 };

    static void SettingsRun()
    {
        Case("S59-01-defaults", "默认登记三个 Cycle：怪物60/交互100/建筑自动回退150；读句与组尾位置正确", () =>
        {
            MapAssets.Reset(); WkUtils.ControlledPawn = _player; MapBoundsProvider.InvalidateMapCache();
            DeleteConfig();
            var nav = ReloadFromDisk();
            Eq(14, nav.Items.Count, "导航辅助组条目数（11旧+3新）");
            Eq(ScanRadiusSettings.EnemyKey, nav.Items[11].Key, "第12条是怪物扫描距离");
            Eq(ScanRadiusSettings.InteractKey, nav.Items[12].Key, "第13条是交互物扫描距离");
            Eq(ScanRadiusSettings.BuildingKey, nav.Items[13].Key, "第14条是建筑扫描距离");
            Eq("怪物扫描距离", Enemy(nav).Name, "怪物条目名");
            Eq("交互物扫描距离", Interact(nav).Name, "交互物条目名");
            Eq("建筑扫描距离", Building(nav).Name, "建筑条目名");
            foreach (var d in new[] { Enemy(nav), Interact(nav), Building(nav) })
            {
                Eq(SettingKind.Cycle, d.Kind, d.Name + " 沿用 Cycle");
                Check(d.ValueProvider != null && d.ReadCycle != null && d.ApplyCycle != null, d.Name + " 回调齐全");
            }
            Eq(1, Enemy(nav).DefaultInt, "怪物默认档");
            Eq(1, Interact(nav).DefaultInt, "交互物默认档");
            Eq(0, Building(nav).DefaultInt, "建筑默认自动档");
            Eq("30米,60米,100米,150米,200米,300米", string.Join(",", Enemy(nav).CycleValues), "怪物档位表");
            Eq("50米,100米,150米,200米,300米", string.Join(",", Interact(nav).CycleValues), "交互物档位表");
            Eq("自动,100米,150米,200米,300米,400米,500米", string.Join(",", Building(nav).CycleValues), "建筑档位表");
            Eq(1, ScanRadiusPolicy.EnemyIndex, "默认怪物索引");
            Eq(1, ScanRadiusPolicy.InteractIndex, "默认交互索引");
            Eq(0, ScanRadiusPolicy.BuildingIndex, "默认建筑自动索引");
            Near(60, ScanRadiusPolicy.EnemyRadiusMeters, "默认怪物生效值");
            Near(100, ScanRadiusPolicy.InteractRadiusMeters, "默认交互生效值");
            Near(60, EnvironmentScanner.EnemyScanRadius, "扫描器默认怪物值");
            Near(100, EnvironmentScanner.ScanRadius, "扫描器默认交互值");
            Near(150, EnvironmentScanner.BuildingScanRadius, "无地图时自动建筑值");
            Eq("当前60米", SettingsRegistry.ValueText(Enemy(nav)), "怪物默认浏览值");
            Eq("当前100米", SettingsRegistry.ValueText(Interact(nav)), "交互默认浏览值");
            Eq("自动，当前150米", SettingsRegistry.ValueText(Building(nav)), "建筑自动回退浏览值");
            Eq("怪物扫描距离，当前60米 12/14", Render(nav, Enemy(nav)), "怪物默认 F3 读句");
            Eq("交互物扫描距离，当前100米 13/14", Render(nav, Interact(nav)), "交互默认 F3 读句");
            Eq("建筑扫描距离，自动，当前150米 14/14", Render(nav, Building(nav)), "建筑自动 F3 读句");
        });

        Case("S59-02-enemy-menu", "怪物全表逐档：生效半径和 F3 读句一致", () =>
        {
            MapAssets.Reset(); WkUtils.ControlledPawn = _player; MapBoundsProvider.InvalidateMapCache();
            DeleteConfig(); var nav = ReloadFromDisk();
            for (int i = 0; i < EnemyValues.Length; i++)
            {
                Enemy(nav).ApplyCycle!(i);
                Eq(i, ScanRadiusPolicy.EnemyIndex, "怪物档位 " + i);
                Near(EnemyValues[i], EnvironmentScanner.EnemyScanRadius, "怪物扫描半径档 " + i);
                Eq($"当前{EnemyValues[i]:0}米", SettingsRegistry.ValueText(Enemy(nav)), "怪物 ValueText " + i);
                Eq(MenuExpected(nav, Enemy(nav), $"当前{EnemyValues[i]:0}米"), Render(nav, Enemy(nav)), "怪物 F3 读句 " + i);
            }
        });

        Case("S59-03-interact-menu", "交互物全表逐档：生效半径和 F3 读句一致", () =>
        {
            MapAssets.Reset(); WkUtils.ControlledPawn = _player; MapBoundsProvider.InvalidateMapCache();
            DeleteConfig(); var nav = ReloadFromDisk();
            for (int i = 0; i < InteractValues.Length; i++)
            {
                Interact(nav).ApplyCycle!(i);
                Eq(i, ScanRadiusPolicy.InteractIndex, "交互档位 " + i);
                Near(InteractValues[i], EnvironmentScanner.ScanRadius, "交互扫描半径档 " + i);
                Eq($"当前{InteractValues[i]:0}米", SettingsRegistry.ValueText(Interact(nav)), "交互 ValueText " + i);
                Eq(MenuExpected(nav, Interact(nav), $"当前{InteractValues[i]:0}米"), Render(nav, Interact(nav)), "交互 F3 读句 " + i);
            }
        });

        Case("S59-04-building-menu-fallback", "建筑默认自动且读不到图时读150；固定全表读固定值和模式", () =>
        {
            MapAssets.Reset(); WkUtils.ControlledPawn = _player; MapBoundsProvider.InvalidateMapCache();
            DeleteConfig(); var nav = ReloadFromDisk();
            Eq("建筑扫描距离，自动，当前150米 14/14", Render(nav, Building(nav)), "默认自动读句");
            for (int i = 0; i < 7; i++)
            {
                Building(nav).ApplyCycle!(i);
                Eq(i, ScanRadiusPolicy.BuildingIndex, "建筑档位 " + i);
                if (i == 0)
                {
                    Near(150, EnvironmentScanner.BuildingScanRadius, "自动回退150");
                    Eq("自动，当前150米", SettingsRegistry.ValueText(Building(nav)), "自动 ValueText");
                    Eq(MenuExpected(nav, Building(nav), "自动，当前150米"), Render(nav, Building(nav)), "自动 F3 读句");
                }
                else
                {
                    Near(BuildingFixed[i - 1], EnvironmentScanner.BuildingScanRadius, "固定建筑半径 " + i);
                    Eq($"固定，当前{BuildingFixed[i - 1]:0}米", SettingsRegistry.ValueText(Building(nav)), "固定 ValueText " + i);
                    Eq(MenuExpected(nav, Building(nav), $"固定，当前{BuildingFixed[i - 1]:0}米"), Render(nav, Building(nav)), "固定 F3 读句 " + i);
                }
            }
        });

        Case("S59-05-building-menu-map", "自动档 F3 浏览随地图实时变化：150回退→140→400→80，不读旧图缓存", () =>
        {
            DeleteConfig(); var nav = ReloadFromDisk();
            UseMapExact(40, "常规图", 120000, 160000);
            Building(nav).ApplyCycle!(0);
            Near(140, ScanRadiusPolicy.BuildingRadiusMeters, "常规图自动命中140");
            Eq("自动，当前140米", SettingsRegistry.ValueText(Building(nav)), "常规图自动 ValueText");
            Eq("建筑扫描距离，自动，当前140米 14/14", Render(nav, Building(nav)), "常规图自动 F3 读句");
            UseMapExact(50, "大图", 480000, 640000);
            Near(400, ScanRadiusPolicy.BuildingRadiusMeters, "大图自动上限400");
            Eq("建筑扫描距离，自动，当前400米 14/14", Render(nav, Building(nav)), "大图自动 F3 读句");
            UseMapExact(10, "小图", 60000, 80000);
            Near(80, ScanRadiusPolicy.BuildingRadiusMeters, "小图自动下限80");
            Eq("建筑扫描距离，自动，当前80米 14/14", Render(nav, Building(nav)), "小图自动 F3 读句");
        });

        Case("S59-06-auto-persist", "固定500切回自动：读句一次报当前140，只落盘0；重启/换图仍保持自动模式", () =>
        {
            DeleteConfig();
            UseMapExact(40, "常规图", 120000, 160000);
            var nav = ReloadFromDisk();
            for (int i = 0; i < 6; i++) SettingsRegistry.CycleNext(Building(nav));
            Eq(6, ScanRadiusPolicy.BuildingIndex, "先切到固定500档");
            Eq(6, WkConfig.TryGetInt(ScanRadiusSettings.BuildingKey, -1), "固定500已落盘");
            Near(500, EnvironmentScanner.BuildingScanRadius, "固定500生效");
            Sim.Speech.Clear();
            SettingsRegistry.CycleNext(Building(nav));
            Eq(0, ScanRadiusPolicy.BuildingIndex, "切回自动档索引0");
            Eq("自动，当前140米", LastSpeech(), "切回自动读实际值");
            Eq(1, Sim.Speech.Count, "切回自动只读一遍");
            Eq(0, WkConfig.TryGetInt(ScanRadiusSettings.BuildingKey, -1), "自动落盘的是模式0，不是140/固定档");
            string raw = File.ReadAllText(WkConfig.FilePath);
            Check(raw.Contains("\"nav.scanRadiusBuilding\": 0"), "原始配置中建筑应写0");
            Check(!raw.Contains("\"nav.scanRadiusBuilding\": 140") && !raw.Contains("\"nav.scanRadiusBuilding\": 2"), "原始配置不得写自动测量值或伪固定档");
            UseMapExact(50, "大图", 480000, 640000);
            var restarted = ReloadFromDisk();
            Eq(0, ScanRadiusPolicy.BuildingIndex, "重启仍自动");
            Near(400, EnvironmentScanner.BuildingScanRadius, "重启后按新地图读自动值400");
            Eq(0, WkConfig.TryGetInt(ScanRadiusSettings.BuildingKey, -1), "重启后配置仍为0");
            Eq("自动，当前400米", SettingsRegistry.ValueText(Building(restarted)), "重启自动读句新值");
        });

        Case("S59-07-enemy-cycle", "怪物Cycle首尾循环：60→100→150→200→300→30→60，逐次只读新值并落盘", () =>
        {
            DeleteConfig(); MapAssets.Reset(); WkUtils.ControlledPawn = _player; MapBoundsProvider.InvalidateMapCache();
            var nav = ReloadFromDisk();
            int[] sequence = { 2, 3, 4, 5, 0, 1 };
            foreach (int next in sequence)
                Press(nav, Enemy(nav), next, $"当前{EnemyValues[next]:0}米", $"当前{EnemyValues[next]:0}米");
        });

        Case("S59-08-interact-cycle", "交互物Cycle首尾循环：100→150→200→300→50→100，逐次只读新值并落盘", () =>
        {
            DeleteConfig(); MapAssets.Reset(); WkUtils.ControlledPawn = _player; MapBoundsProvider.InvalidateMapCache();
            var nav = ReloadFromDisk();
            int[] sequence = { 2, 3, 4, 0, 1 };
            foreach (int next in sequence)
                Press(nav, Interact(nav), next, $"当前{InteractValues[next]:0}米", $"当前{InteractValues[next]:0}米");
        });

        Case("S59-09-building-cycle", "建筑Cycle首尾循环：自动→固定100..500→自动，逐次读当前档/当前自动值并落盘", () =>
        {
            DeleteConfig();
            UseMapExact(40, "常规图", 120000, 160000);
            var nav = ReloadFromDisk();
            int[] sequence = { 1, 2, 3, 4, 5, 6, 0 };
            foreach (int next in sequence)
            {
                if (next == 0)
                    Press(nav, Building(nav), 0, "自动，当前140米", "自动，当前140米");
                else
                    Press(nav, Building(nav), next, $"固定，当前{BuildingFixed[next - 1]:0}米", $"固定，当前{BuildingFixed[next - 1]:0}米");
            }
        });

        Case("S59-10-persist-fixed", "固定档位真实 WkConfig 往返：怪物200/交互300/建筑固定500保存后重启恢复", () =>
        {
            DeleteConfig(); var nav = ReloadFromDisk();
            for (int i = 0; i < 3; i++) SettingsRegistry.CycleNext(Enemy(nav));       // 1→4
            for (int i = 0; i < 3; i++) SettingsRegistry.CycleNext(Interact(nav));    // 1→4
            for (int i = 0; i < 6; i++) SettingsRegistry.CycleNext(Building(nav));    // 0→6
            Eq(4, WkConfig.TryGetInt(ScanRadiusSettings.EnemyKey, -1), "怪物200档已保存");
            Eq(4, WkConfig.TryGetInt(ScanRadiusSettings.InteractKey, -1), "交互300档已保存");
            Eq(6, WkConfig.TryGetInt(ScanRadiusSettings.BuildingKey, -1), "建筑固定500档已保存");
            var restarted = ReloadFromDisk();
            Eq(4, ScanRadiusPolicy.EnemyIndex, "重启怪物索引");
            Eq(4, ScanRadiusPolicy.InteractIndex, "重启交互索引");
            Eq(6, ScanRadiusPolicy.BuildingIndex, "重启建筑索引");
            Near(200, EnvironmentScanner.EnemyScanRadius, "重启怪物200");
            Near(300, EnvironmentScanner.ScanRadius, "重启交互300");
            Near(500, EnvironmentScanner.BuildingScanRadius, "重启建筑固定500");
            Eq("建筑扫描距离，固定，当前500米 14/14", Render(restarted, Building(restarted)), "重启后建筑读句");
        });

        Case("S59-11-old-config", "旧配置无三键：默认各档；保留无关键与新键持久化共存", () =>
        {
            MapAssets.Reset(); WkUtils.ControlledPawn = _player; MapBoundsProvider.InvalidateMapCache();
            WriteRawConfig("{\n  \"nav.chestReach\": false,\n  \"battle.scanAmbient\": true,\n  \"legacy.number\": 7\n}\n");
            var nav = ReloadFromDisk();
            Eq(1, ScanRadiusPolicy.EnemyIndex, "旧配置怪物默认");
            Eq(1, ScanRadiusPolicy.InteractIndex, "旧配置交互默认");
            Eq(0, ScanRadiusPolicy.BuildingIndex, "旧配置建筑自动默认");
            Near(60, EnvironmentScanner.EnemyScanRadius, "旧配置怪物60");
            Near(100, EnvironmentScanner.ScanRadius, "旧配置交互100");
            Near(150, EnvironmentScanner.BuildingScanRadius, "旧配置自动回退150");
            Eq(14, SettingsRegistry.Groups[0].Items.Count, "加入新键后组条目数不重复");
            Press(nav, Enemy(nav), 2, "当前100米", "当前100米");
            Check(WkConfig.TryGetBool("nav.chestReach", out bool chest) && !chest, "旧布尔值保留");
            Check(WkConfig.TryGetBool("battle.scanAmbient", out bool ambient) && ambient, "旧布尔值2保留");
            Eq(7, WkConfig.TryGetInt("legacy.number", -1), "旧数值保留");
            Check(WkConfig.Has("legacy.number"), "旧键仍在配置中");
            // Press 把怪物设为2（100米）；清理临时配置后不影响后续主副本，不读写真实玩家配置。
        });

        Case("S59-12-invalid-negative", "非法负档位不按旧Cycle取模成末档：三键都保持各自默认", () =>
        {
            MapAssets.Reset(); WkUtils.ControlledPawn = _player; MapBoundsProvider.InvalidateMapCache();
            WriteRawConfig("{\n  \"nav.scanRadiusEnemy\": -1,\n  \"nav.scanRadiusInteract\": -1,\n  \"nav.scanRadiusBuilding\": -1\n}\n");
            var nav = ReloadFromDisk();
            Eq(1, ScanRadiusPolicy.EnemyIndex, "怪物负值回默认60档");
            Eq(1, ScanRadiusPolicy.InteractIndex, "交互负值回默认100档");
            Eq(0, ScanRadiusPolicy.BuildingIndex, "建筑负值回默认自动");
            Near(60, EnvironmentScanner.EnemyScanRadius, "负值后怪物60");
            Near(100, EnvironmentScanner.ScanRadius, "负值后交互100");
            Near(150, EnvironmentScanner.BuildingScanRadius, "负值后建筑回退150");
            Check(A11yLog.Warnings.Count(w => w.Contains("忽略越界扫描距离档位")) == 3, "三个越界档各留一次警告");
        });

        Case("S59-13-invalid-high", "非法过大档位不回绕：怪物8/交互7/建筑8均保持默认", () =>
        {
            MapAssets.Reset(); WkUtils.ControlledPawn = _player; MapBoundsProvider.InvalidateMapCache();
            WriteRawConfig("{\n  \"nav.scanRadiusEnemy\": 8,\n  \"nav.scanRadiusInteract\": 7,\n  \"nav.scanRadiusBuilding\": 8\n}\n");
            var nav = ReloadFromDisk();
            Eq(1, ScanRadiusPolicy.EnemyIndex, "怪物8越界回默认60档");
            Eq(1, ScanRadiusPolicy.InteractIndex, "交互7越界回默认100档");
            Eq(0, ScanRadiusPolicy.BuildingIndex, "建筑8越界回默认自动");
            Near(60, EnvironmentScanner.EnemyScanRadius, "高值后怪物60");
            Near(100, EnvironmentScanner.ScanRadius, "高值后交互100");
            Near(150, EnvironmentScanner.BuildingScanRadius, "高值后建筑回退150");
        });

        Case("S59-14-invalid-type", "错误类型（字符串/布尔）不崩不改档：三键均回默认", () =>
        {
            MapAssets.Reset(); WkUtils.ControlledPawn = _player; MapBoundsProvider.InvalidateMapCache();
            WriteRawConfig("{\n  \"nav.scanRadiusEnemy\": \"300米\",\n  \"nav.scanRadiusInteract\": true,\n  \"nav.scanRadiusBuilding\": \"自动\"\n}\n");
            var nav = ReloadFromDisk();
            Eq(1, ScanRadiusPolicy.EnemyIndex, "怪物字符串回默认");
            Eq(1, ScanRadiusPolicy.InteractIndex, "交互布尔回默认");
            Eq(0, ScanRadiusPolicy.BuildingIndex, "建筑字符串回默认自动");
            Near(60, EnvironmentScanner.EnemyScanRadius, "错类型怪物60");
            Near(100, EnvironmentScanner.ScanRadius, "错类型交互100");
            Near(150, EnvironmentScanner.BuildingScanRadius, "错类型建筑150");
        });

        Case("S59-15-reset-reinit", "删除配置+重复初始化恢复出厂；重复注册不叠加、不沿用上一轮内存档位", () =>
        {
            MapAssets.Reset(); WkUtils.ControlledPawn = _player; MapBoundsProvider.InvalidateMapCache();
            DeleteConfig(); var nav = ReloadFromDisk();
            for (int i = 0; i < 4; i++) SettingsRegistry.CycleNext(Enemy(nav));      // 1→5=300
            for (int i = 0; i < 6; i++) SettingsRegistry.CycleNext(Building(nav));   // 0→6=500
            Eq(5, ScanRadiusPolicy.EnemyIndex, "重置前怪物非默认");
            Eq(6, ScanRadiusPolicy.BuildingIndex, "重置前建筑固定");
            // 保留已保存文件连续初始化两次：值从文件恢复而不是重登后变默认。
            var again1 = ReloadFromDisk();
            var again2 = ReloadFromDisk();
            Eq(5, ScanRadiusPolicy.EnemyIndex, "重复初始化恢复怪物已存档");
            Eq(6, ScanRadiusPolicy.BuildingIndex, "重复初始化恢复建筑已存档");
            Eq(14, again1.Items.Count, "第一次重登条目数");
            Eq(14, again2.Items.Count, "第二次重登条目数不叠加");
            Eq(3, again2.Items.Count(d => d.Key.StartsWith("nav.scanRadius", StringComparison.Ordinal)), "仍恰好三个新键");
            // 删除配置再初始化：Register 复位默认，旧内存档位不得残留。
            MapAssets.Reset(); WkUtils.ControlledPawn = _player; MapBoundsProvider.InvalidateMapCache();
            DeleteConfig();
            var defaults = ReloadFromDisk();
            Eq(1, ScanRadiusPolicy.EnemyIndex, "缺配置恢复怪物默认");
            Eq(1, ScanRadiusPolicy.InteractIndex, "缺配置恢复交互默认");
            Eq(0, ScanRadiusPolicy.BuildingIndex, "缺配置恢复建筑自动");
            Near(60, EnvironmentScanner.EnemyScanRadius, "缺配置生成怪物60");
            Near(100, EnvironmentScanner.ScanRadius, "缺配置交互100");
            Near(150, EnvironmentScanner.BuildingScanRadius, "缺配置建筑回退150");
            Eq("建筑扫描距离，自动，当前150米 14/14", Render(defaults, Building(defaults)), "恢复默认后的建筑读句");
        });
    }

    // ── 扫描世界替身准备 ──────────────────────────────────────────

    static void ClearRuntime()
    {
        Sim.Speech.Clear(); Sim.Beeps.Clear(); A11yLog.ResetForTest();
        FollowLock.Scanned.Clear();
        WkAccess.BM.Navigation.WaypointSonar.Spoken.Clear();
        _player.Name = "测试玩家"; _player.Location = new FVector(0, 0, 0); _player.IsDestroyed = false;
        WkUtils.ControlledPawn = _player;
        PathGuidance.Yaw = 0;
        WorldEntityScanner.ResetForTest();
        InteractTracker.Interactables = new();
        GSG.GSPageOP.InteractPage = null;
        BGUFunctionLibraryCS.EnemyTeamDefault = true;
        EnvironmentScanner.ScanAmbientCreatures = false;
    }

    static double AutoExpected(double wCm, double hCm)
    {
        double diagM = Math.Sqrt(wCm * wCm + hCm * hCm) / 100.0;
        return Math.Clamp(diagM * 0.07, 80.0, 400.0);
    }

    static void UseMapExact(int id, string name, double wCm, double hCm)
    {
        MapAssets.Areas.Clear();
        MapAssets.NameToId.Clear();
        MapAssets.AddArea(id, wCm, hCm);
        GameState.CurrentLevelId = id;
        GameState.CurrentMapName = name;
        MapBoundsProvider.InvalidateMapCache();
    }

    static BGUCharacterCS MakeEnemy(string name, double meters)
    {
        var a = new BGUCharacterCS { Name = name, ResId = 0, Location = new FVector((float)(meters * 100.0), 0, 0) };
        a.SetData(new BUC_UnitBarInfoData
        {
            BarType = BtlShare.EBGUBloodBarType.EnemyBar,
            BloodBarPercent = 0.75f,
            IsDead = false,
        });
        return a;
    }

    static string ResultNames(IEnumerable<ScanTarget> targets) => string.Join(",", targets.Select(t => t.Name));

    static void EnemyRun()
    {
        ScanRadiusPolicy.ResetToDefaults();
        MapAssets.Reset(); WkUtils.ControlledPawn = _player; MapBoundsProvider.InvalidateMapCache();

        for (int i = 0; i < EnemyValues.Length; i++)
        {
            int index = i;
            double r = EnemyValues[i];
            Case($"S59-E-{r:0}", $"怪物实际扫描边界：内{r - 0.5:0.0}/等于{r:0}/外{r + 0.5:0.0}；另一类半径不变", () =>
            {
                ClearRuntime();
                Check(ScanRadiusPolicy.TrySetEnemyIndex(index), "设置怪物档");
                double otherI = ScanRadiusPolicy.InteractRadiusMeters;
                double otherB = ScanRadiusPolicy.BuildingRadiusMeters;
                string inName = "怪-内" + F1(r - 0.5), eqName = "怪-等" + F1(r), outName = "怪-外" + F1(r + 0.5);
                var targets = new List<AActor> { MakeEnemy(outName, r + 0.5), MakeEnemy(eqName, r), MakeEnemy(inName, r - 0.5) };
                WorldEntityScanner.FreshEnemies = targets;
                var got = EnvironmentScanner.ScanEnemies();
                Eq(inName + "," + eqName, ResultNames(got), "怪物选中集合（近→远，等于在界内，外排除）");
                Near(r, EnvironmentScanner.EnemyScanRadius, "怪物实际半径");
                Near(100, otherI, "怪物换档未改交互生效值");
                Near(otherI, ScanRadiusPolicy.InteractRadiusMeters, "修改后交互生效值不变");
                Near(otherB, ScanRadiusPolicy.BuildingRadiusMeters, "修改后建筑生效值不变");
                Eq(otherI, ScanRadiusPolicy.InteractRadiusMeters, "另一类数值完全一致");
                Eq(otherB, ScanRadiusPolicy.BuildingRadiusMeters, "建筑数值完全一致");
                Check(got.All(t => t.Distance <= r), "返回距离均不超过半径");
                Check(got.All(t => ReferenceEquals(t.Actor, targets.Single(a => a.Name == t.Name))), "返回的是候选真实对象");
            });
        }
    }

    static AActor MakeInteract(string name, double meters, EInteractType type = EInteractType.StandardObj)
    {
        var a = new AActor { Name = name, Location = new FVector((float)(meters * 100.0), 0, 0) };
        a.SetData(new BUC_InteractData
        {
            InteractiveUnitID = 0,
            InteractiveUnitCommDesc = new FUStInteractiveUnitCommDesc { Name = new FText(name), InteractType = type },
            InteractUnitStatePersistent = EBGUInteractUnitState.None,
        });
        return a;
    }

    static void InteractRun()
    {
        ScanRadiusPolicy.ResetToDefaults();
        for (int i = 0; i < InteractValues.Length; i++)
        {
            int index = i;
            double r = InteractValues[i];
            Case($"S59-I-{r:0}", $"交互物ECS世界枚举实际扫描：内{r - 0.5:0.0}/等于{r:0}/外{r + 0.5:0.0}；另一类半径不变", () =>
            {
                ClearRuntime();
                Check(ScanRadiusPolicy.TrySetInteractIndex(index), "设置交互档");
                double otherE = ScanRadiusPolicy.EnemyRadiusMeters;
                double otherB = ScanRadiusPolicy.BuildingRadiusMeters;
                string inName = "交互-内" + F1(r - 0.5), eqName = "交互-等" + F1(r), outName = "交互-外" + F1(r + 0.5);
                var targets = new List<AActor> { MakeInteract(outName, r + 0.5), MakeInteract(eqName, r, EInteractType.Collection), MakeInteract(inName, r - 0.5) };
                WorldEntityScanner.InteractableActors = targets;
                InteractTracker.Interactables = new();
                GSG.GSPageOP.InteractPage = null;
                var got = EnvironmentScanner.ScanInteractables();
                Eq(inName + "," + eqName, ResultNames(got), "交互物ECS选中集合");
                Near(r, EnvironmentScanner.ScanRadius, "交互物实际半径");
                Near(60, otherE, "交互换档未改怪物默认生效值");
                Near(otherE, ScanRadiusPolicy.EnemyRadiusMeters, "交互换档未改怪物值");
                Near(otherB, ScanRadiusPolicy.BuildingRadiusMeters, "交互换档未改建筑值");
                Eq(otherE, ScanRadiusPolicy.EnemyRadiusMeters, "另一类怪物值不变");
                Eq(otherB, ScanRadiusPolicy.BuildingRadiusMeters, "另一类建筑值不变");
                int calls = WorldEntityScanner.InteractableCalls;
                Check(calls == 1, "一次主动扫描只枚举一次，不自动补扫");
            });
        }

        Case("S59-I-supplement", "交互清单补充路径：只收列表独有对象、跳过ECS已见、边界内/等入选/外排除", () =>
        {
            ClearRuntime();
            Check(ScanRadiusPolicy.TrySetInteractIndex(3), "交互200档");
            var ecs = MakeInteract("ECS已见", 10);
            var inside = MakeInteract("清单独有-内", 199.5, EInteractType.Collection);
            var eq = MakeInteract("清单独有-等", 200, EInteractType.TaskNpc);
            var outside = MakeInteract("清单独有-外", 200.5);
            WorldEntityScanner.InteractableActors = new List<AActor> { ecs };
            InteractTracker.Interactables = new()
            {
                (ecs, EInteractType.StandardObj),
                (inside, EInteractType.Collection),
                (eq, EInteractType.TaskNpc),
                (outside, EInteractType.StandardObj),
            };
            GSG.GSPageOP.InteractPage = null;
            var got = EnvironmentScanner.ScanInteractables();
            Eq("ECS已见,清单独有-内,清单独有-等", ResultNames(got), "清单补充路径选中集合（不重复ECS）");
            Check(ReferenceEquals(got[0].Actor, ecs) && ReferenceEquals(got[1].Actor, inside) && ReferenceEquals(got[2].Actor, eq), "对象引用正确");
        });

        Case("S59-I-fallback", "交互图标兜底路径：半径150时120/150入选、150.5排除（旧写死100会漏）", () =>
        {
            ClearRuntime();
            Check(ScanRadiusPolicy.TrySetInteractIndex(2), "交互150档");
            Near(150, EnvironmentScanner.ScanRadius, "兜底前交互半径150");
            var inside = MakeInteract("图标兜底-内", 120);
            var eq = MakeInteract("图标兜底-等", 150);
            var outside = MakeInteract("图标兜底-外", 150.5);
            WorldEntityScanner.InteractableActors = new List<AActor>();
            InteractTracker.Interactables = new();
            GSG.GSPageOP.InteractPage = new GSUIPage
            {
                InteractIconDic = new Dictionary<object, object?> { [outside] = null, [eq] = null, [inside] = null },
            };
            var got = EnvironmentScanner.ScanInteractables();
            Eq("图标兜底-内,图标兜底-等", ResultNames(got), "图标兜底选中集合");
            Check(ReferenceEquals(got[0].Actor, inside) && ReferenceEquals(got[1].Actor, eq), "兜底返回对象引用正确");
        });

        Case("S59-I-fallback-only-empty", "图标兜底仍只在ECS与清单都为空时启用：有ECS结果不额外读图标、不重复选", () =>
        {
            ClearRuntime();
            Check(ScanRadiusPolicy.TrySetInteractIndex(4), "交互300档");
            var ecs = MakeInteract("已有ECS结果", 20);
            var extra = MakeInteract("图标不应被读", 100);
            WorldEntityScanner.InteractableActors = new List<AActor> { ecs };
            InteractTracker.Interactables = new();
            GSG.GSPageOP.InteractPage = new GSUIPage
            {
                InteractIconDic = new Dictionary<object, object?> { [extra] = null },
            };
            var got = EnvironmentScanner.ScanInteractables();
            Eq("已有ECS结果", ResultNames(got), "非空时兜底不启用");
            Eq(1, got.Count, "不叠加图标对象");
        });
    }

    static AActor MakeBuilding(string name, double meters, EInteractType type = EInteractType.RebirthPoint)
        => new AActor { Name = name, Location = new FVector((float)(meters * 100.0), 0, 0) };

    static List<ScanTarget> ScanBuildingsFrom(params (AActor Actor, EInteractType Type)[] entries)
    {
        InteractTracker.Interactables = entries.ToList();
        WorldEntityScanner.LandmarkActors = new List<AActor>();
        return EnvironmentScanner.ScanBuildings();
    }

    static void BuildingRun()
    {
        Case("S59-B-auto-small", "建筑自动小图：对角线7%低于80→夹取下限80；79.5/80入选、80.5排除", () =>
        {
            ClearRuntime(); ScanRadiusPolicy.ResetToDefaults();
            UseMapExact(10, "小图", 60000, 80000);
            Check(ScanRadiusPolicy.TrySetBuildingIndex(0), "建筑自动");
            Check(ScanRadiusPolicy.IsBuildingAuto, "模式是自动");
            Near(80, AutoExpected(60000, 80000), "独立预期：小图下限80");
            Near(80, MapBoundsProvider.AutomaticBuildingScanRadius, "自动缓存小图80");
            Near(80, ScanRadiusPolicy.BuildingRadiusMeters, "策略小图80");
            Near(80, EnvironmentScanner.BuildingScanRadius, "扫描器小图80");
            var inside = MakeBuilding("小图庙-内", 79.5, EInteractType.RebirthPoint);
            var eq = MakeBuilding("小图庙-等", 80, EInteractType.MeditationPoint);
            var outside = MakeBuilding("小图庙-外", 80.5, EInteractType.RebirthPoint);
            var got = ScanBuildingsFrom((outside, EInteractType.RebirthPoint), (eq, EInteractType.MeditationPoint), (inside, EInteractType.RebirthPoint));
            Eq("小图庙-内,小图庙-等", string.Join(",", got.Select(t => t.Actor!.Name)), "小图自动选中对象");
        });

        Case("S59-B-auto-regular", "建筑自动常规图：3-4-5对角=2000米，7%=140米；边界内外正确", () =>
        {
            ClearRuntime(); ScanRadiusPolicy.ResetToDefaults();
            UseMapExact(40, "常规图", 120000, 160000);
            Check(ScanRadiusPolicy.TrySetBuildingIndex(0), "建筑自动");
            Near(140, AutoExpected(120000, 160000), "独立预期：常规140");
            Near(140, EnvironmentScanner.BuildingScanRadius, "扫描器常规140");
            var inside = MakeBuilding("常规庙-内", 139.5);
            var eq = MakeBuilding("常规庙-等", 140, EInteractType.MeditationPoint);
            var outside = MakeBuilding("常规庙-外", 140.5);
            var got = ScanBuildingsFrom((eq, EInteractType.MeditationPoint), (outside, EInteractType.RebirthPoint), (inside, EInteractType.RebirthPoint));
            Eq("常规庙-内,常规庙-等", string.Join(",", got.Select(t => t.Actor!.Name)), "常规图自动选中对象");
        });

        Case("S59-B-auto-large", "建筑自动大图：对角线7%超过400→夹取上限400；399.5/400入选、400.5排除", () =>
        {
            ClearRuntime(); ScanRadiusPolicy.ResetToDefaults();
            UseMapExact(50, "大图", 480000, 640000);
            Check(ScanRadiusPolicy.TrySetBuildingIndex(0), "建筑自动");
            Near(400, AutoExpected(480000, 640000), "独立预期：大图上限400");
            Near(400, EnvironmentScanner.BuildingScanRadius, "扫描器大图400");
            var inside = MakeBuilding("大图庙-内", 399.5);
            var eq = MakeBuilding("大图庙-等", 400, EInteractType.MeditationPoint);
            var outside = MakeBuilding("大图庙-外", 400.5);
            var got = ScanBuildingsFrom((outside, EInteractType.RebirthPoint), (inside, EInteractType.RebirthPoint), (eq, EInteractType.MeditationPoint));
            Eq("大图庙-内,大图庙-等", string.Join(",", got.Select(t => t.Actor!.Name)), "大图自动选中对象");
        });

        for (int i = 0; i < BuildingFixed.Length; i++)
        {
            int index = i + 1;
            double r = BuildingFixed[i];
            Case($"S59-B-fixed-{r:0}", $"建筑固定{r:0}档：不受自动范围影响，内{r - 0.5:0.0}/等{r:0}入选、外{r + 0.5:0.0}排除", () =>
            {
                ClearRuntime();
                // 维持大图（自动上限400）作背景：固定500也不得被400截断。
                UseMapExact(50, "大图", 480000, 640000);
                Check(ScanRadiusPolicy.TrySetBuildingIndex(index), "设置建筑固定档 " + index);
                Check(!ScanRadiusPolicy.IsBuildingAuto, "固定档不是自动模式");
                Near(r, ScanRadiusPolicy.BuildingRadiusMeters, "固定档生效值");
                Near(r, EnvironmentScanner.BuildingScanRadius, "扫描器固定值");
                var inside = MakeBuilding("固定庙-内" + F1(r - 0.5), r - 0.5);
                var eq = MakeBuilding("固定庙-等" + F1(r), r, EInteractType.MeditationPoint);
                var outside = MakeBuilding("固定庙-外" + F1(r + 0.5), r + 0.5);
                var got = ScanBuildingsFrom((inside, EInteractType.RebirthPoint), (outside, EInteractType.RebirthPoint), (eq, EInteractType.MeditationPoint));
                Eq($"固定庙-内{F1(r - 0.5)},固定庙-等{F1(r)}", string.Join(",", got.Select(t => t.Actor!.Name)), "固定档选中对象");
            });
        }

        Case("S59-B-merge", "建筑两份来源合并：交互列表+ECS土地庙补充，跳过已见并保留真实位置/边界", () =>
        {
            ClearRuntime(); ScanRadiusPolicy.ResetToDefaults();
            UseMapExact(40, "常规图", 120000, 160000);
            Check(ScanRadiusPolicy.TrySetBuildingIndex(0), "建筑自动");
            var a = MakeBuilding("交互列表-独有100", 100, EInteractType.RebirthPoint);
            var outside = MakeBuilding("交互列表-外", 140.5, EInteractType.MeditationPoint);
            var c = MakeBuilding("ECS补充-120", 120, EInteractType.RebirthPoint);
            var d = MakeBuilding("ECS补充-边界140", 140, EInteractType.RebirthPoint);
            var e = MakeBuilding("ECS补充-外", 140.5, EInteractType.RebirthPoint);
            InteractTracker.Interactables = new() { (a, EInteractType.RebirthPoint), (outside, EInteractType.MeditationPoint) };
            WorldEntityScanner.LandmarkActors = new List<AActor> { a, c, d, e };
            var got = EnvironmentScanner.ScanBuildings();
            Eq("交互列表-独有100,ECS补充-120,ECS补充-边界140", string.Join(",", got.Select(t => t.Actor!.Name)), "两来源去重合并选中对象");
            Check(got.All(t => t.Distance <= 140 + 1e-9), "合并结果全部在140边界内");
        });

        Case("S59-B-cross-fixed-auto", "固定500跨图仍500（不被新图自动上限截断）；切回自动立即按新小图80过滤", () =>
        {
            ClearRuntime();
            UseMapExact(50, "大图", 480000, 640000);
            Check(ScanRadiusPolicy.TrySetBuildingIndex(6), "建筑固定500");
            Near(500, EnvironmentScanner.BuildingScanRadius, "大图固定500");
            UseMapExact(10, "小图", 60000, 80000);      // 换图：SceneMonitor 等价调用 InvalidateMapCache；选择索引不变
            Eq(6, ScanRadiusPolicy.BuildingIndex, "换图后仍固定500档");
            Near(500, EnvironmentScanner.BuildingScanRadius, "跨图固定500保持");
            var far = MakeBuilding("跨图固定-450", 450);
            var far500 = MakeBuilding("跨图固定-500", 500, EInteractType.MeditationPoint);
            var tooFar = MakeBuilding("跨图固定-500.5", 500.5);
            var gotFixed = ScanBuildingsFrom((far, EInteractType.RebirthPoint), (tooFar, EInteractType.RebirthPoint), (far500, EInteractType.MeditationPoint));
            Eq("跨图固定-450,跨图固定-500", string.Join(",", gotFixed.Select(t => t.Actor!.Name)), "小图仍按固定500选中450/500");
            Check(ScanRadiusPolicy.TrySetBuildingIndex(0), "切回自动");
            Near(80, EnvironmentScanner.BuildingScanRadius, "切回自动按当前小图80");
            var in80 = MakeBuilding("切回自动-79.5", 79.5);
            var eq80 = MakeBuilding("切回自动-80", 80);
            var out80 = MakeBuilding("切回自动-80.5", 80.5);
            var gotAuto = ScanBuildingsFrom((out80, EInteractType.RebirthPoint), (eq80, EInteractType.RebirthPoint), (in80, EInteractType.RebirthPoint));
            Eq("切回自动-79.5,切回自动-80", string.Join(",", gotAuto.Select(t => t.Actor!.Name)), "切回自动按新图选中集合");
        });
    }

    static void MapRun()
    {
        Case("S59-M-fail-150", "自动大图400→换图当前图资产失败：即使旧候选图10仍可加载也不算它，显式回退150", () =>
        {
            ClearRuntime(); ScanRadiusPolicy.ResetToDefaults();
            UseMapExact(50, "大图", 480000, 640000);
            Check(ScanRadiusPolicy.TrySetBuildingIndex(0), "建筑自动");
            Near(400, ScanRadiusPolicy.BuildingRadiusMeters, "换图前大图400");
            MapAssets.Areas.Clear();
            MapAssets.NameToId.Clear();
            // 诱饵：历史兜底候选图10仍可加载且玩家在其框内。自动档只许读当前图60的直接资产，不得拿140冒充。
            MapAssets.AddArea(10, 120000, 160000);
            GameState.CurrentLevelId = 60;
            GameState.CurrentMapName = "缺图";
            MapBoundsProvider.InvalidateMapCache();
            Near(150, ScanRadiusPolicy.BuildingRadiusMeters, "换图读失败后自动值");
            Near(150, EnvironmentScanner.BuildingScanRadius, "扫描器换图失败后150");
            Eq("自动，当前150米", ScanRadiusPolicy.BuildingDisplayText, "失败读句自动当前150");
        });

        Case("S59-M-nonfinite", "无效地图尺寸不能污染扫描和读句", () =>
        {
            ClearRuntime(); ScanRadiusPolicy.ResetToDefaults();
            foreach (double bad in new[] { double.NaN, double.PositiveInfinity })
            {
                UseMapExact(50, "异常图", bad, 640000);
                Eq("自动，当前150米", ScanRadiusPolicy.BuildingDisplayText, "非有限地图尺寸");
            }
        });
        Case("S59-M-preload", "新地图名先到、关卡编号后到时不能借用上一图的范围", () =>
        {
            ClearRuntime(); ScanRadiusPolicy.ResetToDefaults();
            UseMapExact(50, "旧图", 480000, 640000);
            Near(400, EnvironmentScanner.BuildingScanRadius, "旧值");
            GameState.CurrentMapName = "新图";
            MapAssets.NameToId["新图"] = 60;
            MapBoundsProvider.BeginMapChange();
            Near(150, EnvironmentScanner.BuildingScanRadius, "切图期间");
            MapAssets.AddArea(60, 120000, 160000);
            GameState.CurrentLevelId = 60;
            MapBoundsProvider.LevelReady();
            Near(140, EnvironmentScanner.BuildingScanRadius, "新图就绪");
        });
        Case("S59-M-cache-60s", "失败缓存：同名同号60秒内即使资产恢复也不重试；窗口后下一次主动读取才成功重算", () =>
        {
            // 上例应已留下 mapId=60/mapName=缺图 的失败缓存；若独立运行则重建。
            ClearRuntime(); ScanRadiusPolicy.ResetToDefaults();
            UseMapExact(50, "大图", 480000, 640000);
            Check(ScanRadiusPolicy.TrySetBuildingIndex(0), "建筑自动");
            Near(400, ScanRadiusPolicy.BuildingRadiusMeters, "先成功400");
            MapAssets.Areas.Clear(); MapAssets.NameToId.Clear();
            MapAssets.AddArea(10, 120000, 160000);       // 旧兜底候选在引擎里仍可加载，同样不得采用
            GameState.CurrentLevelId = 60; GameState.CurrentMapName = "缺图";
            MapBoundsProvider.InvalidateMapCache();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Near(150, ScanRadiusPolicy.BuildingRadiusMeters, "失败回150");
            int loadsAfterFailure = MapAssets.LoadRequests.Count;
            MapAssets.AddArea(60, 120000, 160000);      // 同一身份：资产后来能加载了，但还在失败缓存窗口内
            Near(150, ScanRadiusPolicy.BuildingRadiusMeters, "失败缓存窗口内仍150");
            Eq(loadsAfterFailure, MapAssets.LoadRequests.Count, "窗口内不重复尝试加载");
            int remaining = 60300 - (int)sw.ElapsedMilliseconds;
            if (remaining > 0) Thread.Sleep(remaining);
            Near(140, ScanRadiusPolicy.BuildingRadiusMeters, "60秒后现有读取入口重试成功140");
            Check(MapAssets.LoadRequests.Count > loadsAfterFailure, "恢复时确实重新加载一次");
            Console.WriteLine($"INFO S59-M-cache-60s waitedMs={sw.ElapsedMilliseconds}");
        });

        Case("S59-M-identity-recover", "地图编号暂缺(-1/空名)失败后，地图名恢复即重试：不困在只按编号的失败缓存", () =>
        {
            ClearRuntime(); ScanRadiusPolicy.ResetToDefaults();
            UseMapExact(50, "先有图", 480000, 640000);
            Check(ScanRadiusPolicy.TrySetBuildingIndex(0), "建筑自动");
            Near(400, ScanRadiusPolicy.BuildingRadiusMeters, "先解析400");
            MapAssets.Areas.Clear(); MapAssets.NameToId.Clear();
            MapAssets.AddArea(10, 120000, 160000);       // 编号/名暂缺时也不得拿历史候选图10的140
            GameState.CurrentLevelId = -1;
            GameState.CurrentMapName = "";
            MapBoundsProvider.InvalidateMapCache();
            Near(150, ScanRadiusPolicy.BuildingRadiusMeters, "编号和名都缺时150");
            int loads = MapAssets.LoadRequests.Count;
            MapAssets.AddArea(70, 120000, 160000);
            MapAssets.NameToId["恢复图"] = 70;
            GameState.CurrentMapName = "恢复图";           // 编号仍-1，只恢复地图名
            Near(140, ScanRadiusPolicy.BuildingRadiusMeters, "地图名恢复立即按新身份重试140");
            Check(MapAssets.LoadRequests.Count > loads, "恢复时重新读取地图资产");
        });

        Case("S59-M-same-id-reload", "同编号重载：不清缓存时保持旧自动值；PreLoad通知作废后同号重读新尺寸", () =>
        {
            ClearRuntime(); ScanRadiusPolicy.ResetToDefaults();
            UseMapExact(50, "同号图", 480000, 640000);
            Check(ScanRadiusPolicy.TrySetBuildingIndex(0), "建筑自动");
            Near(400, ScanRadiusPolicy.BuildingRadiusMeters, "同号图尺寸A→400");
            MapAssets.AddArea(50, 120000, 160000);         // 同号资产尺寸变了，但未到换图失效时仍用已成功缓存
            Near(400, ScanRadiusPolicy.BuildingRadiusMeters, "未失效前保持缓存400");
            MapBoundsProvider.InvalidateMapCache();        // SceneMonitor.OnEvtPreLoadMap 同一入口
            Near(140, ScanRadiusPolicy.BuildingRadiusMeters, "同号重载失效后重新解析140");
        });
    }

    static void TeleportRun()
    {
        Case("S59-T-boundary-success", "传送同图判断保持原逻辑：边界内3500米（>3km兜底）判同图，边界外不判同图，活实体始终同图", () =>
        {
            ClearRuntime(); ScanRadiusPolicy.ResetToDefaults();
            MapAssets.Areas.Clear(); MapAssets.NameToId.Clear();
            MapAssets.AddArea(50, 800000, 800000);
            GameState.CurrentLevelId = 50; GameState.CurrentMapName = "边界大图";
            WkUtils.ControlledPawn = _player;
            MapBoundsProvider.InvalidateMapCache();
            Check(ScanRadiusPolicy.TrySetBuildingIndex(0), "建筑自动");
            Near(400, ScanRadiusPolicy.BuildingRadiusMeters, "大图自动400（同时不影响边界）");
            Check(MapBoundsProvider.IsSameMap(new FVector(350000, 0, 0), "", false), "边界内3500米判同图（旧3km兜底会判否，证明走的是地图边界）");
            Check(!MapBoundsProvider.IsSameMap(new FVector(450000, 0, 0), "", false), "边界外4500米不判同图");
            Check(MapBoundsProvider.IsSameMap(new FVector(9999999, 0, 0), "远处活实体", true), "活实体目标同图放行不变");
            var s = MakeBuilding("自动边界-内", 399.5);
            var o = MakeBuilding("自动边界-外", 400.5);
            var got = ScanBuildingsFrom((o, EInteractType.RebirthPoint), (s, EInteractType.RebirthPoint));
            Eq("自动边界-内", string.Join(",", got.Select(t => t.Actor!.Name)), "自动扫描边界选择");
        });

        Case("S59-T-autofail-unchanged", "建筑自动失败不改同图边界缓存：同号图自动从400失败回150后，IsSameMap仍按旧边界判3500米同图/4500米不同图", () =>
        {
            // 上一例已成功解析同号图边界；这里确保状态一致后再触发建筑自动失败。
            ClearRuntime(); ScanRadiusPolicy.ResetToDefaults();
            MapAssets.Areas.Clear(); MapAssets.NameToId.Clear();
            MapAssets.AddArea(50, 800000, 800000);
            GameState.CurrentLevelId = 50; GameState.CurrentMapName = "边界大图";
            WkUtils.ControlledPawn = _player;
            MapBoundsProvider.InvalidateMapCache();
            Check(ScanRadiusPolicy.TrySetBuildingIndex(0), "建筑自动");
            Near(400, ScanRadiusPolicy.BuildingRadiusMeters, "先自动400");
            Check(MapBoundsProvider.IsSameMap(new FVector(350000, 0, 0), "", false), "自动成功后旧边界3500米同图");
            MapAssets.Areas.Clear();                       // 同号图资产暂缺
            MapBoundsProvider.InvalidateMapCache();        // 只应失效建筑自动；不触碰传送边界缓存
            Near(150, ScanRadiusPolicy.BuildingRadiusMeters, "自动失败回150");
            Check(MapBoundsProvider.IsSameMap(new FVector(350000, 0, 0), "", false), "自动失败后同号旧边界仍判3500米同图（不得被半径失败清掉）");
            Check(!MapBoundsProvider.IsSameMap(new FVector(450000, 0, 0), "", false), "自动失败后旧边界外仍不同图");
        });
    }

    static void CrossCuttingRun()
    {
        Case("S59-X-no-scan-on-setting", "调范围/读菜单不自动扫描、不导航、不锁定：枚举计数保持0，仅主动调用Scan才增加", () =>
        {
            ClearRuntime(); ScanRadiusPolicy.ResetToDefaults();
            MapAssets.Reset(); WkUtils.ControlledPawn = _player;
            DeleteConfig(); MapBoundsProvider.InvalidateMapCache();
            var nav = ReloadFromDisk();
            WorldEntityScanner.ResetForTest();
            FollowLock.Scanned.Clear();
            int fr0 = WorldEntityScanner.FreshCalls, in0 = WorldEntityScanner.InteractableCalls, la0 = WorldEntityScanner.LandmarkCalls;
            foreach (var d in new[] { Enemy(nav), Interact(nav), Building(nav) })
            {
                for (int i = 0; i < 3; i++) { SettingsRegistry.CycleNext(d); SettingsRegistry.ValueText(d); Render(nav, d); }
            }
            Eq(fr0, WorldEntityScanner.FreshCalls, "设置/读句不调用怪物枚举");
            Eq(in0, WorldEntityScanner.InteractableCalls, "设置/读句不调用交互ECS枚举");
            Eq(la0, WorldEntityScanner.LandmarkCalls, "设置/读句不调用建筑地标枚举");
            Eq(0, FollowLock.Scanned.Count, "设置/读句不触发锁定回调");
            Eq(fr0 + 0, WorldEntityScanner.FreshCalls, "没有任何后台扫描补量");
        });

        Case("S59-X-source-guard", "源码守卫：扫描六处比较全用本次局部生效半径；新增策略/设置文件无定时器、线程、任务、订阅或模拟输入", () =>
        {
            string mod = SourceInputs.ModRoot;
            string scanner = File.ReadAllText(Path.Combine(mod, "BM", "Navigation", "EnvironmentScanner.cs"), Encoding.UTF8);
            Check(!scanner.Contains("const double ScanRadius") && !scanner.Contains("const double EnemyScanRadius"), "旧固定 const 必须消失");
            Check(!scanner.Contains("dist > ScanRadius") && !scanner.Contains("dist > EnemyScanRadius") && !scanner.Contains("dist > BuildingScanRadius"), "不得残留按旧固定/共享属性直接比较的阈值");
            Eq(6, Count(scanner, "if (dist > radius) continue;"), "六处距离判断全部改为局部radius（交互3+怪1+建筑2）");
            Eq(1, Count(scanner, "double radius = ScanRadius;"), "交互本次扫描取一次生效值");
            Eq(1, Count(scanner, "double radius = EnemyScanRadius;"), "怪物本次扫描取一次生效值");
            Eq(1, Count(scanner, "double radius = BuildingScanRadius;"), "建筑本次扫描取一次生效值");
            Check(scanner.Contains("EnvironmentScanner.BuildingScanRadius => ScanRadiusPolicy.BuildingRadiusMeters") || scanner.Contains("BuildingScanRadius => ScanRadiusPolicy.BuildingRadiusMeters"), "建筑属性走策略");
            string policy = File.ReadAllText(Path.Combine(mod, "BM", "Navigation", "ScanRadiusPolicy.cs"), Encoding.UTF8);
            string settings = File.ReadAllText(Path.Combine(mod, "A11yMod", "ScanRadiusSettings.cs"), Encoding.UTF8);
            foreach (var forbidden in new[] { "System.Threading", "System.Timers", "new Timer", "Task.Run", "Thread.Sleep", "OnUpdate", "RunOnGameThread", "InputInject", "SendInput", "AddHandler" })
            {
                Check(!policy.Contains(forbidden, StringComparison.Ordinal), "ScanRadiusPolicy 禁止出现：" + forbidden);
                Check(!settings.Contains(forbidden, StringComparison.Ordinal), "ScanRadiusSettings 禁止出现：" + forbidden);
            }
            Check(!policy.Contains("+=") && !settings.Contains("+="), "新增文件没有事件 += 订阅");
            Check(!policy.Contains("A11yTolk") && !policy.Contains("A11yMod"), "BM半径策略不直接发声、不依赖A11yMod");
            string wiredRegistry = File.ReadAllText(Path.Combine(SourceInputs.WiringRoot, "A11yMod", "SettingsRegistry.cs"), Encoding.UTF8);
            string wiredScene = File.ReadAllText(Path.Combine(SourceInputs.WiringRoot, "BM", "SceneMonitor.cs"), Encoding.UTF8);
            Check(wiredRegistry.Contains("ScanRadiusSettings.Register(nav);"), "接线镜像真实登记三个条目");
            Check(wiredScene.Contains("MapBoundsProvider.BeginMapChange();") && wiredScene.Contains("MapBoundsProvider.LevelReady();"), "换图PreLoad最小接线存在");
            Check(wiredScene.Contains("MapBoundsProvider.InvalidateMapCache();\n    }") || wiredScene.Contains("MapBoundsProvider.InvalidateMapCache();\r\n    }"), "SceneMonitor.Stop卸载清理接线存在");
            // 源码位置仅佐证接线；实际行为由本检查直接链接的方法和镜像构建证据承担。
            foreach (var key in new[] { ScanRadiusSettings.EnemyKey, ScanRadiusSettings.InteractKey, ScanRadiusSettings.BuildingKey })
                Check(wiredRegistry.Contains("ScanRadiusSettings.Register(nav)") && settings.Contains(key), "新键登记来源");
        });
    }

    static int Count(string text, string needle)
    {
        int n = 0, at = 0;
        while ((at = text.IndexOf(needle, at, StringComparison.Ordinal)) >= 0) { n++; at += needle.Length; }
        return n;
    }

    // ── 来源指纹 ────────────────────────────────────────────────

    static bool Audit(string when, out string error)
    {
        error = "";
        try
        {
            foreach (var row in SourceInputs.Sources)
            {
                string root = row.Scope == "M" ? SourceInputs.ModRoot : SourceInputs.WiringRoot;
                string path = Path.Combine(root, row.Path.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(path)) { error = $"{when} missing {path}"; return false; }
                string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
                if (!string.Equals(hash, row.Sha256, StringComparison.OrdinalIgnoreCase)) { error = $"{when} changed {path} expected={row.Sha256} actual={hash}"; return false; }
            }
            Console.WriteLine($"SOURCE_OK {when} files={SourceInputs.Sources.Length} modRoot={SourceInputs.ModRoot} wiringRoot={SourceInputs.WiringRoot}");
            return true;
        }
        catch (Exception ex) { error = when + " " + ex.Message; return false; }
    }
}
