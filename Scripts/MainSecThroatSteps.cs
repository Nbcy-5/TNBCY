using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // The throat scenery of MainSecThroatScene.cs, spread over many frames: SpBuild used to run in one frame (about 0.55 s on the phone).
    // Same pieces and same random numbers. SpPreTick starts this build before SpTick would (SpTick waits 12 ticks, this one 6), and marks the
    // route as built, so SpTick only hides the old fences and walls. SpBuild and SpWall are then not used: change the wall loop here.
    public partial class Main
    {
        internal void SpPreTick()
        {
            if (!SpEnabled || sc == null || sc.Graph == null || !secDone || !sfDone || !soDone) return;
            if (ReferenceEquals(spGraph, sc.Graph) || spWait < 6) return;
            spGraph = sc.Graph; spWait = 0; spFence = null;
            foreach (var n in spNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
            spNodes.Clear();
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
                try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Scenery anchors: " + ex.Message); }
            }
            catch (System.Exception ex) { GD.PrintErr("Throat scenery: " + ex.Message); }
        }
    }
}
