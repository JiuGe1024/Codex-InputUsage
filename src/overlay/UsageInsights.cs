using System;
using System.Collections.Generic;
using System.Linq;

namespace CodexInputUsage
{
    internal sealed class InsightTotals
    {
        internal int Turns, Timed;
        internal long Tokens, Input, Cached, Active;
        internal ApiCost Cost;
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
                    var day = Day(UsageHistoryData.LocalTime(last.TimestampUtcMs).Date);
                    day.Turns++;
                    day.Active += last.ActiveMs;
                    if (last.ActiveMs > 0) day.Timed++;
                }
            }
        }
    }
}
