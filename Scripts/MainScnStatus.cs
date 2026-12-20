using Godot;

namespace TNBCY
{
    // v5.170 / APK 214: one line that tells which scenery steps have run (read only, changes nothing). BushAuto shows it at the top of the game screen.
    // FAILED = the step gave up (the embankment ground was not found, or the houses threw an error); wait = it has not started yet;
    // ok N = it ran and made N pieces (0 would mean it ran but found no free spot). The scenery steps depend on each other: houses, then walls, fences, streets, the corridor road and the landmarks.
    // v5.173 / APK 217: starts with the build number (Updater.ApkVersion) so a screenshot shows which build is running, and ends with the landmark note (lmkNote of MainSecLandmarks.cs):
    //    what was placed and, when a spot was refused, which rule refused it how many times.
    // v5.175 / APK 219: one more line, the metro flyover note (mfoNote of MainMetroFlyover.cs): where it was placed at km 0, or which rule refused the spots.
    public partial class Main
    {
        internal string ScnStatusText(out bool allDone)
        {
            allDone = false;
            string head = "TNBCY build " + Updater.ApkVersion + "\n";
            if (sc == null || sc.Graph == null) return head + "Scenery: waiting for the route";
            bool houses = !tsbOff && ReferenceEquals(tsbGraph, sc.Graph);
            allDone = embReady && houses && soDone && sfDone && scnStreetsDone && corDone && lmkDone;
            return head + "Scenery: Embankment " + (embReady ? "ok" : (embGiveUp ? "FAILED" : "wait"))
                + " | Houses " + (tsbOff ? "FAILED" : (houses ? "ok" : "wait"))
                + " | Walls " + (soDone ? "ok" : "wait")
                + " | Fences " + (sfDone ? "ok " + sfNodes.Count : "wait")
                + " | Streets " + (scnStreetsDone ? "ok " + scnNodes.Count : "wait")
                + " | Road " + (corDone ? "ok" : "wait")
                + " | Landmarks " + (lmkDone ? "ok " + lmkNodes.Count : "wait")
                + "\nLandmarks: " + lmkNote
                + "\nMetro flyover: " + mfoNote;
        }
    }
}
