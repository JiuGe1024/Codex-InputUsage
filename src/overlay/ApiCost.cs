using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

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

        private static readonly Dictionary<string, Rate> Defaults = new Dictionary<string, Rate>(StringComparer.OrdinalIgnoreCase)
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

        private static volatile Dictionary<string, Rate> Rates = Defaults;
        internal static int Version;
        internal static string Status = "内置价格";
        internal static string PricePath { get { return Path.Combine(Path.GetDirectoryName(OverlaySettingsStore.GetSettingsPath()), "prices.json"); } }

        internal static void Edit()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PricePath));
            if (!File.Exists(PricePath))
            {
                var rows = new List<string>();
                foreach (var pair in Defaults)
                    rows.Add(string.Format(CultureInfo.InvariantCulture,
                        "  \"{0}\": {{ \"input\": {1}, \"cache\": {2}, \"output\": {3} }}",
                        pair.Key, pair.Value.Input / 100m, pair.Value.Cache / 100m, pair.Value.Output / 100m));
                File.WriteAllText(PricePath, "{\r\n" + string.Join(",\r\n", rows) + "\r\n}");
            }
            System.Diagnostics.Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), "\"" + PricePath + "\"");
        }

        internal static void Reload(string path)
        {
            try
            {
                var next = new Dictionary<string, Rate>(Defaults, StringComparer.OrdinalIgnoreCase);
                int count = 0;
                if (File.Exists(path))
                {
                    var rows = new JavaScriptSerializer().Deserialize<Dictionary<string, Dictionary<string, decimal>>>(File.ReadAllText(path));
                    if (rows == null) throw new FormatException();
                    foreach (var row in rows)
                    {
                        decimal input, cache, output;
                        if (string.IsNullOrWhiteSpace(row.Key) || row.Value == null || !row.Value.TryGetValue("input", out input)
                            || !row.Value.TryGetValue("cache", out cache) || !row.Value.TryGetValue("output", out output)
                            || cache < 0 || input < cache || output < 0 || input > 10000 || output > 10000
                            || input != decimal.Round(input, 2) || cache != decimal.Round(cache, 2) || output != decimal.Round(output, 2))
                            throw new FormatException();
                        next[row.Key] = new Rate(input, cache, output);
                        count++;
                    }
                }
                Rates = next;
                System.Threading.Interlocked.Increment(ref Version);
                Status = count == 0 ? "内置价格" : "已加载 " + count + " 项";
            }
            catch (Exception ex)
            {
                if (!(ex is ArgumentException || ex is InvalidOperationException || ex is FormatException ||
                    ex is IOException || ex is UnauthorizedAccessException || ex is OverflowException || ex is InvalidCastException)) throw;
                Status = "读取失败，保留原价";
            }
        }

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
