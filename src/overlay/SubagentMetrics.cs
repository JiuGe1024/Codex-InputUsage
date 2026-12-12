using System;
using System.Collections.Generic;
using System.Linq;

namespace CodexInputUsage
{
    internal sealed class SubagentMetricsReader
    {
        private sealed class Entry
        {
            internal readonly RolloutSessionTracker Tracker = new RolloutSessionTracker();
            internal SessionMetricsSnapshot Snapshot;
        }

        private sealed class Family
        {
            internal readonly Dictionary<string, Entry> Entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            internal List<StateThreadRecord> Rows = new List<StateThreadRecord>();
            internal List<SessionMetricsSnapshot> Snapshots = new List<SessionMetricsSnapshot>();
            internal DateTime NextDiscovery;
        }

        private readonly Dictionary<string, Family> _families = new Dictionary<string, Family>(StringComparer.OrdinalIgnoreCase);
        private string _lastRoot;
        private readonly Func<string, List<StateThreadRecord>> _discover;

        internal SubagentMetricsReader(Func<string, List<StateThreadRecord>> discover = null)
        {
            _discover = discover ?? CodexStateDb.TryReadSpawnedSubagents;
        }

        // Keep the current family and the most recently visited one.
        internal void Read(string rootId, Func<bool> cancelled, Action<List<SessionMetricsSnapshot>> publish)
        {
            if (string.IsNullOrEmpty(rootId))
            {
                _families.Clear();
                _lastRoot = null;
                return;
            }

            Family family;
            if (!_families.TryGetValue(rootId, out family))
                _families.Add(rootId, family = new Family());
            foreach (string id in _families.Keys.Where(id => id != rootId && id != _lastRoot).ToArray())
                _families.Remove(id);
            _lastRoot = rootId;
            if (family.Snapshots.Count > 0) publish(family.Snapshots);

            var now = DateTime.UtcNow;
            if (now >= family.NextDiscovery)
            {
                family.NextDiscovery = now.AddSeconds(3);
                family.Rows = _discover(rootId) ?? family.Rows;
                var ids = new HashSet<string>(family.Rows.Select(r => r.Id), StringComparer.OrdinalIgnoreCase);
                foreach (string id in family.Entries.Keys.Where(id => !ids.Contains(id)).ToArray()) family.Entries.Remove(id);
            }

            if (cancelled()) return;
            var discovered = new List<SessionMetricsSnapshot>(family.Rows.Count);
            foreach (var row in family.Rows)
            {
                Entry entry;
                if (!family.Entries.TryGetValue(row.Id, out entry)) family.Entries.Add(row.Id, entry = new Entry());
                if (entry.Snapshot == null)
                {
                    entry.Snapshot = new SessionMetricsSnapshot
                    {
                        ThreadId = row.Id, Agent = row, ModelName = row.Model, ReasoningEffort = row.ReasoningEffort,
                        TotalTokens = Math.Max(0, row.TokensUsed), HasUsage = row.TokensUsed > 0, LoadingRollout = true
                    };
                }
                discovered.Add(entry.Snapshot);
            }
            if (!family.Snapshots.SequenceEqual(discovered)) publish(family.Snapshots = discovered);

            var next = new List<SessionMetricsSnapshot>(family.Rows.Count);
            foreach (var row in family.Rows)
            {
                if (cancelled()) return;
                Entry entry = family.Entries[row.Id];
                bool changed = entry.Tracker.UpdateFromDisk(row.Id, "子代理", row.RolloutPath, cancelled);
                if (cancelled())
                {
                    if (changed) entry.Snapshot = null;
                    return;
                }
                if (changed || entry.Snapshot.LoadingRollout || !SameIdentity(entry.Snapshot.Agent, row))
                {
                    entry.Snapshot = entry.Tracker.BuildSnapshot();
                    entry.Snapshot.Agent = row;
                    if (string.IsNullOrEmpty(entry.Snapshot.ModelName)) entry.Snapshot.ModelName = row.Model;
                    if (string.IsNullOrEmpty(entry.Snapshot.ReasoningEffort)) entry.Snapshot.ReasoningEffort = row.ReasoningEffort;
                    if (!entry.Snapshot.HasRollout)
                    {
                        entry.Snapshot.TotalTokens = Math.Max(0, row.TokensUsed);
                        entry.Snapshot.HasUsage = row.TokensUsed > 0;
                    }
                    foreach (var turn in entry.Snapshot.Turns)
                    {
                        if (string.IsNullOrEmpty(turn.Model)) turn.Model = row.Model;
                        turn.AgentId = row.Id;
                        turn.AgentLabel = SubagentProjection.Label(row);
                        turn.IsSubagent = true;
                        turn.AgentOrdinal = row.AgentOrdinal;
                    }
                }
                next.Add(entry.Snapshot);
            }
            if (!family.Snapshots.SequenceEqual(next)) publish(family.Snapshots = next);
        }

