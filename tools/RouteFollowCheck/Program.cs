using System.Diagnostics;
using WkAccess.A11yMod;

namespace WkAccess.RouteFollowCheck
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            try
            {
                Console.OutputEncoding = new UTF8Encoding(false);
                CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
                CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
                Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;
                RepoPaths.FindRoot();
                if (args.Length == 3 && args[0] == "--compare")
                    return ReplayComparison.Compare(args[1], args[2]);

                var options = Parse(args);
                if (options.Help)
                {
                    PrintHelp();
                    return 0;
                }
                if (!string.IsNullOrEmpty(options.ChildCase))
                    return RunChild(options);
                return RunMaster(options);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"RouteFollowCheck 工具失败: {ex.GetType().Name}: {ex.Message}");
                return 4;
            }
        }

        static RunOptions Parse(string[] args)
        {
            var o = new RunOptions();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string Need()
                {
                    if (i + 1 >= args.Length) throw new ArgumentException($"参数 {a} 缺少值");
                    return args[++i];
                }
                switch (a)
                {
                    case "--case": o.Cases.Add(Need()); break;
                    case "--group": o.Groups.Add(Need()); break;
                    case "--list": o.ListOnly = true; break;
                    case "--help":
                    case "-h": o.Help = true; break;
                    case "--keep-temp": o.KeepTemp = true; break;
                    case "--timestamp": o.Timestamp = Need(); break;
                    case "--out": o.OutDir = Need(); break;
                    case "--timeout-ms":
                        o.TimeoutMs = int.Parse(Need(), CultureInfo.InvariantCulture);
                        if (o.TimeoutMs < 1000) throw new ArgumentException("--timeout-ms 不能小于 1000");
                        break;
                    case "--run-case": o.ChildCase = Need(); break;
                    case "--data-root": o.DataRoot = Need(); break;
                    case "--result": o.ResultPath = Need(); break;
                    default:
                        throw new ArgumentException($"未知参数 {a}");
                }
            }
            if (!string.IsNullOrEmpty(o.ChildCase))
            {
                if (string.IsNullOrEmpty(o.DataRoot) || string.IsNullOrEmpty(o.ResultPath))
                    throw new ArgumentException("子例回放需要 --data-root 和 --result");
            }
            return o;
        }

        static void PrintHelp()
        {
            Console.WriteLine("RouteFollowCheck - 导航跟随离线回放");
            Console.WriteLine();
            Console.WriteLine("  tools\\RouteFollowCheck\\run.bat                     运行全部场景");
            Console.WriteLine("  tools\\RouteFollowCheck\\run.bat --case A1.1         只运行一个场景");
            Console.WriteLine("  tools\\RouteFollowCheck\\run.bat --group D2          只运行一组");
            Console.WriteLine("  tools\\RouteFollowCheck\\run.bat --list              列出场景");
            Console.WriteLine("  tools\\RouteFollowCheck\\run.bat --compare 旧目录 新目录   对照两份已有回放");
            Console.WriteLine("  tools\\RouteFollowCheck\\run.bat --timestamp 固定文本 固定报告中的时间");
            Console.WriteLine("  tools\\RouteFollowCheck\\run.bat --out 目录           指定新的空输出目录");
            Console.WriteLine("  tools\\RouteFollowCheck\\run.bat --keep-temp          保留系统临时目录");
            Console.WriteLine();
            Console.WriteLine("退出码：0 健康；3 行为异常/疑点或压力差异；4 工具或证据不全。");
        }

        static int RunMaster(RunOptions options)
        {
            var catalog = CaseCatalog.All();
            var manifest = ReadManifest();
            ValidateManifest(catalog, manifest);
            if (options.ListOnly)
            {
                var byId = catalog.ToDictionary(c => c.Id, StringComparer.Ordinal);
                foreach (string id in manifest)
                {
                    var c = byId[id];
                    Console.WriteLine($"{id}\t{c.Kind}\t{c.Group}\t{c.Title}");
                }
                return 0;
            }

            var byIdMap = catalog.ToDictionary(c => c.Id, StringComparer.Ordinal);
            var selected = new HashSet<string>(StringComparer.Ordinal);
            if (options.Cases.Count == 0 && options.Groups.Count == 0)
            {
                foreach (var id in manifest) selected.Add(id);
            }
            else
            {
                foreach (var id in options.Cases)
                {
                    if (!byIdMap.ContainsKey(id)) throw new ArgumentException($"没有场景 {id}");
                    selected.Add(id);
                }
                foreach (var g in options.Groups)
                {
                    var hits = catalog.Where(c => string.Equals(c.Group, g, StringComparison.Ordinal)).ToList();
                    if (hits.Count == 0) throw new ArgumentException($"没有场景组 {g}");
                    foreach (var c in hits) selected.Add(c.Id);
                }
            }
            var ordered = manifest.Where(selected.Contains).Select(id => byIdMap[id]).ToList();
            if (ordered.Count == 0) throw new ArgumentException("没有选中任何场景");

            string timestamp = options.Timestamp ?? DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string runId = Guid.NewGuid().ToString("N").Substring(0, 10);
            string runDir;
            if (!string.IsNullOrEmpty(options.OutDir))
            {
                runDir = Path.IsPathRooted(options.OutDir)
                    ? options.OutDir
                    : Path.GetFullPath(Path.Combine(RepoPaths.Root, options.OutDir));
                if (Directory.Exists(runDir) && Directory.EnumerateFileSystemEntries(runDir).Any())
                    throw new InvalidOperationException($"输出目录已存在且非空，拒绝覆盖历史报告：{runDir}");
                Directory.CreateDirectory(runDir);
            }
            else
            {
                runDir = Path.Combine(RepoPaths.ReportsDir,
                    $"run-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N").Substring(0, 8)}");
                Directory.CreateDirectory(runDir);
            }
            Directory.CreateDirectory(Path.Combine(runDir, "raw"));
            Directory.CreateDirectory(Path.Combine(runDir, "logs"));
            Directory.CreateDirectory(Path.Combine(runDir, "inputs", "files"));
            Directory.CreateDirectory(Path.Combine(runDir, "inputs", "cases"));

            string tempRoot = Path.Combine(Path.GetTempPath(), "RF2-" + runId);
            Directory.CreateDirectory(tempRoot);
            var sourceHashes = SourceInfo.FileHashes();
            string sourceFingerprint = SourceInfo.Fingerprint(sourceHashes);
            WriteText(Path.Combine(runDir, "source-hashes.txt"),
                string.Join("\n", sourceHashes.Select(kv => $"{kv.Value}  {kv.Key}")) + "\n");
            var git = ReadGitInfo();
            if (!string.IsNullOrEmpty(git.Status))
                WriteText(Path.Combine(runDir, "git-status-start.txt"), git.Status);

            var results = new List<CaseResult>();
            var inputManifest = new List<object>();
            try
            {
                int index = 0;
                foreach (var definition in ordered)
                {
                    index++;
                    string caseRoot = Path.Combine(tempRoot, "c" + index.ToString(CultureInfo.InvariantCulture));
                    Directory.CreateDirectory(caseRoot);
                    var prepared = CaseData.Write(caseRoot, definition);
                    SaveInput(runDir, definition, prepared);
                    inputManifest.Add(new
                    {
                        CaseId = definition.Id,
                        prepared.PathsSha256,
                        prepared.NarrowSha256,
                        OfficialData = definition.UsesOfficialData,
                        Description = prepared.Description,
                    });

                    string rawPath = Path.Combine(runDir, "raw", definition.Id + ".json");
                    string stdoutPath = Path.Combine(runDir, "logs", definition.Id + ".stdout.txt");
                    string stderrPath = Path.Combine(runDir, "logs", definition.Id + ".stderr.txt");
                    var run = SpawnChild(definition.Id, prepared.DataRoot, rawPath, options.TimeoutMs);
                    WriteText(stdoutPath, run.Stdout);
                    WriteText(stderrPath, run.Stderr);

                    CaseResult result;
                    if (run.TimedOut)
                    {
                        result = FailureResult(definition, "工具/证据不全", 4,
                            $"子进程 {options.TimeoutMs}ms 内未结束，已强制终止。");
                    }
                    else if (!File.Exists(rawPath))
                    {
                        result = FailureResult(definition, "工具/证据不全", 4,
                            $"子进程退出码 {run.ExitCode}，没有写出结果文件。{run.Stderr.Trim()}");
                    }
                    else
                    {
                        try
                        {
                            result = JsonSerializer.Deserialize<CaseResult>(
                                File.ReadAllText(rawPath, Encoding.UTF8), JsonDefaults.Options)
                                ?? throw new InvalidOperationException("结果 JSON 为空");
                        }
                        catch (Exception ex)
                        {
                            result = FailureResult(definition, "工具/证据不全", 4,
                                $"子进程结果无法读取：{ex.Message}");
                        }
                    }
                    result.ChildExitCode = run.ExitCode;
                    if (!run.TimedOut && result.ExitCode != run.ExitCode)
                    {
                        result.ToolErrors.Add($"子进程退出码 {run.ExitCode} 与结果文件退出码 {result.ExitCode} 不一致");
                        result.Outcome = "工具/证据不全";
                        result.ExitCode = 4;
                        result.OutcomeDetail = result.ToolErrors[^1];
                    }
                    if (result.ExitCode != 4 &&
                        (result.Id != definition.Id || result.SourceFingerprint != sourceFingerprint
                         || result.DataFingerprint != $"{prepared.PathsSha256}/{prepared.NarrowSha256}"
                         || result.Timeline.Count == 0 || result.Checks.Count == 0))
                        result = FailureResult(definition, "工具/证据不全", 4, "子例身份、输入指纹或回放证据不符");
                    results.Add(result);
                    Console.WriteLine($"{result.Id}：{result.Outcome}（退出码 {result.ExitCode}）");
                }
            }
            finally
            {
                try
                {
                    if (!options.KeepTemp && Directory.Exists(tempRoot))
                        Directory.Delete(tempRoot, true);
                }
                catch { }
            }

            var summary = BuildSummary(options, timestamp, runDir, sourceFingerprint, git, results);
            if (SourceInfo.Fingerprint() != sourceFingerprint)
            {
                summary.ToolErrors.Add("运行期间源码或输入已变化，本批结果已过期");
                summary.Outcome = "工具/证据不全";
                summary.ExitCode = 4;
                Console.Error.WriteLine(summary.ToolErrors[^1]);
            }
            if (options.KeepTemp) summary.TempRoot = tempRoot;
            WriteInputManifest(runDir, inputManifest);
            WriteJson(Path.Combine(runDir, "behaviors.json"), results);
            WriteJson(Path.Combine(runDir, "summary.json"), summary);
            ReportWriter.Write(runDir, summary, results, sourceHashes);
            Console.WriteLine($"报告目录：{runDir}");
            if (options.KeepTemp) Console.WriteLine($"临时证据：{tempRoot}");
            Console.WriteLine($"汇总：{results.Count} 个场景，通过 {summary.Pass}，疑点复现 {summary.SuspicionReproduced}，" +
                              $"行为异常 {summary.BehaviorAnomaly}，压力差异 {summary.PressureDifference}，" +
                              $"工具/证据不全 {summary.ToolFailure}；退出码 {summary.ExitCode}");
            return summary.ExitCode;
        }

        static int RunChild(RunOptions options)
        {
            var definition = CaseCatalog.All().FirstOrDefault(c => c.Id == options.ChildCase);
            var result = definition != null
                ? new CaseResult
                {
                    Id = definition.Id,
                    Group = definition.Group,
                    Title = definition.Title,
                    Kind = definition.Kind.ToString(),
                    UsesOfficialData = definition.UsesOfficialData,
                    InputNote = definition.InputNote,
                    Suspicion = definition.Suspicion,
                    StartMs = 10000,
                }
                : new CaseResult { Id = options.ChildCase ?? "", Title = "未知场景" };
            try
            {
                if (definition == null)
                {
                    result.ToolErrors.Add($"找不到场景 {options.ChildCase}");
                    result.Outcome = "工具/证据不全";
                    result.ExitCode = 4;
                    WriteJson(options.ResultPath!, result);
                    return 4;
                }

                if (!VerifyInputs(options.DataRoot!, options.ChildCase!, out var meta, out var inputError))
                {
                    result.ToolErrors.Add(inputError);
                    result.Outcome = "工具/证据不全";
                    result.ExitCode = 4;
                    result.OutcomeDetail = inputError;
                    result.DataFingerprint = meta != null
                        ? $"{meta.PathsSha256}/{meta.NarrowSha256}"
                        : "";
                    WriteJson(options.ResultPath!, result);
                    return 4;
                }
                Common.ModDir = options.DataRoot!;
                BuildInfo.ModName = "WkAccess";
                GameFrameTick.ResetForCase();
                var engine = new ReplayEngine(definition, options.DataRoot!);
                ReplayRuntime.Current = engine;
                engine.LoadBundled();
                definition.Run(engine);
                engine.Finish();
                definition.Check(engine);
                engine.CompleteOutcome();
                result = engine.Result;
                result.DataFingerprint = $"{meta!.PathsSha256}/{meta.NarrowSha256}";
                result.SourceFingerprint = SourceInfo.Fingerprint();
                result.ChildExitCode = result.ExitCode;
                WriteJson(options.ResultPath!, result);
                Console.WriteLine($"{result.Id} {result.Outcome}");
                return result.ExitCode;
            }
            catch (Exception ex)
            {
                result.ToolErrors.Add($"子例顶层失败：{ex.GetType().Name}: {ex.Message}");
                result.Outcome = "工具/证据不全";
                result.ExitCode = 4;
                result.OutcomeDetail = result.ToolErrors[^1];
                try { WriteJson(options.ResultPath!, result); } catch { }
                Console.Error.WriteLine(result.OutcomeDetail);
                return 4;
            }
        }

        sealed class ChildRun
        {
            public int ExitCode { get; set; }
            public bool TimedOut { get; set; }
            public string Stdout { get; set; } = "";
            public string Stderr { get; set; } = "";
        }

        static ChildRun SpawnChild(string caseId, string dataRoot, string resultPath, int timeoutMs)
        {
            string processPath = System.Environment.ProcessPath
                ?? throw new InvalidOperationException("无法取得当前进程路径");
            var psi = new ProcessStartInfo
            {
                FileName = processPath,
                WorkingDirectory = RepoPaths.Root,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            if (string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                string? entry = Assembly.GetEntryAssembly()?.Location;
                if (string.IsNullOrEmpty(entry)) throw new InvalidOperationException("无法取得入口程序集路径");
                psi.ArgumentList.Add(entry);
            }
            psi.ArgumentList.Add("--run-case");
            psi.ArgumentList.Add(caseId);
            psi.ArgumentList.Add("--data-root");
            psi.ArgumentList.Add(dataRoot);
            psi.ArgumentList.Add("--result");
            psi.ArgumentList.Add(resultPath);

            using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动子进程");
            var stdoutTask = p.StandardOutput.ReadToEndAsync();
            var stderrTask = p.StandardError.ReadToEndAsync();
            bool exited = p.WaitForExit(timeoutMs);
            if (!exited)
            {
                try { p.Kill(true); } catch { }
                try { p.WaitForExit(5000); } catch { }
            }
            var run = new ChildRun
            {
                TimedOut = !exited,
                Stdout = stdoutTask.GetAwaiter().GetResult(),
                Stderr = stderrTask.GetAwaiter().GetResult(),
                ExitCode = exited ? p.ExitCode : -1,
            };
            return run;
        }

        static CaseResult FailureResult(CaseDefinition definition, string outcome, int exitCode, string detail)
        {
            return new CaseResult
            {
                Id = definition.Id,
                Group = definition.Group,
                Title = definition.Title,
                Kind = definition.Kind.ToString(),
                UsesOfficialData = definition.UsesOfficialData,
                InputNote = definition.InputNote,
                Suspicion = definition.Suspicion,
                Outcome = outcome,
                ExitCode = exitCode,
                OutcomeDetail = detail,
                ToolErrors = { detail },
            };
        }

        static List<string> ReadManifest()
        {
            if (!File.Exists(RepoPaths.ManifestPath))
                throw new FileNotFoundException($"场景清单不存在：{RepoPaths.ManifestPath}");
            var ids = new List<string>();
            foreach (var raw in File.ReadAllLines(RepoPaths.ManifestPath, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                ids.Add(line);
            }
            return ids;
        }

        static void ValidateManifest(List<CaseDefinition> catalog, List<string> manifest)
        {
            var dupCatalog = catalog.GroupBy(c => c.Id, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            var dupManifest = manifest.GroupBy(x => x, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (dupCatalog.Count > 0) throw new InvalidOperationException("编译内重复场景：" + string.Join(",", dupCatalog));
            if (dupManifest.Count > 0) throw new InvalidOperationException("清单重复场景：" + string.Join(",", dupManifest));
            var catIds = catalog.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
            var manIds = manifest.ToHashSet(StringComparer.Ordinal);
            var missing = manIds.Where(id => !catIds.Contains(id)).OrderBy(x => x, StringComparer.Ordinal).ToList();
            var extra = catIds.Where(id => !manIds.Contains(id)).OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (missing.Count > 0 || extra.Count > 0)
                throw new InvalidOperationException(
                    $"场景清单与实现不一致：清单有但未实现=[{string.Join(",", missing)}]，实现有但清单没有=[{string.Join(",", extra)}]");
        }

        static bool VerifyInputs(string dataRoot, string caseId, out InputMeta? meta, out string error)
        {
            meta = null;
            error = "";
            if (string.IsNullOrWhiteSpace(dataRoot) || !Directory.Exists(dataRoot))
            {
                error = $"输入目录不存在：{dataRoot}";
                return false;
            }
            string metaPath = Path.Combine(dataRoot, "case-input.json");
            if (!File.Exists(metaPath))
            {
                error = $"缺少输入清单：{metaPath}";
                return false;
            }
            try
            {
                meta = JsonSerializer.Deserialize<InputMeta>(
                    File.ReadAllText(metaPath, Encoding.UTF8), JsonDefaults.Options);
            }
            catch (Exception ex)
            {
                error = $"输入清单无法读取：{ex.Message}";
                return false;
            }
            if (meta == null || !string.Equals(meta.CaseId, caseId, StringComparison.Ordinal))
            {
                error = $"输入清单场景号不符：期望 {caseId}，实际 {meta?.CaseId}";
                return false;
            }
            string paths = Path.Combine(dataRoot, "WkAccess", "bundled-paths.json");
            string narrow = Path.Combine(dataRoot, "WkAccess", "bundled-narrow.json");
            if (!File.Exists(paths)) { error = $"缺少路线输入：{paths}"; return false; }
            if (!File.Exists(narrow)) { error = $"缺少窄桥输入：{narrow}"; return false; }
            string ph = RepoPaths.Sha256File(paths);
            string nh = RepoPaths.Sha256File(narrow);
            if (!string.Equals(ph, meta.PathsSha256, StringComparison.OrdinalIgnoreCase))
            {
                error = $"路线输入哈希变化：期望 {meta.PathsSha256}，实际 {ph}";
                return false;
            }
            if (!string.Equals(nh, meta.NarrowSha256, StringComparison.OrdinalIgnoreCase))
            {
                error = $"窄桥输入哈希变化：期望 {meta.NarrowSha256}，实际 {nh}";
                return false;
            }
            return true;
        }

        static void SaveInput(string runDir, CaseDefinition definition, PreparedCaseData prepared)
        {
            string filesDir = Path.Combine(runDir, "inputs", "files");
            string casesDir = Path.Combine(runDir, "inputs", "cases");
            SaveByHash(filesDir, prepared.PathsJson, prepared.PathsSha256);
            SaveByHash(filesDir, prepared.NarrowJson, prepared.NarrowSha256);
            var meta = new InputMeta
            {
                CaseId = definition.Id,
                PathsSha256 = prepared.PathsSha256,
                NarrowSha256 = prepared.NarrowSha256,
                OfficialData = definition.UsesOfficialData,
                Description = prepared.Description,
            };
            WriteJson(Path.Combine(casesDir, definition.Id + ".json"), meta);
        }

        static void SaveByHash(string filesDir, string sourcePath, string hash)
        {
            string target = Path.Combine(filesDir, hash.ToLowerInvariant() + ".json");
            if (!File.Exists(target)) File.Copy(sourcePath, target, false);
        }

        static void WriteInputManifest(string runDir, List<object> entries)
        {
            WriteJson(Path.Combine(runDir, "inputs", "manifest.json"), entries);
        }

        static RunSummary BuildSummary(RunOptions options, string timestamp, string runDir,
            string sourceFingerprint, GitInfo git, List<CaseResult> results)
        {
            var s = new RunSummary
            {
                Timestamp = timestamp,
                RepoRoot = RepoPaths.Root,
                GitCommit = git.Commit,
                GitBranch = git.Branch,
                GitStatus = git.StatusSummary,
                SourceFingerprint = sourceFingerprint,
                Cases = results.Select(r => r.Id).ToList(),
                Total = results.Count,
            };
            s.Pass = results.Count(r => r.Outcome == "通过");
            s.SuspicionReproduced = results.Count(r => r.Outcome == "疑点复现");
            s.BehaviorAnomaly = results.Count(r => r.Outcome == "行为异常");
            s.PressureObserved = results.Count(r => r.Outcome == "压力实验观察");
            s.PressureDifference = results.Count(r => r.Outcome == "压力实验差异");
            s.ProbeNotReproduced = results.Count(r => r.Outcome == "疑点未复现");
            s.ToolFailure = results.Count(r => r.Outcome == "工具/证据不全");
            s.ToolErrors = results.SelectMany(r => r.ToolErrors.Select(e => $"{r.Id}: {e}")).ToList();
            if (s.ToolFailure > 0 || s.ToolErrors.Count > 0)
            {
                s.Outcome = "工具/证据不全";
                s.ExitCode = 4;
            }
            else if (s.BehaviorAnomaly > 0 || s.SuspicionReproduced > 0 || s.PressureDifference > 0)
            {
                s.Outcome = "存在行为异常/疑点";
                s.ExitCode = 3;
            }
            else
            {
                s.Outcome = "健康";
                s.ExitCode = 0;
            }
            return s;
        }

        sealed class GitInfo
        {
            public string Commit { get; set; } = "";
            public string Branch { get; set; } = "";
            public string Status { get; set; } = "";
            public string StatusSummary { get; set; } = "";
        }

        static GitInfo ReadGitInfo()
        {
            string commit = RunGit("rev-parse HEAD");
            string branch = RunGit("branch --show-current");
            string status = RunGit("--no-optional-locks status --short -b");
            string summary = "";
            if (!string.IsNullOrEmpty(status))
            {
                int lines = status.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
                summary = $"SHA256:{RepoPaths.Sha256Text(status)} 共 {lines} 行";
            }
            return new GitInfo
            {
                Commit = commit.Trim(),
                Branch = branch.Trim(),
                Status = status,
                StatusSummary = summary,
            };
        }

        static string RunGit(string argLine)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "git",
                    WorkingDirectory = RepoPaths.Root,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                };
                foreach (var part in argLine.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    psi.ArgumentList.Add(part);
                using var p = Process.Start(psi);
                if (p == null) return "";
                string stdout = p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                p.WaitForExit(10000);
                return p.ExitCode == 0 ? stdout : "";
            }
            catch
            {
                return "";
            }
        }

        static void WriteJson<T>(string path, T value)
        {
            File.WriteAllText(path, JsonSerializer.Serialize(value, JsonDefaults.Options), new UTF8Encoding(false));
        }

        static void WriteText(string path, string text)
        {
            File.WriteAllText(path, text ?? "", new UTF8Encoding(false));
        }
    }
}
