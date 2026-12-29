using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyVersion("1.3.0.0")]

namespace CodexInputUsage
{
    internal static class CodexCompanionManager
    {
        private const string LegacyRunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string LegacyValueName = "CodexInputUsageOverlay";
        private static string GetConfigPath()
        {
            return Path.Combine(CodexThemeSource.GetCodexHome(), "config.toml");
        }

        private static string GetCompanionScriptPath()
        {
            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\scripts\codex-mcp-companion.mjs"));
        }

        private static void CleanupLegacyRunKey()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(LegacyRunKeyPath, true))
                {
                    if (key != null && key.GetValue(LegacyValueName) != null)
                        key.DeleteValue(LegacyValueName, false);
                }
            }
            catch { }
        }

        internal static bool IsEnabled()
        {
            try
            {
                string cfg = GetConfigPath();
                if (!File.Exists(cfg)) return false;
                string text = File.ReadAllText(cfg, Encoding.UTF8);
                return CodexCompanionConfig.IsEnabled(text);
            }
            catch { return false; }
        }

        internal static string EnableProblem()
        {
            return CodexCompanionConfig.EnableProblem(GetConfigPath(), GetCompanionScriptPath(),
                CodexCompanionConfig.FindNodeExecutable());
        }

        internal static bool SetEnabled(bool enable)
        {
            try
            {
                if (!CodexCompanionConfig.Update(GetConfigPath(), GetCompanionScriptPath(),
                    enable ? CodexCompanionConfig.FindNodeExecutable() : null, enable))
                    return false;
                CleanupLegacyRunKey();
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (DecoderFallbackException) { return false; }
        }
    }

    internal static class Program
    {
        private static readonly object DiagLock = new object();
        private static string _diagLogPath;
        private static string _diagCapturePath;

        [Flags]
        internal enum Diagnostics { None = 0, Log = 1, Capture = 2 }

        internal static Diagnostics GetDiagnostics(string[] args)
        {
            Diagnostics options = Diagnostics.None;
            if (args.Contains("--diag", StringComparer.OrdinalIgnoreCase)) options |= Diagnostics.Log;
            if (args.Contains("--diag-capture", StringComparer.OrdinalIgnoreCase)) options |= Diagnostics.Capture;
            return options;
        }

        private static string DiagnosticDirectory()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexInputUsage");
        }

        private static string RecordLaunch()
        {
            string dir = DiagnosticDirectory();
            string file = Path.Combine(dir, "launches.txt");
            string previous = Path.Combine(dir, "overlay.pid");
            try
            {
                Directory.CreateDirectory(dir);
                int oldPid;
                bool interrupted = File.Exists(previous) && int.TryParse(File.ReadAllText(previous), out oldPid);
                var lines = File.Exists(file) ? File.ReadAllLines(file).Take(3) : Enumerable.Empty<string>();
                var entry = DateTime.Now.ToString("MM-dd HH:mm:ss") + (interrupted ? "  上次未正常退出" : "  正常启动");
                File.WriteAllLines(file, new[] { entry }.Concat(lines), Encoding.UTF8);
                return entry;
            }
            catch (IOException) { return "启动记录不可用"; }
            catch (UnauthorizedAccessException) { return "启动记录不可用"; }
        }

        // Written only by the mutex owner. A dead PID means an unclean exit.
        private static void PublishOverlayState(string state)
        {
            try
            {
                string dir = DiagnosticDirectory();
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "overlay.pid"), state, Encoding.ASCII);
            }
            catch (IOException ex) { LogDiag("overlay state: " + ex.GetType().Name); }
            catch (UnauthorizedAccessException ex) { LogDiag("overlay state: " + ex.GetType().Name); }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            NativeWin32.SetProcessDpiAwarenessContext(new IntPtr(-4));

            if (args.Length >= 1 && args[0] == "--self-test")
            {
                RunSelfTest(args.Length >= 2 ? args[1] : null);
                return;
            }

            if (args.Length == 2 && args[0] == "--probe")
            {
                IntPtr hwnd = NativeWin32.FindAnyCodexWindow();
                if (hwnd == IntPtr.Zero)
                {
                    File.WriteAllText(args[1], "codex-window-not-found");
                    return;
                }
                var dock = ComposerDockTracker.MeasureOnce(hwnd);
                File.WriteAllText(args[1], dock.Detail ?? dock.Source.ToString());
                return;
            }

            bool exitWithCodex = args.Any(a => string.Equals(a, "--exit-with-codex", StringComparison.OrdinalIgnoreCase));

            bool owns;
            using (var single = new Mutex(true, @"Local\CodexInputUsage.OverlayPrototype", out owns))
            {
                if (!owns) return;

                InitDiagnostics(GetDiagnostics(args));
                ApiCost.Reload(ApiCost.PricePath);
                string launch = RecordLaunch();
                using (var process = Process.GetCurrentProcess())
                    PublishOverlayState(process.Id.ToString());
                if (_diagLogPath != null) LogStartup(exitWithCodex);
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                {
                    var ex = e.ExceptionObject as Exception;
                    if (ex != null)
                        WriteDiagnostic("crash.log", string.Format("thread={0} terminating={1} type={2}{3}{4}",
                            Thread.CurrentThread.Name ?? "unnamed", e.IsTerminating, ex.GetType().FullName,
                            Environment.NewLine, new StackTrace(ex, false)));
                };
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var app = new OverlayController(exitWithCodex, launch))
                {
                    Application.Run(app);
                }
                PublishOverlayState("stopped:" + Environment.GetEnvironmentVariable("INPUT_USAGE_HOST_PID"));
            }
        }

        private static void RunSelfTest(string explicitRolloutPath)
        {
            var sb = new StringBuilder();
            CodexThemeKind theme = CodexThemeSource.Detect();
            sb.AppendLine("theme=" + theme + " codexRunning=" + NativeWin32.HasRunningCodexProcess());

            // 1. Unit-verify multi-followed IPC pool + UIA disambiguation (strict no-guess)
            var matcher = new SessionMatcher();
            using (var mockIpc = new CodexIpcMonitor())
            {
                // Same Codex window follows 3 warm chats concurrently (exact real Codex behavior!)
                mockIpc.ApplyFollowingEventForTest("win-1", "local", "thread-a", true);
                mockIpc.ApplyFollowingEventForTest("win-1", "local", "thread-b", true);
                mockIpc.ApplyFollowingEventForTest("win-1", "local", "thread-c", true);
                var stPool = mockIpc.GetStatus();
                bool okPool = stPool.IsConnected && stPool.FollowedThreadIds.Length == 3;

                var cands = new List<StateThreadRecord>
                {
                    new StateThreadRecord { Id = "thread-a", Name = "测试样本共同标题阿尔法", Title = "测试样本阿尔法的第一个标题" },
                    new StateThreadRecord { Id = "thread-b", Name = "测试样本标题贝塔条目", Title = "测试样本贝塔的标题" },
                    new StateThreadRecord { Id = "thread-c", Name = "测试样本共同标题阿尔法", Title = "测试样本阿尔法的第三个标题" }
                };
                var corpus = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "thread-a", "这是虚构样本阿尔法甲组的独有正文内容，用于精确区分同名对话。" },
                    { "thread-b", "这是虚构样本贝塔的独立回复文本。" },
                    { "thread-c", "这是虚构样本阿尔法乙组完全不同的正文内容。" }
                };

                // Unique header match -> thread-b
                var mHeader = matcher.ResolveFromCandidatesForTest(cands, corpus, new string[] { "测试样本标题贝塔条目" }, new string[0]);
                bool okHeader = mHeader.ThreadId == "thread-b" && mHeader.Source == "IPC+标题";

                // Duplicate title -> breaks tie using visible body text -> thread-a
                var mBody = matcher.ResolveFromCandidatesForTest(cands, corpus,
                    new string[] { "测试样本共同标题阿尔法" },
                    new string[] { "这是虚构样本阿尔法甲组的独有正文内容" });
                bool okBody = mBody.ThreadId == "thread-a" && mBody.Source == "IPC+正文";

                // Multiple warm threads with NO matching header or body -> MUST refuse to guess (null)
                var mAmbig = matcher.ResolveFromCandidatesForTest(cands, corpus, new string[] { "无关按钮" }, new string[0]);
                bool okAmbig = mAmbig.ThreadId == null && mAmbig.Source == "待确认";

                // IPC disconnect without foreground evidence clears the existing binding.
                mockIpc.SimulateDisconnectForTest();
                var mDisc = matcher.Resolve(mockIpc.GetStatus(), new string[0], new string[0]);
                bool okDisc = mDisc.ThreadId == null && mDisc.Source == "IPC 断线";

                // Local matching (used when Codex 26.1117+ removes \\.\pipe\codex-ipc):
                // 1) truncated title prefix match, 2) body match beyond top-12, 3) single long unique snippet, 4) refuse ambiguous
                var mLocHdr = matcher.ResolveLocalFromCandidatesForTest(cands, corpus, new string[] { "测试样本标题贝塔…" }, new string[0]);
                bool okLocHdr = mLocHdr.ThreadId == "thread-b" && mLocHdr.Source == "本地+标题";

                var mLocSingle = matcher.ResolveLocalFromCandidatesForTest(cands, corpus, new string[0],
                    new string[] { "这是虚构样本阿尔法甲组的独有正文内容，用于精确区分同名对话。" });
                bool okLocSingle = mLocSingle.ThreadId == "thread-a" && mLocSingle.Source == "本地+正文";

                var mLocAmbig = matcher.ResolveLocalFromCandidatesForTest(cands, corpus, new string[] { "测试样本共同标题阿尔法" }, new string[0]);
                bool okLocAmbig = mLocAmbig.ThreadId == null && mLocAmbig.Source == "待确认";

                sb.AppendLine(string.Format("match_tests pool={0} header={1} bodyTieBreak={2} refuseAmbig={3} disconnectClear={4} localHdr={5} localSingle={6} localRefuseAmbig={7}",
                    okPool, okHeader, okBody, okAmbig, okDisc, okLocHdr, okLocSingle, okLocAmbig));
            }

            // 1b. Verify state_5.sqlite subagent filtering (Guardian review must never crowd out real threads)
            var realThreads = CodexStateDb.TryReadRecentThreads(0);
            int guardianCount = realThreads.Count(t => string.Equals(t.Name, "Guardian review", StringComparison.OrdinalIgnoreCase));
            int existingRolloutCount = realThreads.Count(t => !string.IsNullOrWhiteSpace(t.RolloutPath) && File.Exists(t.RolloutPath));
            sb.AppendLine(string.Format("db_real_threads total={0} guardianLeaked={1} withRollout={2}",
                realThreads.Count, guardianCount, existingRolloutCount));

            // 2. Test live Codex IPC pipe (1.2s window — optional on Codex 26.1117+)
            IpcRouteStatus liveIpc;
            using (var ipc = new CodexIpcMonitor())
            {
                ipc.Start();
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(1200);
                while (DateTime.UtcNow < deadline)
                {
                    var st = ipc.GetStatus();
                    if (st.IsConnected && st.FollowedThreadIds.Length > 0)
                    {
                        Thread.Sleep(250); // allow full initial replay burst to arrive
                        break;
                    }
                    Thread.Sleep(80);
                }
                liveIpc = ipc.GetStatus();
            }
            sb.AppendLine(string.Format("ipc connected={0} followedCount={1} followed=[{2}] err={3}",
                liveIpc.IsConnected,
                liveIpc.FollowedThreadIds.Length,
                string.Join(",", liveIpc.FollowedThreadIds.Select(id => MetricFormatter.ShortThreadId(id)).ToArray()),
                liveIpc.LastError ?? ""));

            // 3. Cross-check one followed thread or the first local thread with a rollout.
            string testThread = liveIpc.FollowedThreadIds.FirstOrDefault();
            if (testThread == null)
            {
                for (int i = 0; i < realThreads.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(realThreads[i].RolloutPath) && File.Exists(realThreads[i].RolloutPath))
                    {
                        testThread = realThreads[i].Id;
                        break;
                    }
                }
            }

            string targetRollout = explicitRolloutPath;
            string effectiveThread = string.IsNullOrWhiteSpace(explicitRolloutPath) ? testThread : null;
            if (string.IsNullOrWhiteSpace(targetRollout) && !string.IsNullOrWhiteSpace(testThread))
                targetRollout = CodexStateDb.FindRolloutFileByThreadId(testThread);

            var tracker = new RolloutSessionTracker();
            tracker.UpdateFromDisk(effectiveThread, liveIpc.IsConnected ? "IPC+标题" : "本地+标题", targetRollout);
            var snap = tracker.BuildSnapshot();
            sb.AppendLine(string.Format("motion streaming={0} pending={1} calls={2} completed={3} compactions={4}",
                snap.IsStreaming, snap.ToolRunning, snap.ToolStarts, snap.CompletedTurns, snap.Compactions));
            var quotaReader = new AccountQuotaReader();
            var liveQuota = quotaReader.GetLatestQuota(true);
            AccountQuotaReader.ApplyToSnapshot(snap, liveQuota);
            var metaRec = !string.IsNullOrWhiteSpace(testThread) ? CodexStateDb.TryReadThread(testThread) : null;
            if (metaRec != null)
            {
                snap.ModelName = metaRec.Model;
                snap.ReasoningEffort = metaRec.ReasoningEffort;
            }
            sb.AppendLine(string.Format("check_thread={0} model={1}({2}) rollout={3}",
                effectiveThread ?? "(explicit)", snap.ModelName ?? "-", snap.ReasoningEffort ?? "-", targetRollout ?? "(none)"));
            sb.AppendLine(string.Format("metrics hasUsage={0} latestTurn={1} turnCache={2} total={3} input={4} cached={5} output={6} cachePct={7} tps={8} avgTps={9} ttft={10} ctx={11}/{12} (cached={13} uncached={14} rem={15}) turns={16}",
                snap.HasUsage,
                snap.LatestTurn != null ? snap.LatestTurn.TotalTokens : 0,
                snap.LatestTurn != null ? MetricFormatter.FormatCacheTwoDecimals(snap.LatestTurn.CacheHitPct) : "--",
                snap.TotalTokens, snap.InputTokens, snap.CachedInputTokens, snap.OutputTokens,
                MetricFormatter.FormatCacheTwoDecimals(snap.SessionCacheHitPct),
                MetricFormatter.FormatTps(snap.DisplayTps, snap.TpsIsHeld),
                snap.SessionAvgTps.HasValue ? snap.SessionAvgTps.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "--",
                MetricFormatter.FormatSeconds(snap.LatestTtftMs),
                snap.ContextUsedTokens, snap.ContextWindowTokens,
                snap.ContextCachedTokens, snap.ContextUncachedInputTokens, snap.ContextRemainingTokens,
                snap.Turns.Count));
            sb.AppendLine(string.Format("quota timestampKnown={0} 5hUsed={1} ({2}) weekUsed={3} ({4}) src={5}",
                snap.QuotaObservedAtUtc.HasValue,
                snap.PrimaryUsedPct, MetricFormatter.FormatResetCountdown(snap.PrimaryResetsAt, false),
                snap.SecondaryUsedPct, MetricFormatter.FormatResetCountdown(snap.SecondaryResetsAt, true),
                liveQuota != null ? Path.GetFileName(liveQuota.SourcePath) : "(none)"));

            var variants = StripRenderModel.BuildVariants(snap);
            for (int i = 0; i < variants.Length; i++)
                sb.AppendLine("strip" + i + "=" + variants[i].Describe());

            // 4. Verify StripSlotPreferences persistence + guard + custom strip rendering
            string workDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\work"));
            Directory.CreateDirectory(workDir);
            string tmpSettings = Path.Combine(workDir, "selftest-settings.tmp.json");
            var testPrefs = new StripSlotPreferences { ShowTps = false, ShowLatestTurn = true, ShowSessionTotal = true, ShowCache = true, ShowQuota5h = true };
            bool savedOk = OverlaySettingsStore.SaveToPath(tmpSettings, testPrefs);
            var loadedPrefs = OverlaySettingsStore.LoadFromPath(tmpSettings);
            try { if (File.Exists(tmpSettings)) File.Delete(tmpSettings); } catch { }
            bool roundTripOk = savedOk && !loadedPrefs.ShowTps && loadedPrefs.ShowQuota5h && loadedPrefs.ShowCache;
            var onlyOne = new StripSlotPreferences { ShowTps = false, ShowLatestTurn = false, ShowSessionTotal = false, ShowCache = false, ShowQuota5h = true };
            bool guardOk = !onlyOne.Toggle("quota5h") && onlyOne.ShowQuota5h;
            var quota5hPrefs = new StripSlotPreferences { ShowQuota5h = true };
            var quota5hVars = StripRenderModel.BuildVariants(snap, quota5hPrefs);
            var quotaNow = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            const long quotaNowUnix = 1767225600;
            var quotaSample = new SessionMetricsSnapshot { PrimaryUsedPct = 14, PrimaryResetsAt = quotaNowUnix + 60 };
            bool quotaFuture = MetricFormatter.ResolveQuotaRemainingPct(14, quotaSample.PrimaryResetsAt, quotaNow) == 86
                && StripRenderModel.BuildVariants(quotaSample, quota5hPrefs, quotaNow)[0].QuotaPillText == "5h 86%";
            quotaSample.PrimaryResetsAt = quotaNowUnix;
            var resetPill = StripRenderModel.BuildVariants(quotaSample, quota5hPrefs, quotaNow)[0];
            bool quotaReset = MetricFormatter.ResolveQuotaRemainingPct(14, quotaNowUnix, quotaNow) == 100
                && MetricFormatter.ResolveQuotaRemainingPct(50, quotaNowUnix - 1, quotaNow) == 100
                && MetricFormatter.FormatResetCountdown(quotaSample.PrimaryResetsAt, false, quotaNow) == "已重置"
                && MetricFormatter.FormatResetCountdown(quotaSample.PrimaryResetsAt, true, quotaNow) == "已重置"
                && resetPill.QuotaPillText == "5h 100%" && resetPill.QuotaPillTier == MetricTier.Good;
            quotaSample.PrimaryUsedPct = null;
            var missingPill = StripRenderModel.BuildVariants(quotaSample, quota5hPrefs, quotaNow)[0];
            bool quotaMissing = !MetricFormatter.ResolveQuotaRemainingPct(null, quotaNowUnix, quotaNow).HasValue
                && missingPill.QuotaPillText == "5h --" && missingPill.QuotaPillTier == MetricTier.Muted;
            sb.AppendLine(string.Format("quota_reset_tests future={0} reset={1} missing={2} normalizedStrip={3}",
                quotaFuture, quotaReset, quotaMissing, resetPill.Describe()));
            var customVars = StripRenderModel.BuildVariants(snap, loadedPrefs);
            sb.AppendLine(string.Format("settings_test roundTrip={0} guardLastSlot={1} quota5hStrip=\"{2}\" noTpsStrip=\"{3}\"",
                roundTripOk, guardOk,
                quota5hVars.Length > 0 ? quota5hVars[0].Describe() : "",
                customVars.Length > 0 ? customVars[0].Describe() : ""));
            bool stripStyleOk = CheckStripStyle(sb);
            bool modelNameOk = CheckModelNames(sb);
            bool turnsSummaryOk = CheckTurnsSummary(sb);

            var testReader = new HistoryStatsReader();
            var readTimer = Stopwatch.StartNew();
            var history = testReader.Refresh();
            sb.AppendLine("history_full bytes=" + testReader.BytesRead + " ms=" + readTimer.ElapsedMilliseconds);
            readTimer.Restart();
            testReader.Refresh();
            sb.AppendLine("history_repeat bytes=" + testReader.BytesRead + " ms=" + readTimer.ElapsedMilliseconds);
            sb.AppendLine("db_account_usage available=" + (history != null));
            if (history == null) history = new UsageHistoryData(new List<StateThreadRecord>(), new Dictionary<string, UsageResponse[]>());
            DateTime historyNow = DateTime.Now;
            var hist = history.Build(UsagePeriod.Week, historyNow, default(DateTime), default(DateTime));
            bool usageStatsOk = UsageStatsChecks.Run(sb, workDir) & DetailPopoverForm.CheckInsights(workDir, sb);
            using (var bmp = DetailPopoverForm.RenderHistoryPreviewBitmap(snap, history, historyNow, ThemePalette.Light, page: 1))
                bmp.Save(Path.Combine(workDir, "preview-year.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderHistoryPreviewBitmap(snap, history, historyNow, ThemePalette.Dark, page: 1, span: 0))
                bmp.Save(Path.Combine(workDir, "preview-quarter.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderPreviewBitmap(snap, ThemePalette.Light, PopoverTab.Controls))
                bmp.Save(Path.Combine(workDir, "preview-controls.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderPreviewBitmap(snap, ThemePalette.Dark, PopoverTab.Controls))
                bmp.Save(Path.Combine(workDir, "preview-controls-dark.png"), ImageFormat.Png);
            var fees = history.Build(UsagePeriod.Week, historyNow, default(DateTime), default(DateTime), true);
            sb.AppendLine(string.Format("api_cost_week covered={0} tokens={1} estimate={2} saved={3}",
                fees.Total.Cost.Covered, fees.Total.Tokens, fees.Total.Cost.Label(fees.Total.Tokens), ApiCost.Usd(fees.Total.Cost.Saved)));
            using (var bmp = DetailPopoverForm.RenderHistoryPreviewBitmap(snap, history, historyNow, ThemePalette.Light, fees: true))
                bmp.Save(Path.Combine(workDir, "preview-fees.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderHistoryPreviewBitmap(snap, history, historyNow, ThemePalette.Dark, scroll: 245, fees: true))
                bmp.Save(Path.Combine(workDir, "preview-fees-ranked.png"), ImageFormat.Png);
            sb.AppendLine(string.Format("usage real weekTok={0} threads={1} detailedThreads={2} calls={3} fallbackTokens={4} models={5} allTok={6} allThreads={7}",
                hist.Total.Tokens, hist.Total.Sessions, hist.Total.DetailedThreads, hist.Total.Calls, hist.Total.UnbrokenTokens,
                hist.Models.Length, hist.AllTimeTokens, hist.AllTimeThreads));

            if (snap.ContextChannels != null && snap.ContextChannels.Count > 0)
            {
                long chSum = 0;
                var chParts = new List<string>();
                for (int i = 0; i < snap.ContextChannels.Count; i++)
                {
                    chSum += snap.ContextChannels[i].Tokens;
                    chParts.Add(snap.ContextChannels[i].Label + "=" + snap.ContextChannels[i].Tokens);
                }
                sb.AppendLine("ctx_channels sum=" + chSum + " (official=" + snap.ContextUsedTokens + ") | " + string.Join(", ", chParts.ToArray()));
            }

            using (var bmp = StripForm.RenderPreviewBitmap(variants[0], ThemePalette.Light, false, true))
            {
                bmp.Save(Path.Combine(workDir, "preview-strip-light.png"), ImageFormat.Png);
                sb.AppendLine("strip0_px=" + bmp.Width + "x" + bmp.Height);
            }
            using (var bmp = StripForm.RenderPreviewBitmap(variants[1], ThemePalette.Light, false, true))
            {
                bmp.Save(Path.Combine(workDir, "preview-strip-compact-light.png"), ImageFormat.Png);
                sb.AppendLine("strip1_px=" + bmp.Width + "x" + bmp.Height);
            }
            if (quota5hVars.Length > 0)
            {
                using (var bmp = StripForm.RenderPreviewBitmap(quota5hVars[0], ThemePalette.Light, false, true))
                {
                    bmp.Save(Path.Combine(workDir, "preview-strip-quota5h-light.png"), ImageFormat.Png);
                    sb.AppendLine("strip_quota5h_px=" + bmp.Width + "x" + bmp.Height);
                }
            }
            using (var bmp = StripForm.RenderPreviewBitmap(variants[0], ThemePalette.Dark, false, true))
                bmp.Save(Path.Combine(workDir, "preview-strip-dark.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderPreviewBitmap(snap, ThemePalette.Light, history: history))
                bmp.Save(Path.Combine(workDir, "preview-detail-light.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderPreviewBitmap(snap, ThemePalette.Dark, history: history))
                bmp.Save(Path.Combine(workDir, "preview-detail-dark.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderPreviewBitmap(snap, ThemePalette.Light, PopoverTab.Turns))
                bmp.Save(Path.Combine(workDir, "preview-detail-turns-light.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderPreviewBitmap(snap, ThemePalette.Dark, PopoverTab.Turns))
                bmp.Save(Path.Combine(workDir, "preview-detail-turns-dark.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderHistoryPreviewBitmap(snap, history, historyNow, ThemePalette.Light))
                bmp.Save(Path.Combine(workDir, "preview-detail-history-light.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderHistoryPreviewBitmap(snap, history, historyNow, ThemePalette.Dark))
                bmp.Save(Path.Combine(workDir, "preview-detail-history-dark.png"), ImageFormat.Png);

            using (var bmp = DetailPopoverForm.RenderHistoryPreviewBitmap(snap, history, historyNow, ThemePalette.Light, 1f, UsagePeriod.Day))
                bmp.Save(Path.Combine(workDir, "preview-detail-usage-1d-light.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderHistoryPreviewBitmap(snap, history, historyNow, ThemePalette.Light, 1f, UsagePeriod.Custom))
                bmp.Save(Path.Combine(workDir, "preview-detail-usage-custom-light.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderHistoryPreviewBitmap(snap, history, historyNow, ThemePalette.Light, 1f, UsagePeriod.Week, 185))
                bmp.Save(Path.Combine(workDir, "preview-detail-usage-ranked-light.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderPreviewBitmap(snap, ThemePalette.Light, PopoverTab.Turns, 1f, true))
                bmp.Save(Path.Combine(workDir, "preview-detail-turns-summary-light.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderPreviewBitmap(snap, ThemePalette.Dark, PopoverTab.Turns, 1f, true))
                bmp.Save(Path.Combine(workDir, "preview-detail-turns-summary-dark.png"), ImageFormat.Png);
            var mixed = new SessionMetricsSnapshot { ModelName = "gpt-6.2-sol", Turns = snap.Turns.Select((turn, index) =>
                new TurnSummary
                {
                    Index = turn.Index, Model = index % 4 == 0 ? "gpt-6-astra" : null,
                    InputTokens = turn.InputTokens, CachedInputTokens = turn.CachedInputTokens,
                    OutputTokens = turn.OutputTokens, ReasoningOutputTokens = turn.ReasoningOutputTokens,
                    TotalTokens = turn.TotalTokens, ModelActiveMs = turn.ModelActiveMs, ContextInputTokens = turn.ContextInputTokens,
                    Tps = turn.Tps, TtftMs = turn.TtftMs, CacheHitPct = turn.CacheHitPct
                }).ToList() };
            using (var bmp = DetailPopoverForm.RenderPreviewBitmap(mixed, ThemePalette.Light, PopoverTab.Turns, 1f, true))
                bmp.Save(Path.Combine(workDir, "preview-detail-turns-summary-mixed.png"), ImageFormat.Png);

            var usageHover = new Point(429, 352);
            using (var bmp = DetailPopoverForm.RenderHistoryPreviewBitmap(snap, history, historyNow, ThemePalette.Dark, mouse: usageHover, fees: true))
                bmp.Save(Path.Combine(workDir, "preview-fees-hover.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderHistoryPreviewBitmap(snap, history, historyNow, ThemePalette.Light, mouse: usageHover))
                bmp.Save(Path.Combine(workDir, "preview-detail-usage-hover-light.png"), ImageFormat.Png);
            using (var bmp = DetailPopoverForm.RenderHistoryPreviewBitmap(snap, history, historyNow, ThemePalette.Dark, 1.5f, mouse: usageHover))
                bmp.Save(Path.Combine(workDir, "preview-detail-usage-hover-dark-150.png"), ImageFormat.Png);

            const float dpi150 = 1.5f;
            using (var bmp = StripForm.RenderPreviewBitmap(variants[0], ThemePalette.Light, false, true, dpi150))
                SaveDpiPreview(bmp, "strip", workDir, sb);
            using (var bmp = DetailPopoverForm.RenderPreviewBitmap(snap, ThemePalette.Light, PopoverTab.Session, dpi150, history: history))
                SaveDpiPreview(bmp, "session", workDir, sb);
            using (var bmp = DetailPopoverForm.RenderPreviewBitmap(snap, ThemePalette.Light, PopoverTab.Turns, dpi150))
                SaveDpiPreview(bmp, "turns", workDir, sb);
            using (var bmp = DetailPopoverForm.RenderPreviewBitmap(snap, ThemePalette.Light, PopoverTab.Turns, dpi150, true))
                SaveDpiPreview(bmp, "turns-summary", workDir, sb);
            using (var bmp = DetailPopoverForm.RenderHistoryPreviewBitmap(snap, history, historyNow, ThemePalette.Light, dpi150))
                SaveDpiPreview(bmp, "history", workDir, sb);

            bool dpiHit = true, dpiBounds = true;
            foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
            {
                var workArea = new Rectangle(-1920, 0, 1920, 1040);
                var bottomAnchor = new Rectangle(-1880, 980, 300, 40);
                var topAnchor = new Rectangle(-410, 10, 300, 40);
                var bottomPopup = DetailPopoverForm.CalculateBounds(bottomAnchor, workArea, scale);
                var topPopup = DetailPopoverForm.CalculateBounds(topAnchor, workArea, scale);
                dpiBounds &= workArea.Contains(bottomPopup) && workArea.Contains(topPopup)
                    && bottomPopup.Bottom <= bottomAnchor.Top && topPopup.Top >= topAnchor.Bottom
                    && bottomPopup.Width == OverlayDpi.Pixels(540, scale);
                var logical = new Rectangle(120, 80, 40, 24);
                dpiHit &= logical.Contains(OverlayDpi.ToLogical(new Point(
                    OverlayDpi.Pixels(140, scale), OverlayDpi.Pixels(92, scale)), scale))
                    && !logical.Contains(OverlayDpi.ToLogical(new Point(
                    OverlayDpi.Pixels(160, scale), OverlayDpi.Pixels(92, scale)), scale));
            }
            sb.AppendLine(string.Format("dpi_tests logicalHit={0} workArea={1}", dpiHit, dpiBounds));
            bool dockPerfOk = StripForm.CheckHover(sb, workDir) & CheckDockPerformance(sb) & CheckSurfaceMatching(sb) & CheckToolbarGeometry(sb);
            bool privacyOk = PrivacySecurityChecks.Run(sb, workDir);
            bool accuracyOk = MetricsAccuracyChecks.Run(sb, workDir);
            bool agentUsageOk = AgentUsageChecks.Run(sb, workDir);
            File.WriteAllText(Path.Combine(workDir, "selftest-report.txt"), sb.ToString(), Encoding.UTF8);
            if (!quotaFuture || !quotaReset || !quotaMissing || !dpiHit || !dpiBounds || !stripStyleOk || !modelNameOk || !turnsSummaryOk || !usageStatsOk || !dockPerfOk || !privacyOk || !accuracyOk || !agentUsageOk) Environment.ExitCode = 1;
        }

        private static bool CheckSurfaceMatching(StringBuilder report)
        {
            var button = System.Windows.Automation.ControlType.Button;
            bool modes = ComposerDockTracker.IsCodexModeButton(button, "切换模式，当前模式：工作") == false
                && ComposerDockTracker.IsCodexModeButton(button, "Switch mode, current mode: Work") == false
                && ComposerDockTracker.IsCodexModeButton(button, "切换模式，当前模式：Codex") == true
                && ComposerDockTracker.IsCodexModeButton(button, "Switch mode, current mode: Codex") == true
                && ComposerDockTracker.IsCodexModeButton(button, "工作") == null
                && ComposerDockTracker.IsCodexModeButton(System.Windows.Automation.ControlType.Text, "切换模式，当前模式：工作") == null;
            bool labels = ComposerDockTracker.IsDotControl(button, "更多 dot 操作")
                && ComposerDockTracker.IsDotControl(System.Windows.Automation.ControlType.ToolBar, "Dot controls")
                && ComposerDockTracker.IsDotControl(button, "打开活动")
                && !ComposerDockTracker.IsDotControl(button, "Dot")
                && !ComposerDockTracker.IsDotControl(System.Windows.Automation.ControlType.Text, "打开活动");
            var raw = new ComposerDockSnapshot { WindowHandle = new IntPtr(1) };
            var dot = raw.WithFingerprints(new string[0], new string[0], 1, true);
            var chat = raw.WithFingerprints(new string[0], new string[0], 1, false);
            bool surface = ComposerDockTracker.NeedsComposerRefresh(dot, new string[0], false)
                && raw.KeepFingerprints(dot).IsExcludedSurface == true && raw.KeepFingerprints(chat).IsExcludedSurface == false
                && new ComposerDockSnapshot { WindowHandle = new IntPtr(2) }.KeepFingerprints(dot).IsExcludedSurface == null;
            bool changed;
            var ipc = new IpcRouteStatus { IsConnected = true };
            using (var ready = new AutoResetEvent(false))
            {
                var worker = new SessionMatchWorker(() => ready.Set());
                bool gated = worker.Poll(ipc, raw, out changed) == null && !changed
                    && worker.Poll(ipc, dot, out changed) == null && !changed;
                bool pending = worker.Poll(ipc, chat, out changed) == null && changed && ready.WaitOne(3000);
                // A completed request may still be waiting in the UI queue when Dot opens.
                bool stale = worker.Poll(ipc, dot, out changed) == null
                    && worker.Poll(ipc, chat, out changed) == null && ready.WaitOne(3000);
                var result = worker.Poll(ipc, chat, out changed);
                bool restored = result != null && result.Detail == "ipc-no-followed-threads";
                worker.Reset(true);
                report.AppendLine(string.Format("surface_tests modes={6} labels={0} surface={1} gated={2} async={3} stale={4} restored={5}",
                    labels, surface, gated, pending, stale, restored, modes));
                return modes && labels && surface && gated && pending && stale && restored;
            }
        }

        private static bool CheckToolbarGeometry(StringBuilder report)
        {
            var dock = new ComposerDockSnapshot
            {
                WindowHandle = new IntPtr(1), WindowRect = new Rectangle(438, 58, 1315, 888),
                Source = DockSourceKind.UiaContext, ComposerRect = new Rectangle(879, 832, 736, 98),
                ReferenceRect = new Rectangle(1399, 900, 17, 16), RowRect = new Rectangle(1419, 894, 116, 28)
            };
            bool stable = dock.RowCenterY == 908 && ComposerDockTracker.InToolbar(dock.ReferenceRect, dock.ComposerRect, 1f);
            foreach (int height in new[] { 98, 138, 198 })
            {
                var rect = new Rectangle(879, 930 - height, 736, height);
                var missing = new ComposerDockSnapshot { Source = DockSourceKind.UiaComposer, ComposerRect = rect, ReferenceRect = rect };
                stable &= missing.RowCenterY == 908 && !missing.HasToolbarAnchor
                    && !ComposerDockTracker.InToolbar(new Rectangle(920, rect.Top + 4, 32, 32), rect, 1f);
            }
            ComposerDockSnapshot pending = null;
            var moved = dock.ForLiveWindow(new Rectangle(100, 33, 1315, 888));
            bool drag = !ComposerDockTracker.NeedsConfirmation(dock, moved, ref pending);
            var jump = dock.WithFingerprints(new string[0], new string[0], 0, false);
            jump.ReferenceRect.Offset(-160, 0);
            jump.RowRect.Offset(-160, 0);
            bool filter = ComposerDockTracker.NeedsConfirmation(dock, jump, ref pending)
                && !ComposerDockTracker.NeedsConfirmation(dock, dock, ref pending)
                && ComposerDockTracker.NeedsConfirmation(dock, jump, ref pending)
                && !ComposerDockTracker.NeedsConfirmation(dock, jump, ref pending);
            jump.WindowRect.Width -= 200;
            bool resize = ComposerDockTracker.NeedsConfirmation(dock, jump, ref pending)
                && !ComposerDockTracker.NeedsConfirmation(dock, jump, ref pending);
            report.AppendLine(string.Format("toolbar_tests multiline={0} drag={1} jump={2} resize={3}", stable, drag, filter, resize));
            var chat = dock.WithFingerprints(new[] { "A" }, new string[0], 0, false);
            var stale = new ComposerDockSnapshot { ComposerRect = new Rectangle(0, 800, 750, 140), Source = DockSourceKind.UiaComposer };
            var upper = dock.WithFingerprints(new string[0], new string[0], 0, false);
            upper.ComposerRect.Offset(0, -300);
            var modelOnly = dock.WithFingerprints(new string[0], new string[0], 0, false);
            modelOnly.Source = DockSourceKind.UiaModel;
            bool switches = ComposerDockTracker.PreferComposer(modelOnly, dock)
                && !ComposerDockTracker.PreferComposer(dock, modelOnly)
                && ComposerDockTracker.NeedsComposerRefresh(chat, new[] { "B" }, false)
                && ComposerDockTracker.NeedsComposerRefresh(chat.WithFingerprints(new[] { "B" }, new string[0], 0, false), new[] { "A" }, false)
                && !ComposerDockTracker.NeedsComposerRefresh(chat, new[] { "A" }, false)
                && !ComposerDockTracker.NeedsComposerRefresh(chat, new[] { "B" }, true)
                && ComposerDockTracker.PreferComposer(stale, dock) && !ComposerDockTracker.PreferComposer(dock, stale)
                && ComposerDockTracker.PreferComposer(upper, dock) && !ComposerDockTracker.PreferComposer(dock, upper);
            report.AppendLine("same_window_switch_tests refresh_and_selection=" + switches);
            return stable && drag && filter && resize && switches;
        }

        private static bool CheckDockPerformance(StringBuilder report)
        {
            var anchor = new ComposerDockSnapshot
            {
                WindowHandle = new IntPtr(1),
                Source = DockSourceKind.UiaContext,
                WindowRect = new Rectangle(50, 100, 1200, 800),
                ReferenceRect = new Rectangle(900, 820, 30, 30),
                RowRect = new Rectangle(940, 820, 70, 30),
                ComposerRect = new Rectangle(400, 740, 650, 120),
                LeftBarrierX = 470,
                HeaderTexts = new[] { "原会话标题" },
                BodyTexts = new[] { "原会话正文" }
            };
            var degraded = new ComposerDockSnapshot
            {
                WindowHandle = anchor.WindowHandle, WindowRect = anchor.WindowRect, Source = DockSourceKind.UiaComposer
            };

            long? started = null;
            bool holdsTransient = ComposerDockTracker.HoldPreviousAnchor(anchor, degraded, 5000, ref started);
            degraded.Source = DockSourceKind.None;
            holdsTransient &= ComposerDockTracker.HoldPreviousAnchor(anchor, degraded, 5349, ref started);
            bool expires = !ComposerDockTracker.HoldPreviousAnchor(anchor, degraded, 5350, ref started);
            bool resets = !ComposerDockTracker.HoldPreviousAnchor(anchor, anchor, 5360, ref started) && !started.HasValue;
            resets &= ComposerDockTracker.HoldPreviousAnchor(anchor, degraded, 6000, ref started);

            var resized = new Rectangle(50, 100, 1000, 800);
            degraded.WindowRect = resized;
            bool bypasses = !ComposerDockTracker.HoldPreviousAnchor(anchor, degraded, 6010, ref started);
            degraded.WindowRect = anchor.WindowRect;
            degraded.WindowHandle = new IntPtr(2);
            bypasses &= !ComposerDockTracker.HoldPreviousAnchor(anchor, degraded, 6020, ref started);
            degraded.WindowHandle = anchor.WindowHandle;
            degraded.DpiScale = 1.5f;
            bypasses &= !ComposerDockTracker.HoldPreviousAnchor(anchor, degraded, 6030, ref started);

            bool waitsForResize = anchor.ForLiveWindow(resized) == null;
            var moved = anchor.ForLiveWindow(new Rectangle(80, 80, 1200, 800));
            bool translates = moved.ReferenceRect.Location == new Point(930, 800)
                && moved.ComposerRect.Location == new Point(430, 720)
                && moved.RowRect.Location == new Point(970, 800) && moved.LeftBarrierX == 500;

            var sameWindowGeometry = new ComposerDockSnapshot { WindowHandle = anchor.WindowHandle, ReferenceRect = moved.ReferenceRect };
            var merged = sameWindowGeometry.KeepFingerprints(anchor);
            bool keepsFingerprints = merged.HeaderTexts == anchor.HeaderTexts && merged.BodyTexts == anchor.BodyTexts
                && merged.ReferenceRect == moved.ReferenceRect && sameWindowGeometry.HeaderTexts.Length == 0;
            var otherWindow = new ComposerDockSnapshot { WindowHandle = new IntPtr(2) };
            var switched = otherWindow.KeepFingerprints(merged);
            bool clearsFingerprints = switched.HeaderTexts.Length == 0 && switched.BodyTexts.Length == 0;

            report.AppendLine(string.Format("dock_perf_tests holdsTransient={0} expires={1} resets={2} bypasses={3} waitsForResize={4} translates={5} keepsFingerprints={6} clearsFingerprints={7}",
                holdsTransient, expires, resets, bypasses, waitsForResize, translates, keepsFingerprints, clearsFingerprints));
            return holdsTransient && expires && resets && bypasses && waitsForResize && translates && keepsFingerprints && clearsFingerprints;
        }

        private static bool CheckModelNames(StringBuilder report)
        {
            var names = new[] { "gpt-6.2-sol", "gpt-6.1-sol", "gpt-6-astra", "GPT-6-Astra", "gpt-6-astra-mini",
                "gpt-5.4", "gpt-5.3-codex", "o3-mini", "其他模型", "未知模型", null, "   ", "GPT-", "6.2-sol" };
            var expected = new[] { "6.2sol", "6.1sol", "6Astra", "6Astra", "6Astra-mini",
                "5.4", "5.3codex", "o3-mini", "其他模型", "未知模型", "", "", "GPT-", "6.2-sol" };
            bool normalized = names.Select(MetricFormatter.FormatModelName).SequenceEqual(expected);
            bool badge = MetricFormatter.FormatModelBadge("gpt-6.2-sol", "medium") == "6.2sol · 中"
                && MetricFormatter.FormatModelBadge("gpt-6-astra", "high") == "6Astra · 高";
            report.AppendLine(string.Format("model_name_tests normalized={0} badge={1}", normalized, badge));
            return normalized && badge;
        }

        private static bool CheckTurnsSummary(StringBuilder report)
        {
            var snapshot = new SessionMetricsSnapshot { ModelName = "gpt-6.2-sol" };
            snapshot.Turns.Add(new TurnSummary { InputTokens = 100, CachedInputTokens = 90, OutputTokens = 30,
                ReasoningOutputTokens = 10, TotalTokens = 130, ModelActiveMs = 250, TtftMs = 2000 });
            snapshot.Turns.Add(new TurnSummary { Model = "6.2sol", InputTokens = 300, CachedInputTokens = 240,
                OutputTokens = 80, ReasoningOutputTokens = 50, TotalTokens = 380, ModelActiveMs = 750, TtftMs = 4000 });
            snapshot.Turns.Add(new TurnSummary { InputTokens = 10, OutputTokens = 10,
                TotalTokens = 20, ModelActiveMs = 199, TtftMs = -1 });
            var single = SessionAnalytics.BuildSessionModelSummaries(snapshot);
            var sol = single.Single();
            bool totals = sol.Calls == 3 && sol.TotalTokens == 530 && sol.CallSharePct == 100
                && sol.UncachedInputTokens == 80 && sol.CachedInputTokens == 330 && sol.ReasoningTokens == 60 && sol.ReplyOutputTokens == 60;
            bool metrics = sol.AvgTps == 110 && sol.AvgTtftMs == 3000 && Math.Abs(sol.CacheHitPct.Value - 33000.0 / 410) < 1e-9;
            snapshot.Turns.Add(new TurnSummary { Model = "gpt-6-astra", TotalTokens = 30, OutputTokens = 30, ModelActiveMs = 499 });
            var multiple = SessionAnalytics.BuildSessionModelSummaries(snapshot);
            bool groups = multiple.Select(model => model.Name).SequenceEqual(new[] { "6.2sol", "6Astra" })
                && multiple[0].CallSharePct == 75 && multiple[1].Calls == 1
                && multiple[1].AvgTps == null && multiple[1].AvgTtftMs == null && multiple[1].CacheHitPct == null
                && SessionAnalytics.ModelName(new TurnSummary(), new SessionMetricsSnapshot()) == "未知模型";
            bool trend = true;
            foreach (int n in new[] { 0, 1, 2, 5, 12 })
            {
                var data = Enumerable.Range(0, n).Select(i => new TrendSample(2 * i + 1, 20 + i * 3, null)).ToArray();
                var fit = SessionAnalytics.ComputeTrendFit(data, double.MaxValue);
                trend &= fit.Length == (n < 2 ? n : 41) && fit.All(p =>
                    !double.IsNaN(p.X) && !double.IsInfinity(p.X) && p.Low >= 0 && p.Low <= p.Value
                    && p.Value <= p.High && p.High < double.MaxValue);
                if (n == 1) trend &= fit[0].Value == 20;
                if (n > 1) trend &= fit.Last().Value > fit.First().Value;
            }
            var noisy = new[] { 10, 79, 2, 95, 99, 103, 100, 97, 95, 93, 90, 88 };
            bool cache = new[] { 5, 12 }.All(n =>
            {
                var fit = SessionAnalytics.ComputeTrendFit(noisy.Take(n).Select((value, i) => new TrendSample(i, value, null)), 100);
                return fit.All(p => p.Low >= 0 && p.Low <= p.Value && p.Value <= p.High && p.High <= 100)
                    && fit.Any(p => p.High > p.Low);
            });
            for (int i = 0; i < snapshot.Turns.Count; i++) snapshot.Turns[i].Index = i + 1;
            bool interaction = new[] { 1f, 1.25f, 1.5f, 2f }.All(scale => DetailPopoverForm.CheckTurnsInteraction(snapshot, scale));
            report.AppendLine(string.Format("turns_summary_tests totals={0} metrics={1} groups={2} trend={3} cache={4} interaction={5}",
                totals, metrics, groups, trend, cache, interaction));
            return totals && metrics && groups && trend && cache && interaction;
        }

        private static bool CheckStripStyle(StringBuilder report)
        {
            var sample = new SessionMetricsSnapshot
            {
                HasUsage = true,
                DisplayTps = 40,
                LatestTurn = new TurnSummary { TotalTokens = 407632, CacheHitPct = 99.83 },
                TotalTokens = 39287962,
                SessionCacheHitPct = 96.66,
                PrimaryUsedPct = 60
            };
            var variants = StripRenderModel.BuildVariants(sample);
            bool layout = variants.Length == 4
                && variants[0].Describe() == "\u26A1 40 tok/s | [407.6K / 39.3M] | [100% / 97%]"
                && variants[1].Describe() == "\u26A1 40/s | [407.6K/39.3M] | [100%/97%]"
                && variants[2].Describe() == "[407.6K/39.3M] | [100%/97%]"
                && variants[3].Describe() == "[39.3M] | [97%]"
                && StripRenderModel.BuildVariants(sample, new StripSlotPreferences { ShowQuota5h = true })[0].Describe()
                    == variants[0].Describe() + " | [5h 40%]";
            var turnOnly = new StripSlotPreferences { ShowTps = false, ShowSessionTotal = false, ShowCache = false };
            var speedOnly = new StripSlotPreferences { ShowLatestTurn = false, ShowSessionTotal = false, ShowCache = false };
            bool slots = StripRenderModel.BuildVariants(sample, turnOnly)[0].Describe() == "[407.6K]"
                && StripRenderModel.BuildVariants(sample, speedOnly).All(model => model.TpsText != null && !model.Describe().Contains("|"));

            var speeds = new double?[] { 60, 35, 20, 19.9, null };
            var tiers = new[] { MetricTier.Good, MetricTier.Info, MetricTier.Warn, MetricTier.Danger, MetricTier.Muted };
            bool speedTiers = true;
            for (int i = 0; i < speeds.Length; i++)
            {
                sample.DisplayTps = speeds[i];
                speedTiers &= StripRenderModel.BuildVariants(sample)[0].TpsTier == tiers[i];
            }
            sample.DisplayTps = 59.9;
            var below = StripRenderModel.BuildVariants(sample)[0];
            sample.DisplayTps = 60;
            var above = StripRenderModel.BuildVariants(sample)[0];
            bool repaint = below.Describe() == above.Describe() && below.RenderKey() != above.RenderKey();
            report.AppendLine(string.Format("strip_style_tests layout={0} slots={1} speedTiers={2} repaint={3}", layout, slots, speedTiers, repaint));
            return layout && slots && speedTiers && repaint;
        }

        private static void SaveDpiPreview(Bitmap bitmap, string name, string workDir, StringBuilder report)
        {
            bitmap.Save(Path.Combine(workDir, "preview-dpi150-" + name + ".png"), ImageFormat.Png);
            report.AppendLine("dpi150_" + name + "_px=" + bitmap.Width + "x" + bitmap.Height);
        }

        private static void InitDiagnostics(Diagnostics options)
        {
            if (options == Diagnostics.None) return;
            if ((options & Diagnostics.Log) != 0) _diagLogPath = "overlay-diag.log";
            if ((options & Diagnostics.Capture) != 0)
                _diagCapturePath = Path.Combine(DiagnosticDirectory(), "overlay-diag-capture.png");
        }

        internal static void LogDiag(string msg)
        {
            if (_diagLogPath != null) WriteDiagnostic(_diagLogPath, msg);
        }

        private static void WriteDiagnostic(string name, string msg)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + msg + Environment.NewLine;
            lock (DiagLock)
            {
                try
                {
                    string dir = DiagnosticDirectory();
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, name), line, new UTF8Encoding(false));
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        internal static void CaptureRegionOnce(Rectangle area)
        {
            if (string.IsNullOrEmpty(_diagCapturePath)) return;
            try
            {
                var screen = Screen.FromPoint(area.Location).Bounds;
                var crop = Rectangle.Intersect(screen, Rectangle.Inflate(area, 40, 28));
                if (crop.Width <= 0 || crop.Height <= 0) return;
                Directory.CreateDirectory(DiagnosticDirectory());
                using (var bmp = new Bitmap(crop.Width, crop.Height, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                        g.CopyFromScreen(crop.Location, Point.Empty, crop.Size, CopyPixelOperation.SourceCopy);
                    bmp.Save(_diagCapturePath, ImageFormat.Png);
                }
                LogDiag("captured docked strip region crop=" + crop);
            }
            catch (Exception ex)
            {
                LogDiag("capture failed: " + ex.GetType().Name);
            }
        }

        private static void LogStartup(bool exitWithCodex)
        {
            uint dpi = 0;
            try { dpi = NativeWin32.GetDpiForSystem(); } catch { }
            string screens = string.Join("; ", Screen.AllScreens.Select(s =>
                string.Format("{0}(Bounds={1} Work={2})", s.DeviceName, s.Bounds, s.WorkingArea)).ToArray());
            LogDiag(string.Format("startup pid={0} desktop={1} dpi={2} theme={3} codexCompanion={4} exitWithCodex={5} screens=[{6}]",
                Process.GetCurrentProcess().Id, NativeWin32.GetDesktopName(), dpi,
                CodexThemeSource.Current, CodexCompanionManager.IsEnabled(), exitWithCodex, screens));
        }

        private static Icon CreateTrayIcon()
        {
            using (var bmp = new Bitmap(16, 16, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (var bg = new SolidBrush(Color.FromArgb(255, 37, 99, 235)))
                        g.FillEllipse(bg, 1, 1, 14, 14);
                    using (var fg = new SolidBrush(Color.White))
                    {
                        var bolt = new PointF[]
                        {
                            new PointF(9.2f, 2.8f),
                            new PointF(4.8f, 8.6f),
                            new PointF(7.8f, 8.6f),
                            new PointF(6.8f, 13.2f),
                            new PointF(11.2f, 7.4f),
                            new PointF(8.2f, 7.4f)
                        };
                        g.FillPolygon(fg, bolt);
                    }
                }
                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }

        private sealed class OverlayController : ApplicationContext
        {
            private const int ActivePollMs = 250;
            private const int StandbyPollMs = 1500;

            private readonly SynchronizationContext _uiContext;
            private readonly HostWindowEvents _hostEvents = new HostWindowEvents();
            private readonly CodexIpcMonitor _ipc = new CodexIpcMonitor();
            private readonly SessionMatchWorker _matches;
            private readonly AccountQuotaReader _quotaReader = new AccountQuotaReader();
            private readonly HistoryStatsReader _historyReader = new HistoryStatsReader();
            private readonly SubagentMetricsReader _subagentReader = new SubagentMetricsReader();
            private SubagentProjection _projection;
            private string _subagentRoot, _previousSubagentRoot;
            private List<SessionMetricsSnapshot> _previousSubagents;
            private long _nextSubagentPoll;
            private bool _subagentsLoading;
            private int _subagentGeneration;
            private List<SessionMetricsSnapshot> _subagents = new List<SessionMetricsSnapshot>();
            private long _nextHistoryRefresh;
            private bool _historyLoading;
            private StripSlotPreferences _slotPrefs = OverlaySettingsStore.Load();
            private readonly RolloutSessionTracker _rollout = new RolloutSessionTracker();
            private readonly ComposerDockTracker _dockTracker;
            private readonly StripForm _strip = new StripForm();
            private readonly DetailPopoverForm _popover = new DetailPopoverForm();
            private readonly NotifyIcon _trayIcon;
            private readonly ToolStripMenuItem _trayStatusItem;
            private readonly ToolStripMenuItem _trayAutoStartItem;
            private readonly ToolStripMenuItem _traySlotTps;
            private readonly ToolStripMenuItem _traySlotTurn;
            private readonly ToolStripMenuItem _traySlotTotal;
            private readonly ToolStripMenuItem _traySlotCache;
            private readonly ToolStripMenuItem _traySlotQuota5h;
            private readonly System.Windows.Forms.Timer _uiTimer;

            private FileSystemWatcher _rolloutWatcher;
            private string _watchedRolloutPath = string.Empty;
            private int _pendingAsyncRefresh;
            private int _rolloutDirtyFlag;

            private volatile IntPtr _activeCodexHwnd = IntPtr.Zero;
            private IntPtr _metricsWindowHandle;
            private IntPtr _anchorWindowHandle;
            private SessionMetricsSnapshot _lastMetrics = new SessionMetricsSnapshot();
            private SessionMetricsSnapshot StripMetrics
            {
                get { return _projection == null ? _lastMetrics : _projection.Aggregate; }
            }
            private Rectangle _lastStripBounds = Rectangle.Empty;
            private Rectangle _anchorWindowRect = Rectangle.Empty;
            private Rectangle _anchorStripBounds = Rectangle.Empty;
            private float _anchorDpiScale = 1f;
            private DateTime _nextSpaceCheckUtc;
            private DateTime _lastMetricsPollUtc = DateTime.MinValue;
            private DateTime _lastCodexPresenceCheckUtc = DateTime.MinValue;
            private DateTime _lastHeartbeatUtc = DateTime.MinValue;
            private string _lastDiagState = string.Empty;
            private string _lastMatchDetail = string.Empty;
            private readonly bool _exitWithCodex;
            private readonly DateTime _startedUtc = DateTime.UtcNow;
            private DateTime _codexMissingSinceUtc = DateTime.MinValue;
            private bool _everSawCodex;
            private bool _codexRunning;
            private bool _capturedOnce;
            private bool _popoverWanted;

            internal OverlayController(bool exitWithCodex, string launch)
            {
                _exitWithCodex = exitWithCodex;
                _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
                _matches = new SessionMatchWorker(() => PostUiRefresh(false));
                _dockTracker = new ComposerDockTracker(delegate { return _activeCodexHwnd; });
                _popover.PreferenceChanged = ChangeOption;
                _popover.SetLaunch(launch);
                _popover.RecordStatus("浮层启动 · " + ApiCost.Status);
                _strip.StripClicked += OnStripClicked;
                _strip.SlotToggleRequested += OnSlotToggleRequested;
                _strip.AutoStartToggled += OnAutoStartToggled;
                _strip.ExitRequested += delegate { ExitThread(); };
                _popover.HistoryTabActivated += delegate { RefreshHistory(); };
                _popover.VisibleChanged += delegate
                {
                    if (!_popover.Visible)
                    {
                        _popoverWanted = false;
                        _strip.SetPopoverOpen(false);
                    }
                };

                // Event-driven Win32 hooks for <1ms foreground switch & 60fps glued window drag!
                _hostEvents.ForegroundChanged += OnForegroundChanged;
                _hostEvents.TrackedWindowMoved += OnTrackedWindowMoved;
                _hostEvents.TrackedWindowMoveSizeEnded += OnTrackedWindowMoveSizeEnded;
                _hostEvents.TrackedWindowMinimized += OnTrackedWindowMinimized;

                // Wake UI immediately when background UIA or IPC finishes an update
                _dockTracker.SnapshotUpdated += delegate { PostUiRefresh(false); };
                _ipc.RouteUpdated += delegate
                {
                    _dockTracker.WakeNow(false, true);
                    PostUiRefresh(true);
                };

                var trayMenu = new ContextMenuStrip();
                _trayStatusItem = new ToolStripMenuItem("状态：等待原生 Codex 启动") { Enabled = false };
                var traySlotsMenu = new ToolStripMenuItem("状态条显示项");
                _traySlotTps = CreateTraySlotItem("输出速度 (TPS)", "tps");
                _traySlotTurn = CreateTraySlotItem("本轮 Token", "turn");
                _traySlotTotal = CreateTraySlotItem("会话累计", "total");
                _traySlotCache = CreateTraySlotItem("缓存命中率", "cache");
                _traySlotQuota5h = CreateTraySlotItem("配额余量", "quota5h");
                traySlotsMenu.DropDownItems.Add(_traySlotTps);
                traySlotsMenu.DropDownItems.Add(_traySlotTurn);
                traySlotsMenu.DropDownItems.Add(_traySlotTotal);
                traySlotsMenu.DropDownItems.Add(_traySlotCache);
                traySlotsMenu.DropDownItems.Add(_traySlotQuota5h);
                traySlotsMenu.DropDownItems.Add(new ToolStripSeparator());
                traySlotsMenu.DropDownItems.Add("恢复默认显示", null, delegate { OnSlotToggleRequested("reset"); });

                _trayAutoStartItem = new ToolStripMenuItem("跟随原生 Codex 自动启动") { CheckOnClick = false };
                _trayAutoStartItem.Click += OnAutoStartToggled;
                trayMenu.Items.Add(_trayStatusItem);
                trayMenu.Items.Add(new ToolStripSeparator());
                trayMenu.Items.Add(traySlotsMenu);
                trayMenu.Items.Add(_trayAutoStartItem);
                trayMenu.Items.Add("退出 Codex InputUsage", null, delegate { ExitThread(); });

                _trayIcon = new NotifyIcon
                {
                    Icon = CreateTrayIcon(),
                    Text = "Codex InputUsage — 跟随原生 Codex",
                    ContextMenuStrip = trayMenu,
                    Visible = true
                };

                SyncAutoStartMenuState();
                SyncSlotMenuState();
                _dockTracker.Start();

                _uiTimer = new System.Windows.Forms.Timer { Interval = ActivePollMs };
                _uiTimer.Tick += OnTick;
                _uiTimer.Start();
            }

            private void PostUiRefresh(bool markRolloutDirty)
            {
                if (markRolloutDirty) Interlocked.Exchange(ref _rolloutDirtyFlag, 1);
                if (Interlocked.Exchange(ref _pendingAsyncRefresh, 1) != 0) return;
                try
                {
                    _uiContext.Post(delegate
                    {
                        Interlocked.Exchange(ref _pendingAsyncRefresh, 0);
                        if (!_strip.IsDisposed) SyncNow(false);
                    }, null);
                }
                catch
                {
                    Interlocked.Exchange(ref _pendingAsyncRefresh, 0);
                }
            }

            private void RefreshHistory()
            {
                long now = Stopwatch.GetTimestamp();
                if (_historyLoading || now < _nextHistoryRefresh) return;
                _historyLoading = true;
                _nextHistoryRefresh = now + 4 * Stopwatch.Frequency;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    int prices = ApiCost.Version;
                    var data = _historyReader.Refresh();
                    _uiContext.Post(delegate
                    {
                        _historyLoading = false;
                        if (_popover.IsDisposed) return;
                        if (prices != ApiCost.Version) { _nextHistoryRefresh = 0; RefreshHistory(); return; }
                        if (data != null) _popover.UpdateHistoryData(data);
                        else _popover.RecordStatus("历史数据库不可用");
                    }, null);
                });
            }

            private void PollSubagents(string rootId)
            {
                if (!string.Equals(_subagentRoot, rootId, StringComparison.OrdinalIgnoreCase))
                {
                    var cached = string.Equals(rootId, _previousSubagentRoot, StringComparison.OrdinalIgnoreCase)
                        ? _previousSubagents : null;
                    if (_subagentRoot != null)
                    {
                        _previousSubagentRoot = _subagentRoot;
                        _previousSubagents = _subagents;
                    }
                    _subagentRoot = rootId;
                    Interlocked.Increment(ref _subagentGeneration);
                    _nextSubagentPoll = 0;
                    _subagents = cached ?? new List<SessionMetricsSnapshot>();
                }
                long now = Stopwatch.GetTimestamp();
                if (_subagentsLoading || now < _nextSubagentPoll) return;
                _subagentsLoading = true;
                _nextSubagentPoll = now + Stopwatch.Frequency;
                int generation = _subagentGeneration;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    _subagentReader.Read(rootId,
                        () => Volatile.Read(ref _subagentGeneration) != generation,
                        agents => _uiContext.Post(delegate
                        {
                            if (_popover.IsDisposed || generation != _subagentGeneration || ReferenceEquals(_subagents, agents)) return;
                            _subagents = agents;
                            PostUiRefresh(false);
                        }, null));
                    _uiContext.Post(delegate
                    {
                        _subagentsLoading = false;
                        if (!_popover.IsDisposed && generation != _subagentGeneration)
                            PollSubagents(_subagentRoot);
                    }, null);
                });
            }

            private void OnForegroundChanged(object sender, EventArgs e)
            {
                // Instant (<1ms) hide when switching away or frame-1 restore when switching back to Codex!
                SyncNow(true);
            }

            private void OnTrackedWindowMinimized(object sender, EventArgs e)
            {
                _strip.HideStrip();
                if (_popover.Visible) _popover.Hide();
                _popoverWanted = false;
                _strip.SetPopoverOpen(false);
            }

            private void WaitForToolbar()
            {
                _strip.HideStrip();
                if (_popover.Visible)
                {
                    bool restore = _popoverWanted;
                    _popover.Hide();
                    _popoverWanted = restore;
                    _strip.SetPopoverOpen(restore);
                }
                _dockTracker.WakeNow(true, false);
            }

            private void OnTrackedWindowMoved(object sender, EventArgs e)
            {
                IntPtr hwnd = _activeCodexHwnd;
                if (hwnd == IntPtr.Zero || hwnd != _anchorWindowHandle || !_strip.Visible || _anchorWindowRect.IsEmpty || _anchorStripBounds.IsEmpty)
                    return;

                Rectangle curWin = NativeWin32.GetWindowRectangle(hwnd);
                if (curWin.IsEmpty) return;
                if (curWin.Size != _anchorWindowRect.Size || NativeWin32.GetWindowDpiScale(hwnd) != _anchorDpiScale)
                {
                    WaitForToolbar();
                    return;
                }

                // A pure drag needs no UIA round trip. Resizes wait for measured toolbar bounds.
                _lastStripBounds = _strip.MoveFast(_anchorStripBounds.X + curWin.X - _anchorWindowRect.X,
                    _anchorStripBounds.Y + curWin.Y - _anchorWindowRect.Y);
                if (_popoverWanted && _popover.Visible)
                    _popover.PositionAbove(_lastStripBounds);
            }

            private void OnTrackedWindowMoveSizeEnded(object sender, EventArgs e)
            {
                _dockTracker.WakeNow(true, true);
            }

            private void WatchRolloutFile(string rolloutPath)
            {
                string norm = rolloutPath ?? string.Empty;
                if (string.Equals(_watchedRolloutPath, norm, StringComparison.OrdinalIgnoreCase)) return;
                _watchedRolloutPath = norm;

                if (_rolloutWatcher != null)
                {
                    try { _rolloutWatcher.EnableRaisingEvents = false; _rolloutWatcher.Dispose(); } catch { }
                    _rolloutWatcher = null;
                }

                if (string.IsNullOrWhiteSpace(norm)) return;
                try
                {
                    string dir = Path.GetDirectoryName(norm);
                    string file = Path.GetFileName(norm);
                    if (string.IsNullOrWhiteSpace(dir) || string.IsNullOrWhiteSpace(file) || !Directory.Exists(dir))
                        return;
                    var w = new FileSystemWatcher(dir, file)
                    {
                        NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size
                    };
                    w.Changed += delegate { PostUiRefresh(true); };
                    w.EnableRaisingEvents = true;
                    _rolloutWatcher = w;
                }
                catch { }
            }

            private ToolStripMenuItem CreateTraySlotItem(string label, string key)
            {
                var item = new ToolStripMenuItem(label) { CheckOnClick = false };
                item.Click += delegate { OnSlotToggleRequested(key); };
                return item;
            }

            private void SyncSlotMenuState()
            {
                _strip.SetSlotPreferences(_slotPrefs);
                _popover.SetOptions(_slotPrefs, _trayAutoStartItem.Checked);
                if (_traySlotTps != null) _traySlotTps.Checked = _slotPrefs.ShowTps;
                if (_traySlotTurn != null) _traySlotTurn.Checked = _slotPrefs.ShowLatestTurn;
                if (_traySlotTotal != null) _traySlotTotal.Checked = _slotPrefs.ShowSessionTotal;
                if (_traySlotCache != null) _traySlotCache.Checked = _slotPrefs.ShowCache;
                if (_traySlotQuota5h != null) _traySlotQuota5h.Checked = _slotPrefs.ShowQuota5h;
            }

            private void OnSlotToggleRequested(string slotKey)
            {
                var next = _slotPrefs.Clone();
                if (!next.Toggle(slotKey)) { _popover.RecordStatus("至少保留一项"); return; }
                ApplyOptions(next);
            }

            private ThemePalette _customPalette;
            private ThemePalette CurrentPalette()
            {
                var kind = _slotPrefs.Theme == 0 ? CodexThemeSource.Current :
                    _slotPrefs.Theme == 1 ? CodexThemeKind.Light : CodexThemeKind.Dark;
                if (_customPalette == null || _customPalette.Kind != kind)
                    _customPalette = ThemePalette.For(kind).WithAccent(_slotPrefs.Accent);
                return _customPalette;
            }

            private void ChangeOption(string key)
            {
                const string repo = DetailPopoverForm.ProjectUrl;
                if (key == repo || key == repo + "/releases" || key == repo + "/issues")
                {
                    try
                    {
                        using (Process.Start(new ProcessStartInfo(key) { UseShellExecute = true })) { }
                    }
                    catch (System.ComponentModel.Win32Exception)
                    {
                        _trayIcon.ShowBalloonTip(3000, "InputUsage", "无法打开链接，请检查默认浏览器。", ToolTipIcon.Warning);
                    }
                    return;
                }
                if (key == "startup") { OnAutoStartToggled(this, EventArgs.Empty); return; }
                if (key == "prices")
                {
                    try { ApiCost.Edit(); }
                    catch (Exception e)
                    {
                        if (!(e is IOException || e is UnauthorizedAccessException || e is System.ComponentModel.Win32Exception)) throw;
                        _popover.RecordStatus("无法打开单价文件 · " + e.GetType().Name);
                    }
                    return;
                }
                if (key == "reload")
                {
                    ApiCost.Reload(ApiCost.PricePath);
                    _popover.RecordStatus(ApiCost.Status);
                    _nextHistoryRefresh = 0;
                    RefreshHistory();
                    return;
                }
                var next = _slotPrefs.Clone();
                int i = key.Last() - '0';
                if (key.StartsWith("move")) next.Order = i + next.Order.Replace(i.ToString(), "");
                else if (key.StartsWith("theme")) next.Theme = i;
                else if (key.StartsWith("accent")) next.Accent = i;
                else if (key.StartsWith("font")) next.FontSize = i;
                else if (key.StartsWith("warn")) next.Warning = i * 10;
                else if (key.StartsWith("delay")) { next.Hover = i > 0; next.Delay = new[] { 250,150,250,500 }[i]; }
                else if (key == "animate") next.Animate = !next.Animate;
                else if (key == "dot") next.ShowDot = !next.ShowDot;
                else { OnSlotToggleRequested(key); return; }
                ApplyOptions(next);
            }

            private void ApplyOptions(StripSlotPreferences next)
            {
                if (!OverlaySettingsStore.Save(next))
                {
                    _popover.RecordStatus("设置保存失败");
                    _trayIcon.ShowBalloonTip(2500, "InputUsage", "设置保存失败", ToolTipIcon.Warning);
                    return;
                }
                _slotPrefs = next;
                _customPalette = null;
                SyncSlotMenuState();
                Program.LogDiag("strip slots updated -> " + _slotPrefs.Signature());
                SyncNow(false);
            }

            private void SyncAutoStartMenuState()
            {
                bool enabled = CodexCompanionManager.IsEnabled();
                string problem = enabled ? null : CodexCompanionManager.EnableProblem();
                string label = "跟随原生 Codex 自动启动" + (problem == null ? "" : "（" + problem + "）");
                _strip.SetAutoStartState(enabled, problem == null, label);
                _trayAutoStartItem.Checked = enabled;
                _popover.SetOptions(_slotPrefs, enabled);
                _trayAutoStartItem.Enabled = problem == null;
                _trayAutoStartItem.Text = label;
            }

            private void OnAutoStartToggled(object sender, EventArgs e)
            {
                bool target = !CodexCompanionManager.IsEnabled();
                bool updated = CodexCompanionManager.SetEnabled(target);
                SyncAutoStartMenuState();
                if (!updated)
                    _trayIcon.ShowBalloonTip(3000, "Codex InputUsage", "自动启动设置未能保存。", ToolTipIcon.Warning);
                Program.LogDiag("codex companion config " + (updated ? (target ? "enabled" : "disabled") : "write-failed"));
            }

            private void OnStripClicked(object sender, EventArgs e)
            {
                _popoverWanted = !_popoverWanted;
                _strip.SetPopoverOpen(_popoverWanted);
                if (_popoverWanted && !_lastStripBounds.IsEmpty)
                {
                    ThemePalette pal = CurrentPalette();
                    RefreshHistory();
                    _popover.UpdateData(_lastMetrics, pal, _lastStripBounds, _anchorDpiScale);
                    if (!_popover.Visible) _popover.Show();
                    _popover.PositionAbove(_lastStripBounds);
                }
                else if (_popover.Visible)
                {
                    _popover.Hide();
                }
            }

            private void EnterStandby()
            {
                _codexRunning = false;
                _activeCodexHwnd = IntPtr.Zero;
                _hostEvents.SetTrackedWindow(IntPtr.Zero);
                WatchRolloutFile(null);
                if (_ipc.IsRunning) _ipc.Stop();
                _dockTracker.SetSessionBound(false);
                _matches.Reset(true);
                _metricsWindowHandle = IntPtr.Zero;
                _rollout.Reset(null, "等待", null);
                PollSubagents(null);
                _previousSubagentRoot = null;
                _previousSubagents = null;
                _lastMetrics = _rollout.BuildSnapshot();
                _projection = null;
                _strip.HideStrip();
                if (_popover.Visible) _popover.Hide();
                _popoverWanted = false;
                _strip.SetPopoverOpen(false);
                _uiTimer.Interval = StandbyPollMs;
                _trayStatusItem.Text = "状态：待机（等待原生 Codex 启动）";
                _trayIcon.Text = "Codex InputUsage — 待机";
                LogState("standby:codex-not-running");
            }

            private void WakeForCodex()
            {
                _codexRunning = true;
                if (!_ipc.IsRunning) _ipc.Start();
                _uiTimer.Interval = ActivePollMs;
                _trayStatusItem.Text = "状态：已随原生 Codex 激活";
                _trayIcon.Text = "Codex InputUsage — 运行中";
                LogState("active:codex-detected");
            }

            private void OnTick(object sender, EventArgs e)
            {
                SyncNow(false);
            }

            private void SyncNow(bool fromForegroundEvent)
            {
                DateTime now = DateTime.UtcNow;

                if (!_codexRunning || (now - _lastCodexPresenceCheckUtc).TotalSeconds >= 2.0)
                {
                    _lastCodexPresenceCheckUtc = now;
                    bool running = NativeWin32.HasRunningCodexProcess();
                    if (!running)
                    {
                        if (_exitWithCodex)
                        {
                            if (_codexMissingSinceUtc == DateTime.MinValue) _codexMissingSinceUtc = now;
                            bool graceDone = _everSawCodex
                                ? (now - _codexMissingSinceUtc).TotalSeconds >= 3.0
                                : (now - _startedUtc).TotalSeconds >= 15.0;
                            if (graceDone)
                            {
                                Program.LogDiag("codex exited -> closing overlay (--exit-with-codex)");
                                ExitThread();
                                return;
                            }
                        }
                        if (_codexRunning || _uiTimer.Interval != StandbyPollMs) EnterStandby();
                        return;
                    }
                    _everSawCodex = true;
                    _codexMissingSinceUtc = DateTime.MinValue;
                    if (!_codexRunning) WakeForCodex();
                }

                string nonMatch;
                IntPtr fgCodex = NativeWin32.GetForegroundCodexWindow(out nonMatch);
                if (fgCodex == IntPtr.Zero)
                {
                    IntPtr fg = NativeWin32.GetForegroundWindow();
                    bool isOwnWindow = (_strip.IsHandleCreated && fg == _strip.Handle)
                        || (_popover.IsHandleCreated && fg == _popover.Handle);
                    if (isOwnWindow && _activeCodexHwnd != IntPtr.Zero)
                        fgCodex = _activeCodexHwnd;
                }

                bool gainedFocus = fgCodex != IntPtr.Zero && _activeCodexHwnd != fgCodex;
                _activeCodexHwnd = fgCodex;
                _hostEvents.SetTrackedWindow(fgCodex);

                if (fgCodex == IntPtr.Zero)
                {
                    LogState("hidden:" + (nonMatch ?? "not-codex").Split('=')[0].Split(' ')[0]);
                    _strip.HideStrip();
                    if (_popover.Visible) _popover.Hide();
                    _popoverWanted = false;
                    _strip.SetPopoverOpen(false);
                    return;
                }

                if (gainedFocus || fromForegroundEvent)
                {
                    _dockTracker.WakeNow(false, true);
                }

                var dock = _dockTracker.Latest;
                if (dock.WindowHandle != fgCodex || dock.Source == DockSourceKind.None)
                {
                    _matches.Reset(false);
                    LogState(string.Format("dock-pending:{0} hwnd=0x{1:X}", dock.Detail, fgCodex.ToInt64()),
                        string.Format(" geometryMs={0}", dock.GeometryMs));
                    _strip.HideStrip();
                    if (_popover.Visible) _popover.Hide();
                    return;
                }

                if (dock.IsExcludedSurface != false || dock.Source == DockSourceKind.UiaComposer)
                {
                    _matches.Reset(false);
                    if (_metricsWindowHandle != IntPtr.Zero)
                    {
                        _metricsWindowHandle = IntPtr.Zero;
                        WatchRolloutFile(null);
                        _dockTracker.SetSessionBound(false);
                        PollSubagents(null);
                        _rollout.Reset(null, "等待", null);
                        _lastMetrics = _rollout.BuildSnapshot();
                        _projection = null;
                    }
                    OnTrackedWindowMinimized(this, EventArgs.Empty);
                    LogState(dock.IsExcludedSurface == true ? "hidden:excluded-surface" : "pending:toolbar-or-surface");
                    return;
                }

                var effectiveDock = dock.ForLiveWindow(NativeWin32.GetWindowRectangle(fgCodex));
                bool sameDpi = dock.DpiScale == NativeWin32.GetWindowDpiScale(fgCodex);
                if (effectiveDock == null || !sameDpi)
                {
                    WaitForToolbar();
                    return;
                }

                ThemePalette pal = CurrentPalette();
                Rectangle placed = Rectangle.Empty;
                string variant = string.Empty;
                bool newMetricsWindow = _metricsWindowHandle != fgCodex;
                bool firstPlacement = !_strip.Visible || gainedFocus || newMetricsWindow;
                bool shown = false;
                if (firstPlacement)
                {
                    // Place the first frame before matching or reading disk, without reusing another window's metrics.
                    var initialMetrics = newMetricsWindow ? new SessionMetricsSnapshot() : StripMetrics;
                    shown = _strip.ApplyDockedState(effectiveDock, initialMetrics, _slotPrefs, pal, out placed, out variant);
                    if (shown)
                        Program.LogDiag(string.Format("anchor-applied:{0} bounds={1} geometryMs={2} fpMs={3}",
                            effectiveDock.Source, placed, effectiveDock.GeometryMs, effectiveDock.FingerprintMs));
                }

                var ipcSt = _ipc.GetStatus();
                bool matchChanged;
                var matched = _matches.Poll(ipcSt, effectiveDock, out matchChanged);
                bool rolloutDirty = Interlocked.Exchange(ref _rolloutDirtyFlag, 0) != 0;

                bool pollMetrics = newMetricsWindow || matchChanged || (matched != null && (rolloutDirty
                    || !ReferenceEquals(_lastMetrics.Subagents, _subagents)
                    || (now - _lastMetricsPollUtc).TotalMilliseconds >= 450.0));
                if (pollMetrics)
                {
                    _metricsWindowHandle = fgCodex;
                    _lastMetricsPollUtc = now;
                    if (matched == null)
                    {
                        // Do not reset the incremental rollout reader on a transient fingerprint change.
                        _lastMetrics = new SessionMetricsSnapshot { BindingSource = "等待" };
                        _projection = null;
                        _lastMatchDetail = "matching";
                        _dockTracker.SetSessionBound(false);
                    }
                    else
                    {
                        _dockTracker.SetSessionBound(matched.ThreadId != null);
                        _lastMatchDetail = matched.Detail ?? matched.Source;
                        WatchRolloutFile(matched.RolloutPath);

                        bool threadChanged = !string.Equals(_rollout.CurrentThreadId, matched.ThreadId, StringComparison.OrdinalIgnoreCase);
                        if (threadChanged && matched.ThreadId != null && _rollout.CurrentThreadId != null)
                            _dockTracker.WakeNow(true, false);
                        bool sourceChanged = !string.Equals(_lastMetrics.BindingSource, matched.Source, StringComparison.Ordinal);
                        bool rolloutUpdated = _rollout.UpdateFromDisk(matched.ThreadId, matched.Source, matched.RolloutPath);
                        PollSubagents(matched.ThreadId);
                        var liveQuota = _quotaReader.GetLatestQuota(threadChanged);
                        if (rolloutUpdated || threadChanged || sourceChanged || !ReferenceEquals(_lastMetrics.Subagents, _subagents))
                        {
                            var nextMetrics = _rollout.BuildSnapshot();
                            nextMetrics.ModelName = matched.ModelName;
                            nextMetrics.ReasoningEffort = matched.ReasoningEffort;
                            nextMetrics.Subagents = _subagents;
                            _lastMetrics = nextMetrics;
                            _projection = new SubagentProjection(nextMetrics);
                        }
                        AccountQuotaReader.ApplyToSnapshot(_lastMetrics, liveQuota);
                        CheckQuota("5h ", _lastMetrics.PrimaryUsedPct, _lastMetrics.PrimaryResetsAt, ref _warnedPrimary);
                        CheckQuota("每周", _lastMetrics.SecondaryUsedPct, _lastMetrics.SecondaryResetsAt, ref _warnedSecondary);
                        if (!ReferenceEquals(StripMetrics, _lastMetrics))
                            AccountQuotaReader.ApplyToSnapshot(StripMetrics, liveQuota);
                    }
                }

                // Steady-state geometry and metrics updates share one aggregate frame.
                if (!firstPlacement || pollMetrics)
                    shown = _strip.ApplyDockedState(effectiveDock, StripMetrics, _slotPrefs, pal, out placed, out variant);

                if (!shown)
                {
                    // The anchor can stay still while the buttons on its left change.
                    if (now >= _nextSpaceCheckUtc)
                    {
                        _nextSpaceCheckUtc = now.AddSeconds(2);
                        _dockTracker.WakeNow(true, false);
                    }
                    LogState("dock-no-space:" + effectiveDock.Detail);
                    if (_popover.Visible) _popover.Hide();
                    return;
                }

                _lastStripBounds = placed;
                _strip.ObserveMetrics(StripMetrics, _projection);
                _anchorWindowHandle = fgCodex;
                _anchorWindowRect = effectiveDock.WindowRect;
                _anchorStripBounds = placed;
                _anchorDpiScale = effectiveDock.DpiScale;

                LogState(string.Format("docked:{0} bounds={1} source={2} match=[{3}]",
                    effectiveDock.Source, placed, _lastMetrics.BindingSource, _lastMatchDetail),
                    string.Format(" geometryMs={0} fpMs={1}", effectiveDock.GeometryMs, effectiveDock.FingerprintMs));

                if (_popoverWanted)
                {
                    RefreshHistory();
                    _popover.UpdateData(_lastMetrics, pal, placed, _anchorDpiScale);
                    if (!_popover.Visible) _popover.Show();
                }

                if (_diagCapturePath != null && !_capturedOnce && _strip.IsHandleCreated && NativeWin32.IsWindowVisible(_strip.Handle))
                {
                    _capturedOnce = true;
                    Program.CaptureRegionOnce(placed);
                }
            }

            private string _lastStatus;
            private long? _warnedPrimary, _warnedSecondary;
            private void CheckQuota(string name, double? used, long? reset, ref long? warned)
            {
                if (_slotPrefs.Warning == 0 || !used.HasValue || !reset.HasValue || warned == reset) return;
                double? left = MetricFormatter.ResolveQuotaRemainingPct(used, reset, DateTime.UtcNow);
                if (left <= _slotPrefs.Warning)
                {
                    warned = reset;
                    _trayIcon.ShowBalloonTip(3500, "InputUsage", name + "额度剩余 " + left.Value.ToString("0.#") + "%", ToolTipIcon.Info);
                }
            }

            private void LogState(string state, string timing = null)
            {
                var now = DateTime.UtcNow;
                string status = state.Split(' ')[0];
                if (state.StartsWith("dock-no-space:")) status = "输入栏空间不足";
                else if (state.StartsWith("dock-pending:")) status = "等待定位 · " + status.Substring(13);
                else if (state == "hidden:excluded-surface") status = "非 Codex 页面隐藏";
                else if (state.StartsWith("hidden:")) status = "非前台或窗口最小化";
                else if (state.StartsWith("pending:")) status = "等待输入栏工具栏";
                if (status.StartsWith("docked:")) status = "已停靠 · " + _lastMetrics.BindingSource;
                if (status != _lastStatus)
                {
                    _lastStatus = status;
                    var dock = _dockTracker.Latest;
                    _popover.RecordStatus(status + " · 定位 " + dock.GeometryMs + " ms · 识别 " + dock.FingerprintMs + " ms");
                }
                if (state != _lastDiagState || (now - _lastHeartbeatUtc).TotalSeconds >= 8.0)
                {
                    _lastDiagState = state;
                    _lastHeartbeatUtc = now;
                    Program.LogDiag(state + timing);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _matches.Reset(false);
                    _uiTimer.Stop();
                    _uiTimer.Dispose();
                    WatchRolloutFile(null);
                    _hostEvents.Dispose();
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                    _dockTracker.Dispose();
                    _ipc.Dispose();
                    _popover.Dispose();
                    _strip.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
