namespace WkAccess.RouteFollowCheck
{
    public static class ReportWriter
    {
        public static void Write(string runDir, RunSummary summary, List<CaseResult> results,
            Dictionary<string, string> sourceHashes)
        {
            var sb = new StringBuilder();
            sb.AppendLine("RouteFollowCheck 导航跟随离线回放报告");
            sb.AppendLine($"批次：{summary.Batch}");
            sb.AppendLine($"检查时间：{summary.Timestamp}");
            sb.AppendLine($"仓库根目录：{summary.RepoRoot}");
            sb.AppendLine($"Git：分支 {summary.GitBranch}，提交 {summary.GitCommit}，开工状态 {summary.GitStatus}");
            sb.AppendLine($"源码指纹：{summary.SourceFingerprint}");
            if (summary.TempRoot.Length > 0) sb.AppendLine($"临时证据根目录：{summary.TempRoot}");
            sb.AppendLine();
            sb.AppendLine("一、结果汇总");
            sb.AppendLine($"场景 {summary.Total} 个：通过 {summary.Pass}，疑点复现 {summary.SuspicionReproduced}，" +
                          $"行为异常 {summary.BehaviorAnomaly}，压力实验观察 {summary.PressureObserved}，" +
                          $"压力实验差异 {summary.PressureDifference}，疑点未复现 {summary.ProbeNotReproduced}，" +
                          $"工具/证据不全 {summary.ToolFailure}。");
            sb.AppendLine($"统一退出码：{summary.ExitCode}（{summary.Outcome}）");
            sb.AppendLine();
            sb.AppendLine("二、场景状态");
            foreach (var g in results.GroupBy(r => r.Group, StringComparer.Ordinal))
            {
                var list = g.ToList();
                sb.AppendLine($"  {g.Key}：{list.Count} 例；通过 {list.Count(x => x.Outcome == "通过")}，" +
                              $"疑点复现 {list.Count(x => x.Outcome == "疑点复现")}，" +
                              $"行为异常 {list.Count(x => x.Outcome == "行为异常")}，" +
                              $"压力观察 {list.Count(x => x.Outcome == "压力实验观察")}，" +
                              $"压力差异 {list.Count(x => x.Outcome == "压力实验差异")}，" +
                              $"工具/证据不全 {list.Count(x => x.Outcome == "工具/证据不全")}");
                foreach (var r in list)
                {
                    sb.AppendLine($"    {r.Id}  {r.Outcome}  [{r.Kind}]  {r.Title}");
                    foreach (var e in r.ToolErrors)
                        sb.AppendLine($"      工具错误：{e}");
                    foreach (var c in r.Checks.Where(c => !c.Passed).Take(3))
                        sb.AppendLine($"      首个差异：{c.Name}；期望={c.Expected}；实测={c.Actual}" +
                                      (c.ContextId.Length > 0 ? $"；位置={c.ContextId}" : ""));
                }
            }
            sb.AppendLine();
            sb.AppendLine("三、源码复用与模拟边界");
            sb.AppendLine("真实代码：RouteFollower.cs、RouteFollower.Matching.cs、RouteFollower.Deviation.cs、RouteFollower.Arrival.cs、RouteFollower.State.cs、BundledPathReader.cs、RoutePlanner.cs、NarrowCenterline.cs、AreasData.cs 整份链接编译；" +
                          "实际执行 LoadBundledPaths、StartFollowTo、FollowMain、ComputeRoute、FollowStep、FinishFollow、NarrowCenterline.ParseNarrowFile/SetLines/Update/TryAnchor、RoutePlanner.TryPlan。");
            sb.AppendLine("模拟边界：玩家/角色、地图、朝向、CG、寻路返回、游戏线程队列、200ms 登记表、读屏、日志、NavigationBeacon、RouteMarks、AutoPath、RouteRecorder 替身。");
            sb.AppendLine("时间：Environment.TickCount 通过编译期 global using 指向虚拟时钟；工具自身的进程、文件和系统时间写 System.Environment。");
            sb.AppendLine("窄桥锚点：信标替身只证明调用和传参；NarrowCenterline.TryAnchor 为真实源码。");
            sb.AppendLine("未验证：真实 NavMesh 可走性、真实游戏帧泵/线程、真实读屏、真实菜单解锁、跨程序集热重载、真实过桥。");
            sb.AppendLine();
            sb.AppendLine("四、正式源码与工具输入指纹");
            foreach (var kv in sourceHashes.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                sb.AppendLine($"  {kv.Value}  {kv.Key}");
            sb.AppendLine();
            sb.AppendLine("五、输入、期望和实测的存放");
            sb.AppendLine("  输入：inputs/files 下按 SHA-256 保存原始 bundled-paths.json / bundled-narrow.json；inputs/cases 保存每个子例的输入清单；inputs/manifest.json 为总表。");
            sb.AppendLine("  期望：工具的 Expectations 源码只读定义核准期望；普通运行不会写回。");
            sb.AppendLine("  实测：raw/<场景号>.json 保留原始回路结果；behaviors.json 是机器可比的行为总表；logs 保留子进程输出。");
            sb.AppendLine("  两份正式路线数据：官方数据子例使用当前磁盘文件的逐字节副本；合成数据另建文件。");
            sb.AppendLine();
            sb.AppendLine("六、正常、疑点、压力实验和工具失败");
            sb.AppendLine("  “疑点复现”不是通过项，统一退出码仍为 3；基线没有登记已知问题豁免，也不把工具失败归入行为异常。");
            sb.AppendLine();
            sb.AppendLine("七、逐例摘要");
            foreach (var r in results)
            {
                sb.AppendLine($"── {r.Id} {r.Title} ──");
                sb.AppendLine($"  结果：{r.Outcome}（退出码 {r.ExitCode}）；类型：{r.Kind}；正式数据：{(r.UsesOfficialData ? "是" : "否")}");
                if (r.Suspicion.Length > 0) sb.AppendLine($"  疑点：{r.Suspicion}");
                sb.AppendLine($"  输入说明：{r.InputNote}");
                sb.AppendLine($"  输入指纹：{r.DataFingerprint}");
                sb.AppendLine($"  检查：{r.Checks.Count} 项，通过 {r.Checks.Count(c => c.Passed)}，失败 {r.Checks.Count(c => !c.Passed)}");
                if (r.Checks.Count > 0)
                {
                    foreach (var c in r.Checks.Take(8))
                        sb.AppendLine($"    {(c.Passed ? "通过" : "失败")} {c.Name}：期望 {c.Expected}，实测 {c.Actual}");
                    if (r.Checks.Count > 8) sb.AppendLine($"    ……其余 {r.Checks.Count - 8} 项见 raw JSON");
                }
                sb.AppendLine($"  语音 {r.Speech.Count} 句，寻路 {r.PathCalls.Count} 次，选路 {r.Routes.Count} 次，" +
                              $"事件 {r.Events.Count} 次，信标调用 {r.BeaconCalls.Count} 次，调度事件 {r.SchedulerRecords.Count} 次");
                if (r.Speech.Count > 0)
                {
                    foreach (var s in r.Speech.Take(12))
                        sb.AppendLine($"    语音[{s.Order}] @{s.TimeMs} interrupt={s.Interrupt.ToString().ToLowerInvariant()}：{s.Text}");
                    if (r.Speech.Count > 12) sb.AppendLine($"    ……其余 {r.Speech.Count - 12} 句见 raw JSON");
                }
                if (r.Routes.Count > 0)
                {
                    foreach (var route in r.Routes.Take(6))
                        sb.AppendLine($"    选路 reason={route.Reason} mode={route.Mode} 点数={route.Path.Count} " +
                                      $"起点={route.Origin} 终点={route.Goal}");
                }
                sb.AppendLine($"  最终：Following={r.FinalState.Following.ToString().ToLowerInvariant()} Owner={r.FinalState.Owner} " +
                              $"Target={r.FinalState.TargetName} 任务={r.FinalState.TickEntry} 调度项={r.FinalState.SchedulerEntryCount} " +
                              $"Session={r.FinalState.Session}");
                if (!string.IsNullOrEmpty(r.OutcomeDetail))
                    sb.AppendLine($"  结论说明：{r.OutcomeDetail}");
                sb.AppendLine();
            }
            sb.AppendLine("八、一条完整正常轨迹");
            var normal = results.FirstOrDefault(r => r.Id == "A1.1") ?? results.FirstOrDefault(r => r.Outcome == "通过");
            if (normal != null) AppendFullCase(sb, normal);
            else sb.AppendLine("  没有可输出的正常轨迹。");
            sb.AppendLine();
            sb.AppendLine("九、所有疑点的最短复现");
            foreach (var r in results.Where(r => r.Outcome is "疑点复现" or "行为异常" or "压力实验差异"))
            {
                sb.AppendLine($"── {r.Id} {r.Title} ──");
                if (r.Suspicion.Length > 0) sb.AppendLine($"  疑点：{r.Suspicion}");
                foreach (var c in r.Checks.Where(c => !c.Passed).Take(5))
                    sb.AppendLine($"  失败检查：{c.Name}；期望 {c.Expected}；实测 {c.Actual}；位置 {c.ContextId}");
                foreach (var c in r.Checks.Where(c => c.Passed).Take(8))
                    sb.AppendLine($"  复现证据：{c.Name}；{c.Actual}");
                sb.AppendLine("  原始最小步骤：");
                AppendCompactTimeline(sb, r, 12);
                sb.AppendLine();
            }
            if (!results.Any(r => r.Outcome is "疑点复现" or "行为异常" or "压力实验差异"))
                sb.AppendLine("  本次没有疑点或行为异常。");
            sb.AppendLine();
            sb.AppendLine("十、工具/证据不全");
            if (summary.ToolFailure == 0 && summary.ToolErrors.Count == 0) sb.AppendLine("  无。");
            else
            {
                foreach (var e in summary.ToolErrors) sb.AppendLine("  " + e);
            }
            sb.AppendLine();
            sb.AppendLine("十一、只撤回本批新增工具和说明");
            sb.AppendLine("  本批只新增 tools\\RouteFollowCheck\\ 和 csharp\\docs\\ 下的基线报告；不删除、不还原任何已有源码和工具。");
            sb.AppendLine("  不修改 GameDir、存档、个人配置、已有报告、计划、版本或正式路线数据。");
            File.WriteAllText(Path.Combine(runDir, "报告.txt"), sb.ToString(), new UTF8Encoding(false));
        }

        static void AppendFullCase(StringBuilder sb, CaseResult r)
        {
            sb.AppendLine($"场景 {r.Id} {r.Title}；结果 {r.Outcome}；输入说明 {r.InputNote}");
            if (r.Checks.Count > 0)
            {
                sb.AppendLine("  核准检查：");
                foreach (var c in r.Checks)
                    sb.AppendLine($"    {(c.Passed ? "通过" : "失败")} {c.Name}：期望 {c.Expected}，实测 {c.Actual}");
            }
            AppendCompactTimeline(sb, r, int.MaxValue);
            if (r.Speech.Count > 0)
            {
                sb.AppendLine("  全部语音（按发生顺序）：");
                foreach (var s in r.Speech)
                    sb.AppendLine($"    #{s.Order} @{s.TimeMs} interrupt={s.Interrupt.ToString().ToLowerInvariant()} {s.Text}");
            }
            if (r.PathCalls.Count > 0)
            {
                sb.AppendLine("  全部寻路约定与返回：");
                foreach (var p in r.PathCalls)
                {
                    sb.AppendLine($"    #{p.Ordinal} [{p.Label}] 匹配={p.Matched.ToString().ToLowerInvariant()} " +
                                  $"{p.Map} {p.Start} -> {p.Goal} 约定={p.ExpectedKind} 实测={p.ActualKind} " +
                                  $"返回点数={p.ReturnedPoints.Count}" + (p.Mismatch.Length > 0 ? $" 差异={p.Mismatch}" : ""));
                }
            }
            if (r.Routes.Count > 0)
            {
                sb.AppendLine("  全部选路结果：");
                foreach (var route in r.Routes)
                    sb.AppendLine($"    reason={route.Reason} mode={route.Mode} target={route.TargetName} " +
                                  $"path={string.Join(" ", route.Path.Select(p => p.ToString()))}");
            }
            if (r.Events.Count > 0)
            {
                sb.AppendLine("  事件：");
                foreach (var e in r.Events)
                    sb.AppendLine($"    {e.Kind} 参数={e.Argument} 事件内owner={e.InsideState.Owner} " +
                                  $"事件内Following={e.InsideState.Following.ToString().ToLowerInvariant()} " +
                                  $"监听器返回owner={e.AfterHandlerState.Owner} " +
                                  $"整拍结束owner={e.AfterTimelineState.Owner}");
            }
            sb.AppendLine($"  最终状态：Following={r.FinalState.Following.ToString().ToLowerInvariant()} Owner={r.FinalState.Owner} " +
                          $"Target={r.FinalState.TargetName} 任务={r.FinalState.TickEntry} " +
                          $"调度项={r.FinalState.SchedulerEntryCount} Session={r.FinalState.Session}");
        }

        static void AppendCompactTimeline(StringBuilder sb, CaseResult r, int max)
        {
            int n = 0;
            foreach (var t in r.Timeline)
            {
                if (n++ >= max)
                {
                    sb.AppendLine($"    ……其余时间线见 raw/{r.Id}.json");
                    break;
                }
                sb.AppendLine($"    [{t.Seq}] @{t.AtMs} {t.Id} {t.Label} {t.Args}".TrimEnd());
                sb.AppendLine($"      输入：玩家=({t.Before.PlayerX:0.###},{t.Before.PlayerY:0.###},{t.Before.PlayerZ:0.###}) " +
                              $"朝向={t.Before.Yaw:0.###} 地图={t.Before.Map} CG={t.Before.CgState} 角色={t.Before.PawnState}");
                if (t.Speech.Count > 0) sb.AppendLine("      语音：" + string.Join(" ｜ ", t.Speech));
                if (t.PathCallOrdinals.Count > 0) sb.AppendLine("      寻路序号：" + string.Join(",", t.PathCallOrdinals));
                if (t.RouteReasons.Count > 0) sb.AppendLine("      选路：" + string.Join(",", t.RouteReasons));
                if (t.EventKinds.Count > 0) sb.AppendLine("      事件：" + string.Join(",", t.EventKinds));
                if (t.FiredEntries.Count > 0) sb.AppendLine("      触发任务：" + string.Join(",", t.FiredEntries));
                sb.AppendLine($"      结束：Following={t.After.Following.ToString().ToLowerInvariant()} Owner={t.After.Owner} " +
                              $"Target={t.After.TargetName} 任务={t.After.TickEntry} 调度项={t.After.SchedulerEntryCount} " +
                              $"NeedRepath={t.After.NeedRepath.ToString().ToLowerInvariant()} " +
                              $"CacheRouteNarrow={t.After.CacheRouteNarrow.ToString().ToLowerInvariant()} " +
                              $"NarrowInside={t.After.NarrowInside.ToString().ToLowerInvariant()}");
            }
        }
    }
}
