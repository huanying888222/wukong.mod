using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using BtlShare;
using b1;
using WkAccess.BM.Battle;

namespace StatusOnsetCheck;

internal sealed class CaseDef
{
    internal string Id = "", Name = "";
    internal Action<CaseContext> Body = _ => { };
}

public sealed class StepDto
{
    public string Label { get; set; } = "";
    public string ActualOutput { get; set; } = "";
    public string ExpectedOutput { get; set; } = "";
}

public sealed class SlotDto
{
    public string Name { get; set; } = "";
    public int AddCalls { get; set; }
    public int AddStored { get; set; }
    public int RemoveCalls { get; set; }
    public int RemoveSucceeded { get; set; }
    public int Effective { get; set; }
}

public sealed class CaseDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Passed { get; set; }
    public string Error { get; set; } = "";
    public string LogTail { get; set; } = "";
    public List<StepDto> Steps { get; set; } = new();
    public List<SlotDto> ActiveSlots { get; set; } = new();
    public List<SlotDto> StoppedSlots { get; set; } = new();
}

public sealed class ResultDto
{
    public string Result { get; set; } = "";
    public string Label { get; set; } = "";
    public string GeneratedAt { get; set; } = "";
    public string ProductionSource { get; set; } = "";
    public string ProductionSha256 { get; set; } = "";
    public int Total { get; set; }
    public int Passed { get; set; }
    public int Failed { get; set; }
    public bool SourceAuditPassed { get; set; }
    public List<string> SourceAudit { get; set; } = new();
    public List<CaseDto> Cases { get; set; } = new();
}

internal static class Program
{
    static readonly (EAbnormalStateType Type, string Name)[] Abnormals =
    {
        (EAbnormalStateType.Abnormal_Poison, "中毒"),
        (EAbnormalStateType.Abnormal_Burn, "着火"),
        (EAbnormalStateType.Abnormal_Freeze, "冰冻"),
        (EAbnormalStateType.Abnormal_Thunder, "雷蛰")
    };

    static readonly (StatusOnset.SpecialKind Kind, string Name, int IdA, int IdB, EBuffSourceType Source)[] Specials =
    {
        (StatusOnset.SpecialKind.Voice, "魔音", TestCatalog.VoiceA, TestCatalog.VoiceB, EBuffSourceType.MFOverlapEvent),
        (StatusOnset.SpecialKind.Gold, "金光阵", TestCatalog.GoldA, TestCatalog.GoldB, EBuffSourceType.SkillInsts),
        (StatusOnset.SpecialKind.Lava, "熔岩灼伤", TestCatalog.LavaA, TestCatalog.LavaB, EBuffSourceType.EnvironmentSurfaceEffect)
    };

    static CaseDef Case(string id, string name, Action<CaseContext> body) =>
        new() { Id = id, Name = name, Body = body };

    static string OneLine(IEnumerable<string> texts)
    {
        var a = texts.ToArray();
        return a.Length == 0 ? "（静默）" : string.Join(" / ", a.Select(x => "“" + x + "”"));
    }

    static string SlotLine(IEnumerable<SlotInfo> slots)
    {
        return string.Join("; ", slots.Select(s =>
            $"{s.Name} add={s.AddCalls}/{s.AddStored} remove={s.RemoveCalls}/{s.RemoveSucceeded} eff={s.Effective}"));
    }

    static IEnumerable<string> FormatSnapshot(IEnumerable<SlotInfo> slots, string title)
    {
        var all = slots.ToList();
        yield return title + " 有效监听合计=" + all.Sum(x => x.Effective) +
            " 订阅调用/成功落表=" + all.Sum(x => x.AddCalls) + "/" + all.Sum(x => x.AddStored) +
            " 退订调用/成功移除=" + all.Sum(x => x.RemoveCalls) + "/" + all.Sum(x => x.RemoveSucceeded);
        foreach (var g in all.GroupBy(x => x.Name.Substring(0, x.Name.LastIndexOf('/'))))
        {
            if (g.Key == "scene")
            {
                yield return $"    scene*（12类场景生命周期合计） add={g.Sum(x => x.AddCalls)}/{g.Sum(x => x.AddStored)} " +
                    $"remove={g.Sum(x => x.RemoveCalls)}/{g.Sum(x => x.RemoveSucceeded)} eff={g.Sum(x => x.Effective)}";
                continue;
            }
            foreach (var s in g) yield return "    " + SlotLine(new[] { s });
        }
    }

    static List<CaseDto> RunAll(string label, string sourceFile)
    {
        var definitions = BuildCases();
        var results = new List<CaseDto>();
        foreach (var def in definitions)
        {
            StatusOnset.Stop();
            var sim = new Simulation();
            Simulation.Active = sim;
            var ctx = new CaseContext(sim);
            var dto = new CaseDto { Id = def.Id, Name = def.Name };
            try
            {
                def.Body(ctx);
                dto.Passed = true;
            }
            catch (CaseFailure ex)
            {
                dto.Error = ex.Message;
            }
            catch (Exception ex)
            {
                dto.Error = ex.GetType().Name + ": " + ex.Message;
                File.AppendAllText(Path.Combine(ReportDir!, "unexpected-errors.log"),
                    $"[{def.Id}] {ex}\r\n", Encoding.UTF8);
            }
            dto.Steps = ctx.Steps.Select(s => new StepDto
            {
                Label = s.Label, ActualOutput = OneLine(s.Outputs), ExpectedOutput = OneLine(s.Expected)
            }).ToList();
            dto.ActiveSlots = sim.SnapshotSlots().Select(ToDto).ToList();
            try { StatusOnset.Stop(); }
            catch (Exception ex) { dto.Error += " 收尾Stop异常: " + ex.Message; }
            dto.StoppedSlots = sim.SnapshotSlots().Select(ToDto).ToList();
            if (dto.Passed && dto.StoppedSlots.Any(x => x.Effective != 0))
            {
                dto.Passed = false;
                dto.Error = "停止后仍有有效监听: " + string.Join(", ", dto.StoppedSlots.Where(x => x.Effective != 0).Select(x => x.Name + "=" + x.Effective));
            }
            if (!string.IsNullOrEmpty(dto.Error)) dto.Passed = false;
            if (!dto.Passed)
                dto.LogTail = string.Join("\n", sim.Logs.Concat(sim.Warnings).TakeLast(20));
            results.Add(dto);
            Simulation.Active = null;
        }
        StatusOnset.Stop();
        return results;
    }

    static SlotDto ToDto(SlotInfo s) => new()
    {
        Name = s.Name, AddCalls = s.AddCalls, AddStored = s.AddStored,
        RemoveCalls = s.RemoveCalls, RemoveSucceeded = s.RemoveSucceeded, Effective = s.Effective
    };

    static string? ReportDir;
    static string? SourceFile;

