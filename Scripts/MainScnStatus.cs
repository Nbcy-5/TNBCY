using Godot;

namespace TNBCY
{
    // v5.170 / APK 214: one line that tells which scenery steps have run (read only, changes nothing). BushAuto shows it at the top of the game screen while a step is still waiting,
    // has failed, or for the first 30 seconds. FAILED = the step gave up (the embankment ground was not found, or the houses threw an error); wait = it has not started yet;
    // ok N = it ran and made N pieces (0 would mean it ran but found no free spot). The scenery steps depend on each other: houses, then walls, fences, streets, the corridor road and the landmarks.
    public partial class Main
    {
        internal string ScnStatusText(out bool allDone)
        {
            allDone = false;
            if (sc == null || sc.Graph == null) return "Scenery: waiting for the route";
            bool houses = !tsbOff && ReferenceEquals(tsbGraph, sc.Graph);
            allDone = embReady && houses && soDone && sfDone && scnStreetsDone && corDone && lmkDone;
            return "Scenery: Embankment " + (embReady ? "ok" : (embGiveUp ? "FAILED" : "wait"))
                + " | Houses " + (tsbOff ? "FAILED" : (houses ? "ok" : "wait"))
                + " | Walls " + (soDone ? "ok" : "wait")
                + " | Fences " + (sfDone ? "ok " + sfNodes.Count : "wait")
                + " | Streets " + (scnStreetsDone ? "ok " + scnNodes.Count : "wait")
                + " | Road " + (corDone ? "ok" : "wait")
                + " | Landmarks " + (lmkDone ? "ok " + lmkNodes.Count : "wait");
        }
    }
}
