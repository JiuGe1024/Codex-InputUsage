using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;
using System.Web.Script.Serialization;

namespace CodexInputUsage
{
    internal enum UsagePeriod { Today, Day, Week, Month, All, Custom }
    internal enum UsageGrain { Hour, Day, Week, Month }

    internal sealed class UsageResponse
    {
        internal long TimestampUtcMs;
        internal string TurnId, Model, ResponseId, Effort;
        internal long ActiveMs;
        internal long? FirstMs;
        internal RolloutSessionTracker.UsageBag Usage;
    }

    internal sealed class UsageTotals
    {
        internal long Tokens, UncachedInputTokens, CachedInputTokens, ReasoningTokens, OutputTokens, UnbrokenTokens;
        internal int Calls;
        internal ApiCost Cost;
        internal long Amount(bool fees) { return fees ? Cost.Total : Tokens; }
        internal long SubagentTokens, GuardianTokens;
        internal readonly HashSet<string> SubagentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal readonly HashSet<string> SessionIds = new HashSet<string>();
        internal readonly HashSet<string> DetailedIds = new HashSet<string>();
        internal int Sessions { get { return SessionIds.Count; } }
        internal int DetailedThreads { get { return DetailedIds.Count; } }
        internal long DetailedTokens { get { return Tokens - UnbrokenTokens; } }
        internal double? CacheHitPct
        {
            get
            {
                long input = UncachedInputTokens + CachedInputTokens;
                return input > 0 ? CachedInputTokens * 100.0 / input : (double?)null;
            }
        }

        internal void Add(StateThreadRecord row, long tokens, RolloutSessionTracker.UsageBag usage)
        {
            if (row.Kind == StateThreadKind.Main) SessionIds.Add(row.Id);
            else
            {
                SubagentIds.Add(row.Id);
                SubagentTokens += tokens;
                if (row.Kind == StateThreadKind.Guardian) GuardianTokens += tokens;
            }
            Tokens += tokens;
            if (usage == null)
            {
                UnbrokenTokens += tokens;
                return;
            }
            DetailedIds.Add(row.Id);
            Calls++;
            UncachedInputTokens += usage.Input - usage.Cached;
            CachedInputTokens += usage.Cached;
            ReasoningTokens += usage.Reasoning;
            OutputTokens += Math.Max(0, usage.Output - usage.Reasoning);
        }

        internal void Merge(UsageTotals source)
        {
            SessionIds.UnionWith(source.SessionIds);
            SubagentIds.UnionWith(source.SubagentIds);
            SubagentTokens += source.SubagentTokens;
            GuardianTokens += source.GuardianTokens;
            DetailedIds.UnionWith(source.DetailedIds);
            Tokens += source.Tokens;
            Cost.Add(source.Cost);
            UncachedInputTokens += source.UncachedInputTokens;
            CachedInputTokens += source.CachedInputTokens;
            ReasoningTokens += source.ReasoningTokens;
            OutputTokens += source.OutputTokens;
            UnbrokenTokens += source.UnbrokenTokens;
            Calls += source.Calls;
        }
    }

    internal sealed class UsageTrendPoint
    {
        internal DateTime StartLocal, EndLocal;
        internal string AxisLabel, TooltipLabel;
        internal readonly UsageTotals Totals = new UsageTotals();
        internal readonly Dictionary<string, long> ModelAmounts = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    }

    internal sealed class TopThreadItem
    {
        internal string DisplayName, ModelName;
        internal int SubagentCount;
        internal long Tokens;
        internal ApiCost Cost;
        internal DateTime LastActiveLocal;
    }

    internal sealed class HistoryStatsSnapshot
    {
        internal bool Fees;
        internal UsagePeriod Period;
        internal UsageGrain Grain;
        internal DateTime Start, End;
        internal long AllTimeTokens;
        internal int AllTimeThreads, ElapsedBuckets;
        internal readonly UsageTotals Total = new UsageTotals();
        internal readonly List<UsageTrendPoint> Points = new List<UsageTrendPoint>();
        internal KeyValuePair<string, UsageTotals>[] Models = new KeyValuePair<string, UsageTotals>[0];
        internal TopThreadItem[] TopThreads = new TopThreadItem[0];
        internal long Peak { get { return Points.Count == 0 ? 0 : Points.Max(p => p.Totals.Amount(Fees)); } }

