using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Follow-ups to MainSecThroatScene.cs:
    //  - old coaches stay only at the rail ends (z below SpRakeFrom); coaches further along the tracks are hidden,
    //  - the painted wall beside the Platform 10 track is carried on from the throat to the platform end.
    public partial class BushAuto
    {
        public override void _Ready()
        {
            var timer = new Timer { WaitTime = 1.0, Autostart = true };
            timer.Timeout += () =>
            {
                var m = GetTree()?.CurrentScene as Main;
                if (m == null) return;
                Step("Coach trim", () => m.SpTrimCoaches());
                Step("Platform 10 wall", () => m.SpSouthExtend());
            };
            AddChild(timer);
        }
    }

    public partial class Main
    {
        const float SpRakeFrom = -1940f, SpPlatEndZ = -690f, SpPlatBackX = 70.8f;
        Node spExt, spExtFence;

        internal void SpTrimCoaches()
        {
            foreach (var n in spNodes)
            {
                var mi = n as MeshInstance3D;
                if (mi == null || !GodotObject.IsInstanceValid(mi) || mi.Mesh == null || !mi.Visible) continue;
                var size = mi.Mesh.GetAabb().Size;
                bool coach = size.X < 3.4f && size.Y < 4.1f && size.Z > 21f && size.Z < 23f;
                if (coach && mi.Position.Z > SpRakeFrom) mi.Visible = false;
            }
        }

        internal void SpSouthExtend()
        {
            // wait for the main scenery; build again if that was rebuilt (it frees all of spNodes)
            if (spNodes.Count == 0 || spMat == null) return;
            if (spExt == null || !GodotObject.IsInstanceValid(spExt) || !spNodes.Contains(spExt)) SpBuildSouthExtension();
            if (sfNodes.Count > 0 && sfNodes[0] != spExtFence)
            {
                spExtFence = sfNodes[0];
                foreach (var n in sfNodes) SpHideSouth(n as MultiMeshInstance3D);
                foreach (var n in soNodes) SpHideSouth(n as MultiMeshInstance3D);
            }
        }

        void SpHideSouth(MultiMeshInstance3D mi)
        {
            if (mi == null || !GodotObject.IsInstanceValid(mi) || mi.Multimesh == null) return;
            var mm = mi.Multimesh;
            for (int i = 0; i < mm.InstanceCount; i++)
            {
                var o = mm.GetInstanceTransform(i).Origin;
                if (o.Z > SpPlatEndZ || o.Z < SpWallFrom || o.X < 64f || o.X > 84f) continue;
                mm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * .001f), new Vector3(o.X, -20f, o.Z)));
            }
        }

        void SpBuildSouthExtension()
        {
            var pts = new List<Vector3>();
            foreach (var ed in sc.Graph.Edges.Values)
            {
                if (ed == null || ed.Virtual || ed.Pts == null || ed.Pts.Count < 2) continue;
                for (float t = 0f; t <= ed.Length; t += 2f)
                {
                    Vector3 q = ed.PosAt(t);
                    if (q.Z < SpPlatEndZ + 40f && q.Z > SpWallFrom - 40f && q.X > 40f && q.X < 78f) pts.Add(q);
                }
            }
            // points from the platform end to where the throat wall starts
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
                // over the first 40 m the wall comes in from the back edge of the platform
                at[i] = new Vector3(Mathf.Lerp(Mathf.Max(SpPlatBackX, o + SpWallGap), o + SpWallGap, Mathf.Clamp(i / 4f, 0f, 1f)), 0f, z[i]);
            }
            var rng = new RandomNumberGenerator { Seed = 9157 };
            SurfaceTool st = null; int inChunk = 0; spExt = null;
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
                if (++inChunk >= 5) { spExt = SpAdd(st, 700f); st = null; inChunk = 0; }
            }
            if (st != null) spExt = SpAdd(st, 700f);
            spExtFence = null;
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Platform 10 wall anchors: " + ex.Message); }
        }
    }
}
