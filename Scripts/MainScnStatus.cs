using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.170 / APK 214: one line that tells which scenery steps have run (read only, changes nothing). BushAuto shows it at the top of the game screen.
    // Short form: only what needs attention is named, so the screen stays free for other read-outs.
    //    FAILED  = the step gave up (the embankment ground was not found, or the houses threw an error)
    //    Waiting = it has not finished yet
    //    Nothing placed = it ran but found no free spot
    //    "Scenery ok" = none of the above.
    //    Forest slow = the slowest forest step of 30 ms or more so far (MainForestHD.cs), shown only when there is one.
    // It starts with the build number (Updater.ApkVersion) so a screenshot shows which build is running.
    // The long landmark note (lmkNote) and metro flyover note (mfoNote) are written to the log once instead of being drawn on the screen.
    // The long-run numbers (MainLongRun.cs) are started from here and drawn lower down, clear of the boxes at the top.
    public partial class Main
    {
        object scnNotesGraph;

        internal string ScnStatusText(out bool allDone)
        {
            allDone = false;
            string head = "Build " + Updater.ApkVersion + " | ";
            if (sc == null || sc.Graph == null) return head + "Scenery: waiting for the route";
            bool houses = !tsbOff && ReferenceEquals(tsbGraph, sc.Graph);
            allDone = embReady && houses && soDone && sfDone && scnStreetsDone && corDone && lmkDone;

            var failed = new List<string>(); var waiting = new List<string>(); var empty = new List<string>();
            if (!embReady) (embGiveUp ? failed : waiting).Add("Embankment");
            if (tsbOff) failed.Add("Houses"); else if (!houses) waiting.Add("Houses");
            if (!soDone) waiting.Add("Walls");
            if (!sfDone) waiting.Add("Fences"); else if (sfNodes.Count == 0) empty.Add("Fences");
            if (!scnStreetsDone) waiting.Add("Streets"); else if (scnNodes.Count == 0) empty.Add("Streets");
            if (!corDone) waiting.Add("Road");
            if (!lmkDone) waiting.Add("Landmarks"); else if (lmkNodes.Count == 0) empty.Add("Landmarks");

            if (allDone && !ReferenceEquals(scnNotesGraph, sc.Graph))
            {
                scnNotesGraph = sc.Graph;
                GD.Print("Landmarks: " + lmkNote);
                GD.Print("Metro flyover: " + mfoNote);
            }

            var parts = new List<string>();
            if (failed.Count > 0) parts.Add("FAILED: " + string.Join(", ", failed));
            if (waiting.Count > 0) parts.Add("Waiting: " + string.Join(", ", waiting));
            if (empty.Count > 0) parts.Add("Nothing placed: " + string.Join(", ", empty));
            string slow = fstWorstMs > 0 ? " | Forest slow: " + fstWorstName + " " + (int)fstWorstMs + " ms" : "";
            if (tsbNote.Length > 0) slow += " | " + tsbNote;
            if (hrdNote.Length > 0) slow += " | " + hrdNote;
            LrStart();
            return head + (parts.Count == 0 ? "Scenery ok" : string.Join(" | ", parts)) + slow;
        }
    }
}
