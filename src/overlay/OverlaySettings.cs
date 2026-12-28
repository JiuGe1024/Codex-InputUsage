using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace CodexInputUsage
{
    internal sealed class StripSlotPreferences
    {
        internal int Theme, Accent, FontSize = 1, Delay = 250, Warning;
        internal bool Hover = true, Animate = true, ShowDot = true;
        internal string Order = "0123";

        internal bool ShowTps = true;
        internal bool ShowLatestTurn = true;
        internal bool ShowSessionTotal = true;
        internal bool ShowCache = true;
        internal bool ShowQuota5h = false;

        internal bool AnyEnabled()
        {
            return ShowTps || ShowLatestTurn || ShowSessionTotal || ShowCache || ShowQuota5h;
        }

        internal StripSlotPreferences Clone()
        {
            return (StripSlotPreferences)MemberwiseClone();
        }

        internal string Signature()
        {
            return (ShowTps ? "1" : "0")
                + (ShowLatestTurn ? "1" : "0")
                + (ShowSessionTotal ? "1" : "0")
                + (ShowCache ? "1" : "0")
                + (ShowQuota5h ? "1" : "0");
        }

        internal bool Toggle(string slotKey)
        {
            if (string.Equals(slotKey, "reset", StringComparison.OrdinalIgnoreCase))
            {
                ShowTps = true;
                ShowLatestTurn = true;
                ShowSessionTotal = true;
                ShowCache = true;
                ShowQuota5h = false;
                return true;
            }

            StripSlotPreferences next = Clone();
            if (string.Equals(slotKey, "tps", StringComparison.OrdinalIgnoreCase)) next.ShowTps = !next.ShowTps;
            else if (string.Equals(slotKey, "turn", StringComparison.OrdinalIgnoreCase)) next.ShowLatestTurn = !next.ShowLatestTurn;
            else if (string.Equals(slotKey, "total", StringComparison.OrdinalIgnoreCase)) next.ShowSessionTotal = !next.ShowSessionTotal;
            else if (string.Equals(slotKey, "cache", StringComparison.OrdinalIgnoreCase)) next.ShowCache = !next.ShowCache;
            else if (string.Equals(slotKey, "quota5h", StringComparison.OrdinalIgnoreCase)) next.ShowQuota5h = !next.ShowQuota5h;
            else return false;

            if (!next.AnyEnabled()) return false;

            ShowTps = next.ShowTps;
            ShowLatestTurn = next.ShowLatestTurn;
            ShowSessionTotal = next.ShowSessionTotal;
            ShowCache = next.ShowCache;
            ShowQuota5h = next.ShowQuota5h;
            return true;
        }
    }

    internal static class OverlaySettingsStore
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        internal static string GetSettingsPath()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
                localAppData = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(Path.Combine(localAppData, "CodexInputUsage"), "settings.json");
        }

        internal static StripSlotPreferences Load()
        {
            return LoadFromPath(GetSettingsPath());
        }

        internal static StripSlotPreferences LoadFromPath(string path)
        {
            var prefs = new StripSlotPreferences();
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    return prefs;

                string text = File.ReadAllText(path, Encoding.UTF8);
                var root = Json.DeserializeObject(text) as Dictionary<string, object>;
                if (root == null) return prefs;

                object slotsObj;
                var slots = root.TryGetValue("stripSlots", out slotsObj) ? slotsObj as Dictionary<string, object> : root;
                if (slots == null) return prefs;

                prefs.ShowTps = ReadBool(slots, "tps", prefs.ShowTps);
                prefs.ShowLatestTurn = ReadBool(slots, "turn", prefs.ShowLatestTurn);
                prefs.ShowSessionTotal = ReadBool(slots, "total", prefs.ShowSessionTotal);
                prefs.ShowCache = ReadBool(slots, "cache", prefs.ShowCache);
                prefs.ShowQuota5h = ReadBool(slots, "quota5h", prefs.ShowQuota5h);

                prefs.Theme = ReadNumber(root, "theme", 0, 2, 0);
                prefs.Accent = ReadNumber(root, "accent", 0, 2, 0);
                prefs.FontSize = ReadNumber(root, "fontSize", 0, 2, 1);
                prefs.Delay = ReadNumber(root, "delay", 100, 1000, 250);
                prefs.Warning = ReadNumber(root, "warning", 0, 30, 0);
                prefs.Hover = ReadBool(root, "hover", true);
                prefs.Animate = ReadBool(root, "animate", true);
                prefs.ShowDot = ReadBool(root, "showDot", true);
                object order;
                if (root.TryGetValue("order", out order) && order is string && ((string)order).Length == 4
                    && ((string)order).Contains("0") && ((string)order).Contains("1") && ((string)order).Contains("2") && ((string)order).Contains("3"))
                    prefs.Order = (string)order;
                if (!prefs.AnyEnabled())
                    return new StripSlotPreferences();
            }
            catch { }
            return prefs;
        }

        internal static bool Save(StripSlotPreferences prefs)
        {
            return SaveToPath(GetSettingsPath(), prefs);
        }

        internal static bool SaveToPath(string path, StripSlotPreferences prefs)
        {
            if (prefs == null || !prefs.AnyEnabled() || string.IsNullOrWhiteSpace(path))
                return false;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);

                string json = Json.Serialize(new {
                    version = 2, theme = prefs.Theme, accent = prefs.Accent, fontSize = prefs.FontSize,
                    delay = prefs.Delay, hover = prefs.Hover, animate = prefs.Animate, showDot = prefs.ShowDot, warning = prefs.Warning, order = prefs.Order,
                    stripSlots = new { tps = prefs.ShowTps, turn = prefs.ShowLatestTurn, total = prefs.ShowSessionTotal,
                        cache = prefs.ShowCache, quota5h = prefs.ShowQuota5h }
                });
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(temp, json, new UTF8Encoding(false));
                try
                {
                    if (File.Exists(path)) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static int ReadNumber(Dictionary<string, object> map, string key, int min, int max, int fallback)
        {
            object value;
            return map.TryGetValue(key, out value) && value is int && (int)value >= min && (int)value <= max ? (int)value : fallback;
        }

        private static bool ReadBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            object v;
            if (dict != null && dict.TryGetValue(key, out v) && v is bool)
                return (bool)v;
            return fallback;
        }
    }
}
