using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace CodexInputUsage
{
    internal sealed partial class DetailPopoverForm
    {
        private static bool CheckMotionEvents()
        {
            var tracker = new RolloutSessionTracker();
            tracker.Reset("demo", "test", null);
            Action<string> task = kind => tracker.ConsumeInterestingLine(
                @"{""type"":""event_msg"",""payload"":{""type"":""" + kind + @""",""turn_id"":""t""}}");
            Action<string,string> call = (kind,id) => tracker.ConsumeInterestingLine(
                @"{""type"":""response_item"",""payload"":{""type"":""" + kind + @""",""call_id"":""" + id + @"""}}");
            task("task_started");
            call("function_call","a");
            tracker.ConsumeInterestingLine(@"{""ordinal"":2,""type"":""response_item"",""payload"":{""type"":""custom_tool_call"",""id"":""i"",""call_id"":""b""}}");
            call("function_call","a");
            call("function_call_output","a");
            var active = tracker.BuildSnapshot();
            if (!active.IsStreaming || !active.ToolRunning || active.ToolStarts != 2) return false;
            call("custom_tool_call_output","b");
            if (tracker.BuildSnapshot().ToolRunning) return false;
            tracker.ConsumeInterestingLine(@"{""type"":""compacted"",""payload"":{}}");
            call("function_call","c");
            task("task_complete");
            var done = tracker.BuildSnapshot();
            if (done.ToolRunning || done.IsStreaming || done.CompletedTurns != 1 || done.Compactions != 1) return false;
            tracker.Reset("other", "test", null);
            task("task_started");
            call("function_call","a");
            task("turn_aborted");
            var stopped = tracker.BuildSnapshot();
            return !stopped.ToolRunning && !stopped.IsStreaming && stopped.CompletedTurns == 0 && stopped.Compactions == 0;
        }

        internal static bool CheckInsights(string work, StringBuilder log)
        {
            string path = Path.Combine(work, "insight-" + Guid.NewGuid().ToString("N") + ".json");
            bool settings, prices, append, layout = true;
            try
            {
                var prefs = new StripSlotPreferences { Order = "3210", Delay = 500, Theme = 2, FontSize = 2,
                    Accent = 1, Animate = false, ShowDot = false, Hover = false, Warning = 10, ShowQuota5h = true };
                settings = OverlaySettingsStore.SaveToPath(path, prefs) && OverlaySettingsStore.SaveToPath(path, prefs);
                var copy = OverlaySettingsStore.LoadFromPath(path);
                settings &= copy.Delay == 500 && copy.Theme == 2 && copy.FontSize == 2 && copy.Accent == 1 && !copy.Animate && !copy.ShowDot &&
                    !copy.Hover && copy.Warning == 10 && copy.Order == "3210" && copy.ShowQuota5h;
                File.WriteAllText(path, "{}");
                settings &= OverlaySettingsStore.LoadFromPath(path).ShowDot;
                File.WriteAllText(path, "{\"test\":{\"input\":2,\"cache\":0.25,\"output\":5}}");
                ApiCost.Reload(path);
                prices = ApiCost.Estimate("test", 1000000, 400000, 100000, 0).Total == 180000000;
                File.WriteAllText(path, "{\"test\":{\"input\":-1}}");
                ApiCost.Reload(path);
                prices &= ApiCost.Estimate("test", 1000000, 400000, 100000, 0).Total == 180000000;
                string stamp = DateTime.UtcNow.ToString("o");
                string response = "{\"type\":\"token_usage_record\",\"timestamp\":\"" + stamp +
                    "\",\"payload\":{\"turn_id\":\"abc\",\"response_id\":\"a1\",\"usage\":{\"input_tokens\":100,\"output_tokens\":30}}}";
                var reader = new HistoryStatsReader();
                string title = "{\"type\":\"turn_context\",\"payload\":{\"turn_id\":\"abc\",\"model\":\"test\",\"effort\":\"high\"}}";
                File.WriteAllText(path, new string('x', 130000) + "\n" + response + "\n" + title.Substring(0, 24));
                var initial = reader.ReadCached(path,"t");
                reader.BytesRead = 0;
                File.AppendAllText(path, title.Substring(24) + "\n" + response + "\n" + response.Replace("a1","a2") +
                    "\n{\"type\":\"event_msg\",\"timestamp\":\"" + stamp +
                    "\",\"payload\":{\"type\":\"task_complete\",\"turn_id\":\"abc\",\"duration_ms\":2000,\"time_to_first_token_ms\":400}}\n");
                var updated = reader.ReadCached(path,"t");
                var insights = new UsageInsights(new Dictionary<string,UsageResponse[]> { { "t", updated } });
                append = initial.Length == 1 && initial[0].Model == null && updated.Length == 2 &&
                    updated.All(r => r.Model == "test" && r.ActiveMs == 2000) && reader.BytesRead < 2000
                    && insights.Days.Values.Single().Tokens == 260 && insights.Days.Values.Single().Turns == 1
                    && insights.Days.Values.Single().Active == 2000 && insights.Days.Values.Single().Models["test"] == 260;
                log.AppendLine("append_bytes=" + reader.BytesRead);
                File.WriteAllText(path,response);
                append &= reader.ReadCached(path,"t").Length == 1;
                File.WriteAllText(path,response.Replace("a1","a3") + "\n" + title);
                append &= reader.ReadCached(path,"t").Single().ResponseId == "a3";
                foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
                using (var form = new DetailPopoverForm { _logicalHeight = PopoverHeight, _dpiScale = scale })
                using (var bmp = new Bitmap(OverlayDpi.Pixels(PopoverWidth, scale), OverlayDpi.Pixels(PopoverHeight, scale)))
                using (var g = Graphics.FromImage(bmp))
                {
                    int sessionHeight = DesiredPanelHeight(PopoverTab.Session, 22, GrowthHeight - CompactContextHeight);
                    layout &= sessionHeight == PopoverHeight && SessionVisibleRows == 5;
                    var paint = new PaintEventArgs(g, new Rectangle(Point.Empty, bmp.Size));
                    string selected = "";
                    form.PreferenceChanged = s => selected = s;
                    form.SetOptions(copy, false);
                    form.OnPaint(paint);
                    Action<int,int> click = (x,y) => {
                        form.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,OverlayDpi.Pixels(x,scale),OverlayDpi.Pixels(y,scale),0));
                        form.OnPaint(paint);
                    };
                    click(460,55);
                    layout &= form._activeTab == PopoverTab.Controls;
                    layout &= ControlHeight(form._usage) <= PopoverHeight;
                    Action<int> hoverLink = x => {
                        form.OnMouseMove(new MouseEventArgs(MouseButtons.None, 0,
                            OverlayDpi.Pixels(x, scale), OverlayDpi.Pixels(575, scale), 0));
                        form.OnPaint(paint);
                    };
                    int px = OverlayDpi.Pixels(300, scale), py = OverlayDpi.Pixels(524, scale);
                    Color before = bmp.GetPixel(px, py);
                    foreach (int linkX in new[] { 230, 346, 460 })
                    {
                        hoverLink(linkX);
                        layout &= bmp.GetPixel(px, py) != before && selected == "";
                        if (scale == 1f && linkX == 346)
                            bmp.Save(Path.Combine(work, "preview-controls-hover.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                    form.OnMouseLeave(EventArgs.Empty);
                    form.OnPaint(paint);
                    layout &= bmp.GetPixel(px, py) == before;
                    click(260,587);
                    layout &= selected == ProjectUrl;
                    click(360,587);
                    layout &= selected == ProjectUrl + "/releases";
                    click(460,587);
                    layout &= selected == ProjectUrl + "/issues";
                    click(270,389);
                    layout &= selected == "dot" && form._lane == Rectangle.Empty && !form._motion.Enabled;
                    var withDot = copy.Clone();
                    withDot.ShowDot = true;
                    form.SetOptions(withDot, false);
                    form.OnPaint(paint);
                    layout &= form._petBounds != Rectangle.Empty;
                    if (scale == 2f)
                    {
                        form._snapshot.ToolRunning = true;
                        form.OnPaint(paint);
                        using (var header = bmp.Clone(new Rectangle(0, 0, bmp.Width, OverlayDpi.Pixels(43, scale)), bmp.PixelFormat))
                            header.Save(Path.Combine(work, "preview-dot-header.png"), System.Drawing.Imaging.ImageFormat.Png);
                        form._snapshot.ToolRunning = false;
                    }
                    form.SetOptions(copy, false);
                    layout &= form._petBounds == Rectangle.Empty && !form._motion.Enabled;
                    click(100,389);
                    layout &= selected == "animate";
                    click(435,389);
                    layout &= selected == "startup";
                    click(460,98);
                    layout &= selected == "reset";
                    click(200,220);
                    layout &= selected == "theme0";
                    click(50,130);
                    layout &= selected == "tps";
                    for (int i = 0; i < 8; i++) form.RecordStatus("定位完成");
                    form._maxBodyScroll = ControlHeight(form._usage) - PopoverHeight;
                    form.OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, 100, OverlayDpi.Pixels(357, scale), -120));
                    form.OnPaint(paint);
                    click(460, 396);
                    layout &= form._bodyScroll == 40 && selected == "reload";
                    click(360,587);
                    layout &= selected == ProjectUrl + "/releases";
                    form._logicalHeight = 260;
                    form.OnPaint(paint);
                    layout &= form._usage.Hit(new Point(175,235)) == null;
                    click(460,239);
                    layout &= selected == ProjectUrl + "/issues";
                    form._logicalHeight = PopoverHeight;
                    click(325,56);
                    layout &= form._activeTab == PopoverTab.History;
                    form._usage.RebuildInsights(insights);
                    click(390,88);
                    click(310,130);
                    layout &= form._usage.Page == 1 && form._usage.Metric == 1;
                    click(50,180);
                    layout &= form._usage.SelectedDay < DateTime.Today;
                    click(455,88);
                    layout &= form._usage.Page == 1;
                    click(150,88);
                    layout &= form._usage.Page == 0;
                    using (var font = OverlayDpi.FontAt96Dpi("Microsoft YaHei UI",8.6f,FontStyle.Regular))
                        layout &= g.MeasureString("热力图与日报", font).Width < 160 && g.MeasureString("跟随 Codex",font).Width < 112;
                }
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                ApiCost.Reload(path);
            }
            log.AppendLine(string.Format("insight_tests settings={0} prices={1} append={2} layout={3}",settings,prices,append,layout));
            bool motion = CheckMotionEvents();
            log.AppendLine("motion_tests calls_completion_compaction_abort=" + motion);
            return settings && prices && append && layout && motion;
        }
    }
}
