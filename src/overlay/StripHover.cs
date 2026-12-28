using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace CodexInputUsage
{
    internal sealed partial class StripForm
    {
        private readonly Timer _hoverTimer = new Timer { Interval = 250 };
        private List<SlotLayout> _slots = new List<SlotLayout>();
        private SessionMetricsSnapshot _metrics;
        private SubagentProjection _groups;
        private HoverWindow _tip;
        private bool _dirty, _animate = true, _hoverEnabled = true;
        private readonly Timer _fade = new Timer { Interval = 20 };
        private int _frame;

        private void FadeTick(object sender, EventArgs e)
        {
            if (++_frame >= 5) _fade.Stop();
            var slot = _slots.Find(s => s.Kind == _hovered);
            if (slot != null && Visible) ShowTip(slot);
        }

        private sealed class HoverWindow : Form
        {
            internal HoverWindow()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = true;
                AutoScaleMode = AutoScaleMode.None;
                StartPosition = FormStartPosition.Manual;
            }

            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ExStyle |= WsExToolWindow | WsExLayered | WsExNoActivate | 0x20; // click through
                    return cp;
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg != OverlayDpi.WmDpiChanged) base.WndProc(ref m);
            }
        }

        internal void ObserveMetrics(SessionMetricsSnapshot snap, SubagentProjection groups)
        {
            _dirty |= !ReferenceEquals(snap, _metrics);
            _metrics = snap;
            _groups = groups;
        }

        private SlotLayout HitSlot(Point physical)
        {
            var point = OverlayDpi.ToLogical(physical, _dpiScale);
            return _slots.Find(s => s.Kind != SlotKind.Quota && new Rectangle(s.Bounds.Left - 7, 0, s.Bounds.Width + 15, StripHeightPx).Contains(point));
        }

        private void TrackHover(Point point)
        {
            if (!_hoverEnabled || _popoverOpen || ContextMenuStrip.Visible || MouseButtons != MouseButtons.None) return;
            var slot = HitSlot(point);
            if (slot == null) { EndHover(); return; }
            if (_hovered == slot.Kind) return;
            _hovered = slot.Kind;
            BlitCurrentSurface();
            if (_tip != null && _tip.Visible) ShowTip(slot);
            else
            {
                _hoverTimer.Stop();
                _hoverTimer.Start();
            }
        }

        private void HoverTick(object sender, EventArgs e)
        {
            if (!Visible || _popoverOpen || ContextMenuStrip.Visible || _metrics == null)
            {
                EndHover();
                return;
            }
            var point = PointToClient(Cursor.Position);
            var slot = HitSlot(point);
            if (slot == null) { EndHover(); return; }
            if (slot.Kind != _hovered) { TrackHover(point); return; }
            if (_dirty || _tip == null || !_tip.Visible) ShowTip(slot);
        }

        private void EndHover(bool repaint = true)
        {
            if (!_hovered.HasValue) return;
            _hoverTimer.Stop();
            _fade.Stop();
            _hovered = null;
            if (_tip != null) _tip.Hide();
            if (repaint && Visible) BlitCurrentSurface();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _fade.Dispose();
                _hoverTimer.Dispose();
                if (_tip != null) _tip.Dispose();
            }
            base.Dispose(disposing);
        }

        private static Rectangle TipBounds(Rectangle strip, Rectangle slot, Rectangle work, float scale)
        {
            int w = OverlayDpi.Pixels(248, scale), h = OverlayDpi.Pixels(100, scale);
            int x = strip.X + OverlayDpi.Pixels(slot.Left + slot.Width / 2, scale) - w / 2;
            int y = strip.Top - h;
            if (y < work.Top) y = strip.Bottom;
            return new Rectangle(Math.Max(work.Left, Math.Min(x, work.Right - w)),
                Math.Max(work.Top, Math.Min(y, work.Bottom - h)), w, h);
        }

        private void ShowTip(SlotLayout slot)
        {
            if (_metrics == null) return;
            if (_tip == null) _tip = new HoverWindow();
            if (!_tip.Visible && _animate)
            {
                _frame = 0;
                _fade.Start();
            }
            var rect = TipBounds(_targetBounds, slot.Bounds, Screen.FromRectangle(_targetBounds).WorkingArea, _dpiScale);
            using (var bitmap = DrawTip(slot.Kind, _palette, _dpiScale))
            {
                _tip.Bounds = rect;
                if (!_tip.Visible) _tip.Show();
                BlitLayeredBitmap(_tip.Handle, bitmap, rect.Location, rect.Size, (byte)(_fade.Enabled ? 80 + 35 * _frame : 255));
            }
            _dirty = false;
        }

        private List<double> Trend(SlotKind kind)
        {
            var values = new List<double>();
            bool grouped = _groups != null && _groups.Groups.Count > 0;
            int count = grouped ? _groups.Groups.Count : _metrics.Turns.Count;
            for (int i = Math.Max(0, count - 20); i < count; i++)
            {
                var turn = grouped ? _groups.Groups[i].Summarize(i + 1) : _metrics.Turns[i];
                if (kind == SlotKind.Speed)
                {
                    if (turn.Tps.HasValue) values.Add(turn.Tps.Value);
                }
                else if (kind == SlotKind.Tokens) values.Add(turn.TotalTokens);
                else if (turn.CacheHitPct.HasValue) values.Add(turn.CacheHitPct.Value);
            }
            return values;
        }

        private Bitmap DrawTip(SlotKind kind, ThemePalette pal, float scale)
        {
            var snap = _metrics;
            var last = snap.LatestTurn;
            string title, detail, value, unit;
            Color color;
            if (kind == SlotKind.Speed)
            {
                title = "输出速度";
                detail = MetricFormatter.FormatModelBadge(snap.ModelName, snap.ReasoningEffort);
                value = snap.DisplayTps > 0 ? (snap.TpsIsHeld ? "~" : "") + snap.DisplayTps.Value.ToString("0.0", CultureInfo.InvariantCulture) : "—";
                unit = "tok/s";
                color = StripTierColor(pal, MetricFormatter.ClassifySpeed(snap.DisplayTps));
            }
            else if (kind == SlotKind.Cache)
            {
                title = "缓存命中率";
                detail = "累计 " + MetricFormatter.FormatCachePrecise(snap.SessionCacheHitPct);
                double? rate = last == null ? null : last.CacheHitPct;
                value = rate.HasValue ? rate.Value.ToString("0.#", CultureInfo.InvariantCulture) : "—";
                unit = "%";
                color = StripTierColor(pal, MetricFormatter.ClassifyCache(rate));
            }
            else
            {
                title = "本轮消耗";
                detail = "累计 " + (snap.HasUsage ? MetricFormatter.CompactTokens(snap.TotalTokens) : "—");
                value = last == null ? "—" : MetricFormatter.CompactTokens(last.TotalTokens);
                unit = "";
                color = pal.AccentBlue;
            }
            var values = Trend(kind);
            var bmp = new Bitmap(OverlayDpi.Pixels(248, scale), OverlayDpi.Pixels(100, scale), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            using (var label = OverlayDpi.FontAt96Dpi("Microsoft YaHei UI", 8.6f, FontStyle.Regular))
            using (var hero = OverlayDpi.FontAt96Dpi("Segoe UI", 13.5f, FontStyle.Bold))
            using (var small = OverlayDpi.FontAt96Dpi("Segoe UI Semibold", 8.6f, FontStyle.Regular))
            using (var text = new SolidBrush(pal.TextSecondary))
            using (var accent = new SolidBrush(color))
            using (var right = new StringFormat { Alignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.ScaleTransform(scale, scale);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                for (int i = 8; i > 0; i--)
                    using (var shadow = CreateRoundedPath(new Rectangle(10-i, 11-i, 228+i*2, 80+i*2), 11+i))
                    using (var fill = new SolidBrush(Color.FromArgb(2 + (8-i), 8, 16, 32)))
                        g.FillPath(fill, shadow);
                using (var path = CreateRoundedPath(new Rectangle(10, 8, 228, 80), 11))
                using (var surface = new SolidBrush(pal.SurfaceBg))
                using (var edge = new Pen(pal.Border))
                {
                    g.FillPath(surface, path);
                    g.DrawPath(edge, path);
                }
                g.DrawString(title, label, text, 20, 17);
                g.DrawString(detail, label, text, new RectangleF(89, 17, 138, 19), right);
                g.DrawString(value, hero, accent, 19, 57);
                float end = 19 + g.MeasureString(value, hero).Width;
                if (unit.Length > 0)
                {
                    g.DrawString(unit, small, text, end - 3, 64);
                    end += g.MeasureString(unit, small).Width - 3;
                }
                if (values.Count < 2)
                    g.DrawString(kind == SlotKind.Speed ? "有效轮次不足" : "暂无趋势", label, text, 227, 60, right);
                else
                    DrawSpark(g, values, color, Math.Max(105, end + 6));
            }
            return bmp;
        }

        private static void DrawSpark(Graphics g, List<double> values, Color color, float left)
        {
            double min = values.Min(), range = values.Max() - min;
            var pts = values.Select((v, i) => new PointF(left + (224 - left) * i / (values.Count - 1),
                range == 0 ? 63 : 76 - (float)((v - min) / range * 26))).ToArray();
            var end = pts[pts.Length - 1];
            using (var path = new GraphicsPath())
            using (var gradient = new LinearGradientBrush(new Point(0, 49), new Point(0, 82), Color.FromArgb(55, color), Color.FromArgb(0, color)))
            using (var line = new Pen(color, 1.6f) { LineJoin = LineJoin.Round })
            using (var dot = new SolidBrush(color))
            {
                path.AddLines(pts);
                path.AddLine(end.X, 81, left, 81);
                path.CloseFigure();
                g.FillPath(gradient, path);
                g.DrawLines(line, pts);
                g.FillEllipse(dot, end.X - 3, end.Y - 3, 6, 6);
            }
        }

        internal static bool CheckHover(StringBuilder report, string workDir)
        {
            bool ok = true;
            using (var strip = new StripForm())
            {
                var snap = new SessionMetricsSnapshot { ThreadId = "sample", IsStreaming = true, HasUsage = true,
                    ModelName = "gpt-6.3-astra", ReasoningEffort = "high", SessionCacheHitPct = 93.2 };
                double[] speeds = { 32, 34, 39, 46, 45, 31, 35, 41, 33, 34, 39, 36, 34, 39, 37, 46, 43.7 };
                for (int i = 0; i < speeds.Length; i++)
                {
                    snap.DisplayTps = speeds[i];
                    snap.LatestTurn = new TurnSummary { Tps = speeds[i], TotalTokens = 9000 + (i * 17021 % 42000),
                        CacheHitPct = i == speeds.Length - 1 ? 0 : 94 + 3 * Math.Sin(i) };
                    snap.TotalTokens += snap.LatestTurn.TotalTokens;
                    snap.Turns.Add(snap.LatestTurn);
                }
                strip.ObserveMetrics(snap, null);
                var model = StripRenderModel.BuildVariants(snap, new StripSlotPreferences { ShowQuota5h = true })[0];
                int width = MeasureModelWidth(model);
                foreach (var scale in new[] { 1f, 1.25f, 1.5f, 2f })
                {
                    strip._dpiScale = scale;
                    using (var preview = new Bitmap(OverlayDpi.Pixels(width, scale), OverlayDpi.Pixels(24, scale)))
                    using (var g = Graphics.FromImage(preview))
                        strip._slots = DrawStripContent(g, new Size(width, 24), model, ThemePalette.Light, false, scale);
                    ok &= strip._slots.Count == 4;
                    foreach (var slot in strip._slots)
                    {
                        var point = new Point(OverlayDpi.Pixels(slot.Bounds.Left + 3, scale), OverlayDpi.Pixels(12, scale));
                        ok &= strip.HitSlot(point) == (slot.Kind == SlotKind.Quota ? null : slot);
                        var work = new Rectangle(-1920, 0, 1920, 1080);
                        ok &= work.Contains(TipBounds(new Rectangle(-1920, 0, width, 24), slot.Bounds, work, scale))
                            && work.Contains(TipBounds(new Rectangle(-width, 1000, width, 24), slot.Bounds, work, scale));
                    }
                }
                var custom = new StripSlotPreferences { Order = "3210", ShowQuota5h = true, FontSize = 2, Hover = false };
                strip.SetSlotPreferences(custom);
                using (var bmp = new Bitmap(800, 48))
                using (var graphics = Graphics.FromImage(bmp))
                {
                    var ordered = StripRenderModel.BuildVariants(snap, custom)[0];
                    int w = MeasureModelWidth(ordered);
                    var slots = DrawStripContent(graphics, new Size(w,24), ordered, ThemePalette.Dark, false, 1);
                    ok &= slots[0].Kind == SlotKind.Quota && slots[3].Kind == SlotKind.Speed && slots[3].Bounds.Right <= w;
                }
                strip.TrackHover(new Point(20,12));
                ok &= strip._hovered == null;
                strip.SetSlotPreferences(new StripSlotPreferences());
                strip._dpiScale = 1f;
                var first = new Point(strip._slots[0].Bounds.Left, 12);
                strip.TrackHover(first);
                ok &= strip._hovered == SlotKind.Speed && strip._hoverTimer.Enabled && strip._tip == null;
                strip.TrackHover(new Point(strip._slots[1].Bounds.Left, 12));
                ok &= strip._hovered == SlotKind.Tokens;
                strip.TrackHover(new Point(strip._slots[3].Bounds.Left, 12));
                ok &= strip._hovered == null && !strip._hoverTimer.Enabled;
                strip.TrackHover(first);
                strip.OnMouseLeave(EventArgs.Empty);
                ok &= strip._hovered == null && !strip._hoverTimer.Enabled;
                strip.TrackHover(first);
                strip.SetPopoverOpen(true);
                strip.TrackHover(first);
                ok &= strip._hovered == null && !strip._hoverTimer.Enabled;
                strip.SetPopoverOpen(false);

                foreach (var pal in new[] { ThemePalette.Light, ThemePalette.Dark })
                using (var sheet = new Bitmap(1140, 222))
                using (var g = Graphics.FromImage(sheet))
                {
                    g.Clear(pal.Kind == CodexThemeKind.Light ? Color.FromArgb(239, 243, 248) : Color.FromArgb(18, 20, 25));
                    for (int i = 0; i < 3; i++)
                    using (var card = strip.DrawTip((SlotKind)i, pal, 1.5f))
                        g.DrawImageUnscaled(card, 4 + i * 380, 6);
                    var standard = StripRenderModel.BuildVariants(snap)[0];
                    int rowWidth = MeasureModelWidth(standard);
                    for (int i = 0; i < 3; i++)
                    using (var row = new Bitmap(OverlayDpi.Pixels(rowWidth, 1.5f), 36))
                    {
                        using (var rg = Graphics.FromImage(row))
                            DrawStripContent(rg, new Size(rowWidth, 24), standard, pal, false, 1.5f, (SlotKind)i);
                        g.DrawImageUnscaled(row, 190 + i * 380 - row.Width / 2, 162);
                    }
                    sheet.Save(Path.Combine(workDir, "preview-hover-" + pal.Kind + ".png"), ImageFormat.Png);
                }
                ok &= strip.Trend(SlotKind.Speed).SequenceEqual(speeds) && strip.Trend(SlotKind.Cache).Last() == 0;
                snap.IsStreaming = false;
                snap.Turns.InsertRange(0, Enumerable.Range(1, 5).Select(i => new TurnSummary { Tps = i }));
                snap.Turns.Add(new TurnSummary());
                strip.ObserveMetrics(snap.Copy(), null);
                ok &= strip.Trend(SlotKind.Speed).SequenceEqual(new[] { 4d, 5d }.Concat(speeds));
                var other = new SessionMetricsSnapshot { ThreadId = "other" };
                strip.ObserveMetrics(other, null);
                ok &= strip.Trend(SlotKind.Speed).Count == 0;
            }
            report.AppendLine("strip_hover_tests hit_dpi_bounds_turns=" + ok);
            return ok;
        }
    }
}
