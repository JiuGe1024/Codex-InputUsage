using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace CodexInputUsage
{
    internal sealed partial class DetailPopoverForm
    {
        internal const string ProjectUrl = "https://github.com/JiuGe1024/Codex-InputUsage";
        private const int FooterHeight = 40;

        private static int DiagnosticHeight(UsageView view)
        {
            return 44 + Math.Max(1, view.Events.Count) * 18;
        }

        private static int ControlHeight(UsageView view)
        {
            return HeaderHeight + TabBarHeight + 6 + 121 + 222 + 85 + DiagnosticHeight(view) + FooterHeight;
        }

        internal Action<string> PreferenceChanged;
        internal void SetLaunch(string message) { _usage.Launch = message; }
        internal void SetOptions(StripSlotPreferences prefs, bool startup)
        {
            _usage.Options = prefs;
            SyncMotion();
            _usage.Startup = startup;
            _usage.Change = PreferenceChanged;
            Invalidate();
        }
        internal void RecordStatus(string message)
        {
            if (_usage.Events.Count == 8) _usage.Events.RemoveAt(0);
            _usage.Events.Add(DateTime.Now.ToString("HH:mm:ss") + "   " + message);
            if (_activeTab == PopoverTab.Controls) Invalidate();
        }

        private sealed partial class UsageView
        {
            internal StripSlotPreferences Options = new StripSlotPreferences();
            internal string Launch = "";
            internal bool Startup;
            internal Action<string> Change;
            internal readonly List<string> Events = new List<string>();
        }

        private static void DrawControls(Graphics g, Size size, int top, UsageView view, int scroll,
            ThemePalette pal, Font head, Font label, Font small)
        {
            view.Hits.Clear();
            view.Viewport = new Rectangle(0, top, size.Width, size.Height - top);
            int footer = size.Height - FooterHeight;
            var mouse = view.Mouse.Y < footer && view.Viewport.Contains(view.Mouse) ? new Point(view.Mouse.X, view.Mouse.Y + scroll) : new Point(-1,-1);
            var p = view.Options;
            int x = Pad + 12, y = top + 6, w = size.Width - 2 * Pad;
            using (var ink = new SolidBrush(pal.TextPrimary))
            using (var muted = new SolidBrush(pal.TextSecondary))
            {
                // Reserve a stationary footer while the diagnostics scroll underneath.
                int rowY = footer + scroll + 7;
                g.DrawString("v1.2.0 · 本地版", small, muted, x, rowY + 4);
                Action<int,string,string> link = (left, title, url) =>
                {
                    var rect = new Rectangle(left, rowY, 92, 24);
                    bool hover = rect.Contains(view.Mouse.X, view.Mouse.Y + scroll);
                    using (var text = new SolidBrush(hover ? pal.AccentBlue : pal.TextPrimary))
                    using (var pen = new Pen(text.Color, 1.3f))
                    {
                        g.DrawString(title, label, text, left + 6, rowY + 3);
                        int ax = left + 71, ay = rowY + 8;
                        g.DrawLine(pen, ax, ay + 8, ax + 8, ay);
                        g.DrawLines(pen, new[] { new Point(ax, ay), new Point(ax + 8, ay), new Point(ax + 8, ay + 8) });
                        if (hover) g.DrawLine(pen, left + 8, rowY + 21, left + 60, rowY + 21);
                    }
                    RegisterUsageHit(view, rect, scroll, () => { if (view.Change != null) view.Change(url); return false; });
                };
                link(x + 193, "项目主页", ProjectUrl);
                link(x + 293, "检查更新", ProjectUrl + "/releases");
                link(x + 393, "问题反馈", ProjectUrl + "/issues");

                int firstBodyHit = view.Hits.Count;
                var state = g.Save();
                g.IntersectClip(new Rectangle(0, top + scroll, size.Width, Math.Max(0, footer - top)));
                Action<int,int,int,string,bool,string> button = (left, row, width, text, selected, key) =>
                {
                    var r = new Rectangle(left, row, width, 24);
                    DrawUsageButton(g, r, text, selected, mouse, pal, selected ? head : label);
                    RegisterUsageHit(view, r, scroll, () => { if (view.Change != null) view.Change(key); return false; });
                };
                Action<int,string,string[],int,string> choices = (row, title, values, selected, key) =>
                {
                    g.DrawString(title, label, ink, x, row + 4);
                    DrawSegments(g, new Rectangle(x + 112, row, w - 136, 25), values, selected, mouse, pal, label,
                        (i,r) => RegisterUsageHit(view, r, scroll, () => { if (view.Change != null) view.Change(key + i); return false; }), selectedFont: head);
                };
                DrawSummaryCard(g, new Rectangle(Pad, y, w, 112), pal, pal.Border);
                g.DrawString("输入栏", head, ink, x, y + 12);
                button(x+389,y+7,96,"恢复显示项",false,"reset");
                string[] names = { "速度", "本轮", "累计", "缓存", "配额余量" };
                string[] keys = { "tps", "turn", "total", "cache", "quota5h" };
                bool[] enabled = { p.ShowTps, p.ShowLatestTurn, p.ShowSessionTotal, p.ShowCache, p.ShowQuota5h };
                for (int i=0;i<5;i++) button(x+i*98,y+40,91,names[i],enabled[i],keys[i]);
                g.DrawString("点击右侧项目移到首位", small, muted, x, y + 79);
                for (int i=0;i<4;i++)
                {
                    int key = p.Order[i]-'0';
                    button(x+154+i*84,y+74,78,new[] { "速度","Token","缓存","额度" }[key],i==0,"move"+key);
                }
                y += 121;
                DrawSummaryCard(g, new Rectangle(Pad,y,w,213),pal,pal.Border);
                choices(y+10,"界面主题",new[] { "跟随 Codex","浅色","深色" },p.Theme,"theme");
                choices(y+43,"强调色",new[] { "蓝色","青绿","紫色" },p.Accent,"accent");
                choices(y+76,"胶囊字号",new[] { "小","标准","大" },p.FontSize,"font");
                choices(y+109,"悬停延迟",new[] { "关闭","150 ms","250 ms","500 ms" },p.Hover ? (p.Delay == 150 ? 1 : p.Delay == 500 ? 3 : 2) : 0,"delay");
                choices(y+142,"低余量提醒",new[] { "关闭","10%","20%","30%" },p.Warning / 10,"warn");
                button(x,y+178,154,p.Animate ? "淡入动画 · 开" : "淡入动画 · 关",p.Animate,"animate");
                button(x+164,y+178,148,p.ShowDot ? "Dot 伙伴 · 开" : "Dot 伙伴 · 关",p.ShowDot,"dot");
                button(x+322,y+178,164,view.Startup ? "随 Codex 启动 · 开" : "随 Codex 启动 · 关",view.Startup,"startup");
                y += 222;
                DrawSummaryCard(g,new Rectangle(Pad,y,w,76),pal,pal.Border);
                g.DrawString("模型单价",head,ink,x,y+12);
                g.DrawString(ApiCost.Status,small,muted,x+76,y+13);
                button(x+290,y+8,94,"编辑价格",true,"prices");
                button(x+391,y+8,94,"重新加载",false,"reload");
                g.DrawString("美元 / 百万 Token   ·   input 新输入   /   cache 缓存读取   /   output 输出",small,muted,x,y+43);
                y += 85;
                DrawSummaryCard(g,new Rectangle(Pad,y,w,DiagnosticHeight(view)),pal,pal.Border);
                g.DrawString("运行诊断",head,ink,x,y+11);
                g.DrawString("最近 8 条 · 仅内存",small,muted,x+85,y+12);
                DrawSummaryText(g,view.Launch,small,muted,new Rectangle(x+224,y+10,w-248,18));
                if (view.Events.Count == 0)
                    g.DrawString("暂无状态变化",small,muted,x,y+38);
                int offset = 0;
                foreach (string status in view.Events.AsEnumerable().Reverse())
                    DrawSummaryText(g,status,small,muted,new Rectangle(x,y+34+offset++*18,w-24,18));
                g.Restore(state);
                var body = Rectangle.FromLTRB(0, top, size.Width, footer);
                for (int i = firstBodyHit; i < view.Hits.Count; i++)
                    view.Hits[i].Bounds.Intersect(body);
            }
        }
    }
}