        internal string PeriodLabel
        {
            get { return new[] { "今天", "近 24 小时", "近 7 天", "近 30 天", "全部", "自定义" }[(int)Period]; }
        }
    }

    internal struct QuotaCycleUsage
    {
        internal long Tokens, InputTokens, CachedInputTokens, Cost, PricedTokens;
        internal string CostLabel
        {
            get
            {
                if (Tokens == 0) return "$0.00";
                if (PricedTokens == 0) return "—";
                return (PricedTokens < Tokens ? "部分 " : "") + ApiCost.Usd(Cost);
            }
        }
        internal double? CacheHitPct
        {
            get { return InputTokens > 0 ? CachedInputTokens * 100.0 / InputTokens : (double?)null; }
        }
    }

    internal sealed class UsageHistoryData
    {
        private struct CycleSample
        {
            internal long Time, Total, Input, Cached, Cost, PricedTokens;
        }

        internal static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        internal readonly UsageInsights Insights;
        internal readonly List<StateThreadRecord> Rows;
        internal readonly Dictionary<string, UsageResponse[]> Responses;
        private readonly long[] _cycleTimes, _cycleSums, _cycleInputs, _cycleCached, _cycleCosts, _cyclePricedTokens;

        internal UsageHistoryData(List<StateThreadRecord> rows, Dictionary<string, UsageResponse[]> responses)
        {
            Rows = rows;
            // Prefer the first recorded response globally. A duplicate never triggers SQLite fallback.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            Responses = new Dictionary<string, UsageResponse[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows.OrderBy(r => r.Kind != StateThreadKind.Main).ThenBy(r => r.CreatedAtMs))
            {
                UsageResponse[] records;
                if (responses.TryGetValue(row.Id, out records) && records.Length > 0)
                    Responses[row.Id] = records.Where(r => string.IsNullOrEmpty(r.ResponseId) || seen.Add(r.ResponseId)).ToArray();
            }

            Insights = new UsageInsights(Responses);
            var cycle = new List<CycleSample>();
            foreach (var row in rows)
            {
                UsageResponse[] records;
                if (Responses.TryGetValue(row.Id, out records))
                    foreach (var record in records)
                    {
                        if (record.TimestampUtcMs > 0)
                        {
                            long input = Math.Max(0, record.Usage.Input);
                            long cached = Math.Max(0, Math.Min(record.Usage.Cached, input));
                            var cost = ApiCost.Estimate(record.Model, input, cached, record.Usage.Output, record.Usage.Reasoning);
                            cycle.Add(new CycleSample { Time = record.TimestampUtcMs, Total = record.Usage.Total,
                                Input = input, Cached = cached, Cost = cost.Total, PricedTokens = cost.Covered });
                        }
                    }
                else if (row.RecencyAtMs > 0 && row.TokensUsed > 0)
                    cycle.Add(new CycleSample { Time = row.RecencyAtMs, Total = row.TokensUsed });
            }
            cycle.Sort((a, b) => a.Time.CompareTo(b.Time));
            _cycleTimes = new long[cycle.Count];
            _cycleSums = new long[cycle.Count + 1];
            _cycleInputs = new long[cycle.Count + 1];
            _cycleCached = new long[cycle.Count + 1];
            _cycleCosts = new long[cycle.Count + 1];
            _cyclePricedTokens = new long[cycle.Count + 1];
            for (int i = 0; i < cycle.Count; i++)
            {
                _cycleTimes[i] = cycle[i].Time;
                _cycleSums[i + 1] = _cycleSums[i] + cycle[i].Total;
                _cycleInputs[i + 1] = _cycleInputs[i] + cycle[i].Input;
                _cycleCached[i + 1] = _cycleCached[i] + cycle[i].Cached;
                _cycleCosts[i + 1] = _cycleCosts[i] + cycle[i].Cost;
                _cyclePricedTokens[i + 1] = _cyclePricedTokens[i] + cycle[i].PricedTokens;
            }
        }

        internal static DateTime FloorHour(DateTime date) { return date.AddTicks(-(date.Ticks % TimeSpan.TicksPerHour)); }
        internal static DateTime LocalTime(long millis) { return Epoch.AddMilliseconds(millis).ToLocalTime(); }

