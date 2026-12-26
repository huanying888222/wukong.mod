using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace QuickItemResultCheck;

internal static class Program
{
    static int Main(string[] args)
    {
        string? jsonPath = null;
        HashSet<string>? only = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--json" && i + 1 < args.Length) jsonPath = args[++i];
            else if (args[i] == "--only" && i + 1 < args.Length)
                only = new HashSet<string>(args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            else
            {
                Console.Error.WriteLine("未知参数：" + args[i]);
                return 4;
            }
        }

        BindingCases.Register();
        UsageCases.Register();
        LifecycleCases.Register();
        var cases = Registry.All.Where(c => only == null || only.Contains(c.Id)).ToList();
        if (cases.Count == 0 || cases.Count != (only?.Count ?? 98) || cases.Select(c => c.Id).Distinct().Count() != cases.Count)
        {
            Console.Error.WriteLine("没有匹配的用例");
            return 4;
        }

        var results = new List<Dictionary<string, object?>>();
        int passed = 0, failed = 0;
        var total = Stopwatch.StartNew();
        foreach (var c in cases)
        {
            var sw = Stopwatch.StartNew();
            string status;
            string message = "";
            try
            {
                c.Body();
                status = "PASS";
                passed++;
                Console.WriteLine("PASS " + c.Id + " " + c.Title);
            }
            catch (Exception ex)
            {
                status = "FAIL";
                failed++;
                message = ex is CheckFailed ? ex.Message : ex.GetType().Name + ": " + ex.Message;
                if (WkAccess.A11y.A11yLog.WarningLines.Count > 0)
                    message += " | WARN=" + string.Join(" || ", WkAccess.A11y.A11yLog.WarningLines.Take(2));
                Console.WriteLine("FAIL " + c.Id + " " + c.Title + " :: " + message);
            }
            sw.Stop();
            results.Add(new Dictionary<string, object?>
            {
                ["id"] = c.Id, ["title"] = c.Title, ["status"] = status,
                ["message"] = message, ["elapsedMs"] = sw.ElapsedMilliseconds
            });
        }
        total.Stop();
        Console.WriteLine("RESULT total=" + cases.Count + " passed=" + passed + " failed=" + failed + " elapsedMs=" + total.ElapsedMilliseconds);
        if (jsonPath != null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(jsonPath))!);
            var payload = new Dictionary<string, object?>
            {
                ["tool"] = "QuickItemResultCheck",
                ["total"] = cases.Count,
                ["passed"] = passed,
                ["failed"] = failed,
                ["elapsedMs"] = total.ElapsedMilliseconds,
                ["results"] = results
            };
            File.WriteAllText(jsonPath, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        }
        // 反向故障脚本要求行为失败稳定为 3；工具/参数错误 4；全通过 0。
        return failed == 0 ? 0 : 3;
    }
}