        private static bool SameIdentity(StateThreadRecord a, StateThreadRecord b)
        {
            return a != null && a.AgentOrdinal == b.AgentOrdinal && a.AgentNickname == b.AgentNickname &&
                a.AgentRole == b.AgentRole && a.AgentPath == b.AgentPath && a.Model == b.Model &&
                a.TokensUsed == b.TokensUsed && a.RecencyAtMs == b.RecencyAtMs;
        }
    }

    internal sealed class RootTurnGroup
    {
        internal string Id;
        internal TurnSummary Main;
        internal readonly List<TurnSummary> Steps = new List<TurnSummary>();

        internal TurnSummary Summarize(int index)
        {
            var display = Main ?? Steps[0];
            long input = Steps.Sum(t => t.InputTokens);
            long cached = Steps.Sum(t => t.CachedInputTokens);
            var timed = Steps.Where(t => t.Tps.HasValue).ToArray();
            var started = Steps.Where(t => t.StartedAtMs.HasValue).Select(t => t.StartedAtMs.Value).ToArray();
            var ended = Steps.Where(t => t.EndedAtMs.HasValue).Select(t => t.EndedAtMs.Value).ToArray();
            return new TurnSummary
            {
                Index = Main != null ? Main.Index : index,
                GroupSteps = Steps,
                GroupId = Id, TurnId = display.TurnId, Model = display.Model, Effort = display.Effort, Complete = Steps.All(t => t.Complete),
                AgentId = display.AgentId, AgentLabel = display.AgentLabel, AgentOrdinal = display.AgentOrdinal, IsSubagent = display.IsSubagent,
                StepCount = Steps.Count, SubagentCount = Steps.Where(t => t.IsSubagent).Select(t => t.AgentId).Distinct().Count(),
                StartedAtMs = started.Length > 0 ? (long?)started.Min() : null,
                EndedAtMs = ended.Length > 0 ? (long?)ended.Max() : null,
                CompletedAtLocal = Steps.Max(t => t.CompletedAtLocal),
                ContextInputTokens = display.ContextInputTokens, TtftMs = display.TtftMs,
                InputTokens = input, CachedInputTokens = cached,
                OutputTokens = Steps.Sum(t => t.OutputTokens), ReasoningOutputTokens = Steps.Sum(t => t.ReasoningOutputTokens),
                TotalTokens = Steps.Sum(t => t.TotalTokens), ModelActiveMs = timed.Sum(t => t.ModelActiveMs),
                Tps = RolloutSessionTracker.ComputeAverageTps(timed.Sum(t => t.OutputTokens), timed.Sum(t => t.ModelActiveMs)),
                CacheHitPct = input > 0 ? (double?)(cached * 100.0 / input) : null,
                ToolExclusiveMs = Steps.Sum(t => t.ToolExclusiveMs),
                WallDurationMs = started.Length > 0 && ended.Length > 0 ? Math.Max(0, ended.Max() - started.Min()) : display.WallDurationMs
            };
        }
    }

    internal sealed class SubagentProjection
    {
        internal const string All = "all", Main = "main", Auto = "auto";
        internal readonly SessionMetricsSnapshot Original;
        internal readonly SessionMetricsSnapshot Aggregate;
        internal readonly List<RootTurnGroup> Groups = new List<RootTurnGroup>();

