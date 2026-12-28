using System;
using System.Collections.Generic;
using System.Linq;

namespace CodexInputUsage
{
    internal sealed class MeasuredTurn
    {
        internal DateTime Day;
        internal string Model, Effort;
        internal long Tokens, Input, Cached, Output, Active;
        internal long? First;
        internal ApiCost Cost;
        internal double? Speed
        {
            get
            {
                double speed = Active < 200 ? 0 : Output * 1000.0 / Active;
                return speed > 0 && speed <= 100000 ? (double?)speed : null;
            }
        }
    }

    internal sealed class InsightTotals
    {
        internal int Turns, Timed, Priced;
        internal long Tokens, Input, Cached, Active;
        internal ApiCost Cost;
        internal readonly List<double> Speeds = new List<double>(), Firsts = new List<double>();
        internal readonly Dictionary<string, long> Models = new Dictionary<string, long>();
        internal void AddUsage(string model, long tokens, long input, long cached, ApiCost cost)
        {
            Tokens += tokens;
            Input += input;
            Cached += cached;
            Cost.Add(cost);
            long prior;
            Models.TryGetValue(model, out prior);
            Models[model] = prior + tokens;
        }

        internal void AddTiming(MeasuredTurn t)
        {
            Turns++;
            Active += t.Active;
            if (t.Active > 0) Timed++;
            if (t.Speed.HasValue) Speeds.Add(t.Speed.Value);
            if (t.First.HasValue) Firsts.Add(t.First.Value / 1000.0);
            if (t.Cost.Covered > 0) Priced++;
        }

        internal static string Quantile(List<double> values, double p)
        {
            if (values.Count == 0) return "—";
            var sorted = values.OrderBy(x => x).ToArray();
            double k = (sorted.Length - 1) * p;
            int i = (int)k;
            return (sorted[i] + (sorted[(int)Math.Ceiling(k)] - sorted[i]) * (k - i)).ToString("0.0");
        }

        internal string Cache { get { return Input > 0 ? (Cached * 100.0 / Input).ToString("0.#") + "%" : "—"; } }
        internal string Duration { get { return Timed == 0 ? "—" : Active < 60000 ? (Active / 1000.0).ToString("0.#") + " 秒" :
            Active < 3600000 ? (Active / 60000.0).ToString("0.#") + " 分" : (Active / 3600000.0).ToString("0.##") + " 小时"; } }
        internal long Amount(int metric) { return metric == 0 ? Tokens : metric == 1 ? Cost.Total : metric == 2 ? Turns : Active; }
        internal string Label(int metric)
        {
            return metric == 0 ? MetricFormatter.CompactTokens(Tokens) + " Token" :
                metric == 1 ? Cost.Label(Tokens) : metric == 2 ? Turns + " 轮" : Duration;
        }
    }

    internal sealed class UsageInsights
    {
        internal readonly List<MeasuredTurn> Turns = new List<MeasuredTurn>();
        internal readonly Dictionary<DateTime, InsightTotals> Days = new Dictionary<DateTime, InsightTotals>();
        private InsightTotals Day(DateTime date)
        {
            InsightTotals d;
            if (!Days.TryGetValue(date, out d)) Days[date] = d = new InsightTotals();
            return d;
        }

        internal UsageInsights(Dictionary<string, UsageResponse[]> threads)
        {
            foreach (var records in threads.Values)
            {
                foreach (var r in records)
                {
                    var u = r.Usage;
                    Day(UsageHistoryData.LocalTime(r.TimestampUtcMs).Date).AddUsage(r.Model ?? "未知模型", u.Total, u.Input,
                        u.Cached, ApiCost.Estimate(r.Model, u.Input, u.Cached, u.Output, u.Reasoning));
                }
                foreach (var group in records.Where(r => !string.IsNullOrEmpty(r.TurnId)).GroupBy(r => r.TurnId))
                {
                    var last = group.OrderByDescending(r => r.TimestampUtcMs).First();
                    var t = new MeasuredTurn { Day = UsageHistoryData.LocalTime(last.TimestampUtcMs).Date,
                        Model = last.Model ?? "未知模型", Effort = last.Effort ?? "未记录", Active = last.ActiveMs, First = last.FirstMs };
                    foreach (var r in group)
                    {
                        t.Tokens += r.Usage.Total;
                        t.Input += r.Usage.Input;
                        t.Cached += r.Usage.Cached;
                        t.Output += r.Usage.Output;
                        t.Cost.Add(ApiCost.Estimate(r.Model, r.Usage.Input, r.Usage.Cached, r.Usage.Output, r.Usage.Reasoning));
                    }
                    Turns.Add(t);
                    Day(t.Day).AddTiming(t);
                }
            }
        }

        internal KeyValuePair<string, InsightTotals>[] Compare(DateTime start, DateTime end, string effort)
        {
            return Turns.Where(t => t.Day >= start && t.Day <= end && (effort == null || t.Effort == effort))
                .GroupBy(t => t.Model).Select(g =>
                {
                    var total = new InsightTotals();
                    foreach (var t in g)
                    {
                        total.AddTiming(t);
                        total.AddUsage(t.Model, t.Tokens, t.Input, t.Cached, t.Cost);
                    }
                    return new KeyValuePair<string, InsightTotals>(g.Key, total);
                }).OrderByDescending(m => m.Value.Turns).ToArray();
        }
    }
}
