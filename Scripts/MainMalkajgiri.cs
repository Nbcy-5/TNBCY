using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // DRAFT (branch feature/malkajgiri-line): the earth embankment and the bridge of RAISED track.
    // A track edge is raised when its via points carry a third number, the height above the ground: [x, z, y] (see TrackGraph.Build).
    // The rails, ballast and sleepers follow the height by themselves (they are built from PosAt). This file adds what stands under them:
    //  - below MjBridgeMinY the track lies on an earth embankment with sloping sides down to the ground;
    //  - above it the track is carried by a concrete bridge deck with parapets and, every 24 m, a pier (a pier is left out where another track runs close by,
    //    so the line the bridge crosses stays free);
    //  - where the two meet, a cap closes the open end of the embankment.
    // Old edges are all flat (MaxY = 0), so nothing is built for them. Started from NtTick (twice a second), built once per track graph, inside try / catch,
    // ONE edge per tick (mjJobs).
    // v5.180: on the Malkajgiri flyover (edges mk_*, MalkajgiriLine.InFlyover) the generic piers are left out: the flyover has its own pillars and truss (MainRailFlyover.cs).
    // v5.192: beyond that flyover (MalkajgiriRaise.cs) the raised line stands on a wide solid embankment, one for both tracks, and the station on one flat mound.
    public partial class Main
    {
        object mjGraph;
        readonly Queue<System.Action> mjJobs = new Queue<System.Action>();
        const float MjBridgeMinY = 5.5f, MjSample = 4f, MjTopHalf = 2.2f, MjSlope = 1.6f, MjDeckHalf = 2.7f, MjDeckThick = .9f, MjPierEvery = 24f;
        const float MjPairHalf = 7.5f, MjStationHalf = 19f;

        // false = there is more to build: call again
        internal bool MjTick()
        {
            if (sc == null || sc.Graph == null) return false;
            if (!ReferenceEquals(mjGraph, sc.Graph))
            {
                mjGraph = sc.Graph; mjJobs.Clear();
                int n = 0;
                foreach (var e in sc.Graph.Edges.Values)
                {
                    if (e.Virtual || e.MaxY < .3f || MalkajgiriRaise.IsStationEdge(e.Id)) continue;
                    var edge = e;
                    mjJobs.Enqueue(() => { try { MjBuildEdge(edge); } catch (System.Exception ex) { GD.PrintErr("Raised track " + edge.Id + ": " + ex.Message); } });
                    n++;
                }
                if (MalkajgiriRaise.Raised)
                    mjJobs.Enqueue(() => { try { MjStationMound(); } catch (System.Exception ex) { GD.PrintErr("Malkajgiri station mound: " + ex.Message); } });
                if (n > 0) GD.Print("Raised track: embankment / bridge to build for " + n + " edge(s)");
            }
            if (mjJobs.Count > 0) mjJobs.Dequeue()();
            return mjJobs.Count == 0;
        }

        static void MjQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nrm, Color ca, Color cb, Color cc, Color cd)
        {
            VC(st, a, nrm, ca); VC(st, b, nrm, cb); VC(st, c, nrm, cc);
            VC(st, a, nrm, ca); VC(st, c, nrm, cc); VC(st, d, nrm, cd);
        }

        static StandardMaterial3D MjEarthMat() { return new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled }; }

        void MjBuildEdge(TEdge e)
        {
            var mat = MjEarthMat();
            int count = Mathf.Max(3, Mathf.CeilToInt(e.Length / MjSample) + 1);
            var P = new Vector3[count]; var R = new Vector3[count]; var D = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                float s = Mathf.Min(e.Length, i * MjSample);
                P[i] = e.PosAt(s); D[i] = e.DirAt(s); R[i] = Right(D[i]);
            }
            bool mk = e.Id.StartsWith("mk_"), upLine = e.Id.StartsWith("mk_u_");
            var solid = new bool[count - 1];
            var br = new bool[count - 1];
            for (int i = 0; i < count - 1; i++)
            {
                solid[i] = mk && MalkajgiriRaise.Solid((P[i] + P[i + 1]) * .5f);
                br[i] = !solid[i] && (P[i].Y + P[i + 1].Y) * .5f > MjBridgeMinY;
            }

            int i0 = 0;
            while (i0 < count - 1)
            {
                int i1 = Mathf.Min(count - 1, i0 + 36);      // pieces of about 144 m, hidden by distance
                var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
                bool any = false;
                for (int i = i0; i < i1; i++)
                {
                    if (P[i].Y < .3f && P[i + 1].Y < .3f) continue;
                    if (solid[i])
                    {
                        if (upLine) continue;                 // the Down line's embankment carries both tracks
                        float h = MalkajgiriLine.Half;
                        MjBank(st, P[i] + R[i] * h, R[i], P[i + 1] + R[i + 1] * h, R[i + 1], MjPairHalf, MjPairHalf);
                        if (i > 0 && !solid[i - 1]) MjBankEnd(st, P[i] + R[i] * h, R[i], D[i], MjPairHalf);     // closes it where the flyover ends
                        any = true;
                        continue;
                    }
                    if (br[i]) MjDeck(st, P[i], R[i], P[i + 1], R[i + 1]); else MjEmbank(st, P[i], R[i], P[i + 1], R[i + 1]);
                    any = true;
                    if (i + 1 < count - 1 && br[i] != br[i + 1] && !solid[i + 1]) MjCap(st, P[i + 1], R[i + 1], D[i + 1]);
                }
                if (any) { var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = mat }; AddChild(mi); Far(mi, 1800f); }
                i0 = i1;
            }

            // piers under the bridge deck
            var concrete = Mat(new Color(.58f, .57f, .54f));
            for (float s = MjPierEvery * .5f; s < e.Length; s += MjPierEvery)
            {
                Vector3 p = e.PosAt(s);
                if (p.Y <= MjBridgeMinY) continue;
                if (mk && (MalkajgiriLine.InFlyover(p) || MalkajgiriRaise.Solid(p))) continue;       // the flyover has its own pillars; the embankment needs none
                Vector3 d = e.DirAt(s);
                bool free = true;
                foreach (var o in sc.Graph.Edges.Values)
                    if (o != e && !o.Virtual && DistToPts(p, o.Pts) < 3.0f && Mathf.Abs(o.PosAt(0f).Y - p.Y) < 3f + p.Y) { if (o.MaxY < .3f) { free = false; break; } }
                if (!free) continue;
                float bottom = p.Y - .2f - MjDeckThick, h = bottom + .03f;
                if (h < .5f) continue;
                Box(this, new Vector3(p.X, -.03f + h * .5f, p.Z), Basis.LookingAt(d, Vector3.Up), new Vector3(1.6f, h, 1.2f), concrete);
            }
        }

        // one flat mound under the whole station: both platforms, the loop and the crossovers stand on it; it narrows to the pair width at both ends
        void MjStationMound()
        {
            const float Length = 960f, Step = 16f, Taper = 60f;
            var mat = MjEarthMat();
            Vector3 r = -MalkajgiriLine.StLeft;
            for (float from = 0f; from < Length; from += 160f)
            {
                var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
                for (float u = from; u < from + 160f && u < Length; u += Step)
                {
                    float u1 = Mathf.Min(u + Step, Length);
                    Vector3 p0 = MalkajgiriLine.StPoint(u, 0f), p1 = MalkajgiriLine.StPoint(u1, 0f);
                    p0.Y = p1.Y = MalkajgiriLine.DeckY;
                    float w0 = Mathf.Lerp(MjPairHalf, MjStationHalf, Mathf.Clamp(Mathf.Min(u, Length - u) / Taper, 0f, 1f));
                    float w1 = Mathf.Lerp(MjPairHalf, MjStationHalf, Mathf.Clamp(Mathf.Min(u1, Length - u1) / Taper, 0f, 1f));
                    MjBank(st, p0, r, p1, r, w0, w1);
                }
                var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = mat }; AddChild(mi); Far(mi, 1800f);
            }
        }

        // solid embankment with a flat earth top just under the ballast and sloping sides; p0 / p1 are on its centre line at rail level
        void MjBank(SurfaceTool st, Vector3 p0, Vector3 r0, Vector3 p1, Vector3 r1, float half0, float half1)
        {
            Color top = new Color(.46f, .36f, .26f), foot = new Color(.36f, .39f, .21f);
            float g = -.03f, ty0 = Mathf.Max(g, p0.Y - .27f), ty1 = Mathf.Max(g, p1.Y - .27f);
            float w0 = half0 + MjSlope * (ty0 - g), w1 = half1 + MjSlope * (ty1 - g);
            Vector3 c0 = new Vector3(p0.X, 0f, p0.Z), c1 = new Vector3(p1.X, 0f, p1.Z), up = Vector3.Up;
            Vector3 lt0 = c0 - r0 * half0 + up * ty0, lt1 = c1 - r1 * half1 + up * ty1, rt0 = c0 + r0 * half0 + up * ty0, rt1 = c1 + r1 * half1 + up * ty1;
            Vector3 lg0 = c0 - r0 * w0 + up * g, lg1 = c1 - r1 * w1 + up * g, rg0 = c0 + r0 * w0 + up * g, rg1 = c1 + r1 * w1 + up * g;
            Vector3 rr = (r0 + r1) * .5f;
            Vector3 nl = (-rr / MjSlope + up).Normalized(), nr = (rr / MjSlope + up).Normalized();
            MjQuad(st, lt0, rt0, rt1, lt1, up, top, top, top, top);
            MjQuad(st, lt0, lg0, lg1, lt1, nl, top, foot, foot, top);
            MjQuad(st, rt0, rg0, rg1, rt1, nr, top, foot, foot, top);
        }

        void MjBankEnd(SurfaceTool st, Vector3 p, Vector3 r, Vector3 d, float half)
        {
            Color top = new Color(.46f, .36f, .26f), foot = new Color(.36f, .39f, .21f);
            float g = -.03f, ty = p.Y - .27f;
            if (ty <= g + .1f) return;
            float w = half + MjSlope * (ty - g);
            Vector3 lt = new Vector3(p.X, ty, p.Z) - r * half, rt = new Vector3(p.X, ty, p.Z) + r * half;
            Vector3 lg = new Vector3(p.X, g, p.Z) - r * w, rg = new Vector3(p.X, g, p.Z) + r * w;
            MjQuad(st, lt, rt, rg, lg, -d, top, top, foot, foot);
        }

        // earth embankment: the crown lies just under the ballast, the two sides slope down to the ground
        void MjEmbank(SurfaceTool st, Vector3 p0, Vector3 r0, Vector3 p1, Vector3 r1)
        {
            Color top = new Color(.46f, .36f, .26f), foot = new Color(.36f, .39f, .21f);
            float ty0 = p0.Y - .2f, ty1 = p1.Y - .2f, g = -.03f;
            float w0 = MjTopHalf + MjSlope * (ty0 - g), w1 = MjTopHalf + MjSlope * (ty1 - g);
            Vector3 lt0 = new Vector3(p0.X, ty0, p0.Z) - r0 * MjTopHalf, lt1 = new Vector3(p1.X, ty1, p1.Z) - r1 * MjTopHalf;
            Vector3 rt0 = new Vector3(p0.X, ty0, p0.Z) + r0 * MjTopHalf, rt1 = new Vector3(p1.X, ty1, p1.Z) + r1 * MjTopHalf;
            Vector3 lg0 = new Vector3(p0.X, g, p0.Z) - r0 * w0, lg1 = new Vector3(p1.X, g, p1.Z) - r1 * w1;
            Vector3 rg0 = new Vector3(p0.X, g, p0.Z) + r0 * w0, rg1 = new Vector3(p1.X, g, p1.Z) + r1 * w1;
            Vector3 rr = (r0 + r1) * .5f;
            Vector3 nl = (-rr / MjSlope + Vector3.Up).Normalized(), nr = (rr / MjSlope + Vector3.Up).Normalized();
            MjQuad(st, lt0, lg0, lg1, lt1, nl, top, foot, foot, top);
            MjQuad(st, rt0, rg0, rg1, rt1, nr, top, foot, foot, top);
        }

        // concrete bridge deck with an underside, two side faces and two parapets
        void MjDeck(SurfaceTool st, Vector3 p0, Vector3 r0, Vector3 p1, Vector3 r1)
        {
            Color conc = new Color(.60f, .59f, .56f), dark = new Color(.38f, .37f, .35f), cap = new Color(.68f, .67f, .64f);
            float dt0 = p0.Y - .2f, dt1 = p1.Y - .2f, db0 = dt0 - MjDeckThick, db1 = dt1 - MjDeckThick;
            float pi = 2.55f, po = 2.75f, ph = 1.0f;
            Vector3 up = Vector3.Up; Vector3 rr = (r0 + r1) * .5f;
            Vector3 B0 = new Vector3(p0.X, 0f, p0.Z), B1 = new Vector3(p1.X, 0f, p1.Z);
            Vector3 tl0 = B0 - r0 * MjDeckHalf + up * dt0, tr0 = B0 + r0 * MjDeckHalf + up * dt0, tl1 = B1 - r1 * MjDeckHalf + up * dt1, tr1 = B1 + r1 * MjDeckHalf + up * dt1;
            Vector3 bl0 = B0 - r0 * MjDeckHalf + up * db0, br0 = B0 + r0 * MjDeckHalf + up * db0, bl1 = B1 - r1 * MjDeckHalf + up * db1, br1 = B1 + r1 * MjDeckHalf + up * db1;
            MjQuad(st, tl0, tr0, tr1, tl1, up, conc, conc, conc, conc);                  // top
            MjQuad(st, bl0, br0, br1, bl1, -up, dark, dark, dark, dark);                  // underside
            MjQuad(st, tl0, bl0, bl1, tl1, -rr, conc, dark, dark, conc);                  // left side
            MjQuad(st, tr0, br0, br1, tr1, rr, conc, dark, dark, conc);                   // right side
            foreach (float sd in new[] { -1f, 1f })
            {
                Vector3 ai0 = B0 + r0 * (sd * pi) + up * dt0, ao0 = B0 + r0 * (sd * po) + up * dt0, ai1 = B1 + r1 * (sd * pi) + up * dt1, ao1 = B1 + r1 * (sd * po) + up * dt1;
                Vector3 hu = up * ph;
                MjQuad(st, ai0, ai0 + hu, ai1 + hu, ai1, -rr * sd, conc, conc, conc, conc);   // inner face
                MjQuad(st, ao0, ao0 + hu, ao1 + hu, ao1, rr * sd, conc, conc, conc, conc);    // outer face
                MjQuad(st, ai0 + hu, ao0 + hu, ao1 + hu, ai1 + hu, up, cap, cap, cap, cap);   // top of the parapet
            }
        }

        // closes the open end of the embankment where the bridge deck begins (or ends)
        void MjCap(SurfaceTool st, Vector3 p, Vector3 r, Vector3 d)
        {
            Color top = new Color(.46f, .36f, .26f), foot = new Color(.36f, .39f, .21f);
            float ty = p.Y - MjDeckThick - .2f, g = -.03f;
            if (ty <= g + .1f) return;
            float w = MjTopHalf + MjSlope * (ty - g);
            Vector3 lt = new Vector3(p.X, ty, p.Z) - r * MjTopHalf, rt = new Vector3(p.X, ty, p.Z) + r * MjTopHalf;
            Vector3 lg = new Vector3(p.X, g, p.Z) - r * w, rg = new Vector3(p.X, g, p.Z) + r * w;
            MjQuad(st, lt, rt, rg, lg, d, top, top, foot, foot);
        }
    }
}
