using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Lazy sleepers: the sleeper pieces are built only near the train and freed again when the train has left.
    //
    // Why: the track has about 66,000 sleepers. BuildRealTrack made them in pieces of 40 sleepers (about 24 m), 6 MultiMesh nodes each
    // (full sleeper, middle sleeper, rail fittings, three far tiers) plus one visibility anchor node for each: roughly 20,000 nodes built at the
    // start and kept for the whole run. They were the biggest part of the start-up time and of the scene.
    //
    // Now BuildRealTrackTiled does everything BuildRealTrack did, but for the sleepers it only keeps the numbers of each piece (positions, shades,
    // fitting positions: a few MB). LzUpdate (called 4 times a second from TlsUpdate) builds the nodes of a piece when it is within LzIn metres
    // of the camera, nearest first, and frees them when it is beyond LzOut. A built piece is the same as before (same meshes, materials, distance
    // windows and anchors), so the track looks the same.
    //
    // Not lazy yet: rails, ballast, formation, overhead line, points, grass, trees and the rest of the scenery are still built at the start.
    //
    // Switch off: set LzEnabled to false. Every piece is then built straight away, as before.
    public partial class Main
    {
        const bool LzEnabled = true;
        const float LzIn = 2700f, LzOut = 3100f;               // build / free distance (the farthest sleeper tier ends at 2600 m)
        const int LzBudget = 40, LzFirstBudget = 600, LzMaxFree = 200;     // pieces built per tick; the first tick fills the area around the start

        sealed class LzPiece
        {
            public int N, IdxBase;
            public Transform3D[] T, F;
            public Color[] C;
            public Vector3 Ctr;
            public List<Node> Nodes;                           // null = not built
        }
        readonly List<LzPiece> lzPieces = new List<LzPiece>();
        bool lzReady, lzFirst = true;

        // The same as BuildRealTrack (MainRealTrack.cs); only the two sleeper-piece loops are replaced by LzAdd.
        void BuildRealTrackTiled()
        {
            RTMaterials();
            MakeTrackMeshes();
            RTV24Init();                                            // v24: N26-style sleeper and rail fastening
            RTV28Init();                                            // v28 base track materials
            RTV29Init();                                            // v29: rounded rail profile, muddy ballast, gently bowed sleepers
            RTFixJoints();                                          // v23: both pieces share one direction at every joint
            lzPieces.Clear(); lzReady = false; lzFirst = true;
            var min = new Vector3(1e9f, 0, 1e9f); var max = new Vector3(-1e9f, 0, -1e9f);
            var fanZones = RTFindFanZones();
            foreach (var e in sc.Graph.Edges.Values)
            {
                RTRibbons(e); RTFormation(e); RTGapFill(e);
                int cnt = Mathf.Max(1, Mathf.RoundToInt(e.Length / RTSleeperSpacing)); float slStep = e.Length / cnt;
                for (int c0 = 0; c0 < cnt; c0 += 220)
                {
                    int cn = Mathf.Min(220, cnt - c0);
                    var tl = new List<Transform3D>(); var cl = new List<Color>(); var fl = new List<Transform3D>();
                    for (int k = 0; k < cn; k++)
                    {
                        float st = (c0 + k + .5f) * slStep; if (st > e.Length) break;
                        if (RTInFanZone(e, st, fanZones)) continue;
                        var p = e.PosAt(st); var q = Basis.LookingAt(e.DirAt(st), Vector3.Up);
                        min = min.Min(p); max = max.Max(p); if ((c0 + k) % 60 == 0) trackPts.Add(p);
                        float shade = .86f + .24f * RTHash(c0 + k, 11, 3);
                        Vector3 sp = p + Vector3.Up * .345f;
                        tl.Add(Xf(q, sp, new Vector3(2.75f, .21f, .26f))); cl.Add(new Color(shade, shade * .99f, shade * .96f));
                        fl.Add(Xf(q, sp + q.Y * .1f - q.X * RailG, Vector3.One)); fl.Add(Xf(q, sp + q.Y * .1f + q.X * RailG, Vector3.One));
                    }
                    if (tl.Count == 0) continue;
                    for (int pb = 0; pb < tl.Count; pb += RTSleeperPiece)
                    {
                        int pn = Mathf.Min(RTSleeperPiece, tl.Count - pb);
                        var job = new LzPiece { N = pn, IdxBase = c0 + pb, T = tl.GetRange(pb, pn).ToArray(), C = cl.GetRange(pb, pn).ToArray(), F = fl.GetRange(pb * 2, pn * 2).ToArray() };
                        job.Ctr = (job.T[0].Origin + job.T[pn - 1].Origin) * .5f;
                        if (LzEnabled) lzPieces.Add(job); else LzBuild(job);
                    }
                }
                RTBuildOHE(e);                                       // v23: realistic 25 kV overhead line
            }
            foreach (var zone in fanZones) RTBuildFanSleepers(zone);
            foreach (var e in sc.Graph.Edges.Values) if (e.Turnout) BuildJoints(e);
            RTTurnouts();
            var c = (min + max) * .5f;
            var gm = new ShaderMaterial { Shader = new Shader { Code = RTGroundShader } };
            gm.SetShaderParameter("grass_tex", ProcTex.Grass()); gm.SetShaderParameter("dirt_tex", ProcTex.Dirt()); gm.SetShaderParameter("macro_tex", ProcTex.Macro());
            AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(max.X - min.X + 8000f, max.Z - min.Z + 8000f) }, MaterialOverride = gm, Position = new Vector3(c.X, -.03f, c.Z), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            RTScatter();
            lzReady = LzEnabled;
            GD.Print("Lazy sleepers: " + lzPieces.Count + " pieces kept as numbers, built near the train");
        }

        // Called from TlsUpdate (the 4-times-a-second tick).
        void LzUpdate()
        {
            if (!lzReady || cam == null || lzPieces.Count == 0) return;
            Vector3 c = cam.GlobalPosition; int freed = 0;
            var want = new List<KeyValuePair<float, LzPiece>>();
            foreach (var j in lzPieces)
            {
                float d = StrmDist(c, j.Ctr);
                if (j.Nodes == null) { if (d < LzIn) want.Add(new KeyValuePair<float, LzPiece>(d, j)); }
                else if (d > LzOut && freed < LzMaxFree) { LzFree(j); freed++; }
            }
            if (want.Count == 0) return;
            want.Sort((a, b) => a.Key.CompareTo(b.Key));                 // nearest first: the sleepers under the train come before the far ones
            int budget = lzFirst ? LzFirstBudget : LzBudget; lzFirst = false;
            for (int i = 0; i < want.Count && i < budget; i++) LzBuild(want[i].Value);
        }

        // Builds the nodes of one piece (the same nodes the old code made) and remembers them so they can be freed later.
        void LzBuild(LzPiece j)
        {
            int first = GetChildCount();
            try { LzMake(j); } catch (System.Exception ex) { GD.PrintErr("Sleeper piece: " + ex.Message); }
            int mid = GetChildCount();
            for (int i = first; i < mid; i++)
            {
                var g = GetChild(i) as GeometryInstance3D;
                if (g != null) { try { LzFixAnchor(g); } catch (System.Exception ex) { GD.PrintErr("Sleeper anchor: " + ex.Message); } }
            }
            int last = GetChildCount();
            j.Nodes = new List<Node>(last - first);
            for (int i = first; i < last; i++) j.Nodes.Add(GetChild(i));
        }

        void LzMake(LzPiece j)
        {
            var pSlp = RTMultiMeshLodColor(rtSleeperN26, matConcrete, j.N, 0f, RTSleeperNearRange);
            var pMid = RTMultiMeshLodColor(rtSleeperMid, matConcrete, j.N, RTSleeperNearRange, 150f);
            var pFit = RTMultiMeshLod(fitMesh, matFit, j.N * 2, 0f, 55f);
            for (int pk = 0; pk < j.N; pk++)
            {
                pSlp.SetInstanceTransform(pk, j.T[pk]); pSlp.SetInstanceColor(pk, j.C[pk]);
                pMid.SetInstanceTransform(pk, j.T[pk]); pMid.SetInstanceColor(pk, j.C[pk]);
                pFit.SetInstanceTransform(pk * 2, j.F[pk * 2]); pFit.SetInstanceTransform(pk * 2 + 1, j.F[pk * 2 + 1]);
            }
            var fNear = new List<Transform3D>(); var fMid = new List<Transform3D>(); var fFar = new List<Transform3D>();
            for (int pk = 0; pk < j.N; pk++)
            {
                int sleeperIndex = j.IdxBase + pk;
                if (sleeperIndex % 2 == 0) fNear.Add(j.T[pk]);
                if (sleeperIndex % 4 == 0) fMid.Add(j.T[pk]);
                if (sleeperIndex % 8 == 0) fFar.Add(j.T[pk]);
            }
            var mNear = RTMultiMeshLod(rtSleeperFar1, matConcrete, fNear.Count, 90f, 480f);
            for (int i = 0; i < fNear.Count; i++) mNear.SetInstanceTransform(i, fNear[i]);
            var mMid = RTMultiMeshLod(rtSleeperFar1, matConcrete, fMid.Count, 480f, 1250f);
            for (int i = 0; i < fMid.Count; i++) mMid.SetInstanceTransform(i, fMid[i]);
            var mFar = RTMultiMeshLod(rtSleeperFar2, matConcrete, fFar.Count, 1250f, 2600f);
            for (int i = 0; i < fFar.Count; i++) mFar.SetInstanceTransform(i, fFar[i]);
        }

        // The visibility anchor of a MultiMesh is made before its transforms are set (it sits at the origin), so put it at the real centre now.
        // This is what RefreshVisibilityAnchors does for the pieces built at the start.
        void LzFixAnchor(GeometryInstance3D g)
        {
            var bb = g.GetAabb(); if (bb.Size.LengthSquared() < 0.0001f) return;
            Vector3 pos = ToLocal(g.ToGlobal(bb.GetCenter()));
            Node3D a;
            if (visibilityAnchors.TryGetValue(g, out a) && GodotObject.IsInstanceValid(a)) a.Position = pos;
            else AnchorVisibility(g);
        }

        void LzFree(LzPiece j)
        {
            if (j.Nodes == null) return;
            foreach (var n in j.Nodes)
            {
                try
                {
                    if (!GodotObject.IsInstanceValid(n)) continue;
                    var g = n as GeometryInstance3D; if (g != null) visibilityAnchors.Remove(g);
                    n.QueueFree();
                }
                catch (System.Exception ex) { GD.PrintErr("Sleeper free: " + ex.Message); }
            }
            j.Nodes = null;
        }
    }
}
