using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Interval = CodexInputUsage.RolloutSessionTracker.Interval;

namespace CodexInputUsage
{
    internal partial class DetailPopoverForm
    {
        private static int GrowthSpace(SessionMetricsSnapshot snap)
        {
            return snap.ContextHistory.Length >= 2 ? GrowthHeight : 0;
        }

        private static string SignedTokens(long value)
        {
            return (value > 0 ? "+" : "") + MetricFormatter.CompactTokensLower(value);
        }

        private static void DrawGrowth(Graphics g, int x, int y, int width, ContextSample[] history, ThemePalette pal, Font font)
        {
            var latest = history.Last();
            long delta = latest.Tokens - history[history.Length - 2].Tokens;
            long low = history.Min(p => p.Tokens), high = history.Max(p => p.Tokens);
            using (var ink = new SolidBrush(pal.TextSecondary))
            using (var blue = new SolidBrush(pal.AccentBlue))
            using (var marker = new SolidBrush(pal.ForContextChannel("checkpoint")))
            using (var line = new Pen(pal.AccentBlue, 1.4f))
            using (var right = new StringFormat { Alignment = StringAlignment.Far })
            {
                g.DrawString("较上轮 " + SignedTokens(delta), font, blue, x, y + 1);
                PointF prior = PointF.Empty;
                for (int i = 0; i < history.Length; i++)
                {
                    var sample = history[i];
                    float ratio = high == low ? .5f : (sample.Tokens - low) / (float)(high - low);
                    var point = new PointF(x + 106 + 84f * i / (history.Length - 1), y + 15 - 11 * ratio);
                    if (i > 0) g.DrawLine(line, prior, point);
                    if (sample.BeforeCompaction.HasValue)
                        g.FillEllipse(marker, point.X - 3, point.Y - 3, 6, 6);
                    else if (i == history.Length - 1) g.FillEllipse(blue, point.X - 2, point.Y - 2, 4, 4);
                    prior = point;
                }
                var compact = history.LastOrDefault(p => p.BeforeCompaction.HasValue);
                string info = compact == null ? "近 " + history.Length + " 轮" :
                    "压缩前后 " + MetricFormatter.CompactTokensLower(compact.BeforeCompaction.Value)
                    + " → " + MetricFormatter.CompactTokensLower(compact.AfterCompaction.Value);
                g.DrawString(info, font, ink, x + 201, y + 1);
                g.DrawString("分项变化为估算", font, ink, x + width, y + 1, right);
            }
        }

        private static void DrawWaterfall(Graphics g, int y, int width, TurnSummary turn, ThemePalette pal, Font head, Font font)
        {
            var steps = turn.GroupSteps;
            var focus = steps == null ? turn : steps.FirstOrDefault(s => !s.IsSubagent) ?? steps[0];
            var timing = focus.Timing;
            bool grouped = steps != null && steps.Count > 1;
            long? start = grouped ? turn.StartedAtMs : timing != null ? (long?)timing.Start : focus.StartedAtMs;
            long? duration = grouped ? turn.WallDurationMs : focus.WallDurationMs;
            using (var ink = new SolidBrush(pal.TextSecondary))
            using (var title = new SolidBrush(pal.TextPrimary))
            using (var right = new StringFormat { Alignment = StringAlignment.Far })
            {
                g.DrawString("耗时瀑布图  #" + turn.Index, head, title, Pad, y + 2);
                if (!duration.HasValue || duration <= 0 || !start.HasValue)
                {
                    g.DrawString("缺少轮次时间记录", font, ink, Pad + 120, y + 3);
                    return;
                }
                long origin = start.Value, wall = duration.Value;
                long? focusStart = timing != null ? (long?)timing.Start : focus.StartedAtMs;
                var wait = new List<Interval>();
                if (focusStart.HasValue && focus.TtftMs >= 0 && focus.TtftMs <= focus.WallDurationMs)
                    wait.Add(new Interval { Start = focusStart.Value, End = focusStart.Value + focus.TtftMs.Value });
                var children = new List<Interval>();
                if (grouped)
                    foreach (var step in steps.Where(s => s != focus && s.StartedAtMs.HasValue && s.EndedAtMs > s.StartedAtMs))
                        children.Add(new Interval { Start = step.StartedAtMs.Value, End = step.EndedAtMs.Value });
                int left = Pad + 70, span = width - 141;
                g.DrawString(grouped ? "主轮与子代理 · 同轨重叠只计一次" : "同轨重叠只计一次 · 空白处无记录", font, ink, Pad + width, y + 3, right);
                using (var grid = new Pen(pal.Border))
                    for (int i = 0; i <= 4; i++)
                    {
                        float x = left + span * i / 4f;
                        g.DrawLine(grid, x, y + 36, x, y + (grouped ? 110 : 91));
                        string tick = i == 0 ? "0s" : MetricFormatter.FormatSeconds(wall * i / 4);
                        g.DrawString(tick, font, ink, x - g.MeasureString(tick, font).Width / 2, y + 19);
                    }
                DrawLane(g, left, y + 36, span, origin, wall, "首字等待", wait, pal.ForContextChannel("skills"), pal, font);
                DrawLane(g, left, y + 55, span, origin, wall, "模型事件", timing == null ? null : timing.ModelSpans, pal.AccentBlue, pal, font);
                DrawLane(g, left, y + 74, span, origin, wall, "工具执行", timing == null ? null : timing.ToolSpans, pal.ForContextChannel("systemTools"), pal, font);
                if (grouped)
                    DrawLane(g, left, y + 93, span, origin, wall, "子代理", children, pal.ForContextChannel("userInput"), pal, font);
            }
        }

        private static void DrawLane(Graphics g, int left, int y, int width, long origin, long wall,
            string label, List<Interval> spans, Color color, ThemePalette pal, Font font)
        {
            var visible = (spans ?? new List<Interval>()).Select(s => new Interval {
                Start = Math.Max(origin, s.Start), End = Math.Min(origin + wall, s.End)
            }).Where(s => s.End > s.Start).OrderBy(s => s.Start).ToList();
            long total = RolloutSessionTracker.MergeIntervals(visible).Sum(s => s.End - s.Start);
            using (var ink = new SolidBrush(pal.TextSecondary))
            using (var bar = new SolidBrush(color))
            using (var track = new SolidBrush(pal.TrackBg))
            {
                g.DrawString(label, font, ink, Pad, y);
                g.FillRectangle(track, left, y + 3, width, 10);
                g.DrawString(total > 0 ? MetricFormatter.FormatSeconds(total) : "—", font, ink, left + width + 9, y);
                // Pack overlapping events into up to three stripes. Extra concurrency shares the last stripe.
                var ends = new List<long>();
                var rows = new List<int>();
                foreach (var s in visible)
                {
                    int row = ends.FindIndex(end => end <= s.Start);
                    if (row < 0 && ends.Count < 3) { row = ends.Count; ends.Add(s.End); }
                    if (row < 0) row = 2;
                    ends[row] = Math.Max(ends[row], s.End);
                    rows.Add(row);
                }
                for (int i = 0; i < visible.Count; i++)
                {
                    var s = visible[i];
                    float x = width * ((s.Start - origin) / (float)wall);
                    float w = width * ((s.End - s.Start) / (float)wall);
                    float h = 11f / ends.Count;
                    g.FillRectangle(bar, left + Math.Min(width - 1, x), y + 3 + rows[i] * h, Math.Max(1, w), h - 1);
                }
            }
        }
    }
}
