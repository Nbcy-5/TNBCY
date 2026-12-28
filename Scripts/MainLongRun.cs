using Godot;

namespace TNBCY
{
    // Long-run test tool (read only, changes nothing in the game). Small lines above the bottom driving read-out:
    //    Run 12 min | avg 16 fps | over 100 ms: 5 | nodes 29300 (+120) | video 850 MB | C# 90 MB
    //    worst 875 ms at 5:12, 4.2 km driven, nodes +640 in that frame | saved: Download/TNBCY_longrun_1228_2120.txt
    //    in view 2900: trees+bushes 400, ...                       (MainDrawCount.cs)
    //  - counting starts 60 s after the first call, so that loading is not counted
    //  - "over 100 ms" = frames that took longer than that, a freeze that can be felt
    //  - nodes (+n) = change since counting started; a number that only ever rises on a long drive points to something that is never freed
    //  - worst freeze: the time on the run clock, the distance the camera had travelled since the start, and how many nodes were
    //    added or freed in that frame (a large number points to building or freeing as the cause)
    //  - time outside the app is not counted: the frames around leaving and coming back are skipped (and any gap of more than 30 s)
    //  - the lines are hidden together with the driving controls (eye button)
    //  - report file: the same lines are added once a minute to a text file that can be sent on. It is written again each minute and
    //    when the app is left. It goes to Download, else Documents, else the app's own folder ("saved:" shows which).
    //    The minute writes run in the background, so that a slow storage does not hold up a frame.
    //  - the report also has one "freeze" line for every frame over 250 ms, with the "Peak frame" timers of MainStreaming.cs for it.
    //    When those timers are all small, the time went somewhere that they do not measure.
    // The same lines are written to the log every 5 minutes.
    public partial class Main
    {
        const double LrWarmUpMs = 60000, LrSlowMs = 100, LrGapMs = 30000, LrLogEveryMs = 300000, LrShowEveryMs = 500, LrSaveEveryMs = 60000;
        const double LrBigMs = 250, LrTimerWaitMs = 6000;      // the timers are summed up every 4 s
        const int LrMaxFreezeLines = 100;
        const float LrJumpM = 200f;               // a camera move this long in one frame is a change of view, not driving
        const int LrSkipAfterAway = 3;            // frames not counted after the app was left or came back
        bool lrArmed, lrHasPos; int lrFrames, lrSlowCount, lrNodes0, lrPrevNodes, lrWorstNodes, lrSkip; ulong lrFirstUs, lrLastUs;
        double lrSumMs, lrWorstMs, lrWorstAtMs, lrMetres, lrWorstAtM, lrShownMs, lrNextLogMs = LrLogEveryMs, lrNextSaveMs = LrSaveEveryMs;
        Vector3 lrPos; Label lrLabel;
        readonly System.Text.StringBuilder lrReport = new System.Text.StringBuilder();
        readonly object lrLock = new object();
        string[] lrFolders; string lrName, lrFile; volatile string lrFileShown = "";
        System.Threading.Tasks.Task lrWriting;
        string lrPending; double lrPendingMs, lrPendingUntil; int lrFreezeLines;     // a freeze that still waits for its timers

        // hears when the app is left or comes back
        public partial class LrWatch : Node
        {
            public System.Action Changed, Left;
            public override void _Notification(int what)
            {
                if (what == NotificationApplicationPaused || what == NotificationApplicationResumed
                    || what == NotificationApplicationFocusOut || what == NotificationApplicationFocusIn) Changed?.Invoke();
                if (what == NotificationApplicationPaused || what == NotificationApplicationFocusOut) Left?.Invoke();
            }
        }

        // called with the scenery status (MainScnStatus.cs); the first call starts the tool
        internal void LrStart()
        {
            if (lrArmed) return;
            var tree = GetTree(); if (tree == null) return;
            lrArmed = true; lrFirstUs = lrLastUs = Godot.Time.GetTicksUsec();
            // the engine is asked for the folders here, once, on the main thread
            lrName = "TNBCY_longrun_" + System.DateTime.Now.ToString("MMdd_HHmm") + ".txt";
            lrFolders = new[] { OS.GetSystemDir(OS.SystemDir.Downloads), OS.GetSystemDir(OS.SystemDir.Documents), ProjectSettings.GlobalizePath("user://") };
            AddChild(new LrWatch { Changed = () => lrSkip = LrSkipAfterAway, Left = LrSaveNow, ProcessMode = ProcessModeEnum.Always });
            tree.ProcessFrame += LrOnFrame;
        }

