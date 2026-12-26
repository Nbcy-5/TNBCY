using Godot;

namespace TNBCY
{
    // Long-run test tool (read only, changes nothing in the game). Shown as a second line under the scenery status (MainScnStatus.cs):
    //    Run 12 min | avg 16 fps | over 100 ms: 5 (worst 240 ms) | nodes 29300 (+120) | video 850 MB | C# 90 MB
    //  - counting starts 60 s after the first call, so that loading is not counted
    //  - "over 100 ms" = frames that took longer than that, a freeze that can be felt
    //  - nodes (+n) = change since counting started; a number that only ever rises on a long drive points to something that is never freed
    //  - a gap of more than 30 s is not counted (the app was in the background)
    // The same line is written to the log every 5 minutes.
    public partial class Main
    {
        const double LrWarmUpMs = 60000, LrSlowMs = 100, LrGapMs = 30000, LrLogEveryMs = 300000;
        bool lrArmed; int lrFrames, lrSlowCount, lrNodes0; ulong lrFirstUs, lrLastUs;
        double lrSumMs, lrWorstMs, lrNextLogMs = LrLogEveryMs;

        // empty until counting has started
        internal string LrText()
        {
            if (!lrArmed)
            {
                var tree = GetTree(); if (tree == null) return "";
                lrArmed = true; lrFirstUs = lrLastUs = Godot.Time.GetTicksUsec();
                tree.ProcessFrame += LrOnFrame;
            }
            if (lrFrames == 0 || lrSumMs <= 0) return "";
            int nodes = (int)Godot.Performance.GetMonitor(Godot.Performance.Monitor.ObjectNodeCount), grown = nodes - lrNodes0;
            int video = (int)(Godot.Performance.GetMonitor(Godot.Performance.Monitor.RenderVideoMemUsed) / 1048576.0);
            int heap = (int)(System.GC.GetTotalMemory(false) / 1048576L);
            return "Run " + (int)(lrSumMs / 60000.0) + " min | avg " + (int)System.Math.Round(lrFrames * 1000.0 / lrSumMs) + " fps | over 100 ms: " + lrSlowCount
                + " (worst " + (int)lrWorstMs + " ms) | nodes " + nodes + " (" + (grown >= 0 ? "+" : "") + grown + ") | video " + video + " MB | C# " + heap + " MB";
        }

        void LrOnFrame()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            ulong now = Godot.Time.GetTicksUsec();
            double ms = (now - lrLastUs) / 1000.0;
            lrLastUs = now;
            if ((now - lrFirstUs) / 1000.0 < LrWarmUpMs || ms > LrGapMs) return;
            if (lrFrames == 0) lrNodes0 = (int)Godot.Performance.GetMonitor(Godot.Performance.Monitor.ObjectNodeCount);
            lrFrames++; lrSumMs += ms;
            if (ms > LrSlowMs) lrSlowCount++;
            if (ms > lrWorstMs) lrWorstMs = ms;
            if (lrSumMs >= lrNextLogMs) { lrNextLogMs += LrLogEveryMs; GD.Print("Long run: " + LrText()); }
        }
    }
}