        internal static QuotaCycleUsage? QuotaCycle(UsageHistoryData data, long? resetsAt, int windowMinutes, DateTime utcNow)
        {
            if (data == null || !resetsAt.HasValue || resetsAt <= 0 ||
                resetsAt >= (DateTime.MaxValue - Epoch).TotalSeconds || windowMinutes <= 0) return null;
            bool reset = MetricFormatter.IsQuotaWindowReset(resetsAt, utcNow);
            long end = (utcNow.Ticks - Epoch.Ticks) / TimeSpan.TicksPerMillisecond;
            long start = (resetsAt.Value - (reset ? 0L : (long)windowMinutes * 60)) * 1000L;
            if (start > end) return new QuotaCycleUsage();
            int first = data.FindCycleBoundary(start, reset);
            int last = data.FindCycleBoundary(end, true);
            return new QuotaCycleUsage
            {
                Cost = data._cycleCosts[last] - data._cycleCosts[first],
                PricedTokens = data._cyclePricedTokens[last] - data._cyclePricedTokens[first],
                Tokens = data._cycleSums[last] - data._cycleSums[first],
                InputTokens = data._cycleInputs[last] - data._cycleInputs[first],
                CachedInputTokens = data._cycleCached[last] - data._cycleCached[first]
            };
        }

        internal static long? QuotaCycleTokens(UsageHistoryData data, long? resetsAt, int windowMinutes, DateTime utcNow)
        {
            var usage = QuotaCycle(data, resetsAt, windowMinutes, utcNow);
            return usage.HasValue ? (long?)usage.Value.Tokens : null;
        }

        private int FindCycleBoundary(long time, bool exclusive)
        {
            int left = 0, right = _cycleTimes.Length;
            while (left < right)
            {
                int middle = left + (right - left) / 2;
                if (_cycleTimes[middle] < time || (exclusive && _cycleTimes[middle] == time)) left = middle + 1;
                else right = middle;
            }
            return left;
        }

        private sealed class TopThreadTotals
        {
            internal readonly Dictionary<string, long> Models = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            internal readonly HashSet<string> Subagents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal long Tokens;
            internal ApiCost Cost;
            internal DateTime Last;
        }

        private static StateThreadRecord FindRoot(StateThreadRecord row, Dictionary<string, StateThreadRecord> threads)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (row.Kind == StateThreadKind.SubagentSpawn)
            {
                if (!seen.Add(row.Id) || string.IsNullOrEmpty(row.ParentThreadId)
                    || !threads.TryGetValue(row.ParentThreadId, out row)) return null;
            }
            return row.Kind == StateThreadKind.Main ? row : null;
        }

