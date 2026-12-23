using System;
using System.Collections.Generic;
using System.Globalization;

namespace CodexInputUsage
{
    // Standard short-context USD per million tokens, 2026-12-23 snapshot.
    // https://developers.openai.com/api/docs/pricing/
    internal struct ApiCost
    {
        private struct Rate
        {
            internal long Input, Cache, Output;
            internal Rate(decimal input, decimal cache, decimal output)
            {
                // Store amounts in hundredths of a microdollar, round only at display time.
                Input = (long)(input * 100);
                Cache = (long)(cache * 100);
                Output = (long)(output * 100);
            }
        }

        private static readonly Dictionary<string, Rate> Rates = new Dictionary<string, Rate>(StringComparer.OrdinalIgnoreCase)
        {
            { "gpt-6.3-astra", new Rate(8, .40m, 40) },
            { "gpt-6.2-astra", new Rate(8, .40m, 40) },
            { "gpt-6-astra", new Rate(10, 1, 50) },
            { "gpt-6.2-sol", new Rate(2, .10m, 10) },
            { "gpt-6.1-sol", new Rate(2, .10m, 10) },
            { "gpt-6-sol", new Rate(2, .20m, 10) },
            { "gpt-6.1-terra", new Rate(1, .05m, 5) },
            { "gpt-6-luna", new Rate(.10m, .01m, .50m) },
            { "gpt-5.6-sol", new Rate(5, .50m, 30) },
            { "gpt-5.6-terra", new Rate(2, .20m, 12) },
            { "gpt-5.6-luna", new Rate(.20m, .02m, 1.20m) },
            { "gpt-5.5", new Rate(5, .50m, 30) },
            { "gpt-5.4", new Rate(2.50m, .25m, 15) }
        };

        internal long Input, Cache, Reasoning, Text, Saved, Covered;
        internal long Total { get { return Input + Cache + Reasoning + Text; } }

        internal static ApiCost Estimate(string model, long input, long cached, long output, long reasoning)
        {
            Rate rate;
            if (model == null || !Rates.TryGetValue(model, out rate)) return new ApiCost();
            reasoning = Math.Min(output, reasoning);
            return new ApiCost {
                Input = (input - cached) * rate.Input, Cache = cached * rate.Cache,
                Reasoning = reasoning * rate.Output, Text = (output - reasoning) * rate.Output,
                Saved = cached * (rate.Input - rate.Cache), Covered = input + output
            };
        }

        internal void Add(ApiCost part)
        {
            Input += part.Input;
            Cache += part.Cache;
            Reasoning += part.Reasoning;
            Text += part.Text;
            Saved += part.Saved;
            Covered += part.Covered;
        }

        internal static ApiCost ForTurn(TurnSummary turn)
        {
            return turn.GroupSteps != null ? Sum(turn.GroupSteps)
                : Estimate(turn.Model, turn.InputTokens, turn.CachedInputTokens, turn.OutputTokens, turn.ReasoningOutputTokens);
        }

        internal static ApiCost Sum(IEnumerable<TurnSummary> turns)
        {
            var sum = new ApiCost();
            foreach (var t in turns)
                sum.Add(ForTurn(t));
            return sum;
        }

        internal static string Usd(long amount)
        {
            if (amount > 0 && amount < 1000000) return "<$0.01";
            decimal usd = amount / 100000000m;
            return "$" + (usd >= 10000 ? (usd / 1000).ToString("0.##", CultureInfo.InvariantCulture) + "k"
                : usd.ToString("0.00", CultureInfo.InvariantCulture));
        }

        internal string Label(long tokens)
        {
            return tokens == 0 ? "—" : Covered == 0 ? "无法估算" : (Covered < tokens ? "部分 " : "") + Usd(Total);
        }
    }
}
