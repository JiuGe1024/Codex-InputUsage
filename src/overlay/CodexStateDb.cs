using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using System.Text;

namespace CodexInputUsage
{
    internal enum StateThreadKind { Main, SubagentSpawn, Guardian, OtherSubagent }

    internal sealed class StateThreadRecord
    {
        internal string Id;
        internal string RolloutPath;
        internal string Name;
        internal string Title;
        internal string FirstUserMessage;
        internal string Model;
        internal string ReasoningEffort;
        internal long TokensUsed;
        internal long RecencyAtMs, CreatedAtMs;
        internal string Source, ParentThreadId, AgentNickname, AgentRole, AgentPath;
        internal StateThreadKind Kind;
        internal int SubagentDepth, AgentOrdinal;
    }

    internal static class CodexStateDb
    {
        private const int SqliteOpenReadOnly = 0x00000001;
        private const int SqliteOk = 0;
        private const int SqliteRow = 100;
        private const int SqliteDone = 101;

        private const string ThreadColumns = "id, rollout_path, name, title, first_user_message, model, reasoning_effort, tokens_used, recency_at_ms";

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int sqlite3_open_v2(IntPtr filename, out IntPtr db, int flags, IntPtr vfs);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int sqlite3_close_v2(IntPtr db);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int sqlite3_prepare_v2(IntPtr db, IntPtr sql, int byteCount, out IntPtr stmt, IntPtr tail);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int sqlite3_bind_text(IntPtr stmt, int index, IntPtr value, int byteCount, IntPtr destructor);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int sqlite3_step(IntPtr stmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern int sqlite3_finalize(IntPtr stmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern long sqlite3_column_int64(IntPtr stmt, int col);

        internal static string ResolveDatabasePath()
        {
            return Path.Combine(CodexThemeSource.GetCodexHome(), "state_5.sqlite");
        }

        internal static StateThreadRecord TryReadThread(string threadId)
        {
            if (string.IsNullOrWhiteSpace(threadId)) return null;
            var rows = QueryRows(
                ResolveDatabasePath(),
                "SELECT " + ThreadColumns + " FROM threads WHERE id = ?1 LIMIT 1",
                new string[] { threadId });
            return rows.Count > 0 ? rows[0] : null;
        }

        internal static List<StateThreadRecord> TryReadRecentThreads(int limit)
        {
            string limitClause = limit > 0 ? " LIMIT " + limit : string.Empty;
            return QueryRows(
                ResolveDatabasePath(),
                "SELECT " + ThreadColumns + " FROM threads WHERE archived = 0 AND (source IS NULL OR source NOT LIKE '{\"subagent\"%') ORDER BY recency_at_ms DESC" + limitClause,
                null);
        }

        internal static List<StateThreadRecord> TryReadAllThreadsForUsage(int limit = 0, bool includeArchived = false)
        {
            string tail = " FROM threads" + (includeArchived ? "" : " WHERE archived = 0")
                + " ORDER BY recency_at_ms DESC" + (limit > 0 ? " LIMIT " + limit : "");
            string prefix = "SELECT " + ThreadColumns;
            string metadata = ", source, agent_nickname, agent_role, agent_path, COALESCE(created_at_ms, created_at * 1000)";
            string edge = ", (SELECT min(parent_thread_id) FROM thread_spawn_edges WHERE child_thread_id = threads.id)";
            string path = ResolveDatabasePath();
            return QueryRows(path, prefix + metadata + edge + tail, null, true)
                ?? QueryRows(path, prefix + metadata + ", NULL" + tail, null, true)
                ?? QueryRows(path, prefix + ", source, NULL, NULL, NULL, recency_at_ms, NULL" + tail, null, true);
        }

        internal static void ClassifyThread(StateThreadRecord row, JavaScriptSerializer json)
        {
            if (!string.IsNullOrEmpty(row.ParentThreadId)) row.Kind = StateThreadKind.SubagentSpawn;
            if (string.IsNullOrEmpty(row.Source) || !row.Source.TrimStart().StartsWith("{", StringComparison.Ordinal)) return;
            Dictionary<string, object> source;
            try { source = json.DeserializeObject(row.Source) as Dictionary<string, object>; }
            catch (ArgumentException) { return; }
            catch (InvalidOperationException) { return; }
            var subagent = RolloutSessionTracker.GetDict(source, "subagent");
            if (subagent == null) return;
            var spawn = RolloutSessionTracker.GetDict(subagent, "thread_spawn");
            if (spawn != null)
            {
                row.Kind = StateThreadKind.SubagentSpawn;
                row.ParentThreadId = row.ParentThreadId ?? RolloutSessionTracker.GetStr(spawn, "parent_thread_id");
                row.AgentNickname = row.AgentNickname ?? RolloutSessionTracker.GetStr(spawn, "agent_nickname");
                row.AgentRole = row.AgentRole ?? RolloutSessionTracker.GetStr(spawn, "agent_role");
                row.AgentPath = row.AgentPath ?? RolloutSessionTracker.GetStr(spawn, "agent_path");
                object depth;
                if (spawn.TryGetValue("depth", out depth) && depth is int) row.SubagentDepth = (int)depth;
            }
            else row.Kind = RolloutSessionTracker.GetStr(subagent, "other") == "guardian"
                ? StateThreadKind.Guardian : StateThreadKind.OtherSubagent;
        }

        internal static List<StateThreadRecord> TryReadSpawnedSubagents(string rootThreadId)
        {
            if (string.IsNullOrEmpty(rootThreadId)) return new List<StateThreadRecord>();
            var rows = TryReadAllThreadsForUsage(0, true);
            return rows == null ? null : FindSpawnedSubagents(rootThreadId, rows);
        }

        internal static List<StateThreadRecord> FindSpawnedSubagents(string rootThreadId, IEnumerable<StateThreadRecord> rows)
        {
            var children = rows.Where(r => r.Kind == StateThreadKind.SubagentSpawn && !string.IsNullOrEmpty(r.ParentThreadId))
                .ToLookup(r => r.ParentThreadId, StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { rootThreadId };
            var pending = new Queue<string>();
            var result = new List<StateThreadRecord>();
            pending.Enqueue(rootThreadId);
            while (pending.Count > 0)
                foreach (var row in children[pending.Dequeue()])
                    if (seen.Add(row.Id))
                    {
                        result.Add(row);
                        pending.Enqueue(row.Id);
                    }
            result = result.OrderBy(r => r.CreatedAtMs > 0 ? r.CreatedAtMs : r.RecencyAtMs)
                .ThenBy(r => r.Id, StringComparer.OrdinalIgnoreCase).ToList();
            for (int i = 0; i < result.Count; i++) result[i].AgentOrdinal = i + 1;
            return result;
        }

        internal static string FindRolloutFileByThreadId(string threadId)
        {
            if (string.IsNullOrWhiteSpace(threadId)) return null;
            StateThreadRecord rec = TryReadThread(threadId);
            if (rec != null && !string.IsNullOrWhiteSpace(rec.RolloutPath))
            {
                string clean = NormalizeWinPath(rec.RolloutPath);
                if (File.Exists(clean)) return clean;
            }

            string sessionsRoot = Path.Combine(CodexThemeSource.GetCodexHome(), "sessions");
            if (!Directory.Exists(sessionsRoot)) return null;
            try
            {
                string pattern = "*" + threadId + ".jsonl";
                string[] hits = Directory.GetFiles(sessionsRoot, pattern, SearchOption.AllDirectories);
                if (hits.Length > 0) return hits[hits.Length - 1];
            }
            catch { }
            return null;
        }

        internal static string NormalizeWinPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return path;
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
                return path.Substring(4);
            return path;
        }

        private static List<StateThreadRecord> QueryRows(string dbPath, string sql, string[] parameters, bool usage = false)
        {
            var result = new List<StateThreadRecord>();
            if (string.IsNullOrWhiteSpace(dbPath) || !File.Exists(dbPath)) return usage ? null : result;

            IntPtr db = IntPtr.Zero;
            IntPtr stmt = IntPtr.Zero;
            IntPtr dbPtr = IntPtr.Zero;
            IntPtr sqlPtr = IntPtr.Zero;
            var paramPtrs = new List<IntPtr>();

            try
            {
                dbPtr = AllocUtf8(dbPath);
                if (sqlite3_open_v2(dbPtr, out db, SqliteOpenReadOnly, IntPtr.Zero) != SqliteOk) return usage ? null : result;

                sqlPtr = AllocUtf8(sql);
                if (sqlite3_prepare_v2(db, sqlPtr, -1, out stmt, IntPtr.Zero) != SqliteOk) return usage ? null : result;

                if (parameters != null)
                {
                    for (int i = 0; i < parameters.Length; i++)
                    {
                        IntPtr p = AllocUtf8(parameters[i] ?? string.Empty);
                        paramPtrs.Add(p);
                        if (sqlite3_bind_text(stmt, i + 1, p, -1, IntPtr.Zero) != SqliteOk) return result;
                    }
                }

                var json = usage ? new JavaScriptSerializer() : null;
                int status;
                while ((status = sqlite3_step(stmt)) == SqliteRow)
                {
                    var row = new StateThreadRecord
                    {
                        Id = ReadUtf8(stmt, 0) ?? string.Empty,
                        RolloutPath = NormalizeWinPath(ReadUtf8(stmt, 1)),
                        Name = ReadUtf8(stmt, 2),
                        Title = ReadUtf8(stmt, 3),
                        FirstUserMessage = ReadUtf8(stmt, 4),
                        Model = ReadUtf8(stmt, 5),
                        ReasoningEffort = ReadUtf8(stmt, 6),
                        TokensUsed = sqlite3_column_int64(stmt, 7),
                        RecencyAtMs = sqlite3_column_int64(stmt, 8)
                    };
                    if (usage)
                    {
                        row.Source = ReadUtf8(stmt, 9);
                        row.AgentNickname = ReadUtf8(stmt, 10);
                        row.AgentRole = ReadUtf8(stmt, 11);
                        row.AgentPath = ReadUtf8(stmt, 12);
                        row.CreatedAtMs = sqlite3_column_int64(stmt, 13);
                        row.ParentThreadId = ReadUtf8(stmt, 14);
                        ClassifyThread(row, json);
                    }
                    result.Add(row);
                }
                if (usage && status != SqliteDone) return null;
            }
            catch { if (usage) return null; }
            finally
            {
                if (stmt != IntPtr.Zero) { try { sqlite3_finalize(stmt); } catch { } }
                if (db != IntPtr.Zero) { try { sqlite3_close_v2(db); } catch { } }
                if (dbPtr != IntPtr.Zero) Marshal.FreeHGlobal(dbPtr);
                if (sqlPtr != IntPtr.Zero) Marshal.FreeHGlobal(sqlPtr);
                for (int i = 0; i < paramPtrs.Count; i++) Marshal.FreeHGlobal(paramPtrs[i]);
            }

            return result;
        }

        private static IntPtr AllocUtf8(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            IntPtr ptr = Marshal.AllocHGlobal(bytes.Length + 1);
            Marshal.Copy(bytes, 0, ptr, bytes.Length);
            Marshal.WriteByte(ptr, bytes.Length, 0);
            return ptr;
        }

        private static string ReadUtf8(IntPtr stmt, int col)
        {
            IntPtr ptr = sqlite3_column_text(stmt, col);
            if (ptr == IntPtr.Zero) return null;
            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0) len++;
            if (len == 0) return string.Empty;
            byte[] buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }
    }
}