        internal HistoryStatsSnapshot Build(UsagePeriod period, DateTime now, DateTime start, DateTime end, bool fees = false)
        {
            DateTime hour = FloorHour(now);
            var snap = new HistoryStatsSnapshot { Fees = fees, Period = period, End = now.AddTicks(1), Grain = UsageGrain.Day };
            switch (period)
            {
                case UsagePeriod.Today:
                    snap.Start = now.Date;
                    snap.Grain = UsageGrain.Hour;
                    break;
                case UsagePeriod.Day:
                    snap.Start = now.AddHours(-24);
                    snap.Grain = UsageGrain.Hour;
                    break;
                case UsagePeriod.Month:
                    snap.Start = now.Date.AddDays(-29);
                    break;
                case UsagePeriod.All:
                    snap.Start = now.Date;
                    bool found = false;
                    foreach (var row in Rows)
                    {
                        UsageResponse[] records;
                        if (Responses.TryGetValue(row.Id, out records) && records.Length > 0)
                        {
                            snap.Start = Min(snap.Start, LocalTime(records.Min(r => r.TimestampUtcMs)).Date);
                            found = true;
                        }
                        else if (IsValidRecency(row.RecencyAtMs))
                        {
                            snap.Start = Min(snap.Start, LocalTime(row.RecencyAtMs).Date);
                            found = true;
                        }
                    }
                    if (!found) snap.Start = now.Date.AddDays(-6);
                    snap.Grain = ChooseGrain(snap.End - snap.Start, false);
                    break;
                case UsagePeriod.Custom:
                    snap.Start = FloorHour(Min(start, end));
                    DateTime lastHour = FloorHour(start > end ? start : end);
                    snap.End = lastHour.AddHours(1);
                    snap.Grain = ChooseGrain(lastHour - snap.Start, true);
                    break;
                default:
                    snap.Start = now.Date.AddDays(-6);
                    break;
            }

            DateTime bucket = snap.Grain == UsageGrain.Hour ? FloorHour(snap.Start) : snap.Start.Date;
            if (snap.Grain == UsageGrain.Month) bucket = bucket.AddDays(1 - bucket.Day);
            while (bucket < snap.End)
            {
                DateTime next = NextBucket(bucket, snap.Grain);
                snap.Points.Add(CreatePoint(bucket, next, snap.Grain));
                bucket = next;
            }
            snap.ElapsedBuckets = snap.Points.Count;
            if (period == UsagePeriod.Today && snap.Points.Count == 1)
                snap.Points.Add(CreatePoint(hour.AddHours(1), hour.AddHours(2), snap.Grain));

            var models = new Dictionary<string, UsageTotals>(StringComparer.OrdinalIgnoreCase);
            var byId = Rows.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);
            var top = new Dictionary<string, TopThreadTotals>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in Rows)
            {
                UsageResponse[] records;
                bool detailed = Responses.TryGetValue(row.Id, out records);
                if (row.Kind == StateThreadKind.Main) snap.AllTimeThreads++;
                snap.AllTimeTokens += detailed ? records.Sum(record => record.Usage.Total) : Math.Max(0, row.TokensUsed);
                var root = FindRoot(row, byId);
                TopThreadTotals thread = null;
                if (root != null && !top.TryGetValue(root.Id, out thread))
                    top[root.Id] = thread = new TopThreadTotals();

                if (detailed)
                {
                    foreach (var record in records)
                        AddResponse(row, LocalTime(record.TimestampUtcMs), record.Model ?? row.Model, record.Usage.Total,
                            record.Usage, snap, models, thread, record.Model);
                }
                else if (IsValidRecency(row.RecencyAtMs))
                    AddResponse(row, LocalTime(row.RecencyAtMs), row.Model, Math.Max(0, row.TokensUsed),
                        null, snap, models, thread);
            }
            var sorted = models.OrderByDescending(m => m.Value.Amount(fees)).ThenByDescending(m => m.Value.Sessions)
                .ThenBy(m => m.Key, StringComparer.OrdinalIgnoreCase).ToList();
            if (sorted.Count > 5)
            {
                var other = new UsageTotals();
                foreach (var pair in sorted.Skip(5)) other.Merge(pair.Value);
                sorted = sorted.Take(5).ToList();
                sorted.Add(new KeyValuePair<string, UsageTotals>("其他模型", other));
            }
            snap.Models = sorted.ToArray();
            snap.TopThreads = top.Where(t => t.Value.Last != DateTime.MinValue && (!fees || t.Value.Cost.Covered > 0))
                .OrderByDescending(t => fees ? t.Value.Cost.Total : t.Value.Tokens).ThenByDescending(t => t.Value.Last).Take(5)
                .Select(t =>
                {
                    var row = byId[t.Key];
                    string title = !string.IsNullOrWhiteSpace(row.Name) ? row.Name : row.Title;
                    return new TopThreadItem
                    {
                        DisplayName = string.IsNullOrWhiteSpace(title) ? MetricFormatter.ShortThreadId(row.Id)
                            : title.Trim().Replace('\r', ' ').Replace('\n', ' '),
                        ModelName = t.Value.Models.OrderByDescending(m => m.Value).ThenBy(m => m.Key).First().Key,
                        Cost = t.Value.Cost, Tokens = t.Value.Tokens, LastActiveLocal = t.Value.Last, SubagentCount = t.Value.Subagents.Count
                    };
                }).ToArray();
            return snap;
        }

        private static void AddResponse(StateThreadRecord row, DateTime time, string model, long tokens, RolloutSessionTracker.UsageBag usage,
            HistoryStatsSnapshot snap, Dictionary<string, UsageTotals> models, TopThreadTotals thread, string recordedModel = null)
        {
            if (time < snap.Start || time >= snap.End) return;
            int left = 0, right = snap.Points.Count;
            while (left < right)
            {
                int mid = left + (right - left) / 2;
                if (time >= snap.Points[mid].EndLocal) left = mid + 1;
                else right = mid;
            }
            var point = snap.Points[left];
            point.Totals.Add(row, tokens, usage);
            snap.Total.Add(row, tokens, usage);
            string key = MetricFormatter.FormatModelName(model);
            if (key.Length == 0) key = "未知模型";
            var cost = snap.Fees && usage != null
                ? ApiCost.Estimate(recordedModel, usage.Input, usage.Cached, usage.Output, usage.Reasoning)
                : new ApiCost();
            point.Totals.Cost.Add(cost);
            snap.Total.Cost.Add(cost);
            long amount = snap.Fees ? cost.Total : tokens;
            long pointModelAmounts;
            point.ModelAmounts.TryGetValue(key, out pointModelAmounts);
            point.ModelAmounts[key] = pointModelAmounts + amount;
            UsageTotals modelTotal;
            if (!models.TryGetValue(key, out modelTotal))
                models.Add(key, modelTotal = new UsageTotals());
            modelTotal.Add(row, tokens, usage);
            modelTotal.Cost.Add(cost);
            if (thread == null) return;
            long prior;
            thread.Models.TryGetValue(key, out prior);
            thread.Models[key] = prior + amount;
            thread.Cost.Add(cost);
            thread.Tokens += tokens;
            if (row.Kind == StateThreadKind.SubagentSpawn) thread.Subagents.Add(row.Id);
            if (time > thread.Last) thread.Last = time;
        }

        private static bool IsValidRecency(long millis)
        {
            return millis > 0 && millis < (DateTime.MaxValue - Epoch).TotalMilliseconds;
        }

        private static DateTime Min(DateTime a, DateTime b) { return a < b ? a : b; }

        private static UsageGrain ChooseGrain(TimeSpan span, bool allowHours)
        {
            if (allowHours && span.TotalHours <= 48) return UsageGrain.Hour;
            if (span.TotalDays <= 90) return UsageGrain.Day;
            return span.TotalDays <= 365 ? UsageGrain.Week : UsageGrain.Month;
        }

        private static DateTime NextBucket(DateTime value, UsageGrain grain)
        {
            switch (grain)
            {
                case UsageGrain.Hour: return value.AddHours(1);
                case UsageGrain.Week: return value.AddDays(7);
                case UsageGrain.Month: return value.AddMonths(1);
                default: return value.AddDays(1);
            }
        }

        private static UsageTrendPoint CreatePoint(DateTime start, DateTime end, UsageGrain grain)
        {
            string axis = start.ToString(grain == UsageGrain.Hour ? "HH:mm" : grain == UsageGrain.Month ? "yy/MM" : "MM/dd");
            string tip = grain == UsageGrain.Hour ? start.ToString("MM/dd HH:mm") :
                grain == UsageGrain.Week ? start.ToString("MM/dd") + "–" + end.AddDays(-1).ToString("MM/dd") :
                grain == UsageGrain.Month ? start.ToString("yyyy/MM") : axis;
            return new UsageTrendPoint { StartLocal = start, EndLocal = end, AxisLabel = axis, TooltipLabel = tip };
        }
    }

    internal sealed class HistoryStatsReader
    {
        private sealed class RolloutCache
        {
            internal long Length;
            internal DateTime WriteTime;
            internal UsageResponse[] Records = new UsageResponse[0];
            internal long Offset, Ordinal, StartOrdinal;
            internal DateTime Created;
            internal byte[] Tail = new byte[0];
            internal readonly Dictionary<string, string> Models = new Dictionary<string, string>();
            internal readonly Dictionary<string, string> Efforts = new Dictionary<string, string>();
            internal readonly HashSet<string> Seen = new HashSet<string>(StringComparer.Ordinal);
            internal readonly RolloutSessionTracker Timing = new RolloutSessionTracker();
        }

        private readonly Dictionary<string, RolloutCache> _rollouts = new Dictionary<string, RolloutCache>(StringComparer.OrdinalIgnoreCase);

        private int _priceVersion;
        internal long BytesRead;
        private UsageHistoryData _lastData;
        private Dictionary<string, UsageResponse[]> _lastRaw;

        internal UsageHistoryData Refresh()
        {
            BytesRead = 0;
            int version = ApiCost.Version;
            var rows = CodexStateDb.TryReadAllThreadsForUsage();
            if (rows == null) return null;
            var data = new Dictionary<string, UsageResponse[]>(StringComparer.OrdinalIgnoreCase);
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                if (string.IsNullOrWhiteSpace(row.RolloutPath) || !File.Exists(row.RolloutPath)) continue;
                string key = row.Id + "|" + row.RolloutPath;
                paths.Add(key);
                var file = new FileInfo(row.RolloutPath);
                RolloutCache cached;
                _rollouts.TryGetValue(key, out cached);
                try
                {
                    if (cached == null || cached.Length != file.Length || cached.WriteTime != file.LastWriteTimeUtc
                        || cached.Created != file.CreationTimeUtc)
                    {
                        cached = ReadChanged(file, row.Id, cached);
                        _rollouts[key] = cached;
                    }
                }
                catch (IOException e) { _rollouts.Remove(key); Program.LogDiag("usage rollout read: " + e.GetType().Name); }
                catch (UnauthorizedAccessException e) { _rollouts.Remove(key); Program.LogDiag("usage rollout read: " + e.GetType().Name); }
                if (cached != null && cached.Records.Length > 0) data[row.Id] = cached.Records;
            }
            foreach (string key in _rollouts.Keys.Where(key => !paths.Contains(key)).ToArray())
                _rollouts.Remove(key);
            if (_priceVersion == ApiCost.Version && _lastData != null && rows.Count == _lastData.Rows.Count &&
                rows.Zip(_lastData.Rows, SameUsageRow).All(same => same) &&
                data.Count == _lastRaw.Count &&
                data.All(pair => _lastRaw.ContainsKey(pair.Key) && ReferenceEquals(_lastRaw[pair.Key], pair.Value)))
                return _lastData;
            _priceVersion = version;
            _lastRaw = data;
            return _lastData = new UsageHistoryData(rows, data);
        }

        private static bool SameUsageRow(StateThreadRecord a, StateThreadRecord b)
        {
            return a.Id == b.Id && a.Name == b.Name && a.Title == b.Title && a.Model == b.Model &&
                a.Kind == b.Kind && a.ParentThreadId == b.ParentThreadId && a.CreatedAtMs == b.CreatedAtMs &&
                a.TokensUsed == b.TokensUsed && a.RecencyAtMs == b.RecencyAtMs;
        }

        internal static UsageResponse[] ReadRollout(string path, string threadId)
        {
            return new HistoryStatsReader().ReadChanged(new FileInfo(path), threadId, null).Records;
        }

        internal UsageResponse[] ReadCached(string path, string threadId)
        {
            RolloutCache old;
            _rollouts.TryGetValue(path, out old);
            return (_rollouts[path] = ReadChanged(new FileInfo(path), threadId, old)).Records;
        }

        private RolloutCache ReadChanged(FileInfo info, string threadId, RolloutCache prior)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            using (var file = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long length = info.Length;
                var cache = prior;
                if (cache == null || cache.Created != info.CreationTimeUtc || length <= cache.Length)
                    cache = new RolloutCache();
                if (cache.Tail.Length > 0)
                {
                    file.Position = cache.Offset - cache.Tail.Length;
                    var probe = new byte[cache.Tail.Length];
                    if (file.Read(probe, 0, probe.Length) != probe.Length || !probe.SequenceEqual(cache.Tail))
                        cache = new RolloutCache();
                    BytesRead += probe.Length;
                }
                file.Position = cache.Offset;
                // Stream only the appended bytes; retain at most one incomplete line.
                var buffer = new byte[65536];
                var pending = new MemoryStream();
                var result = new List<UsageResponse>(cache.Records);
                var models = cache.Models;
                var seen = cache.Seen;
                bool changed = false;
                while (file.Position < length)
                {
                    int read = file.Read(buffer, 0, (int)Math.Min(length - file.Position, buffer.Length));
                    if (read == 0) throw new EndOfStreamException();
                    BytesRead += read;
                    int pos = 0;
                    while (pos < read)
                    {
                        int end = Array.IndexOf(buffer, (byte)10, pos, read - pos);
                        bool trailing = end < 0;
                        if (trailing) end = read;
                        pending.Write(buffer, pos, end - pos);
                        pos = trailing ? end : end + 1;
                        if (trailing && file.Position < length) break;
                        string line = Encoding.UTF8.GetString(pending.GetBuffer(), 0, (int)pending.Length);
                        pending.SetLength(0);
                        if (trailing)
                        {
                            if (!line.TrimEnd().EndsWith("}", StringComparison.Ordinal)) break;
                            try { json.DeserializeObject(line); }
                            catch (ArgumentException) { break; }
                            catch (InvalidOperationException) { break; }
                        }
                        cache.Offset = file.Position - read + pos;
                        long ordinal = cache.Ordinal++;
                        if (ordinal == 0) line = line.TrimStart((char)0xfeff);
                        if (ordinal >= cache.StartOrdinal && line.IndexOf("\"event_msg\"", StringComparison.Ordinal) >= 0
                            && (line.Contains("\"task_complete\"") || line.Contains("\"task_started\"") || line.Contains("\"item_completed\"")))
                            changed |= cache.Timing.ConsumeInterestingLine(line);
                        if (ordinal != 0 && !line.Contains("\"token_usage_record\"") && !line.Contains("\"turn_context\"")) continue;
                        Dictionary<string, object> row;
                        try { row = json.DeserializeObject(line) as Dictionary<string, object>; }
                        catch (ArgumentException) { continue; }
                        catch (InvalidOperationException) { continue; }
                        string type = RolloutSessionTracker.GetStr(row, "type");
                        var payload = RolloutSessionTracker.GetDict(row, "payload");
                        if (ordinal == 0 && type == "session_meta")
                            cache.StartOrdinal = RolloutSessionTracker.GetLong(payload, "subagent_history_start_ordinal") ?? 0;
                        if ((RolloutSessionTracker.GetLong(row, "ordinal") ?? ordinal) < cache.StartOrdinal) continue;
                        string turn = RolloutSessionTracker.GetStr(payload, "turn_id");
                        if (type == "turn_context")
                        {
                            string model = RolloutSessionTracker.GetStr(payload, "model");
                            if (!string.IsNullOrWhiteSpace(turn) && !string.IsNullOrWhiteSpace(model)) {
                                models[turn] = model;
                                cache.Efforts[turn] = RolloutSessionTracker.GetStr(payload, "effort");
                                changed = true;
                            }
                            continue;
                        }
                        if (type != "token_usage_record") continue;
                        string recordThread = RolloutSessionTracker.GetStr(payload, "thread_id");
                        if (!string.IsNullOrEmpty(recordThread) && !string.Equals(recordThread, threadId, StringComparison.OrdinalIgnoreCase)) continue;
                        var time = RolloutSessionTracker.ParseTimestampMs(RolloutSessionTracker.GetStr(row, "timestamp"));
                        var usage = RolloutSessionTracker.ParseUsage(RolloutSessionTracker.GetDict(payload, "usage"));
                        string response = RolloutSessionTracker.GetStr(payload, "response_id");
                        if (!time.HasValue || usage == null || usage.Total < 0 ||
                            (!string.IsNullOrWhiteSpace(response) && !seen.Add(response))) continue;
                        result.Add(new UsageResponse { TimestampUtcMs = time.Value, TurnId = turn, Usage = usage, ResponseId = response });
                    }
                }
                cache.Length = length;
                cache.Created = info.CreationTimeUtc;
                cache.WriteTime = info.LastWriteTimeUtc;
                int size = (int)Math.Min(cache.Offset, 128);
                cache.Tail = new byte[size];
                file.Position = cache.Offset - size;
                if (file.Read(cache.Tail, 0, size) != size) throw new EndOfStreamException();
                BytesRead += size;
                if (changed || result.Count != cache.Records.Length)
                {
                    // Publish fresh records: the UI may still be using the previous snapshot.
                    var timings = new Dictionary<string, TurnSummary>();
                    cache.Records = result.Select(r =>
                    {
                        var copy = new UsageResponse { TimestampUtcMs = r.TimestampUtcMs, TurnId = r.TurnId,
                            Usage = r.Usage, ResponseId = r.ResponseId };
                        if (!string.IsNullOrEmpty(r.TurnId))
                        {
                            models.TryGetValue(r.TurnId, out copy.Model);
                            cache.Efforts.TryGetValue(r.TurnId, out copy.Effort);
                            TurnSummary timing;
                            if (!timings.TryGetValue(r.TurnId, out timing))
                                timings[r.TurnId] = timing = cache.Timing.CompletedTiming(r.TurnId);
                            if (timing != null) { copy.ActiveMs = timing.ModelActiveMs; copy.FirstMs = timing.TtftMs; }
                        }
                        return copy;
                    }).ToArray();
                }
                return cache;
            }
        }
    }
}
