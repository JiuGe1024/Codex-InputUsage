using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace CodexInputUsage
{
    internal static class AgentUsageChecks
    {
        internal static bool Run(StringBuilder report, string workDir)
        {
            DateTime now = DateTime.UtcNow;
            long end = Millis(now) / 1000 * 1000;
            var rows = new List<StateThreadRecord>
            {
                new StateThreadRecord { Id = "root", Title = "示例主会话", Model = "gpt-6.2-sol" },
                new StateThreadRecord { Id = "child", ParentThreadId = "root", Kind = StateThreadKind.SubagentSpawn, Model = "gpt-6-astra" },
                new StateThreadRecord { Id = "guardian", Kind = StateThreadKind.Guardian, Model = "codex-auto-review" },
                new StateThreadRecord { Id = "lost", ParentThreadId = "child", Kind = StateThreadKind.SubagentSpawn, TokensUsed = 30,
                    RecencyAtMs = end - 60000, Model = "gpt-6.2-sol" }
            };
            var data = new UsageHistoryData(rows, new Dictionary<string, UsageResponse[]>
            {
                { "root", new[] { Response(end - 60 * 60000, 10, "boundary", 8, 5, "gpt-6.2-sol"), Response(end - 60 * 60000 - 1, 20, "older", 16, 16, "gpt-6.3-astra"), Response(end, 50, "now", 40, 36, "gpt-6.2-sol") } },
                { "child", new[] { Response(end - 1000, 10, "boundary", 8, 5, "gpt-6.2-sol"), Response(end - 1000, 40, "child-response", 32, 24) } },
                { "guardian", new[] { Response(end - 30000, 90, "guardian-response", 80, 40), Response(end + 60000, 120, "future", 100, 100) } }
            });
            long reset = end / 1000 + 3600;
            var fixedNow = UsageHistoryData.Epoch.AddMilliseconds(end);
            var cycle120 = UsageHistoryData.QuotaCycle(data, reset, 120, fixedNow);
            var cycleWeek = UsageHistoryData.QuotaCycle(data, reset, 10080, fixedNow);
            var cycleEmpty = UsageHistoryData.QuotaCycle(data, reset, 1, fixedNow);
            var cycleResetEmpty = UsageHistoryData.QuotaCycle(data, end / 1000, 300, fixedNow);
            var cycleResetAfter = UsageHistoryData.QuotaCycle(data, end / 1000 - 1, 300, fixedNow);
            var fallbackOnly = new UsageHistoryData(
                new List<StateThreadRecord> { new StateThreadRecord { Id = "only-sqlite", TokensUsed = 30, RecencyAtMs = end - 60000 } },
                new Dictionary<string, UsageResponse[]>());
            var cycleFallback = UsageHistoryData.QuotaCycle(fallbackOnly, reset, 120, fixedNow);

            bool boundaries = UsageHistoryData.QuotaCycleTokens(data, reset, 120, fixedNow) == 220
                && UsageHistoryData.QuotaCycleTokens(data, reset, 10080, fixedNow) == 240
                && UsageHistoryData.QuotaCycleTokens(data, reset, 1, fixedNow) == 0;
            bool resets = UsageHistoryData.QuotaCycleTokens(data, end / 1000, 300, fixedNow) == 0
                && UsageHistoryData.QuotaCycleTokens(data, end / 1000 - 1, 300, fixedNow) == 50
                && UsageHistoryData.QuotaCycleTokens(data, null, 300, fixedNow) == null
                && UsageHistoryData.QuotaCycleTokens(data, 0, 300, fixedNow) == null
                && UsageHistoryData.QuotaCycleTokens(null, reset, 300, fixedNow) == null;
            bool cycleCosts = cycle120.Value.Cost == 13810 && cycle120.Value.PricedTokens == 60
                && cycle120.Value.CostLabel == "<$0.01" && cycleWeek.Value.Cost == 30450
                && cycleResetEmpty.Value.CostLabel == "$0.00" && cycleResetAfter.Value.Cost == 11160
                && cycleResetAfter.Value.CostLabel == "<$0.01" && cycleFallback.Value.CostLabel == "—";
            report.AppendLine("quota_cycle_cost_tests pricing=" + cycleCosts);
            bool cacheRates = cycle120.HasValue && cycle120.Value.InputTokens == 160 && cycle120.Value.CachedInputTokens == 105
                && cycle120.Value.CacheHitPct.HasValue && Math.Abs(cycle120.Value.CacheHitPct.Value - 65.625) < 1e-6
                && cycleWeek.HasValue && cycleWeek.Value.InputTokens == 176 && cycleWeek.Value.CachedInputTokens == 121
                && cycleWeek.Value.CacheHitPct.HasValue && Math.Abs(cycleWeek.Value.CacheHitPct.Value - 68.75) < 1e-6
                && cycleEmpty.HasValue && !cycleEmpty.Value.CacheHitPct.HasValue
                && cycleResetEmpty.HasValue && !cycleResetEmpty.Value.CacheHitPct.HasValue
                && cycleResetAfter.HasValue && cycleResetAfter.Value.CacheHitPct.HasValue && Math.Abs(cycleResetAfter.Value.CacheHitPct.Value - 90.0) < 1e-6
                && cycleFallback.HasValue && cycleFallback.Value.Tokens == 30 && !cycleFallback.Value.CacheHitPct.HasValue
                && !UsageHistoryData.QuotaCycle(null, reset, 300, fixedNow).HasValue;
            var quotaTracker = new RolloutSessionTracker();
            quotaTracker.Reset("root", "IPC", null);
            string quotaLine = Event(fixedNow, "token_count",
                "\"rate_limits\":{\"limit_id\":\"codex\",\"primary\":{\"used_percent\":28,\"window_minutes\":120},\"secondary\":{\"used_percent\":40}}");
            quotaTracker.ConsumeInterestingLine(quotaLine);
            var windows = quotaTracker.BuildSnapshot();
            var reader = new AccountQuotaReader();
            var account = reader.ParseRateLimitsLine(quotaLine, "synthetic");
            var patched = new SessionMetricsSnapshot();
            AccountQuotaReader.ApplyToSnapshot(patched, account);
            bool defaults = windows.PrimaryWindowMinutes == 120 && windows.SecondaryWindowMinutes == 10080 &&
                new AccountQuotaSnapshot().PrimaryWindowMinutes == 300 && account != null &&
                patched.PrimaryWindowMinutes == 120 && patched.SecondaryWindowMinutes == 10080 &&
                reader.ParseRateLimitsLine(quotaLine.Replace("\"codex\"", "\"other\""), "synthetic") == null;
            report.AppendLine(string.Format("quota_cycle_usage_tests boundaries_dedup={0} resets_missing={1} cache_rate={2} window_minutes={3}", boundaries, resets, cacheRates, defaults));

            string week = "{\"used_percent\":37,\"window_minutes\":10080,\"resets_at\":" + reset + "}";
            string first = Event(fixedNow.AddSeconds(1), "token_count",
                "\"rate_limits\":{\"primary\":" + week + ",\"secondary\":null}");
            string second = Event(fixedNow.AddSeconds(2), "token_count",
                "\"rate_limits\":{\"primary\":null,\"secondary\":" + week + "}");
            quotaTracker.ConsumeInterestingLine(first);
            var single = quotaTracker.BuildSnapshot();
            AccountQuotaReader.ApplyToSnapshot(patched, reader.ParseRateLimitsLine(second, "synthetic"));
            AccountQuotaReader.ApplyToSnapshot(patched, account);
            var prefs = new StripSlotPreferences { ShowQuota5h = true };
            bool weekly = single.WeeklyOnly && single.SecondaryUsedPct == 37 && single.SecondaryResetsAt == reset
                && patched.WeeklyOnly && patched.SecondaryUsedPct == 37 && !patched.PrimaryResetsAt.HasValue
                && patched.SecondaryWindowMinutes == 10080 && !windows.WeeklyOnly
                && StripRenderModel.BuildVariants(single, prefs, fixedNow)[0].QuotaPillText == "周 63%";
            report.AppendLine("weekly_only_tests slots_and_pill=" + weekly);
            single.SecondaryResetsAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86400;
            single.QuotaObservedAtUtc = DateTime.UtcNow;
            using (var preview = DetailPopoverForm.RenderPreviewBitmap(single, ThemePalette.Light, PopoverTab.Session))
                preview.Save(Path.Combine(workDir, "preview-weekly-only.png"), ImageFormat.Png);

            var history = data.Build(UsagePeriod.Day, fixedNow.ToLocalTime(), now, now);
            bool totals = history.AllTimeThreads == 1 && history.Total.Sessions == 1 && history.Total.SubagentIds.Count == 3
                && history.Total.GuardianTokens == 90 && history.Total.SubagentTokens == 160 && history.Total.Tokens == 240
                && history.TopThreads.Length == 1 && history.TopThreads[0].Tokens == 150 && history.TopThreads[0].SubagentCount == 2
                && history.Models.Any(m => m.Key == "codex-auto-review" && m.Value.Tokens == 90);
            bool graph = CheckGraph();
            bool fork = CheckFork(workDir, fixedNow, report);
            bool progressive = CheckProgressiveLoad();
            bool projected, interacted, previews;
            CheckProjection(report, workDir, now, out projected, out interacted, out previews);
            report.AppendLine(string.Format("subagent_detail_tests graph={0} fork_incremental={1} projection={2} usage={3} interaction={4} previews={5} progressive={6}",
                graph, fork, projected, totals, interacted, previews, progressive));
            return weekly && cycleCosts && boundaries && resets && cacheRates && defaults && graph && fork && projected && totals && interacted && previews && progressive;
        }

        private static bool CheckProgressiveLoad()
        {
            int lookups = 0;
            var child = new StateThreadRecord { Id = "child", TokensUsed = 42, ParentThreadId = "root" };
            var reader = new SubagentMetricsReader(id =>
            {
                lookups++;
                return id == "root" ? new List<StateThreadRecord> { child } : new List<StateThreadRecord>();
            });
            var frames = new List<SessionMetricsSnapshot>();
            reader.Read("root", () => frames.Count > 0, agents => frames.Add(agents.Single()));
            if (frames.Count != 1 || !frames[0].LoadingRollout || frames[0].TotalTokens != 42) return false;

            frames.Clear();
            reader.Read("other", () => false, agents => frames.AddRange(agents));
            reader.Read("root", () => false, agents => frames.Add(agents.Single()));
            if (frames.Count != 2 || !frames[0].LoadingRollout || frames[1].LoadingRollout ||
                frames[1].HasRollout || frames[1].TotalTokens != 42) return false;

            frames.Clear();
            reader.Read("other", () => false, agents => frames.AddRange(agents));
            reader.Read("root", () => false, agents => frames.Add(agents.Single()));
            return lookups == 2 && frames.Count == 1 && !frames[0].LoadingRollout;
        }

        private static bool CheckGraph()
        {
            var json = new JavaScriptSerializer();
            var child = new StateThreadRecord { Id = "child", CreatedAtMs = 20,
                Source = "{\"subagent\":{\"thread_spawn\":{\"parent_thread_id\":\"root\",\"depth\":1,\"agent_nickname\":\"Descartes\",\"agent_role\":\"worker\",\"agent_path\":\"/root/child\"}}}" };
            var nested = new StateThreadRecord { Id = "nested", CreatedAtMs = 30, ParentThreadId = "child",
                Source = "{\"subagent\":{\"thread_spawn\":{\"parent_thread_id\":\"wrong\",\"depth\":2}}}" };
            var edgeOnly = new StateThreadRecord { Id = "edge-only", CreatedAtMs = 40, ParentThreadId = "nested" };
            var cycle = new StateThreadRecord { Id = "root", Kind = StateThreadKind.SubagentSpawn, ParentThreadId = "nested" };
            var guardian = new StateThreadRecord { Id = "guardian", Source = "{\"subagent\":{\"other\":\"guardian\"}}" };
            var main = new StateThreadRecord { Id = "main", Source = "\"vscode\"" };
            foreach (var row in new[] { child, nested, edgeOnly, cycle, guardian, main }) CodexStateDb.ClassifyThread(row, json);
            var family = CodexStateDb.FindSpawnedSubagents("root", new[] { nested, guardian, cycle, child, edgeOnly, main });
            return family.SequenceEqual(new[] { child, nested, edgeOnly }) && child.AgentOrdinal == 1 && nested.AgentOrdinal == 2 && edgeOnly.AgentOrdinal == 3
                && child.ParentThreadId == "root" && nested.ParentThreadId == "child" && nested.SubagentDepth == 2
                && child.AgentNickname == "Descartes" && child.AgentRole == "worker" && child.AgentPath == "/root/child"
                && guardian.Kind == StateThreadKind.Guardian && main.Kind == StateThreadKind.Main;
        }

        private static bool CheckFork(string workDir, DateTime now, StringBuilder report)
        {
            string path = Path.Combine(workDir, "agent-check-" + Guid.NewGuid().ToString("N") + ".jsonl");
            var tracker = new RolloutSessionTracker();
            try
            {
                string childStart = Event(now, "task_started", "\"turn_id\":\"child-turn\",\"turn_attribution\":{\"root_turn_id\":\"root-turn\",\"parent_turn_id\":\"parent-turn\"}");
                File.WriteAllLines(path, new[]
                {
                    "{\"type\":\"session_meta\",\"ordinal\":0,\"payload\":{\"forked_from_id\":\"root\",\"subagent_history_start_ordinal\":6}}",
                    Event(now.AddSeconds(-10), "task_started", "\"turn_id\":\"inherited\""),
                    "{\"type\":\"turn_context\",\"payload\":{\"turn_id\":\"inherited\",\"model\":\"gpt-6-astra\"}}",
                    Record(now.AddSeconds(-9), "inherited", "copied-response", 8000, 10000),
                    "{\"type\":\"response_item\",\"payload\":{\"type\":\"message\",\"role\":\"developer\",\"content\":\"<skills_instructions>" + new string('x', 70000) + "</skills_instructions>\"}}",
                    Event(now.AddSeconds(-8), "task_complete", "\"turn_id\":\"inherited\",\"duration_ms\":2000,\"time_to_first_token_ms\":900"),
                    childStart, Record(now.AddSeconds(1), "child-turn", "own-response", 100, 10110)
                });
                int chunks = 0;
                tracker.UpdateFromDisk("child", "child", path, () => ++chunks == 2);
                bool first = tracker.UpdateFromDisk("child", "child", path);
                bool unchanged = !tracker.UpdateFromDisk("child", "child", path);
                File.AppendAllLines(path, new[]
                {
                    Record(now.AddSeconds(1), "child-turn", "own-response", 100, 10110),
                    Event(now.AddSeconds(1), "token_count", "\"info\":{\"model_context_window\":475000,\"last_token_usage\":{\"input_tokens\":5000,\"output_tokens\":10}}"),
                    Event(now.AddSeconds(2), "task_complete", "\"turn_id\":\"child-turn\",\"duration_ms\":2000,\"time_to_first_token_ms\":300")
                });
                bool appended = tracker.UpdateFromDisk("child", "child", path);
                var snap = tracker.BuildSnapshot();
                var own = snap.Turns.SingleOrDefault();
                var records = HistoryStatsReader.ReadRollout(path, "child");
                bool parsed = own != null && own.Index == 1 && own.TurnId == "child-turn" && own.RootTurnId == "root-turn"
                    && own.ParentTurnId == "parent-turn" && own.TotalTokens == 110 && snap.TotalTokens == 110
                    && own.Tps == 5 && own.TtftMs == 300 && own.Complete && records.Length == 1 && records[0].ResponseId == "own-response"
                    && snap.ContextUsedTokens == 5000 && snap.ContextWindowTokens == 475000 && snap.ContextChannels.Count == 10
                    && snap.ContextChannels.Single(c => c.Key == "skills").Tokens == 5000;
                File.Delete(path);
                bool gone = tracker.UpdateFromDisk("child", "child", path) && !tracker.BuildSnapshot().HasRollout;
                report.AppendLine(string.Format("  fork_fixture first={0} unchanged={1} appended={2} parsed={3} gone={4}", first, unchanged, appended, parsed, gone));
                if (!parsed)
                    report.AppendLine(string.Format("  fork_values turns={0} total={1} records={2} context={3}/{4} skills={5} tps={6} ttft={7}",
                        snap.Turns.Count, snap.TotalTokens, records.Length, snap.ContextUsedTokens, snap.ContextWindowTokens,
                        snap.ContextChannels.Single(c => c.Key == "skills").Tokens, own == null ? null : own.Tps, own == null ? null : own.TtftMs));
                return first && unchanged && appended && parsed && gone;
            }
            finally { File.Delete(path); }
        }

        private static void CheckProjection(StringBuilder report, string workDir, DateTime now, out bool projected, out bool interacted, out bool previews)
        {
            long ms = Millis(now);
            var root = new SessionMetricsSnapshot { ThreadId = "root", BindingSource = "IPC", ModelName = "gpt-6.2-sol", TotalTokens = 1200000,
                HasUsage = true, HasRollout = true, InputTokens = 1000000, CachedInputTokens = 800000, OutputTokens = 200000,
                ContextUsedTokens = 73500, ContextWindowTokens = 475000, ContextPct = 15.47, ContextRemainingTokens = 401500,
                PrimaryUsedPct = 28, SecondaryUsedPct = 63, QuotaObservedAtUtc = now.AddMinutes(-7),
                PrimaryResetsAt = ms / 1000 + 3600, SecondaryResetsAt = ms / 1000 + 4 * 86400 };
            var agent = new SessionMetricsSnapshot { ThreadId = "child", Agent = new StateThreadRecord { Id = "child", AgentOrdinal = 1,
                    AgentNickname = "Descartes", Kind = StateThreadKind.SubagentSpawn }, ModelName = "gpt-6-astra",
                HasUsage = true, HasRollout = true, TotalTokens = 600000, InputTokens = 500000, CachedInputTokens = 400000, OutputTokens = 100000,
                ContextUsedTokens = 218800, ContextWindowTokens = 475000, ContextPct = 46.06, ContextRemainingTokens = 256200 };
            var fallback = new SessionMetricsSnapshot { ThreadId = "lost", Agent = new StateThreadRecord { Id = "lost", AgentOrdinal = 2,
                    AgentNickname = "Locke", Kind = StateThreadKind.SubagentSpawn, Model = "gpt-6.2-sol", TokensUsed = 300000 },
                HasUsage = true, TotalTokens = 300000 };
            root.Turns.Add(Step("r1", null, 1, ms - 7000, 1200000));
            agent.Turns.Add(Step("s1", "r1", 1, ms - 6000, 400000));
            agent.Turns.Add(Step("s2", "unknown", 2, ms - 2000, 200000));
            root.LatestTurn = root.Turns.Last();
            agent.LatestTurn = agent.Turns.Last();
            using (var preview = DetailPopoverForm.RenderPreviewBitmap(root, ThemePalette.Light, PopoverTab.Turns))
                preview.Save(Path.Combine(workDir, "preview-main-turns-light.png"), ImageFormat.Png);
            root.Subagents.AddRange(new[] { agent, fallback });
            var channels = new[] { "userRules", "skills", "systemTools", "mcpTools", "systemPrompt", "userInput", "assistant", "toolResults", "subagentMsg", "checkpoint" };
            foreach (var snap in new[] { root, agent })
                snap.ContextChannels = channels.Select((key, i) => new ContextChannelItem
                    { Key = key, Label = new[] { "用户规则", "技能", "系统工具", "MCP 工具", "系统提示", "用户输入", "助手输出", "工具结果", "子代理消息", "压缩摘要" }[i],
                        Tokens = snap.ContextUsedTokens / 10 }).ToList();

            var view = new SubagentProjection(root);
            var group = view.Groups.Single(g => g.Id == "main:r1");
            var groupedRows = view.GroupedRows(new HashSet<string> { group.Id });
            projected = view.Aggregate.TotalTokens == 2100000 && view.Aggregate.SessionCacheHitPct == 80
                && view.Aggregate.Turns.Select(t => t.Index).SequenceEqual(new[] { 1, 2, 3 })
                && view.Aggregate.SessionAvgTps == 75 && view.Resolve(SubagentProjection.Main) == root && view.Resolve("lost") == fallback
                && !fallback.HasRollout && view.ResolveContext(SubagentProjection.All, SubagentProjection.Auto) == agent
                && view.ResolveContext(SubagentProjection.All, SubagentProjection.Main).ContextUsedTokens == 73500
                && view.Groups.Count == 2 && group.Steps.Count == 2 && group.Summarize(1).TotalTokens == 1600000
                && groupedRows.Count == 4 && groupedRows[1].IsChildStep && groupedRows[2].StepCount == 2
                && groupedRows[2].GroupSteps.Count == 2 && groupedRows[2].WallDurationMs == 3000;
            interacted = new[] { 1f, 1.25f, 1.5f, 2f }.All(scale => DetailPopoverForm.CheckAgentInteraction(root, scale));

            var usageRows = new List<StateThreadRecord>
            {
                new StateThreadRecord { Id = "root", Name = "示例主会话", Model = root.ModelName },
                new StateThreadRecord { Id = "child", ParentThreadId = "root", Model = agent.ModelName, Kind = StateThreadKind.SubagentSpawn },
                new StateThreadRecord { Id = "guardian", Model = "codex-auto-review", Kind = StateThreadKind.Guardian }
            };
            var previewData = new UsageHistoryData(usageRows, new Dictionary<string, UsageResponse[]>
            {
                { "root", new[] { Response(ms - 60000, 11000000, "root", 10400000, 9900000), Response(ms - 86400000, 105000000, "prior", 98000000, 88000000) } },
                { "child", new[] { Response(ms - 900000, 1500000, "child", 1400000, 1260000), Response(ms - 86400000, 30600000, "child-prior", 28500000, 24800000) } },
                { "guardian", new[] { Response(ms - 1200000, 300000, "guardian", 280000, 210000) } }
            });
            using (var ranked = DetailPopoverForm.RenderHistoryPreviewBitmap(root, previewData, now.ToLocalTime(), ThemePalette.Dark, 1.5f, UsagePeriod.Week, 185))
                ranked.Save(Path.Combine(workDir, "preview-agents-history-ranked-dark-150.png"), ImageFormat.Png);
            previews = true;
            foreach (float scale in new[] { 1f, 1.5f })
                foreach (var theme in new[] { ThemePalette.Light, ThemePalette.Dark })
                    foreach (var tab in new[] { PopoverTab.Session, PopoverTab.Turns, PopoverTab.History })
                    {
                        string kind = tab == PopoverTab.Session ? "session" : tab == PopoverTab.Turns ? "turns-expanded" : "history";
                        string name = "preview-agents-" + kind + (theme == ThemePalette.Dark ? "-dark-" : "-light-") + (int)(100 * scale);
                        using (var bmp = tab == PopoverTab.History
                            ? DetailPopoverForm.RenderHistoryPreviewBitmap(root, previewData, now.ToLocalTime(), theme, scale)
                            : DetailPopoverForm.RenderPreviewBitmap(root, theme, tab, scale, false, previewData, true))
                        {
                            previews &= bmp.Width == (int)(540 * scale) && bmp.Height == (int)(608 * scale);
                            bmp.Save(Path.Combine(workDir, name + ".png"), ImageFormat.Png);
                        }
                    }
        }

        private static TurnSummary Step(string id, string rootId, int index, long time, long tokens)
        {
            bool child = rootId != null;
            return new TurnSummary { TurnId = id, Index = index, RootTurnId = rootId, StartedAtMs = time, EndedAtMs = time + 2000,
                AgentId = child ? "child" : "main", AgentLabel = child ? "Descartes" : "主", Model = child ? "gpt-6-astra" : "gpt-6.3-astra", Effort = "medium",
                AgentOrdinal = child ? 1 : 0, IsSubagent = child, Complete = true, ModelActiveMs = 2000, WallDurationMs = 2000,
                Tps = 75, TtftMs = 300, TotalTokens = tokens, InputTokens = tokens - 150, OutputTokens = 150, CachedInputTokens = tokens / 2 };
        }

        private static long Millis(DateTime time) { return (long)(time.ToUniversalTime() - UsageHistoryData.Epoch).TotalMilliseconds; }

        private static UsageResponse Response(long time, long tokens, string id, long? input = null, long? cached = null, string model = null)
        {
            long inp = input ?? (tokens * 8 / 10);
            long cache = cached ?? (tokens * 5 / 10);
            return new UsageResponse { TimestampUtcMs = time, ResponseId = id, Model = model, Usage = new RolloutSessionTracker.UsageBag
                { Input = inp, Cached = cache, Output = Math.Max(0, tokens - inp), Total = tokens } };
        }

        private static string Event(DateTime time, string type, string fields)
        {
            return "{\"timestamp\":\"" + time.ToString("o") + "\",\"type\":\"event_msg\",\"payload\":{\"type\":\"" + type + "\"," + fields + "}}";
        }

        private static string Record(DateTime time, string turn, string id, long input, long cumulative)
        {
            return "{\"timestamp\":\"" + time.ToString("o") + "\",\"type\":\"token_usage_record\",\"payload\":{\"turn_id\":\"" + turn
                + "\",\"response_id\":\"" + id + "\",\"usage\":{\"input_tokens\":" + input + ",\"output_tokens\":10},\"thread_token_usage\":{\"input_tokens\":10000,\"output_tokens\":100,\"total_tokens\":" + cumulative + "}}}";
        }
    }
}
