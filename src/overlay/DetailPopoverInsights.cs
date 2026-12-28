using System;
using System.Drawing;
using System.Linq;

namespace CodexInputUsage
{
    internal sealed partial class DetailPopoverForm
    {
        private sealed partial class UsageView
        {
            internal int Page, Metric, Span = 2;
            internal int DaysShown { get { return Span == 0 ? 90 : Span == 1 ? 182 : 365; } }
            internal DateTime SelectedDay = DateTime.Today;
            internal UsageInsights Insights;
            internal readonly double[] Peaks = new double[4];

            internal void RebuildInsights(UsageInsights data)
            {
                Insights = data;
                ScaleHeatmap();
            }

            internal void ScaleHeatmap()
            {
                for (int i = 0; i < 4; i++)
                    Peaks[i] = Insights.Days.Where(d => d.Key >= DateTime.Today.AddDays(1 - DaysShown) && d.Key <= DateTime.Today)
                        .Select(d => (double)d.Value.Amount(i)).DefaultIfEmpty().Max();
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
