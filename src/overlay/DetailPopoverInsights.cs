using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace CodexInputUsage
{
    internal sealed partial class DetailPopoverForm
    {
        private sealed partial class UsageView
        {
            internal int Page, Metric, Range = 1, EffortIndex, Span = 2;
            internal int DaysShown { get { return Span == 0 ? 90 : Span == 1 ? 182 : 365; } }
            internal DateTime SelectedDay = DateTime.Today;
            internal UsageInsights Insights;
            internal string[] Efforts = { null };
            internal KeyValuePair<string, InsightTotals>[] Models = new KeyValuePair<string, InsightTotals>[0];
            internal readonly double[] Peaks = new double[4];

            internal void RebuildInsights(UsageInsights data)
            {
                Insights = data;
                string effort = Efforts[EffortIndex];
                Efforts = new string[] { null }.Concat(data.Turns.Select(t => t.Effort).Distinct().OrderBy(s => s)).ToArray();
                EffortIndex = Math.Max(0, Array.IndexOf(Efforts, effort));
                ScaleHeatmap();
                Compare();
            }

            internal void ScaleHeatmap()
            {
                for (int i = 0; i < 4; i++)
                    Peaks[i] = Insights.Days.Where(d => d.Key >= DateTime.Today.AddDays(1 - DaysShown) && d.Key <= DateTime.Today)
                        .Select(d => (double)d.Value.Amount(i)).DefaultIfEmpty().Max();
            }

            internal void Compare()
            {
                if (Insights == null) return;
                var start = Range == 2 ? DateTime.MinValue : DateTime.Today.AddDays(Range == 0 ? -6 : -29);
                Models = Insights.Compare(start, DateTime.Today, Efforts[EffortIndex]);
            }
        }

        private static string CostCoverageText(InsightTotals day)
        {
            return day.Tokens == 0 ? "暂无用量" : "价格覆盖 " + (100.0 * day.Cost.Covered / day.Tokens).ToString("0.#") + "%";
        }

        private static void DrawInsights(Graphics g, UsageView v, int scroll, Point mouse, int top, int width,
            ThemePalette pal, Font head, Font label, Font sub, Font hero)
        {
            using (var ink = new SolidBrush(pal.TextPrimary))
            using (var muted = new SolidBrush(pal.TextSecondary))
            using (var blue = new SolidBrush(pal.AccentBlue))
            using (var far = new StringFormat { Alignment = StringAlignment.Far })
            {
                int x = Pad + 12, edge = Pad + width - 12;
                if (v.Insights == null)
                {
                    g.DrawString("正在读取本机记录…", label, muted, x, top + 15);
                    return;
                }
                if (v.Page == 2)
                {
                    DrawSummaryCard(g, new Rectangle(Pad, top, width, 78), pal, pal.Border);
                    DrawSegments(g, new Rectangle(x, top + 10, 246, 25), new[] { "近 7 天", "近 30 天", "全部" }, v.Range, mouse, pal, label,
                        (i, r) => RegisterUsageHit(v, r, scroll, () => { v.Range = i; v.Compare(); return true; }));
                    string effort = v.Efforts[v.EffortIndex] ?? "全部";
                    var filter = new Rectangle(edge - 222, top + 10, 222, 25);
                    DrawUsageButton(g, filter, "推理档位   " + effort + "   ›", true, mouse, pal, label);
                    RegisterUsageHit(v, filter, scroll, () => { v.EffortIndex = (v.EffortIndex + 1) % v.Efforts.Length; v.Compare(); return true; });
                    g.DrawString("按轮次统计 · 均值 / 中位数 / P90 · 速度单位 tok/s，首字单位秒", sub, muted, x, top + 46);
                    int y = top + 88;
                    if (v.Models.Length == 0) g.DrawString("所选条件下没有轮次明细", label, muted, x, y + 14);
                    foreach (var pair in v.Models)
                    {
                        var m = pair.Value;
                        DrawSummaryCard(g, new Rectangle(Pad, y, width, 104), pal, pal.Border);
                        DrawSummaryText(g, MetricFormatter.FormatModelName(pair.Key), head, ink, new Rectangle(x, y + 6, 206, 20));
                        string fee = m.Priced == 0 ? "—" : ApiCost.Usd(m.Cost.Total / m.Priced);
                        g.DrawString(m.Turns + " 轮    缓存 " + m.Cache + "    每轮 " + fee, sub, muted, edge, y + 9, far);
                        var sets = new[] { m.Speeds, m.Firsts };
                        for (int j = 0; j < 2; j++)
                        {
                            var set = sets[j];
                            int col = x + j * 245;
                            g.DrawString((j == 0 ? "输出速度" : "首字等待") + "  ·  " + set.Count + " 个样本", label, muted, col, y + 34);
                            string summary = set.Count == 0 ? "—" : set.Average().ToString("0.0") + "   /   " +
                                InsightTotals.Quantile(set, .5) + "   /   " + InsightTotals.Quantile(set, .9);
                            DrawSummaryText(g, summary, head, j == 0 ? blue : ink, new Rectangle(col, y + 52, 238, 22));
                        }
                        g.DrawString(m.Label(0) + "   ·   可计价 " + m.Priced + "/" + m.Turns + " 轮   ·   " + m.Label(1), sub, muted, x, y + 79);
                        y += 112;
                    }
                    return;
                }

                DrawSummaryCard(g, new Rectangle(Pad, top, width, 204), pal, pal.Border);
                DrawSegments(g, new Rectangle(x, top + 9, 169, 25), new[] { "90 天", "半年", "一年" },
                    v.Span, mouse, pal, label, (i, r) => RegisterUsageHit(v, r, scroll, () => {
                        v.Span = i;
                        v.ScaleHeatmap();
                        if (v.SelectedDay < DateTime.Today.AddDays(1 - v.DaysShown)) v.SelectedDay = DateTime.Today;
                        return false;
                    }));
                DrawSegments(g, new Rectangle(edge - 305, top + 9, 305, 25), new[] { "Token", "费用", "轮数", "活跃时长" },
                    v.Metric, mouse, pal, label, (i, r) => RegisterUsageHit(v, r, scroll, () => { v.Metric = i; return false; }));
                DateTime today = DateTime.Today, startDay = today.AddDays(1 - v.DaysShown);
                int lead = ((int)startDay.DayOfWeek + 6) % 7;
                int grid = x + 14;
                int cols = (v.DaysShown + lead + 6) / 7;
                var day = v.SelectedDay;
                int active = 0, lastLabel = -40;
                for (int i = 0; i < v.DaysShown; i++)
                {
                    var date = startDay.AddDays(i);
                    int column = (i + lead) / 7;
                    int cx = grid + column * (edge - grid) / cols, cy = top + 62 + (i + lead) % 7 * 13;
                    int step = grid + (column + 1) * (edge - grid) / cols - cx;
                    if (date.Day == 1 && cx - lastLabel >= 30 && cx < edge - 25)
                    {
                        g.DrawString(date.Month + "月", sub, muted, cx - 2, top + 40);
                        lastLabel = cx;
                    }
                    InsightTotals d;
                    v.Insights.Days.TryGetValue(date, out d);
                    if (d != null && d.Tokens > 0) active++;
                    long amount = d == null ? 0 : d.Amount(v.Metric);
                    var cell = new Rectangle(cx, cy, step - (cols < 30 ? 2 : 1), 11);
                    bool hover = new Rectangle(cx, cy, step, 13).Contains(mouse);
                    if (hover) day = date;
                    int opacity = (int)(65 + 190 * Math.Sqrt(Math.Min(1, amount / Math.Max(1, v.Peaks[v.Metric]))));
                    using (var shape = StripForm.CreateRoundedPath(cell, 2))
                    using (var fill = new SolidBrush(amount == 0 ? pal.TrackBg : Color.FromArgb(opacity, pal.AccentBlue)))
                    {
                        g.FillPath(fill, shape);
                        if (hover || date == v.SelectedDay)
                            using (var outline = new Pen(pal.TextPrimary, 1.3f)) g.DrawPath(outline, shape);
                    }
                    RegisterUsageHit(v, new Rectangle(cx, cy, step, 13), scroll, () => { v.SelectedDay = date; return false; });
                }
                for (int i = 0; i < 3; i++) g.DrawString(new[] { "一", "三", "五" }[i], sub, muted, x, top + 59 + i * 26);
                g.DrawString(startDay.ToString("yy/MM/dd") + " – " + today.ToString("yy/MM/dd") +
                    "   ·   活跃 " + active + " 天   ·   点击日期固定日报", sub, muted, x, top + 169);
                g.DrawString("少", sub, muted, edge - 110, top + 169);
                for (int j = 0; j < 5; j++)
                    using (var b = new SolidBrush(j == 0 ? pal.TrackBg : Color.FromArgb(55 + j * 50, pal.AccentBlue)))
                        g.FillRectangle(b, edge - 86 + j * 13, top + 172, 10, 10);
                g.DrawString("多", sub, muted, edge, top + 169, far);

                int reportY = top + 214;
                DrawSummaryCard(g, new Rectangle(Pad, reportY, width, 245), pal, pal.Border);
                g.DrawString("用量日报   " + day.ToString("yyyy / MM / dd"), head, ink, x, reportY + 14);
                var back = new Rectangle(edge - 66, reportY + 9, 66, 24);
                DrawUsageButton(g, back, "今天", day == today, mouse, pal, label);
                RegisterUsageHit(v, back, scroll, () => { v.SelectedDay = today; return false; });
                InsightTotals summaryDay;
                if (!v.Insights.Days.TryGetValue(day, out summaryDay))
                {
                    g.DrawString("这一天没有本机轮次明细", label, muted, x, reportY + 65);
                    return;
                }
                var titles = new[] { "Token 用量", "总费用", "轮数", "活跃时长" };
                for (int j = 0; j < 4; j++)
                {
                    int col = x + j * 122;
                    g.DrawString(titles[j], label, muted, col, reportY + 51);
                    DrawSummaryText(g, summaryDay.Label(j).Replace(" Token", ""), hero, j == v.Metric ? blue : ink,
                        new Rectangle(col, reportY + 68, 122, 30));
                }
                g.DrawString("缓存命中 " + summaryDay.Cache + "     有耗时 " + summaryDay.Timed + " 轮     " + CostCoverageText(summaryDay),
                    sub, muted, x, reportY + 107);
                int rowY = reportY + 137;
                foreach (var model in summaryDay.Models.OrderByDescending(m => m.Value).Take(3))
                {
                    DrawSummaryText(g, MetricFormatter.FormatModelName(model.Key), label, ink, new Rectangle(x, rowY, 152, 18));
                    using (var bar = new SolidBrush(pal.AccentBlue))
                        g.FillRectangle(bar, x + 160, rowY + 6, (float)(224.0 * model.Value / Math.Max(1, summaryDay.Tokens)), 5);
                    g.DrawString(Tokens(model.Value), label, ink, edge, rowY, far);
                    rowY += 23;
                }
                g.DrawString("用量按响应归日 · 轮次按末次响应归日 · 耗时含并行代理，按轮累加", sub, muted, x, reportY + 216);
            }
        }
    }
}
