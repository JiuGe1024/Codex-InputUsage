using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace CodexInputUsage
{
    internal partial class DetailPopoverForm
    {
        private const int AgentRowHeight = 24;
        private const int AgentsPerRow = 6;

        private sealed class AgentView
        {
            internal string Scope = SubagentProjection.All, ContextAgent = SubagentProjection.Auto;
            internal int ScopePage, ContextPage;
            internal readonly HashSet<string> Expanded = new HashSet<string>(StringComparer.Ordinal);
            internal SubagentProjection Projection;
            private List<TurnSummary> _groupedRows, _recentRows;

            internal void Update(SessionMetricsSnapshot snapshot)
            {
                var prior = Projection == null ? null : Projection.Original;
                if (prior == snapshot) return;
                if (prior == null || prior.ThreadId != snapshot.ThreadId)
                {
                    Scope = SubagentProjection.All;
                    ContextAgent = SubagentProjection.Auto;
                    ScopePage = ContextPage = 0;
                    Expanded.Clear();
                }
                if (Scope != SubagentProjection.All && Scope != SubagentProjection.Main &&
                    !snapshot.Subagents.Any(a => a.ThreadId == Scope)) Scope = SubagentProjection.All;
                if (ContextAgent != SubagentProjection.Auto && ContextAgent != SubagentProjection.Main &&
                    !snapshot.Subagents.Any(a => a.ThreadId == ContextAgent)) ContextAgent = SubagentProjection.Auto;
                Projection = new SubagentProjection(snapshot);
                _groupedRows = _recentRows = null;
            }

            internal void ToggleGroup(string id)
            {
                if (!Expanded.Add(id)) Expanded.Remove(id);
                _groupedRows = null;
            }

            internal List<TurnSummary> Rows(bool detail)
            {
                var scoped = Projection.Resolve(Scope);
                if (scoped.Subagents.Count == 0 || Scope != SubagentProjection.All) return scoped.Turns;
                if (detail)
                    return _groupedRows ?? (_groupedRows = Projection.GroupedRows(Expanded));
                return _recentRows ?? (_recentRows = Projection.Groups.Select((group, index) => group.Summarize(index + 1)).ToList());
            }

            internal int Height(bool context)
            {
                int count = Projection.Original.Subagents.Count;
                if (count == 0 || (context && Scope != SubagentProjection.All)) return 0;
                return (count + 2 > AgentsPerRow && (context ? ContextPage : ScopePage) > 0 ? 2 : 1) * AgentRowHeight;
            }
        }

        private AgentView Agents
        {
            get
            {
                _turnsView.Agents.Update(_snapshot);
                return _turnsView.Agents;
            }
        }
        private List<TurnSummary> TableRows { get { return Agents.Rows(_activeTab == PopoverTab.Turns); } }

        private static void DrawAgentChoices(Graphics g, int x, int y, bool context,
            ThemePalette pal, Font font, TurnsView view, int scroll, int clipTop)
        {
            var agents = view.Agents;
            var snapshots = agents.Projection.Original.Subagents;
            var items = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>(context ? SubagentProjection.Auto : SubagentProjection.All, context ? "自动" : "全部"),
                new KeyValuePair<string, string>(SubagentProjection.Main, "主")
            };
            items.AddRange(snapshots.Select(a => new KeyValuePair<string, string>(a.ThreadId, SubagentProjection.Label(a.Agent))));
            var autoContext = context && agents.ContextAgent == SubagentProjection.Auto
                ? agents.Projection.ResolveContext(agents.Scope, agents.ContextAgent) : null;
            string selection = context
                ? (autoContext != null ? autoContext.Agent == null ? SubagentProjection.Main : autoContext.ThreadId : agents.ContextAgent)
                : agents.Scope;
            int page = context ? agents.ContextPage : agents.ScopePage;
            if (items.Count <= AgentsPerRow) page = 0;
            int collapsed = items.Count > AgentsPerRow ? AgentsPerRow - 1 : items.Count;
            if (page > 0 && collapsed + (page - 1) * (AgentsPerRow - 1) >= items.Count) page = 0;
            int overflowIndex = items.FindIndex(item => item.Key == selection);
            if (page == 0 && overflowIndex >= collapsed)
                items[collapsed - 1] = items[overflowIndex];
            Action<string, string, int, int, bool, int> draw = (id, text, col, row, toggle, next) =>
            {
                var rect = new Rectangle(x + col * 79, y + row * AgentRowHeight, 74, 20);
                var hit = rect;
                hit.Offset(0, -scroll);
                Color accent = id == selection ? pal.AccentBlue : pal.TextSecondary;
                if (id == selection || hit.Contains(view.Mouse))
                    using (var brush = new SolidBrush(Color.FromArgb(26, pal.AccentBlue)))
                    using (var path = StripForm.CreateRoundedPath(rect, 7))
                        g.FillPath(brush, path);
                using (var pen = new Pen(id == selection ? pal.AccentBlue : pal.Border))
                using (var path = StripForm.CreateRoundedPath(rect, 7))
                    g.DrawPath(pen, path);
                using (var brush = new SolidBrush(accent))
                using (var fmt = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(text, font, brush, rect, fmt);
                hit.Intersect(new Rectangle(0, clipTop, PopoverWidth, PopoverHeight - clipTop));
                if (hit.IsEmpty) return;
                view.AddButton(hit, () =>
                {
                    if (toggle)
                    {
                        if (context) agents.ContextPage = next;
                        else agents.ScopePage = next;
                    }
                    else if (context) agents.ContextAgent = id;
                    else agents.Scope = id;
                });
            };
            for (int i = 0; i < collapsed; i++) draw(items[i].Key, items[i].Value, i, 0, false, 0);
            if (items.Count <= AgentsPerRow) return;
            draw(null, page > 0 ? "收起" : "+" + (items.Count - collapsed), collapsed, 0, true, page > 0 ? 0 : 1);
            if (page == 0) return;
            int start = collapsed + (page - 1) * (AgentsPerRow - 1);
            int remaining = items.Count - start;
            int shown = remaining > AgentsPerRow ? AgentsPerRow - 1 : remaining;
            for (int i = 0; i < shown; i++) draw(items[start + i].Key, items[start + i].Value, i, 1, false, 0);
            if (remaining > shown) draw(null, "更多 ›", shown, 1, true, page + 1);
            else if (page > 1 && shown < AgentsPerRow) draw(null, "第一页", shown, 1, true, 1);

        }

        private const int AgentBadgeLeft = Pad + 40;
        private const int AgentBadgeWidth = 72;

        internal static bool CheckAgentInteraction(SessionMetricsSnapshot snapshot, float scale)
        {
            using (var form = new DetailPopoverForm { _snapshot = snapshot, _logicalHeight = PopoverHeight, _dpiScale = scale, _visibleRows = 5 })
            using (var bitmap = new Bitmap(OverlayDpi.Pixels(PopoverWidth, scale), OverlayDpi.Pixels(PopoverHeight, scale)))
            using (var graphics = Graphics.FromImage(bitmap))
            {
                var paint = new System.Windows.Forms.PaintEventArgs(graphics, new Rectangle(Point.Empty, bitmap.Size));
                Action<int, int> click = (x, y) => form.OnMouseUp(new System.Windows.Forms.MouseEventArgs(
                    System.Windows.Forms.MouseButtons.Left, 1, OverlayDpi.Pixels(x, scale), OverlayDpi.Pixels(y, scale), 0));
                form.OnPaint(paint);
                var contextMain = form._turnsView.Buttons[5];
                click(contextMain.Left + 4, contextMain.Top + 4);
                if (form.Agents.ContextAgent != SubagentProjection.Main ||
                    form.Agents.Projection.ResolveContext(form.Agents.Scope, form.Agents.ContextAgent).ContextUsedTokens != 73500) return false;
                click(250, 55);
                if (form._activeTab != PopoverTab.Turns) return false;
                form.OnPaint(paint);
                Rectangle tableRows = form._tableRowsRect;
                int parentRow = tableRows.Top + RowHeight + 8;
                click(Pad + 7, parentRow);
                if (form.TableRows.Count != 4) return false;
                form.OnPaint(paint);
                click(Pad + 7, parentRow);
                if (form.TableRows.Count != 2) return false;
                form.OnPaint(paint);
                click(Pad + 7, parentRow);
                form.OnPaint(paint);
                click(AgentBadgeLeft + 6, parentRow + RowHeight * 2);
                if (form.Agents.Scope != "child" || form.TableRows.Count != 2) return false;
                form.OnPaint(paint);
                click(495, form._turnsView.BodyTop - 16);
                if (!form.ShowingSummary || form._turnsView.Models(form.Agents.Projection.Resolve(form.Agents.Scope)).Length != 1) return false;
                form.OnPaint(paint);
                click(48, HeaderHeight + TabBarHeight + 9);
                if (form.Agents.Scope != SubagentProjection.All ||
                    form._turnsView.Models(form.Agents.Projection.Resolve(form.Agents.Scope)).Length != 2) return false;

                var extra = snapshot.Copy();
                extra.Subagents = new List<SessionMetricsSnapshot>(snapshot.Subagents);
                for (int i = 3; i < 10; i++)
                    extra.Subagents.Add(new SessionMetricsSnapshot { ThreadId = "extra" + i,
                        Agent = new StateThreadRecord { AgentOrdinal = i } });
                form._snapshot = extra;
                form.OnPaint(paint);
                click(Pad + 5 * 79 + 7, HeaderHeight + TabBarHeight + 9);
                if (form.Agents.ScopePage != 1) return false;
                form.OnPaint(paint);
                click(Pad + 7, HeaderHeight + TabBarHeight + AgentRowHeight + 9);
                return form.Agents.Scope == extra.Subagents[3].ThreadId;
            }
        }

        private static void DrawAgentUsageBadge(Graphics g, TurnSummary turn, Rectangle rect, ThemePalette pal, Font font)
        {
            string text = turn.StepCount > 1 ? "+" + turn.SubagentCount + "子"
                : turn.IsSubagent ? (turn.AgentLabel ?? "子#" + turn.AgentOrdinal) : "主";
            var agentColors = new[] { pal.CtxMcpTools, pal.CtxToolResults, pal.CtxUserInput, pal.CtxSystemTools };
            Color accent = turn.StepCount > 1 ? pal.CtxMcpTools
                : turn.IsSubagent ? agentColors[Math.Max(0, turn.AgentOrdinal - 1) % agentColors.Length] : pal.AccentBlue;
            using (var bg = new SolidBrush(Color.FromArgb(32, accent)))
            using (var fg = new SolidBrush(pal.TextPrimary))
            using (var path = StripForm.CreateRoundedPath(rect, 5))
            using (var format = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            {
                g.FillPath(bg, path);
                g.DrawString(text, font, fg, rect, format);
            }
        }

        private void ResetTurnNavigation()
        {
            _scrollOffset = 0;
            _selectedTurnKey = null;
            _hoveredRowIndex = -1;
        }
    }
}