        string LrText()
        {
            if (lrFrames == 0 || lrSumMs <= 0) return "";
            int nodes = (int)Godot.Performance.GetMonitor(Godot.Performance.Monitor.ObjectNodeCount);
            int video = (int)(Godot.Performance.GetMonitor(Godot.Performance.Monitor.RenderVideoMemUsed) / 1048576.0);
            int heap = (int)(System.GC.GetTotalMemory(false) / 1048576L);
            return "Run " + (int)(lrSumMs / 60000.0) + " min | avg " + (int)System.Math.Round(lrFrames * 1000.0 / lrSumMs) + " fps | over 100 ms: " + lrSlowCount
                + " | nodes " + nodes + " (" + LrSigned(nodes - lrNodes0) + ") | video " + video + " MB | C# " + heap + " MB"
                + "\nworst " + (int)lrWorstMs + " ms at " + LrClock(lrWorstAtMs) + ", "
                + (lrWorstAtM / 1000.0).ToString("0.0") + " km driven, nodes " + LrSigned(lrWorstNodes) + " in that frame"
                + (dcText.Length > 0 ? "\n" + dcText : "");
        }

        static string LrSigned(int n) { return (n >= 0 ? "+" : "") + n; }
        static string LrClock(double ms) { int at = (int)(ms / 1000.0); return (at / 60) + ":" + (at % 60).ToString("00"); }

        // notes every big freeze, and adds the "Peak frame" timers once they have been summed up
        void LrFreezes(double ms, int change)
        {
            if (lrPending != null)
            {
                bool found = LrPeakIs(hitchText, lrPendingMs);
                if (found || lrSumMs >= lrPendingUntil || ms > LrBigMs) LrFreezeDone(found ? hitchText : "no timer reading");
            }
            if (ms <= LrBigMs || lrFreezeLines >= LrMaxFreezeLines) return;
            lrFreezeLines++; lrPendingMs = ms; lrPendingUntil = lrSumMs + LrTimerWaitMs;
            lrPending = "freeze " + (int)ms + " ms at " + LrClock(lrSumMs) + ", " + (lrMetres / 1000.0).ToString("0.0")
                + " km driven, nodes " + LrSigned(change) + " in that frame";
        }

        void LrFreezeDone(string timers)
        {
            lrReport.Append(lrPending).Append(" | ").Append(timers).Append("\n\n");
            lrPending = null;
        }

        // true when the "Peak frame 915ms | ..." text is about a frame of this length
        static bool LrPeakIs(string text, double ms)
        {
            const string head = "Peak frame ";
            if (text == null || !text.StartsWith(head, System.StringComparison.Ordinal)) return false;
            int end = text.IndexOf("ms", head.Length, System.StringComparison.Ordinal), peak;
            return end > 0 && int.TryParse(text.Substring(head.Length, end - head.Length), out peak) && System.Math.Abs(peak - ms) <= 30;
        }

        // once a minute: add the present numbers and write the whole report in the background
        void LrSaveMinute()
        {
            string now = LrText(); if (now.Length == 0) return;
            lrReport.Append(now).Append("\n\n");
            if (lrWriting != null && !lrWriting.IsCompleted) return;       // the last write is still going: the next one has everything
            string all = lrReport.ToString();
            lrWriting = System.Threading.Tasks.Task.Run(() => LrWrite(all));
        }

        // when the app is left: write at once, as a background job may not get to finish
        void LrSaveNow()
        {
            if (lrPending != null) LrFreezeDone("no timer reading");
            if (lrReport.Length == 0) return;
            LrWrite(lrReport.ToString());
        }

