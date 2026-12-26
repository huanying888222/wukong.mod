using System.Text.Json;
using System.Text.Json.Serialization;

namespace EquipChangeCheck;

internal sealed class CheckResult
{
    public string Label { get; set; } = "";
    public string Expected { get; set; } = "";
    public string Actual { get; set; } = "";
    public bool Pass { get; set; }
}

internal sealed class Probe
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Input { get; init; } = "";
    public List<CheckResult> Checks { get; } = new();

    public void Eq(string label, string expected, string actual)
        => Checks.Add(new CheckResult { Label = label, Expected = expected, Actual = actual, Pass = expected == actual });

    public void True(string label, bool actual, string expected = "true")
        => Checks.Add(new CheckResult { Label = label, Expected = expected, Actual = actual ? "true" : "false", Pass = actual });
}

internal sealed class CaseReport
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Input { get; set; } = "";
    public string Expected { get; set; } = "";
    public string Actual { get; set; } = "";
    public bool Pass { get; set; }
    public List<CheckResult> Checks { get; set; } = new();
}

internal sealed class RunReport
{
    public string Tool { get; set; } = "EquipChangeCheck";
    public int Executed { get; set; }
    public int Passed { get; set; }
    public int Failed { get; set; }
    public int Assertions { get; set; }
    public int AssertionsPassed { get; set; }
    public int AssertionsFailed { get; set; }
    public List<CaseReport> Cases { get; set; } = new();
}

internal static partial class Program
{
    static readonly Dictionary<string, Action<Probe>> Cases = new(StringComparer.Ordinal);
    static readonly Dictionary<string, (string Name, string Input)> Meta = new(StringComparer.Ordinal);

    static void Add(string id, string name, string input, Action<Probe> run)
    {
        Cases.Add(id, run);
        Meta.Add(id, (name, input));
    }

    static GamePlayer Begin(params WornEquip[] worn)
    {
        var player = Lab.NewPlayer(1);
        Lab.Worn(player, worn);
        EquipChangeAnnouncer.Start();
        return player;
    }

    static void DefineA()
    {
        Lab.Suit(10, "齐天套装", 2, 4);
        for (int id = 101; id <= 106; id++) Lab.Equip(id, 10);
        Lab.Suit(20, "行者套装", 2, 4);
        for (int id = 201; id <= 206; id++) Lab.Equip(id, 20);
        Lab.Suit(30, "异档套装", 2, 6);
        for (int id = 301; id <= 306; id++) Lab.Equip(id, 30);
        Lab.Suit(40, "三阶套装", 3);
        for (int id = 401; id <= 405; id++) Lab.Equip(id, 40);
        Lab.Equip(501, 0, BtlB1.EquipPosition.Head);
        Lab.Equip(502, 0, BtlB1.EquipPosition.Head);
    }

    static WornEquip P(int id) => Lab.Piece(id, (ulong)id + 1000);
    static WornEquip[] Pcs(params int[] ids) => ids.Select(P).ToArray();

    static int Main(string[] args)
    {
        EquipChangeAnnouncer.OnAnnounce += text => TestLog.Speaks.Add(text);
        RegisterSuitCases();
        RegisterStateCases();
        RegisterResponseCases();
        RegisterDecoderCases();
        RegisterFocusCases();
        RegisterWeaponCases();
        RegisterIntegration();

        string? output = null;
        var selected = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--out" && i + 1 < args.Length) output = args[++i];
            else if (args[i] == "--case" && i + 1 < args.Length)
                selected.AddRange(args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            else
            {
                Console.Error.WriteLine("用法: EquipChangeCheck [--out results.json] [--case A01,A02]");
                return 4;
            }
        }
        if (selected.Count == 0) selected.AddRange(Cases.Keys);
        var ids = selected.Select(x => x.ToUpperInvariant()).ToList();
        if (ids.Count != ids.Distinct(StringComparer.Ordinal).Count() || ids.Any(id => !Cases.ContainsKey(id)))
        {
            Console.Error.WriteLine("包含未知或重复的场景编号");
            return 4;
        }

        var report = new RunReport();
        foreach (string id in ids)
        {
            Lab.Reset();
            var probe = new Probe { Id = id, Name = Meta[id].Name, Input = Meta[id].Input };
            try
            {
                Cases[id](probe);
            }
            catch (Exception ex)
            {
                probe.Checks.Add(new CheckResult { Label = "用例未抛异常", Expected = "正常完成", Actual = ex.GetType().Name + ": " + ex.Message, Pass = false });
            }
            bool pass = probe.Checks.Count > 0 && probe.Checks.All(c => c.Pass);
            var result = new CaseReport
            {
                Id = id,
                Name = probe.Name,
                Input = probe.Input,
                Expected = string.Join("；", probe.Checks.Select(c => c.Label + "=" + c.Expected)),
                Actual = string.Join("；", probe.Checks.Select(c => c.Label + "=" + c.Actual)),
                Pass = pass,
                Checks = probe.Checks,
            };
            report.Cases.Add(result);
            report.Executed++;
            if (pass) report.Passed++; else report.Failed++;
            report.Assertions += probe.Checks.Count;
            report.AssertionsPassed += probe.Checks.Count(c => c.Pass);
            report.AssertionsFailed += probe.Checks.Count(c => !c.Pass);

            Console.WriteLine("[" + id + "] " + (pass ? "通过" : "失败") + " " + probe.Name);
            Console.WriteLine("  输入: " + probe.Input);
            foreach (var check in probe.Checks)
            {
                if (!check.Pass)
                    Console.WriteLine("  断言失败 [" + check.Label + "] 期望=" + check.Expected + " 实际=" + check.Actual);
            }
            Console.WriteLine("  整句: " + string.Join(" | ", TestLog.Speaks.DefaultIfEmpty("静默")));
        }
        Console.WriteLine("EquipChangeCheck：执行 " + report.Executed + "，通过 " + report.Passed + "，失败 " + report.Failed
                          + "；断言 " + report.AssertionsPassed + "/" + report.Assertions + " 通过");
        if (!string.IsNullOrEmpty(output))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }));
        }
        return report.Failed == 0 ? 0 : 3;
    }
}