        internal SubagentProjection(SessionMetricsSnapshot main)
        {
            Original = main;
            Aggregate = main;
            if (main.Subagents.Count == 0) return;

            Aggregate = main.Copy();
            var family = new[] { main }.Concat(main.Subagents).ToArray();
            Aggregate.HasUsage = family.Any(a => a.HasUsage);
            Aggregate.LoadingRollout = family.Any(a => a.LoadingRollout);
            Aggregate.IsStreaming = family.Any(a => a.IsStreaming);
            Aggregate.TotalTokens = family.Sum(a => a.TotalTokens);
            Aggregate.InputTokens = family.Sum(a => a.InputTokens);
            Aggregate.CachedInputTokens = family.Sum(a => a.CachedInputTokens);
            Aggregate.OutputTokens = family.Sum(a => a.OutputTokens);
            Aggregate.ReasoningOutputTokens = family.Sum(a => a.ReasoningOutputTokens);
            Aggregate.SessionCacheHitPct = Aggregate.InputTokens > 0
                ? (double?)(Aggregate.CachedInputTokens * 100.0 / Aggregate.InputTokens) : null;
            Aggregate.Turns = family.SelectMany(a => a.Turns).OrderBy(t => t.SortAtMs).ToList();
            var timed = Aggregate.Turns.Where(t => t.OutputTokens > 0 && t.ModelActiveMs >= 200).ToArray();
            Aggregate.SessionAvgTps = RolloutSessionTracker.ComputeAverageTps(timed.Sum(t => t.OutputTokens), timed.Sum(t => t.ModelActiveMs));
            var active = family.Where(a => a.DisplayTps.HasValue).OrderByDescending(a => a.IsStreaming)
                .ThenByDescending(a => ActivityAt(a)).FirstOrDefault();
            if (active != null)
            {
                Aggregate.DisplayTps = active.DisplayTps;
                Aggregate.TpsIsHeld = active.TpsIsHeld;
                Aggregate.LatestTtftMs = active.LatestTtftMs;
                Aggregate.LatestModelActiveMs = active.LatestModelActiveMs;
            }

            var byTurn = new Dictionary<string, RootTurnGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (var turn in main.Turns)
            {
                var group = new RootTurnGroup { Id = "main:" + (turn.TurnId ?? turn.Index.ToString()), Main = turn };
                group.Steps.Add(turn);
                Groups.Add(group);
                if (!string.IsNullOrEmpty(turn.TurnId)) byTurn[turn.TurnId] = group;
            }
            foreach (var turn in Aggregate.Turns.Where(t => t.IsSubagent))
            {
                RootTurnGroup group;
                if ((!string.IsNullOrEmpty(turn.RootTurnId) && byTurn.TryGetValue(turn.RootTurnId, out group)) ||
                    (!string.IsNullOrEmpty(turn.ParentTurnId) && byTurn.TryGetValue(turn.ParentTurnId, out group)))
                    group.Steps.Add(turn);
                else
                {
                    group = new RootTurnGroup { Id = turn.AgentId + ":" + (turn.TurnId ?? turn.Index.ToString()) };
                    group.Steps.Add(turn);
                    Groups.Add(group);
                }
            }
            for (int i = 0; i < Groups.Count; i++)
                Groups[i].Steps.Sort((a, b) => a.SortAtMs != b.SortAtMs ? a.SortAtMs.CompareTo(b.SortAtMs) : a.AgentOrdinal.CompareTo(b.AgentOrdinal));
            Groups = Groups.OrderBy(g => (g.Main ?? g.Steps[0]).SortAtMs).ToList();
            if (Groups.Count > 0) Aggregate.LatestTurn = Groups[Groups.Count - 1].Summarize(Groups.Count);
            Aggregate.Turns = Aggregate.Turns.Select((turn, index) =>
            {
                var step = turn.Copy();
                step.Index = index + 1;
                return step;
            }).ToList();
        }

        internal SessionMetricsSnapshot Resolve(string scope)
        {
            if (scope == All) return Aggregate;
            return Original.Subagents.FirstOrDefault(a => a.ThreadId == scope) ?? Original;
        }

        internal SessionMetricsSnapshot ResolveContext(string scope, string contextAgent)
        {
            if (scope != All) return Resolve(scope);
            if (contextAgent != Auto) return Resolve(contextAgent);
            return Original.Subagents.Where(a => a.HasRollout && a.ContextUsedTokens > 0)
                .OrderByDescending(ActivityAt).FirstOrDefault(a => ActivityAt(a) > ActivityAt(Original)) ?? Original;
        }

        internal static long ActivityAt(SessionMetricsSnapshot agent)
        {
            var turn = agent.LatestTurn;
            return Math.Max(agent.Agent != null ? agent.Agent.RecencyAtMs : 0,
                turn != null ? turn.EndedAtMs ?? turn.SortAtMs : 0);
        }

        internal static string Label(StateThreadRecord agent)
        {
            if (agent == null) return "主";
            return string.IsNullOrWhiteSpace(agent.AgentNickname) ? "子#" + agent.AgentOrdinal : agent.AgentNickname;
        }

        internal List<TurnSummary> GroupedRows(HashSet<string> expanded)
        {
            var rows = new List<TurnSummary>();
            for (int i = 0; i < Groups.Count; i++)
            {
                var group = Groups[i];
                if (group.Steps.Count > 1 && expanded.Contains(group.Id))
                {
                    // The existing table renders its list in reverse order.
                    foreach (var step in group.Steps.AsEnumerable().Reverse())
                    {
                        var child = step.Copy();
                        child.IsChildStep = true;
                        rows.Add(child);
                    }
                }
                rows.Add(group.Summarize(i + 1));
            }
            return rows;
        }
    }
}
