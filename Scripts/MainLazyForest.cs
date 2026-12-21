using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Lazy Forest HD patches: the trees, shrubs, weeds and grass of the Forest HD pack (MainForestHD.cs) are made as MultiMeshes per 450 m patch.
    // Before, every patch of the whole route was a node in the scene from the moment it was planted, tens of thousands of instances for the whole route.
    // Now FstSpawnSliced only keeps the numbers of each patch (positions, sizes, tints: the same lists it always made) and the nodes of a patch are only made
    // when the camera is near enough to see the patch, and freed again when the camera has left:
    //   build when the patch centre is within (view distance of its plants x graphics scale + 350 m) of the camera, at most 2.7 km
    //   free  when it is 400 m beyond that
    // The view distance is the one the plants have always had (trees 1300 m, shrubs 600 m, tall grass 240 m, weeds 170 m, times the graphics scale),
    // so nothing that could be seen is missing. A patch that is built is the same as before: same models, materials, ranges, tints, and the embankment
    // marking, so the look does not change. Patches near the camera when they are planted are built over the next frames.
    // Not changed: which trees are planted, where, their size and tint (all decided by the Forest HD code).
    // The new-object checks of MainFeed.cs see every patch as it is built (ChildEnteredTree), so far-patch thinning (MainSmooth.cs) still applies to it.
    // The 2 km tiles (MainTiles.cs, TlsRescan) are told to leave these nodes alone (tlsKnown), because they are already made and freed here.
    //
    // FIX (Moula Ali): LfAdd drops every plant that stands on a Moula Ali road (MtOnRoad, MainMoulaliLife.cs), so no bush, grass or tree grows on the asphalt or the footpath.
    // The street trees of the town itself are planted with mtTreeBypass set, so they are kept.
    //
    // Switch off: set LfEnabled to false. Every patch is then a node from the start, as before (and TlsRescan puts them into the 2 km tiles).
    public partial class Main
    {
        const bool LfEnabled = true;
        const float LfPad = 350f, LfHyst = 400f, LfMaxIn = 2700f;      // patch half-diagonal allowance, free margin, farthest build distance
        const ulong LfTickMs = 4, LfTickGap = 250;                     // build time per frame, time between distance checks
        const int LfMaxFree = 3;                                       // patches freed per distance check

        sealed class LfPiece
        {
            public List<FstG>[] Arr; public List<FstModel> Models; public float Range; public Vector3 Ctr;
            public List<Node> Nodes;                           // null = not built
            public int Next;                                   // next plant type to make
        }
        readonly List<LfPiece> lfPieces = new List<LfPiece>();
        List<KeyValuePair<float, LfPiece>> lfQueue = new List<KeyValuePair<float, LfPiece>>();     // patches waiting to be built, nearest first
        ulong lfLast;

        float LfInDist(LfPiece p) { return Mathf.Min(p.Range * Mathf.Max(visScale, 1f) + LfPad, LfMaxIn); }

        // Called by FstSpawnSliced for each patch (all the models of one 450 m patch, one list of plants per model).
        void LfAdd(List<FstG>[] arr, List<FstModel> models, float range)
        {
            if (!mtTreeBypass && MoulaliStation.Applied)
                for (int m = 0; m < arr.Length; m++)
                {
                    var rl = arr[m];
                    if (rl != null && rl.Count > 0) rl.RemoveAll(g => MtOnRoad(g.T.Origin.X, g.T.Origin.Z));      // nothing grows on the Moula Ali roads
                }
            Vector3 sum = Vector3.Zero; int cnt = 0;
            for (int m = 0; m < arr.Length && m < models.Count; m++)
            {
                var l = arr[m]; if (l == null) continue;
                for (int i = 0; i < l.Count; i++) { sum += l[i].T.Origin; cnt++; }
            }
            if (cnt == 0) return;
            var p = new LfPiece { Arr = arr, Models = models, Range = range, Ctr = sum / cnt };
            lfPieces.Add(p);
            if (cam != null && StrmDist(cam.GlobalPosition, p.Ctr) < LfInDist(p)) lfQueue.Add(new KeyValuePair<float, LfPiece>(0f, p));       // near the camera: built from the next frame on
        }

        // Called every frame from FstOnFrame. Distances are checked 4 times a second; building goes on every frame, one plant type of one patch
        // at a time, so that a whole patch is never made in one frame (v5.134: that caused short freezes while driving).
        void LfTick()
        {
            if (lfPieces.Count == 0 || cam == null) return;
            ulong now = Time.GetTicksMsec();
            if (now - lfLast >= LfTickGap)
            {
                lfLast = now;
                Vector3 c = cam.GlobalPosition; int freed = 0;
                lfQueue.Clear();
                foreach (var p in lfPieces)
                {
                    float inD = LfInDist(p), d = StrmDist(c, p.Ctr);
                    if (p.Nodes != null && d > inD + LfHyst) { if (freed < LfMaxFree) { LfFree(p); freed++; } }
                    else if (d < inD && p.Next < p.Arr.Length && p.Next < p.Models.Count) lfQueue.Add(new KeyValuePair<float, LfPiece>(d, p));
                }
                lfQueue.Sort((a, b) => a.Key.CompareTo(b.Key));                 // nearest first
            }
            ulong t0 = Time.GetTicksMsec();
            while (lfQueue.Count > 0)
            {
                if (!LfStep(lfQueue[0].Value)) lfQueue.RemoveAt(0);
                if (Time.GetTicksMsec() - t0 >= LfTickMs) break;
            }
        }

        // Makes the next plant type of a patch. False when the patch is complete.
        bool LfStep(LfPiece p)
        {
            int count = Mathf.Min(p.Arr.Length, p.Models.Count);
            while (p.Next < count && (p.Arr[p.Next] == null || p.Arr[p.Next].Count == 0)) p.Next++;
            if (p.Next >= count) return false;
            int m = p.Next++;
            int before = GetChildCount();
            try
            {
                var l = p.Arr[m];
                var mm = MM(p.Models[m].Mesh, p.Models[m].Mat, l.Count, p.Range, true);
                for (int i = 0; i < l.Count; i++) { mm.SetInstanceTransform(i, l[i].T); mm.SetInstanceColor(i, l[i].C); }
            }
            catch (System.Exception ex) { GD.PrintErr("Forest patch: " + ex.Message); }
            int mid = GetChildCount();
            for (int i = before; i < mid; i++)
            {
                var g = GetChild(i) as GeometryInstance3D;
                if (g != null) { try { LzFixAnchor(g); } catch (System.Exception ex) { GD.PrintErr("Forest anchor: " + ex.Message); } }
            }
            FstMark(before, null);                  // already at ground height: the embankment pass must not lower them again
            int last = GetChildCount();
            if (p.Nodes == null) p.Nodes = new List<Node>();
            for (int i = before; i < last; i++)
            {
                var ch = GetChild(i); p.Nodes.Add(ch);
                if (ch is MultiMeshInstance3D) tlsKnown.Add(ch.GetInstanceId());      // the 2 km tiles must not take these as well
            }
            return p.Next < count;
        }

        void LfFree(LfPiece p)
        {
            if (p.Nodes == null) return;
            foreach (var n in p.Nodes)
            {
                try
                {
                    if (!GodotObject.IsInstanceValid(n)) continue;
                    var g = n as GeometryInstance3D;
                    if (g != null)
                    {
                        visibilityAnchors.Remove(g);
                        int ix = farNodes.LastIndexOf(g);                 // nodes made with Far() are in the quality list: take them out before they are freed
                        if (ix >= 0) { farNodes.RemoveAt(ix); farBase.RemoveAt(ix); }
                    }
                    n.QueueFree();
                }
                catch (System.Exception ex) { GD.PrintErr("Forest free: " + ex.Message); }
            }
            p.Nodes = null; p.Next = 0;
        }
    }
}