    public static int Main(string[] args)
    {
        string label = "clean";
        ReportDir = null;
        SourceFile = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--report-dir" && i + 1 < args.Length) ReportDir = Path.GetFullPath(args[++i]);
            else if (args[i] == "--label" && i + 1 < args.Length) label = args[++i];
            else if (args[i] == "--production-file" && i + 1 < args.Length) SourceFile = Path.GetFullPath(args[++i]);
        }
        if (ReportDir == null || SourceFile == null)
        {
            Console.Error.WriteLine("用法: StatusOnsetCheck --report-dir DIR --production-file FILE [--label LABEL]");
            return 4;
        }
        try
        {
            Directory.CreateDirectory(ReportDir);
            var audit = SourceAudit.Run(SourceFile);
            var policy = SourceAudit.Run(Path.Combine(new FileInfo(SourceFile).Directory!.Parent!.Parent!.FullName, "A11yMod", "Features", "Control", "StatusOnsetPolicy.cs"));
            audit.Passed &= policy.Passed;
            audit.Lines.AddRange(policy.Lines);
            File.WriteAllLines(Path.Combine(ReportDir, "source-audit.txt"), audit.Lines, Encoding.UTF8);
            var cases = RunAll(label, SourceFile);
            int passed = cases.Count(x => x.Passed);
            string result = cases.Count > 0 && passed == cases.Count && audit.Passed ? "PASS" : "FAIL";
            var dto = new ResultDto
            {
                Result = result, Label = label, GeneratedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                ProductionSource = SourceFile, ProductionSha256 = SourceAudit.Sha256(SourceFile),
                Total = cases.Count, Passed = passed, Failed = cases.Count - passed,
                SourceAuditPassed = audit.Passed, SourceAudit = audit.Lines, Cases = cases
            };
            WriteOutputs(ReportDir, dto);
            Console.WriteLine($"StatusOnsetCheck RESULT: {result}; cases={dto.Total}; passed={dto.Passed}; failed={dto.Failed}; sourceAudit={audit.Passed}");
            foreach (var f in cases.Where(x => !x.Passed))
                Console.WriteLine($"FAIL {f.Id} {f.Name}: {f.Error}");
            Console.WriteLine("报告: " + Path.Combine(ReportDir, "report.txt"));
            return result == "PASS" ? 0 : 3;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("StatusOnsetCheck 工具失败: " + ex);
            return 4;
        }
    }

    static void WriteOutputs(string dir, ResultDto dto)
    {
        var r = new List<string>
        {
            "AD659 第二批学生6 第43/45项 StatusOnsetCheck 行为回放报告",
            "标签: " + dto.Label + "  生成: " + dto.GeneratedAt,
            "生产源: " + dto.ProductionSource,
            "生产源 SHA-256: " + dto.ProductionSha256,
            "范围: 直接链接正式 StatusOnset.cs；游戏通知、角色/效果、数据行、读屏、日志由独立替身模拟。",
            "说明: 测试行号 710xxx 仅是替身编号，不是游戏 BuffID；真机通知标识仍待采集。",
            "RESULT: " + dto.Result + "  用例=" + dto.Total + "  通过=" + dto.Passed + "  失败=" + dto.Failed,
            ""
        };
        var stepsTsv = new List<string> { "case\tresult\tstep\tactual_output\texpected_output" };
        var subsTsv = new List<string> { "case\tstage\tclass\tadd_calls\tadd_stored\tremove_calls\tremove_succeeded\teffective" };
        foreach (var c in dto.Cases)
        {
            r.Add((c.Passed ? "[PASS] " : "[FAIL] ") + c.Id + " " + c.Name);
            if (!c.Passed) r.Add("    失败断言: " + c.Error);
            if (!c.Passed && c.LogTail.Length > 0) r.Add("    日志尾部: " + c.LogTail.Replace("\n", "\n      "));
            foreach (var s in c.Steps)
            {
                r.Add("    " + s.Label + " -> " + s.ActualOutput + (s.ActualOutput == s.ExpectedOutput ? "" : "  [期望 " + s.ExpectedOutput + "]"));
                stepsTsv.Add(string.Join("\t", new[] { c.Id, c.Passed ? "PASS" : "FAIL", CleanTsv(s.Label), s.ActualOutput, s.ExpectedOutput }));
            }
            foreach (var line in FormatSnapshot(c.ActiveSlots.Select(x => FromDto(x)), "  活跃期末"))
                r.Add(line);
            foreach (var line in FormatSnapshot(c.StoppedSlots.Select(x => FromDto(x)), "  停止之后"))
                r.Add(line);
            foreach (var s in c.ActiveSlots) subsTsv.Add(string.Join("\t", new[] { c.Id, "active", s.Name, s.AddCalls.ToString(), s.AddStored.ToString(), s.RemoveCalls.ToString(), s.RemoveSucceeded.ToString(), s.Effective.ToString() }));
            foreach (var s in c.StoppedSlots) subsTsv.Add(string.Join("\t", new[] { c.Id, "stopped", s.Name, s.AddCalls.ToString(), s.AddStored.ToString(), s.RemoveCalls.ToString(), s.RemoveSucceeded.ToString(), s.Effective.ToString() }));
            r.Add("");
        }
        r.Add("===== 无新增定时任务/帧回调的源码审计（只作补充，不替代行为回放）=====");
        r.AddRange(dto.SourceAudit);
        r.Add("");
        r.Add("RESULT: " + dto.Result);
        File.WriteAllLines(Path.Combine(dir, "report.txt"), r, Encoding.UTF8);
        File.WriteAllLines(Path.Combine(dir, "steps.tsv"), stepsTsv, Encoding.UTF8);
        File.WriteAllLines(Path.Combine(dir, "subscriptions.tsv"), subsTsv, Encoding.UTF8);
        var json = JsonSerializer.Serialize(dto, new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        File.WriteAllText(Path.Combine(dir, "results.json"), json, new UTF8Encoding(false));
    }

    static string CleanTsv(string s) => s.Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
    static SlotInfo FromDto(SlotDto s) => new()
    {
        Name = s.Name, AddCalls = s.AddCalls, AddStored = s.AddStored, RemoveCalls = s.RemoveCalls,
        RemoveSucceeded = s.RemoveSucceeded, Effective = s.Effective
    };

    static List<CaseDef> BuildCases()
    {
        var list = new List<CaseDef>();

        // 四灾：每项都在一份全新替身中走完六拍，包含真实的“刷新仍发最终触发通知”路径。
        foreach (var entry in Abnormals)
        {
            var type = entry.Type;
            string name = entry.Name;
            list.Add(Case("F43-" + type, name + "：未生效→首次→重复→持续→解除→再生效", c =>
            {
                var actor = c.Sim.AddActorWithControl();
                c.Silent("启用：仅订事件", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
                c.Silent("未生效：只积累，尚无最终效果通知", () => { });
                c.Step("首次：进入最终效果", () => c.Sim.TriggerAbnormalFinal(actor, type, 8001), name);
                c.Silent("重复：同一最终效果再次触发（刷新）", () =>
                {
                    c.Sim.RefreshAbnormal(actor, type, 8001);
                    c.Sim.RefreshAbnormal(actor, type, 8001);
                });
                c.Silent("持续：扣血/时间经过不产生新通知", () => { });
                c.Silent("解除：AbnormalRemoved 不播报", () => c.Sim.RemoveAbnormal(actor, type));
                c.Silent("解除后重复/陈旧解除通知不播报", () => c.Sim.NotifyAbnormalRemovedOnly(actor, type));
                c.Step("解除后再次进入最终效果", () => c.Sim.TriggerAbnormalFinal(actor, type, 8002), name);
            }));
        }

        // 45：每项走未生效（被免疫未进字典）、实际新增、刷新/重复通知、持续、解除、再生效。
        foreach (var entry in Specials)
        {
            var kind = entry.Kind;
            int id = entry.IdA;
            var source = entry.Source;
            string name = entry.Name;
            list.Add(Case("F45-" + kind, name + "：未生效→首次→重复→持续→解除→再生效", c =>
            {
                var actor = c.Sim.AddActorWithControl();
                c.Silent("启用：仅订事件", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
                c.Silent("未生效：免疫拒绝原始添加请求，字典无实例", () => c.Sim.RejectBuffRequest(id));
                c.Step("首次：字典实际新增有效实例", () => c.Sim.AddBuff(actor, id, source), name);
                c.Silent("刷新：同 ID 续时/叠层，不触发字典新增", () =>
                {
                    c.Sim.RefreshBuff(actor, id);
                    c.Sim.RefreshBuff(actor, id);
                });
                c.Silent("重复：即使重送字典新增通知也不重报", () => c.Sim.RaiseBuffAddedOnly(actor, id, source));
                c.Silent("持续：周期扣血/时间推进无新增通知", () => c.Sim.TickBuff(actor, id, 1f));
                c.Silent("解除：最后一份实际移除不播报", () => c.Sim.RemoveBuff(actor, id));
                c.Silent("解除后重复/陈旧移除通知不播报", () => c.Sim.NotifyBuffRemovedOnly(actor, id));
                c.Step("解除后再次实际新增", () => c.Sim.AddBuff(actor, id, source), name);
            }));
        }

        list.Add(Case("B-Abnormal", "初始化时已有四灾：不补报；清除后再生效才报", c =>
        {
            var actor = c.Sim.AddActorWithControl();
            foreach (var a in Abnormals) c.Sim.SeedAbnormal(actor, a.Type);
            c.Silent("同角色重新初始化：已有四种最终状态全部静默", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            c.Silent("初始化后四种刷新通知全部静默", () =>
            {
                foreach (var a in Abnormals) c.Sim.RefreshAbnormal(actor, a.Type);
            });
            foreach (var a in Abnormals)
            {
                c.Silent("清除已有 " + a.Name + " 不报", () => c.Sim.RemoveAbnormal(actor, a.Type));
                c.Step("清除后再次进入 " + a.Name, () => c.Sim.TriggerAbnormalFinal(actor, a.Type), a.Name);
            }
        }));

        list.Add(Case("B-Special", "初始化时已有三种特殊状态：不补报；解除后再生效才报", c =>
        {
            var actor = c.Sim.AddActorWithControl();
            foreach (var s in Specials) c.Sim.InsertBuff(actor, s.IdA, s.Source);
            c.Silent("同角色重新初始化：已有魔音/金光阵/熔岩灼伤全部静默", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            c.Silent("初始化后已有实例的重复添加通知仍静默", () =>
            {
                foreach (var s in Specials) c.Sim.RaiseBuffAddedOnly(actor, s.IdA, s.Source);
            });
            foreach (var s in Specials)
            {
                c.Silent("解除已有 " + s.Name + " 不报", () => c.Sim.RemoveBuff(actor, s.IdA));
                c.Step("解除后再次新增 " + s.Name, () => c.Sim.AddBuff(actor, s.IdA, s.Source), s.Name);
            }
        }));

        list.Add(Case("C-Abnormal", "四灾并存：独立防重、独立解除与再生效", c =>
        {
            var actor = c.Sim.AddActorWithControl();
            c.Silent("启用", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            foreach (var a in Abnormals)
                c.Step("首次 " + a.Name, () => c.Sim.TriggerAbnormalFinal(actor, a.Type), a.Name);
            c.Silent("四灾同时刷新均不重报", () =>
            {
                foreach (var a in Abnormals) c.Sim.RefreshAbnormal(actor, a.Type);
            });
            c.Silent("仅解除雷蛰不报，其他仍在", () => c.Sim.RemoveAbnormal(actor, EAbnormalStateType.Abnormal_Thunder));
            c.Silent("其他三灾刷新不受雷蛰解除影响", () =>
            {
                c.Sim.RefreshAbnormal(actor, EAbnormalStateType.Abnormal_Poison);
                c.Sim.RefreshAbnormal(actor, EAbnormalStateType.Abnormal_Burn);
                c.Sim.RefreshAbnormal(actor, EAbnormalStateType.Abnormal_Freeze);
            });
            c.Step("雷蛰解除后再次生效", () => c.Sim.TriggerAbnormalFinal(actor, EAbnormalStateType.Abnormal_Thunder), "雷蛰");
        }));

        list.Add(Case("C-Special", "三种特殊状态并存：各报一次，互不吞并", c =>
        {
            var actor = c.Sim.AddActorWithControl();
            c.Silent("启用", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            c.Step("先魔音", () => c.Sim.AddBuff(actor, TestCatalog.VoiceA, EBuffSourceType.MFOverlapEvent), "魔音");
            c.Step("再金光阵", () => c.Sim.AddBuff(actor, TestCatalog.GoldA, EBuffSourceType.SkillInsts), "金光阵");
            c.Step("再熔岩灼伤", () => c.Sim.AddBuff(actor, TestCatalog.LavaA, EBuffSourceType.EnvironmentSurfaceEffect), "熔岩灼伤");
            c.Silent("三者并存刷新/重复通知静默", () =>
            {
                c.Sim.RefreshBuff(actor, TestCatalog.VoiceA);
                c.Sim.RefreshBuff(actor, TestCatalog.GoldA);
                c.Sim.RefreshBuff(actor, TestCatalog.LavaA);
                c.Sim.RaiseBuffAddedOnly(actor, TestCatalog.VoiceA, EBuffSourceType.MFOverlapEvent);
                c.Sim.RaiseBuffAddedOnly(actor, TestCatalog.GoldA, EBuffSourceType.SkillInsts);
                c.Sim.RaiseBuffAddedOnly(actor, TestCatalog.LavaA, EBuffSourceType.EnvironmentSurfaceEffect);
            });
            c.Silent("解除金光阵，其他两种仍在", () => c.Sim.RemoveBuff(actor, TestCatalog.GoldA));
            c.Step("金光阵再次实际新增", () => c.Sim.AddBuff(actor, TestCatalog.GoldA, EBuffSourceType.SkillInsts), "金光阵");
        }));

        list.Add(Case("I-Abnormal", "免疫/未生效：即便到达最终触发通知，游戏状态仍非最终则不报", c =>
        {
            var actor = c.Sim.AddActorWithControl();
            c.Silent("启用", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            foreach (var a in Abnormals)
                c.Silent("免疫/未生效 " + a.Name + "：仅有通知、最终状态 false", () =>
                    actor.Events.AbnormalFinal.Fire(h => h(a.Type, 0)));
            foreach (var a in Abnormals)
                c.Step("真正生效 " + a.Name, () => c.Sim.TriggerAbnormalFinal(actor, a.Type), a.Name);
        }));

        list.Add(Case("I-Special", "免疫/未生效：仅有添加通知但字典无有效实例时不报（三种）", c =>
        {
            var actor = c.Sim.AddActorWithControl();
            c.Silent("启用", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            foreach (var s in Specials)
            {
                c.Silent(s.Name + "：先免疫拒绝原始请求", () => c.Sim.RejectBuffRequest(s.IdA));
                c.Silent(s.Name + "：误导性字典新增通知但无实例", () => c.Sim.RaiseBuffAddedOnly(actor, s.IdA, s.Source));
            }
            foreach (var s in Specials)
                c.Step("字典真实插入并有效后才报 " + s.Name, () => c.Sim.AddBuff(actor, s.IdA, s.Source), s.Name);
        }));

        list.Add(Case("N-Special", "未生效实例：非激活、延迟未到、已过期均不报；实际生效后才报", c =>
        {
            var actor = c.Sim.AddActorWithControl();
            c.Silent("启用", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            foreach (var s in Specials)
            {
                c.Silent(s.Name + "：bActive=false 的字典项", () =>
                {
                    c.Sim.InsertBuff(actor, s.IdA, s.Source, active: false);
                    c.Sim.RaiseBuffAddedOnly(actor, s.IdA, s.Source);
                    c.Sim.RemoveBuff(actor, s.IdA);
                });
                c.Silent(s.Name + "：DelayTime>0，插入时尚未生效；到点无通知也不补查", () =>
                {
                    c.Sim.InsertBuff(actor, s.IdA, s.Source, active: true, delay: 1f);
                    c.Sim.RaiseBuffAddedOnly(actor, s.IdA, s.Source);
                    actor.Buffs.Active[s.IdA].DelayTime = 0f;
                    c.Sim.TickBuff(actor, s.IdA, 1f);
                    c.Sim.RemoveBuff(actor, s.IdA);
                });
                c.Silent(s.Name + "：正 Duration 但 LeftTime<=0 的过期项", () =>
                {
                    c.Sim.InsertBuff(actor, s.IdA, s.Source, active: true, duration: 10f, left: 0f);
                    c.Sim.RaiseBuffAddedOnly(actor, s.IdA, s.Source);
                    c.Sim.RemoveBuff(actor, s.IdA);
                });
                c.Step("真正有效的实际新增 " + s.Name, () => c.Sim.AddBuff(actor, s.IdA, s.Source), s.Name);
                c.Silent("清场 " + s.Name, () => c.Sim.RemoveBuff(actor, s.IdA));
            }
        }));

        list.Add(Case("U-Unrelated", "无关/免疫/正面/不可读提示不报；不按近似效果猜身份", c =>
        {
            var actor = c.Sim.AddActorWithControl();
            c.Silent("启用", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            c.Silent("无关状态：同样是减生命上限+加攻+禁变身，但没有魔音身份", () =>
                c.Sim.AddBuff(actor, TestCatalog.UnrelatedHp, EBuffSourceType.SkillInsts));
            c.Silent("无关环境地表效果：瘴气侵蚀（来源 EnvironmentSurfaceEffect）", () =>
                c.Sim.AddBuff(actor, TestCatalog.UnrelatedSurface, EBuffSourceType.EnvironmentSurfaceEffect));
            c.Silent("免疫说明的实例", () => c.Sim.AddBuff(actor, TestCatalog.ImmuneVoice, EBuffSourceType.SkillInsts));
            c.Silent("正面状态魔音庇佑", () => c.Sim.AddBuff(actor, TestCatalog.PositiveVoice, EBuffSourceType.SkillInsts));
            c.Silent("数据行提示为空/无效", () => c.Sim.AddBuff(actor, TestCatalog.Garbled, EBuffSourceType.SkillInsts));
            c.Step("对照：可确认身份的真实新增才报", () =>
                c.Sim.AddBuff(actor, TestCatalog.VoiceA, EBuffSourceType.MFOverlapEvent), "魔音");
        }));

        foreach (var entry in Specials)
        {
            var kind = entry.Kind;
            int a = entry.IdA, b = entry.IdB;
            var source = entry.Source;
            string name = entry.Name;
            list.Add(Case("M-" + kind, name + "：同类多个实例/层次；部分移除不解除，最后解除才清账", c =>
            {
                var actor = c.Sim.AddActorWithControl();
                c.Silent("启用", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
                c.Step("实例A首次生效", () => c.Sim.AddBuff(actor, a, source), name);
                c.Silent("同类实例B首次生效：状态已激活不重报", () => c.Sim.AddBuff(actor, b, source));
                c.Silent("A、B各叠层/续时并重复通知：不重报", () =>
                {
                    c.Sim.RefreshBuff(actor, a, addLayer: true);
                    c.Sim.RefreshBuff(actor, b, addLayer: true);
                    c.Sim.RaiseBuffAddedOnly(actor, a, source);
                    c.Sim.RaiseBuffAddedOnly(actor, b, source);
                });
                c.Silent("A只移除一层（仍有一层）：不报、不解除", () => c.Sim.RemoveBuff(actor, a, 1));
                c.Silent("A最后一层移除，但B仍在：不报、不解除语义", () => c.Sim.RemoveBuff(actor, a, 1));
                c.Silent("A解除后B仍有效，重送B的重复通知也不重报", () => c.Sim.RaiseBuffAddedOnly(actor, b, source));
                c.Silent("B只移除一层（仍有一层）：不报、不解除", () => c.Sim.RemoveBuff(actor, b, 1));
                c.Silent("B最后解除：不播报，只清语义账", () => c.Sim.RemoveBuff(actor, b, 1));
                c.Step("全部解除后A再次生效：重新报一次", () => c.Sim.AddBuff(actor, a, source), name);
            }));
        }

        list.Add(Case("T-Variant", "名称变体仍按同一语义提示：魔音贯耳/魔音入耳/描述式魔音", c =>
        {
            var actor = c.Sim.AddActorWithControl();
            c.Silent("启用", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            c.Step("魔音贯耳（带富文本）", () => c.Sim.AddBuff(actor, TestCatalog.VoiceA, EBuffSourceType.SkillInsts), "魔音");
            c.Silent("解除贯耳，准备验证另一种称谓", () => c.Sim.RemoveBuff(actor, TestCatalog.VoiceA));
            c.Step("魔音入耳", () => c.Sim.AddBuff(actor, TestCatalog.VoiceB, EBuffSourceType.SkillInsts), "魔音");
            c.Silent("解除入耳，准备验证描述式身份", () => c.Sim.RemoveBuff(actor, TestCatalog.VoiceB));
            c.Step("描述式魔音+对应减益组", () => c.Sim.AddBuff(actor, TestCatalog.VoiceFallback, EBuffSourceType.SkillInsts), "魔音");
            c.Step("金光阵（变体描述）", () => c.Sim.AddBuff(actor, TestCatalog.GoldB, EBuffSourceType.SkillInsts), "金光阵");
            c.Step("熔岩灼伤（变体描述）", () => c.Sim.AddBuff(actor, TestCatalog.LavaB, EBuffSourceType.EnvironmentSurfaceEffect), "熔岩灼伤");
        }));

        list.Add(Case("NP-NonPlayer", "非当前控制角色：所有通知静默；当前角色不受影响", c =>
        {
            var player = c.Sim.AddActorWithControl();
            var other = c.Sim.AddActor();
            c.Silent("启用，只订当前角色", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            c.Silent("非玩家进入着火最终状态", () => c.Sim.TriggerAbnormalFinal(other, EAbnormalStateType.Abnormal_Burn));
            c.Silent("非玩家实际新增魔音并移除", () =>
            {
                c.Sim.AddBuff(other, TestCatalog.VoiceA, EBuffSourceType.MFOverlapEvent);
                c.Sim.RemoveBuff(other, TestCatalog.VoiceA);
            });
            c.Step("当前角色首次中毒", () => c.Sim.TriggerAbnormalFinal(player, EAbnormalStateType.Abnormal_Poison), "中毒");
            c.Step("当前角色首次金光阵", () => c.Sim.AddBuff(player, TestCatalog.GoldA, EBuffSourceType.SkillInsts), "金光阵");
        }));

        list.Add(Case("L-MapChange", "换图：离开先退旧，新图就绪再订新；新角色已有状态不补报；旧对象迟到静默", c =>
        {
            var a = c.Sim.AddActorWithControl();
            c.Silent("启用A", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            c.Step("A 首次着火", () => c.Sim.TriggerAbnormalFinal(a, EAbnormalStateType.Abnormal_Burn), "着火");
            c.Step("A 首次魔音", () => c.Sim.AddBuff(a, TestCatalog.VoiceA, EBuffSourceType.MFOverlapEvent), "魔音");
            var lateFinal = a.Events.AbnormalFinal.Snapshot();
            var lateAdded = a.Events.BuffAdded.Snapshot();
            c.Silent("换图开始：PreLoadMap 立即退旧，不提前订新", () => c.Sim.BeginLeaveMap("TestOnlyMapB"));
            c.Check(a.Events.AbnormalFinal.Effective == 0 && a.Events.AbnormalRemoved.Effective == 0 &&
                    a.Events.BuffAdded.Effective == 0 && a.Events.BuffRemoved.Effective == 0, "换图开始未退净旧角色监听");
            var b = c.Sim.AddActor();
            c.Sim.SeedAbnormal(b, EAbnormalStateType.Abnormal_Freeze);
            c.Sim.InsertBuff(b, TestCatalog.GoldA, EBuffSourceType.SkillInsts);
            c.Sim.Controlled = b;
            c.Sim.World = new UnrealEngine.Engine.UObject();
            c.Silent("新世界/新角色就绪：只订新角色，已有冰冻与金光阵作为基线静默", () => c.Sim.FireWorldReady());
            c.Check(b.Events.AbnormalFinal.Effective == 1 && b.Events.BuffAdded.Effective == 1, "换图后未订新角色");
            c.Silent("新角色已有冰冻刷新通知不重报", () => c.Sim.RefreshAbnormal(b, EAbnormalStateType.Abnormal_Freeze));
            c.Silent("新角色已有金光阵重复添加通知不重报", () => c.Sim.RaiseBuffAddedOnly(b, TestCatalog.GoldA));
            a.Final.Add(EAbnormalStateType.Abnormal_Thunder);
            c.Sim.InsertBuff(a, TestCatalog.LavaA, EBuffSourceType.EnvironmentSurfaceEffect);
            c.Silent("旧A已排队的异常/效果回调迟到", () =>
            {
                foreach (var h in lateFinal) h(EAbnormalStateType.Abnormal_Thunder, 0);
                foreach (var h in lateAdded) h(TestCatalog.LavaA, 30f, EBuffSourceType.EnvironmentSurfaceEffect, a);
            });
            c.Step("新角色首次雷蛰", () => c.Sim.TriggerAbnormalFinal(b, EAbnormalStateType.Abnormal_Thunder), "雷蛰");
            c.Step("新角色首次熔岩灼伤", () => c.Sim.AddBuff(b, TestCatalog.LavaA, EBuffSourceType.EnvironmentSurfaceEffect), "熔岩灼伤");
        }));

        list.Add(Case("L-Seamless", "无缝过渡：离开/落地复用既有生命周期事件，不叠加", c =>
        {
            var a = c.Sim.AddActorWithControl();
            c.Silent("启用A", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            c.Step("A 首次冰冻", () => c.Sim.TriggerAbnormalFinal(a, EAbnormalStateType.Abnormal_Freeze), "冰冻");
            c.Silent("SeamlessTravelStart 立即退旧", () => c.Sim.Scene.SeamlessTravelStart.Fire(h => h("seamless")));
            c.Check(a.Events.AbnormalFinal.Effective == 0, "无缝过渡开始未退旧角色");
            var b = c.Sim.AddActor();
            c.Sim.Controlled = b;
            c.Silent("PostSeamlessTravel 落地订新", () => c.Sim.FirePostSeamless());
            c.Check(b.Events.AbnormalFinal.Effective == 1 && a.Events.AbnormalFinal.Effective == 0, "无缝过渡落地未正确订新/退旧");
            c.Step("B 首次雷蛰", () => c.Sim.TriggerAbnormalFinal(b, EAbnormalStateType.Abnormal_Thunder), "雷蛰");
        }));

        list.Add(Case("L-TeleportBaseline", "传送落地重订以当前真实状态为新基线，不补播已有状态", c =>
        {
            var a = c.Sim.AddActorWithControl();
            c.Silent("启用", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            c.Step("传送前已中毒", () => c.Sim.TriggerAbnormalFinal(a, EAbnormalStateType.Abnormal_Poison), "中毒");
            c.Step("传送前已熔岩灼伤", () => c.Sim.AddBuff(a, TestCatalog.LavaA, EBuffSourceType.EnvironmentSurfaceEffect), "熔岩灼伤");
            c.Silent("TeleportFinished：退旧订新并把现存状态记作基线", () => c.Sim.FireTeleportFinished());
            c.Check(a.Events.AbnormalFinal.Effective == 1 && a.Events.BuffAdded.Effective == 1, "传送落地未重订到唯一监听");
            c.Silent("传送后仍在的中毒刷新不重报", () => c.Sim.RefreshAbnormal(a, EAbnormalStateType.Abnormal_Poison));
            c.Silent("传送后仍在的熔岩灼伤重复通知不重报", () => c.Sim.RaiseBuffAddedOnly(a, TestCatalog.LavaA, EBuffSourceType.EnvironmentSurfaceEffect));
            c.Step("传送后新着火", () => c.Sim.TriggerAbnormalFinal(a, EAbnormalStateType.Abnormal_Burn), "着火");
            c.Step("传送后新金光阵", () => c.Sim.AddBuff(a, TestCatalog.GoldA, EBuffSourceType.SkillInsts), "金光阵");
        }));

        list.Add(Case("R-RepeatedInit", "同对象重复初始化：不叠加、不重置基线、不重复开口", c =>
        {
            var a = c.Sim.AddActorWithControl();
            c.Silent("Start + 重复 Start/TryInit 多次", () =>
            {
                StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
                StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
                StatusOnset.TryInit(c.Sim.World);
                StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), null);
                StatusOnset.TryInit(null);
            });
            c.Check(a.Events.AbnormalFinal.AddCalls == 1 && a.Events.AbnormalFinal.Effective == 1 &&
                    a.Events.AbnormalRemoved.Effective == 1 && a.Events.BuffAdded.Effective == 1 &&
                    a.Events.BuffRemoved.Effective == 1, "重复初始化叠加/丢失角色监听");
            c.Check(c.Sim.Scene.PreLoadMap.Effective == 1 && c.Sim.Scene.PostLoadMapWithWorld.Effective == 1 &&
                    c.Sim.Scene.TeleportFinished.Effective == 1 && c.Sim.Players.PawnChanging.Effective == 1 &&
                    c.Sim.Players.PawnChanged.Effective == 1, "重复初始化叠加/丢失根生命周期监听");
            c.Step("首次中毒只报一次", () => c.Sim.TriggerAbnormalFinal(a, EAbnormalStateType.Abnormal_Poison), "中毒");
            c.Step("首次魔音只报一次", () => c.Sim.AddBuff(a, TestCatalog.VoiceA, EBuffSourceType.MFOverlapEvent), "魔音");
        }));

        for (int stage = 0; stage < 4; stage++)
        {
            int s = stage;
            string[] labels = { "异常生效", "异常解除", "效果新增", "效果解除" };
            list.Add(Case("P-Actor-" + (s + 1), "仅部分角色订阅成功（第" + (s + 1) + "项" + labels[s] + "添加异常）：先全撤回，后续生命周期再订", c =>
            {
                var a = c.Sim.AddActorWithControl();
                EventSlotBase target = s switch
                {
                    0 => a.Events.AbnormalFinal, 1 => a.Events.AbnormalRemoved,
                    2 => a.Events.BuffAdded, _ => a.Events.BuffRemoved
                };
                target.FailAddAfterStore = true;
                c.Silent("第四/一部分落表后抛错：本次事务全部撤回，不播报", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
                c.Check(a.Events.AbnormalFinal.Effective == 0 && a.Events.AbnormalRemoved.Effective == 0 &&
                        a.Events.BuffAdded.Effective == 0 && a.Events.BuffRemoved.Effective == 0,
                    "角色四类通知未全部撤回: " + SlotLine(FromInfos(c.Sim, a)));
                c.Check(c.Sim.Scene.PostLoadMapWithWorld.Effective == 1, "既有场景根订阅被无关失败误伤");
                c.Silent("撤回后主动触发角色事件也不再有处理器", () =>
                {
                    a.Final.Add(EAbnormalStateType.Abnormal_Burn);
                    a.Events.AbnormalFinal.Fire(h => h(EAbnormalStateType.Abnormal_Burn, 0));
                    c.Sim.InsertBuff(a, TestCatalog.VoiceA, EBuffSourceType.MFOverlapEvent);
                    a.Events.BuffAdded.Fire(h => h(TestCatalog.VoiceA, 30f, EBuffSourceType.MFOverlapEvent, a));
                    c.Sim.RemoveBuff(a, TestCatalog.VoiceA);
                });
                c.Silent("复用一次换角就绪生命周期事件重新绑定（不另开定时器）", () => c.Sim.FirePawnChanged(a));
                c.Check(a.Events.AbnormalFinal.Effective == 1 && a.Events.AbnormalRemoved.Effective == 1 &&
                        a.Events.BuffAdded.Effective == 1 && a.Events.BuffRemoved.Effective == 1,
                    "生命周期事件后未恢复四类订阅");
                c.Step("恢复后新的雷蛰生效", () => c.Sim.TriggerAbnormalFinal(a, EAbnormalStateType.Abnormal_Thunder), "雷蛰");
                c.Step("恢复后新的金光阵生效", () => c.Sim.AddBuff(a, TestCatalog.GoldA, EBuffSourceType.SkillInsts), "金光阵");
            }));
        }

        list.Add(Case("P-PlayerRoot", "换角两类订阅第二项失败：该组全部撤回，功能现有订阅仍独立工作；场景事件再补订", c =>
        {
            var a = c.Sim.AddActorWithControl();
            c.Sim.Players.PawnChanged.FailAddAfterStore = true;
            c.Silent("换角第二项落表后抛错：本组撤回", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            c.Check(c.Sim.Players.PawnChanging.Effective == 0 && c.Sim.Players.PawnChanged.Effective == 0,
                "换角订阅失败后残留部分处理器");
            c.Check(a.Events.AbnormalFinal.Effective == 1 && c.Sim.Scene.PostLoadMapWithWorld.Effective == 1,
                "独立成功的场景/角色订阅被换角失败误伤");
            c.Step("未换角时原有异常通知仍可播", () => c.Sim.TriggerAbnormalFinal(a, EAbnormalStateType.Abnormal_Poison), "中毒");
            c.Silent("复用场景就绪事件补订换角组", () => c.Sim.FireWorldReady());
            c.Check(c.Sim.Players.PawnChanging.Effective == 1 && c.Sim.Players.PawnChanged.Effective == 1,
                "场景就绪后换角订阅未恢复");
            c.Check(a.Events.AbnormalFinal.Effective == 1, "场景就绪补订时角色订阅叠加");
            var b = c.Sim.AddActor();
            c.Sim.Controlled = b;
            c.Silent("补订后真实换角事件生效（退旧订新）", () => c.Sim.FirePawnChanged(b));
            c.Check(b.Events.AbnormalFinal.Effective == 1 && a.Events.AbnormalFinal.Effective == 0,
                "补订后的换角订阅未正常迁移角色");
            c.Step("新角色首次着火", () => c.Sim.TriggerAbnormalFinal(b, EAbnormalStateType.Abnormal_Burn), "着火");
        }));

        list.Add(Case("P-SceneRoot", "场景生命周期部分失败：该组全部撤回；换角事件复用已有回调补齐", c =>
        {
            var a = c.Sim.AddActorWithControl();
            c.Sim.Scene.LeavingMap.FailAddAfterStore = true;
            c.Silent("场景第四项落表后抛错：整套场景订阅撤回", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            c.Check(c.Sim.Scene.PreLoadMap.Effective == 0 && c.Sim.Scene.LeavingMap.Effective == 0 &&
                    c.Sim.Scene.PostLoadMapWithWorld.Effective == 0 && c.Sim.Scene.TeleportFinished.Effective == 0,
                "场景生命周期订阅失败后有残留处理器");
            c.Check(c.Sim.Players.PawnChanged.Effective == 1 && a.Events.AbnormalFinal.Effective == 1,
                "独立成功的换角/角色订阅被场景失败误伤");
            c.Step("场景根缺失时角色通知仍独立可播", () => c.Sim.TriggerAbnormalFinal(a, EAbnormalStateType.Abnormal_Freeze), "冰冻");
            c.Silent("复用换角就绪事件重试场景根", () => c.Sim.FirePawnChanged(a));
            c.Check(c.Sim.Scene.PreLoadMap.Effective == 1 && c.Sim.Scene.PostLoadMapWithWorld.Effective == 1 &&
                    c.Sim.Scene.TeleportFinished.Effective == 1, "换角事件后场景根未恢复");
            c.Check(a.Events.AbnormalFinal.Effective == 1 && c.Sim.Players.PawnChanged.Effective == 1,
                "恢复场景根时叠加了已有订阅");
            c.Step("恢复后新雷蛰", () => c.Sim.TriggerAbnormalFinal(a, EAbnormalStateType.Abnormal_Thunder), "雷蛰");
        }));

        list.Add(Case("S-StopRestart", "停止后旧回调失效、有效监听清零；同静态重开只留一份新监听", c =>
        {
            var a = c.Sim.AddActorWithControl();
            c.Silent("启用", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            var lateFinal = a.Events.AbnormalFinal.Snapshot();
            var lateAdded = a.Events.BuffAdded.Snapshot();
            var lateRemoved = a.Events.AbnormalRemoved.Snapshot();
            c.Step("停止前中毒", () => c.Sim.TriggerAbnormalFinal(a, EAbnormalStateType.Abnormal_Poison), "中毒");
            c.Step("停止前魔音", () => c.Sim.AddBuff(a, TestCatalog.VoiceA, EBuffSourceType.MFOverlapEvent), "魔音");
            c.Silent("Stop 两次：全部退订，读屏不再收到旧轮", () =>
            {
                StatusOnset.Stop();
                StatusOnset.Stop();
            });
            c.Check(a.Events.AbnormalFinal.Effective == 0 && a.Events.AbnormalRemoved.Effective == 0 &&
                    a.Events.BuffAdded.Effective == 0 && a.Events.BuffRemoved.Effective == 0 &&
                    c.Sim.Scene.PreLoadMap.Effective == 0 && c.Sim.Players.PawnChanged.Effective == 0,
                "Stop 后仍有有效监听");
            a.Final.Add(EAbnormalStateType.Abnormal_Burn);
            c.Sim.InsertBuff(a, TestCatalog.GoldA, EBuffSourceType.SkillInsts);
            c.Silent("已排队的旧异常/效果回调在 Stop 后迟到", () =>
            {
                foreach (var h in lateFinal) h(EAbnormalStateType.Abnormal_Burn, 0);
                foreach (var h in lateAdded) h(TestCatalog.GoldA, 30f, EBuffSourceType.SkillInsts, a);
                foreach (var h in lateRemoved) h(EAbnormalStateType.Abnormal_Poison);
            });
            c.Silent("同一进程再次 Start：旧对象旧回调仍失效，当前状态作为基线不补报", () =>
            {
                StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
                foreach (var h in lateFinal) h(EAbnormalStateType.Abnormal_Burn, 0);
                foreach (var h in lateAdded) h(TestCatalog.GoldA, 30f, EBuffSourceType.SkillInsts, a);
            });
            c.Check(a.Events.AbnormalFinal.Effective == 1 && a.Events.AbnormalRemoved.Effective == 1 &&
                    a.Events.BuffAdded.Effective == 1 && a.Events.BuffRemoved.Effective == 1 &&
                    c.Sim.Scene.PreLoadMap.Effective == 1 && c.Sim.Players.PawnChanged.Effective == 1,
                "重开后不是唯一一份新监听");
            c.Silent("重开后已有着火/金光阵刷新重复通知不重报", () =>
            {
                c.Sim.RefreshAbnormal(a, EAbnormalStateType.Abnormal_Burn);
                c.Sim.RaiseBuffAddedOnly(a, TestCatalog.GoldA);
            });
            c.Step("重开后新的冰冻首次生效", () => c.Sim.TriggerAbnormalFinal(a, EAbnormalStateType.Abnormal_Freeze), "冰冻");
            c.Step("重开后新的熔岩灼伤首次生效", () => c.Sim.AddBuff(a, TestCatalog.LavaA, EBuffSourceType.EnvironmentSurfaceEffect), "熔岩灼伤");
        }));

        list.Add(Case("S-StopWhileUnsubFails", "退订某类抛错仍继续摘其它类并作废旧轮；旧处理器不再能播", c =>
        {
            var a = c.Sim.AddActorWithControl();
            c.Silent("启用", () => StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World));
            var late = a.Events.AbnormalFinal.Snapshot();
            a.Events.AbnormalFinal.FailRemove = true;
            c.Silent("Stop：第一类退订调用抛错也继续清理", () => StatusOnset.Stop());
            c.Check(a.Events.AbnormalFinal.Effective == 0 && a.Events.AbnormalRemoved.Effective == 0 && a.Events.BuffAdded.Effective == 0 &&
                    a.Events.BuffRemoved.Effective == 0 && c.Sim.Scene.PreLoadMap.Effective == 0 &&
                    c.Sim.Players.PawnChanged.Effective == 0, "一类退订抛错阻断了其它退订");
            a.Final.Add(EAbnormalStateType.Abnormal_Poison);
            c.Silent("已保存的旧处理器在 Stop 后迟到调用：已作废，不开口", () =>
            {
                foreach (var h in late) h(EAbnormalStateType.Abnormal_Poison, 0);
            });
            c.Silent("再次 Stop 重复调用安全且不产生新退订", () => StatusOnset.Stop());
            c.Check(a.Events.AbnormalFinal.Effective == 0, "第二次 Stop 产生了残留")
            ;
        }));

        list.Add(Case("J-OldPawn", "换角后旧通知迟到", c =>
        {
            var a = c.Sim.AddActorWithControl();
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            var b = c.Sim.AddActorWithControl();
            c.Sim.FirePawnChanging(a,b);
            c.Sim.FirePawnChanged(b);
            c.Sim.FirePawnChanged(a);
            c.Step("迟到旧换角后新角色", () => c.Sim.TriggerAbnormalFinal(b,EAbnormalStateType.Abnormal_Burn), "着火");
            c.Sim.FirePawnChanging(a,null!);
            c.Step("旧空通知后新角色", () => c.Sim.AddBuff(b,TestCatalog.GoldA), "金光阵");
        }));
        list.Add(Case("J-Leaving","换图间隙的角色通知", c =>
        {
            var a = c.Sim.AddActorWithControl();
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            c.Sim.BeginLeaveMap("old");
            c.Sim.FirePawnChanged(a);
            c.Silent("旧角色不能重挂", () => c.Sim.TriggerAbnormalFinal(a,EAbnormalStateType.Abnormal_Burn));
            c.Sim.FireWorldReady();
            c.Step("落地恢复", () => c.Sim.AddBuff(a,TestCatalog.GoldA), "金光阵");
        }));
        list.Add(Case("J-Scene","场景事件集换代", c =>
        {
            var a = c.Sim.AddActorWithControl();
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            var old = c.Sim.Scene;
            var late = old.PreLoadMap.Snapshot();
            c.Sim.Scene = new BGW_EventCollection();
            c.Sim.FirePawnChanged(a);
            c.Check(old.PreLoadMap.Effective == 0, "旧场景仍绑定");
            foreach (var h in late) h("old");
            c.Step("迟到旧场景后新角色", () => c.Sim.AddBuff(a,TestCatalog.GoldA), "金光阵");
        }));
        list.Add(Case("J-Bus","同角色替换事件集", c =>
        {
            var a = c.Sim.AddActorWithControl();
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            var old = a.Events;
            a.Events = new BUS_GSEventCollection();
            c.Sim.FireWorldReady();
            c.Check(old.AbnormalFinal.Effective == 0 && a.Events.AbnormalFinal.Effective == 1, "未切换角色事件集");
            c.Step("换事件集后", () => c.Sim.AddBuff(a,TestCatalog.GoldA), "金光阵");
        }));
        list.Add(Case("J-Clear","游戏整表清除没有单键删除通知", c =>
        {
            var a = c.Sim.AddActorWithControl();
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            c.Step("首次", () => c.Sim.AddBuff(a,TestCatalog.VoiceA), "魔音");
            c.Silent("整表清空", a.Buffs.Clear);
            c.Step("清空后重新获得", () => c.Sim.AddBuff(a,TestCatalog.VoiceA), "魔音");
        }));
        list.Add(Case("J-Remove","解除时配置文本暂不可读", c =>
        {
            var a = c.Sim.AddActorWithControl();
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            c.Step("首次", () => c.Sim.AddBuff(a,TestCatalog.VoiceA), "魔音");
            var row = c.Sim.Rows[TestCatalog.VoiceA];
            c.Sim.Rows.Remove(TestCatalog.VoiceA);
            c.Sim.RemoveBuff(a,TestCatalog.VoiceA);
            c.Sim.Rows[TestCatalog.VoiceA] = row;
            c.Step("恢复后重入", () => c.Sim.AddBuff(a,TestCatalog.VoiceA), "魔音");
            c.Sim.NotifyBuffRemovedOnly(a,TestCatalog.VoiceA);
            c.Silent("旧解除不得消掉本轮", () => c.Sim.RaiseBuffAdded(a,TestCatalog.VoiceA));
        }));
        list.Add(Case("J-Mention","说明文字提及熔岩", c =>
        {
            var a = c.Sim.AddActorWithControl();
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            c.Sim.Rows[TestCatalog.LavaA].BuffTips = "提高对熔岩灼伤的抗性";
            c.Silent("抗性说明", () => c.Sim.AddBuff(a,TestCatalog.LavaA,EBuffSourceType.EnvironmentSurfaceEffect));
            c.Sim.Rows[TestCatalog.LavaB].BuffTips = "熔岩地带降低灼伤积累";
            c.Silent("不凭两个散词", () => c.Sim.AddBuff(a,TestCatalog.LavaB,EBuffSourceType.EnvironmentSurfaceEffect));
        }));
        list.Add(Case("J-Source","物品、天赋、装备、四灾带来的同名行", c =>
        {
            var a = c.Sim.AddActorWithControl();
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            foreach (var source in new[]{EBuffSourceType.PlayerItem,EBuffSourceType.Talent,EBuffSourceType.EquipFabao,EBuffSourceType.Armor,EBuffSourceType.AbnormalState})
            {
                c.Silent("无关来源", () => c.Sim.AddBuff(a,TestCatalog.GoldA,source));
                c.Sim.RemoveBuff(a,TestCatalog.GoldA);
            }
            c.Step("正常来源", () => c.Sim.AddBuff(a,TestCatalog.GoldA), "金光阵");
        }));
        list.Add(Case("J-Invalid","零层和编号不符", c =>
        {
            var a = c.Sim.AddActorWithControl();
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            var id = TestCatalog.GoldA;
            var inst = c.Sim.InsertBuff(a,id,layer:0);
            c.Silent("零层", () => c.Sim.RaiseBuffAdded(a,id));
            inst.Layer=1; inst.BuffID=TestCatalog.VoiceA;
            c.Silent("身份矛盾", () => c.Sim.RaiseBuffAdded(a,id));
        }));
        list.Add(Case("J-Log","无关效果不输出提示全文", c =>
        {
            var a = c.Sim.AddActorWithControl();
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            c.Sim.AddBuff(a,TestCatalog.UnrelatedHp);
            c.Check(!c.Sim.Logs.Any(s=>s.Contains("气血翻涌")), "无关效果写入日志");
        }));
        list.Add(Case("J-Delay","延迟效果只等玩家本人的首次效果事件", c =>
        {
            var a = c.Sim.AddActorWithControl();
            var b = c.Sim.AddActor();
            var id = TestCatalog.VoiceA;
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            c.Check(a.Events.Effect.Effective==0, "平时不应挂效果通知");
            c.Silent("插入", () => c.Sim.AddBuff(a,id,delay:2f));
            c.Silent("没到时间", () => a.Events.Apply(id,a));
            a.Buffs.Active[id].DelayTime=0;
            c.Silent("其他人", () => a.Events.Apply(id,b));
            c.Sim.Rows[id].BuffEffects[1].EffectTrigger=EBuffEffectTriggerType.Remove;
            c.Silent("移除效果", () => a.Events.Apply(id,a,1));
            c.Step("本人首次真实效果", () => a.Events.Apply(id,a), "魔音");
            c.Check(a.Events.Effect.Effective==0, "已生效仍挂效果通知");
            c.Silent("重复", () => a.Events.Apply(id,a));
        }));
        list.Add(Case("J-DelayCancel","延迟中取消、换角、卸载", c =>
        {
            var a = c.Sim.AddActorWithControl();
            int id=TestCatalog.GoldA;
            c.Sim.InsertBuff(a,id,delay:1);
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            c.Check(a.Events.Effect.Effective==1,"基线未接延迟中的效果");
            var late = a.Events.Effect.Snapshot();
            c.Sim.RemoveBuff(a,id);
            c.Check(a.Events.Effect.Effective==0,"取消后残留");
            c.Sim.AddBuff(a,id,delay:1);
            var b = c.Sim.AddActorWithControl();
            c.Sim.FirePawnChanged(b);
            c.Check(a.Events.Effect.Effective==0 && a.Buffs.BuffInstsDict.ClearSlot.Effective==0,"换角后残留");
            c.Silent("旧回调", () => { foreach (var h in late) h(id,a,0,default,false); });
            c.Sim.AddBuff(b,id,delay:1);
            StatusOnset.Stop();
            c.Check(b.Events.Effect.Effective==0 && b.Buffs.BuffInstsDict.ClearSlot.Effective==0,"卸载后残留");
        }));
        list.Add(Case("J-LateData","角色先就绪，效果数据晚到", c =>
        {
            var a = c.Sim.AddActorWithControl();
            a.DataMissing = true;
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            a.DataMissing = false;
            c.Step("数据晚到仍收四灾", () => c.Sim.TriggerAbnormalFinal(a,EAbnormalStateType.Abnormal_Freeze),"冰冻");
            c.Step("数据晚到首个效果", () => c.Sim.AddBuff(a,TestCatalog.GoldA),"金光阵");
            c.Silent("清空",a.Buffs.Clear);
            c.Step("晚到字典也可重入", () => c.Sim.AddBuff(a,TestCatalog.GoldA),"金光阵");
        }));
        list.Add(Case("J-PendingPair","两种效果延迟、取消一个，另一个仍能生效", c =>
        {
            var a = c.Sim.AddActorWithControl();
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            c.Sim.AddBuff(a,TestCatalog.VoiceA,delay:2);
            c.Sim.AddBuff(a,TestCatalog.GoldA,delay:1);
            c.Sim.RemoveBuff(a,TestCatalog.VoiceA);
            c.Check(a.Events.Effect.Effective==1,"第二种效果仍要监听且仅一份");
            a.Buffs.Active[TestCatalog.GoldA].DelayTime=0;
            c.Silent("持续伤害不是首次通知", () => a.Events.Apply(TestCatalog.GoldA,a,0,true));
            c.Step("金光阵首次效果", () => a.Events.Apply(TestCatalog.GoldA,a),"金光阵");
            c.Check(a.Events.Effect.Effective==0,"最后一个效果生效后应停订");
        }));
        list.Add(Case("J-PartialClear","清空事件订阅抛错也要撤回", c =>
        {
            var a = c.Sim.AddActorWithControl();
            a.Buffs.BuffInstsDict.ClearSlot.FailAddAfterStore=true;
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            c.Check(a.Buffs.BuffInstsDict.ClearSlot.Effective==0 && a.Events.AbnormalFinal.Effective==0,"清空订阅失败后残留");
            c.Sim.FireWorldReady();
            c.Step("已有生命周期恢复", () => c.Sim.AddBuff(a,TestCatalog.VoiceA),"魔音");
        }));
        list.Add(Case("J-PartialDelay","延迟监听注册抛错撤回", c =>
        {
            var a = c.Sim.AddActorWithControl();
            StatusOnset.Start(() => new WkAccess.A11yMod.StatusOnsetPolicy(), c.Sim.World);
            a.Events.Effect.FailAddAfterStore=true;
            c.Sim.AddBuff(a,TestCatalog.VoiceA,delay:1);
            c.Check(a.Events.Effect.Effective==0,"注册失败后仍有监听");
            c.Sim.AddBuff(a,TestCatalog.GoldA,delay:1);
            a.Buffs.Active[TestCatalog.GoldA].DelayTime=0;
            c.Step("下一次延迟效果恢复", () => a.Events.Apply(TestCatalog.GoldA,a),"金光阵");
        }));
        return list;
    }

    static IEnumerable<SlotInfo> FromInfos(Simulation sim, APawn actor)
    {
        return sim.SnapshotSlots().Where(x => x.Effective != 0 && (x.Name.StartsWith("actor") || x.Name.StartsWith("player/")));
    }
}

internal sealed class SourceAuditResult
{
    internal bool Passed;
    internal List<string> Lines = new();
}

internal static class SourceAudit
{
    internal static string Sha256(string path)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(path)));
    }

    static string StripComments(string source)
    {
        source = Regex.Replace(source, @"/\*.*?\*/", "", RegexOptions.Singleline);
        return Regex.Replace(source, @"//[^\r\n]*", "");
    }

    internal static SourceAuditResult Run(string path)
    {
        var text = File.ReadAllText(path, Encoding.UTF8);
        var code = StripComments(text);
        var lines = new List<string>();
        var patterns = new (string Name, string Pattern)[]
        {
            ("计时器 Timer", @"\bTimer\b"),
            ("线程 Thread", @"\bThread\b"),
            ("任务 Task/async", @"\bTask\b|\basync\b|\bawait\b"),
            ("Stopwatch/单调时钟", @"\bStopwatch\b|MonotonicClock|TickCount"),
            ("帧泵 GameFrameTick", @"GameFrameTick"),
            ("帧/节拍入口 OnTick", @"\bOnTick\b|\.Tick\(|\.Poll\("),
            ("循环 while", @"\bwhile\s*\(")
        };
        bool ok = true;
        foreach (var p in patterns)
        {
            int n = Regex.Matches(code, p.Pattern).Count;
            lines.Add($"prohibited[{p.Name}]={n}");
            if (n != 0) ok = false;
        }
        lines.Add("file=" + path);
        lines.Add("sha256=" + Sha256(path));
        lines.Add("订阅语句（正式源码）：");
        int lineNo = 0;
        foreach (var raw in text.Split('\n'))
        {
            lineNo++;
            var line = raw.TrimEnd('\r');
            if (line.Contains(" += ") || line.Contains(" -= ")) lines.Add($"  {lineNo}: {line.Trim()}");
        }
        int threadUsing = Regex.Matches(code, @"using\s+System\.Threading").Count;
        lines.Add("prohibited[using System.Threading]=" + threadUsing);
        if (threadUsing != 0) ok = false;
        lines.Add("判定=" + (ok ? "PASS：仅事件订阅/回调及一次性基线快照" : "FAIL"));
        return new SourceAuditResult { Passed = ok, Lines = lines };
    }
}