        // may run on a background thread: only .NET file calls here
        void LrWrite(string all)
        {
            lock (lrLock)
            {
                if (lrFile != null && LrTryWrite(lrFile, all)) return;
                for (int i = 0; i < lrFolders.Length; i++)
                {
                    string dir = lrFolders[i];
                    if (string.IsNullOrEmpty(dir)) continue;
                    string path = System.IO.Path.Combine(dir, lrName);
                    if (!LrTryWrite(path, all)) continue;
                    lrFile = path;
                    lrFileShown = i == lrFolders.Length - 1 ? "app folder only (" + lrName + ")" : System.IO.Path.GetFileName(dir.TrimEnd('/')) + "/" + lrName;
                    return;
                }
                lrFileShown = "could not be saved";
            }
        }

        static bool LrTryWrite(string path, string all)
        {
            try { System.IO.File.WriteAllText(path, all); return true; }
            catch (System.Exception) { return false; }
        }

        void LrShow()
        {
            string text = LrText(); if (text.Length == 0) return;
            string saved = lrFileShown;
            if (saved.Length > 0)         // at the end of the "worst" line: a line of its own would cover the driving read-out
            {
                int first = text.IndexOf('\n'), end = text.IndexOf('\n', first + 1);
                text = text.Insert(end < 0 ? text.Length : end, " | saved: " + saved);
            }
            if (lrLabel == null || !GodotObject.IsInstanceValid(lrLabel))
            {
                var layer = new CanvasLayer { Layer = 5 };
                lrLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
                lrLabel.AddThemeColorOverride("font_color", new Color(1f, .88f, .5f));
                lrLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
                lrLabel.AddThemeConstantOverride("outline_size", 4);
                layer.AddChild(lrLabel); AddChild(layer);
            }
            Vector2 screen = GetViewport().GetVisibleRect().Size;
            lrLabel.AddThemeFontSizeOverride("font_size", Mathf.Max(10, (int)(screen.Y * .019f)));
            lrLabel.Position = new Vector2(0f, screen.Y * .66f);
            lrLabel.Size = new Vector2(screen.X, screen.Y * .09f);
            lrLabel.Text = text;
        }

        void LrOnFrame()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            bool shown = touch == null || touch.HudVisible;
            if (lrLabel != null && GodotObject.IsInstanceValid(lrLabel)) lrLabel.Visible = shown;
            ulong now = Godot.Time.GetTicksUsec();
            double ms = (now - lrLastUs) / 1000.0;
            lrLastUs = now;
            if (cam != null && GodotObject.IsInstanceValid(cam) && cam.IsInsideTree())
            {
                Vector3 p = cam.GlobalPosition;
                if (lrHasPos) { float moved = p.DistanceTo(lrPos); if (moved < LrJumpM) lrMetres += moved; }
                lrPos = p; lrHasPos = true;
            }
            int nodes = (int)Godot.Performance.GetMonitor(Godot.Performance.Monitor.ObjectNodeCount);
            int change = nodes - lrPrevNodes; lrPrevNodes = nodes;
            if (lrSkip > 0) { lrSkip--; return; }
            if ((now - lrFirstUs) / 1000.0 < LrWarmUpMs || ms > LrGapMs) return;
            if (lrFrames == 0) lrNodes0 = nodes;
            lrFrames++; lrSumMs += ms;
            if (ms > LrSlowMs) lrSlowCount++;
            if (ms > lrWorstMs) { lrWorstMs = ms; lrWorstAtMs = lrSumMs; lrWorstAtM = lrMetres; lrWorstNodes = change; }
            LrFreezes(ms, change);
            if (shown) { try { DcStep(); } catch (System.Exception ex) { dcWalk.Clear(); GD.PrintErr("Draw count: " + ex.Message); } }
            if (lrSumMs - lrShownMs >= LrShowEveryMs) { lrShownMs = lrSumMs; LrShow(); }
            if (lrSumMs >= lrNextSaveMs) { lrNextSaveMs += LrSaveEveryMs; LrSaveMinute(); }
            if (lrSumMs >= lrNextLogMs) { lrNextLogMs += LrLogEveryMs; GD.Print("Long run: " + LrText()); }
        }
    }
}
