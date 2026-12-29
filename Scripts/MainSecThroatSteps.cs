using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // The throat scenery of MainSecThroatScene.cs, spread over many frames: SpBuild used to run in one frame (about 0.55 s on the phone).
    // Same pieces and same random numbers. SpPreTick starts this build before SpTick would (SpTick waits 12 ticks, this one 6), and marks the
    // route as built, so SpTick only hides the old fences and walls. SpBuild and SpWall are then not used: change the wall loop here.
    // The Platform 10 wall of MainSecCoachTrim.cs (about 0.42 s in one frame) is built here too, at the end. A placeholder node in spExt tells
    // SpSouthExtend that the wall is there, so it only hides the old fences. SpBuildSouthExtension is then not used: change that wall here.
    public partial class Main
    {
        internal void SpPreTick()
        {
            if (!SpEnabled || sc == null || sc.Graph == null || !secDone || !sfDone || !soDone) return;
            if (ReferenceEquals(spGraph, sc.Graph) || spWait < 6) return;
            spGraph = sc.Graph; spWait = 0; spFence = null;
            foreach (var n in spNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
            spNodes.Clear();
            spExt = new Node(); AddChild(spExt); spNodes.Add(spExt); spExtFence = null;
            SpBuildSteps(sc.Graph);
        }

        async void SpBuildSteps(object graph)
        {
            try
            {
                if (!await BushFrame(graph)) return;
                spMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .95f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
                var pts = SpTrackPoints();
                var rng = new RandomNumberGenerator { Seed = 7231 };
                if (!await BushFrame(graph)) return;
                foreach (float side in new[] { -1f, 1f })
                {
                    int n = Mathf.CeilToInt((SpWallFrom - SpWallTo) / 10f) + 1;
                    var x = new float[n];
                    for (int i = 0; i < n; i++)
                    {
                        float z = SpWallFrom - i * 10f, edge = side < 0f ? -2.25f : 61.85f;
                        foreach (var k in pts)
                        {
                            if (Mathf.Abs(k.Value.Z - z) >= 16f) continue;
                            float kx = k.Value.X;
                            if (side < 0f && kx < edge && kx > -40f) edge = kx;
                            if (side > 0f && kx > edge && kx < 78f) edge = kx;
                        }
                        x[i] = edge;
                    }
                    var at = new Vector3[n];
                    for (int i = 0; i < n; i++)
                    {
                        float o = x[i];
                        for (int j = Mathf.Max(0, i - 2); j <= Mathf.Min(n - 1, i + 2); j++) o = side < 0f ? Mathf.Min(o, x[j]) : Mathf.Max(o, x[j]);
                        float end = Mathf.Clamp((n - 1 - i) / 5f, 0f, 1f);
                        at[i] = new Vector3(o + side * Mathf.Lerp(4.6f, SpWallGap, end), 0f, SpWallFrom - i * 10f);
                    }
                    if (!await BushFrame(graph)) return;

                    SurfaceTool st = null; int inChunk = 0;
                    ulong t0 = Time.GetTicksUsec();
                    for (int i = 0; i + 1 < n; i++)
                    {
                        Vector3 a = at[i], b = at[i + 1];
                        Vector3 dir = (b - a).Normalized(); float len = a.DistanceTo(b);
                        Vector3 nr = dir.Cross(Vector3.Up).Normalized(); if (nr.X * side > 0f) nr = -nr;
                        if (st == null) st = SpStart();
                        float h = Mathf.Lerp(SpWallLow, SpWallH, Mathf.Clamp((n - 2 - i) / 5f, 0f, 1f));
                        bool painted = i % 2 == 0 && h >= SpWallH - .01f;
                        Color cement = SpMul(new Color(.56f, .55f, .52f), rng.RandfRange(.88f, 1.1f));
                        Color face = painted ? SpMul(new Color(.24f, .62f, .52f), rng.RandfRange(.9f, 1.1f)) : cement;
                        SpRect(st, a, dir, nr, -.3f, cement, 0f, len, 0f, h);
                        SpRect(st, a, dir, nr, 0f, face, 0f, len, 0f, h);
                        for (float v = .5f; v < h; v += .5f) SpRect(st, a, dir, nr, .006f, SpMul(face, .82f), 0f, len, v, v + .025f);
                        if (painted) SpMural(st, a, dir, nr, (i / 2) % 4, rng);
                        SpRect(st, a, dir, nr, .12f, SpMul(cement, 1.12f), 0f, len, h - .14f, h);
                        SpRect(st, a, dir, nr, .15f, SpMul(cement, .8f), 0f, .4f, 0f, h + .2f);
                        for (int k = 0; k < 14; k++)
                        {
                            float u = rng.RandfRange(.3f, len - .3f), w = rng.RandfRange(.04f, .22f), drop = rng.RandfRange(.4f, h * .55f);
                            SpFace(st, a, dir, nr, .040f + k * .0004f, SpMul(face, rng.RandfRange(.45f, .7f)), new Vector2(u - w, h - .14f), new Vector2(u + w, h - .14f), new Vector2(u, h - .14f - drop));
                        }
                        SpPaintGreen(st, a, dir, nr, len, h, rng);
                        if (++inChunk >= 5) { SpAdd(st, 700f); st = null; inChunk = 0; }
                        if (Time.GetTicksUsec() - t0 > 6000UL) { if (!await BushFrame(graph)) return; t0 = Time.GetTicksUsec(); }
                    }
                    if (st != null) SpAdd(st, 700f);
                    if (!await BushFrame(graph)) return;
                }
                try { SpCoaches(pts); } catch (System.Exception ex) { GD.PrintErr("Old coaches: " + ex.Message); }
                if (!await BushFrame(graph)) return;
                try { SpBuildings(pts); } catch (System.Exception ex) { GD.PrintErr("Cabin and houses: " + ex.Message); }
                if (!await BushFrame(graph)) return;
                try { SpGreen(pts, rng); } catch (System.Exception ex) { GD.PrintErr("Tank and trees: " + ex.Message); }
                if (!await BushFrame(graph)) return;
                if (!await SpSouthSteps(graph)) return;
                try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Scenery anchors: " + ex.Message); }
            }
            catch (System.Exception ex) { GD.PrintErr("Throat scenery: " + ex.Message); }
        }

        // the Platform 10 wall, from the platform end to where the throat wall starts; false = the drive was left
        async System.Threading.Tasks.Task<bool> SpSouthSteps(object graph)
        {
            var pts = new List<Vector3>();
            ulong t0 = Time.GetTicksUsec();
            var edges = new List<TEdge>(sc.Graph.Edges.Values);
            foreach (var ed in edges)
            {
                if (ed == null || ed.Virtual || ed.Pts == null || ed.Pts.Count < 2) continue;
                for (float t = 0f; t <= ed.Length; t += 2f)
                {
                    Vector3 q = ed.PosAt(t);
                    if (q.Z < SpPlatEndZ + 40f && q.Z > SpWallFrom - 40f && q.X > 40f && q.X < 78f) pts.Add(q);
                }
                if (Time.GetTicksUsec() - t0 > 6000UL) { if (!await BushFrame(graph)) return false; t0 = Time.GetTicksUsec(); }
            }
            int n = Mathf.CeilToInt((SpPlatEndZ - SpWallFrom) / 10f) + 1;
            var x = new float[n];
            var z = new float[n];
            for (int i = 0; i < n; i++)
            {
                z[i] = Mathf.Max(SpWallFrom, SpPlatEndZ - i * 10f);
                x[i] = 61.85f;
                foreach (var q in pts) if (Mathf.Abs(q.Z - z[i]) < 16f && q.X > x[i]) x[i] = q.X;
            }
            var at = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float o = x[i];
                for (int j = Mathf.Max(0, i - 2); j <= Mathf.Min(n - 1, i + 2); j++) o = Mathf.Max(o, x[j]);
                at[i] = new Vector3(Mathf.Lerp(Mathf.Max(SpPlatBackX, o + SpWallGap), o + SpWallGap, Mathf.Clamp(i / 4f, 0f, 1f)), 0f, z[i]);
            }
            if (!await BushFrame(graph)) return false;
            var rng = new RandomNumberGenerator { Seed = 9157 };
            SurfaceTool st = null; int inChunk = 0;
            t0 = Time.GetTicksUsec();
            for (int i = 0; i + 1 < n; i++)
            {
                Vector3 a = at[i], b = at[i + 1];
                float len = a.DistanceTo(b); if (len < 2.5f) continue;
                Vector3 dir = (b - a) / len;
                Vector3 nr = dir.Cross(Vector3.Up).Normalized(); if (nr.X > 0f) nr = -nr;
                if (st == null) st = SpStart();
                bool painted = i % 2 == 0 && len > 9.5f;
                Color cement = SpMul(new Color(.56f, .55f, .52f), rng.RandfRange(.88f, 1.1f));
                Color face = painted ? SpMul(new Color(.24f, .62f, .52f), rng.RandfRange(.9f, 1.1f)) : cement;
                SpRect(st, a, dir, nr, -.3f, cement, 0f, len, 0f, SpWallH);
                SpRect(st, a, dir, nr, 0f, face, 0f, len, 0f, SpWallH);
                for (float v = .5f; v < SpWallH; v += .5f) SpRect(st, a, dir, nr, .006f, SpMul(face, .82f), 0f, len, v, v + .025f);
                if (painted) SpMural(st, a, dir, nr, (i / 2) % 4, rng);
                SpRect(st, a, dir, nr, .12f, SpMul(cement, 1.12f), 0f, len, SpWallH - .14f, SpWallH);
                SpRect(st, a, dir, nr, .15f, SpMul(cement, .8f), 0f, .4f, 0f, SpWallH + .2f);
                for (int k = 0; k < 14; k++)
                {
                    float u = rng.RandfRange(.1f, .9f) * len, w = rng.RandfRange(.04f, .22f), drop = rng.RandfRange(.4f, SpWallH * .55f);
                    SpFace(st, a, dir, nr, .040f + k * .0004f, SpMul(face, rng.RandfRange(.45f, .7f)), new Vector2(u - w, SpWallH - .14f), new Vector2(u + w, SpWallH - .14f), new Vector2(u, SpWallH - .14f - drop));
                }
                SpPaintGreen(st, a, dir, nr, len, SpWallH, rng);
                if (++inChunk >= 5) { SpAdd(st, 700f); st = null; inChunk = 0; }
                if (Time.GetTicksUsec() - t0 > 6000UL) { if (!await BushFrame(graph)) return false; t0 = Time.GetTicksUsec(); }
            }
            if (st != null) SpAdd(st, 700f);
            return true;
        }
    }
}
