using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.101: more tree and bush varieties, and extra trees and bushes scattered round the line.
    //   trees  : 4 new shapes next to the 5 of MainScenery2: broad oak, airy open-crown tree with visible branches, dense oval tree that reaches the ground,
    //            linden / rain tree (tall straight trunk, yellow-green dome). The old trees get the new shapes too (see ScTreeVariant).
    //   bushes : 3 new shapes: light flowering shrub, long low hedge row, tall dense round shrub.
    //   extra  : about 1500 more trees and 2600 more bushes in groves and patches, never closer than 11 m (trees) or 8.5 m (bushes) to any track,
    //            and away from the stations. Same textures, season colours and quality ranges as the other scenery. If anything fails the old scenery stays.
    public partial class Main
    {
        const int ScTreeKinds = 9, ScBushKinds = 6;

        static void ScTreeExtra(SurfaceTool st, int v)
        {
            Color top = new Color(1f, 1f, .97f), bot = new Color(.58f, .66f, .58f), wh = Colors.White, bark = new Color(1f, .96f, .92f);
            switch (v)
            {
                case 5:     // broad oak: short thick trunk, very wide rounded crown
                    ScPrism(st, new Vector3(0f, 0f, 0f), new Vector3(.1f, 2.3f, 0f), .42f, .30f, 7, bark);
                    ScPrism(st, new Vector3(.1f, 2.0f, 0f), new Vector3(-1.9f, 3.7f, .7f), .22f, .12f, 5, bark);
                    ScPrism(st, new Vector3(.1f, 2.0f, 0f), new Vector3(2.0f, 3.8f, -.6f), .22f, .12f, 5, bark);
                    ScPrism(st, new Vector3(.1f, 2.0f, 0f), new Vector3(.2f, 4.0f, 1.6f), .20f, .11f, 5, bark);
                    ScBlob(st, new Vector3(0f, 5.2f, 0f), new Vector3(3.5f, 2.6f, 3.3f), 4, 9, .17f, 61, top, bot, ScVA0, ScVA1, 3f, false);
                    ScBlob(st, new Vector3(-2.5f, 4.3f, .9f), new Vector3(2.0f, 1.6f, 2.0f), 3, 7, .2f, 62, top, bot, ScVA0, ScVA1, 2f, false);
                    ScBlob(st, new Vector3(2.6f, 4.5f, -.8f), new Vector3(2.1f, 1.7f, 2.0f), 3, 7, .2f, 63, top, bot, ScVA0, ScVA1, 2f, false);
                    ScBlob(st, new Vector3(.4f, 6.0f, 1.7f), new Vector3(2.1f, 1.5f, 2.0f), 3, 7, .2f, 64, top, bot, ScVA0, ScVA1, 2f, false);
                    ScRing(st, new Vector3(0f, 5.0f, 0f), 3.3f, 7, 1.2f, 1.0f, .2f, wh);
                    break;
                case 6:     // airy open-crown tree: forked trunk, visible limbs, separate leaf clumps at the tips
                    {
                        Color atop = new Color(1f, 1f, .90f), abot = new Color(.62f, .70f, .56f);
                        ScPrism(st, new Vector3(0f, 0f, 0f), new Vector3(.2f, 3.0f, 0f), .36f, .22f, 6, bark);
                        ScPrism(st, new Vector3(.2f, 2.8f, 0f), new Vector3(-2.6f, 5.0f, .9f), .20f, .07f, 5, bark);
                        ScPrism(st, new Vector3(.2f, 2.8f, 0f), new Vector3(2.7f, 5.2f, -.8f), .20f, .07f, 5, bark);
                        ScPrism(st, new Vector3(.2f, 2.8f, 0f), new Vector3(.3f, 5.4f, 2.6f), .18f, .07f, 5, bark);
                        ScPrism(st, new Vector3(.2f, 2.8f, 0f), new Vector3(-.2f, 5.6f, -2.5f), .18f, .07f, 5, bark);
                        ScPrism(st, new Vector3(.2f, 2.8f, 0f), new Vector3(.2f, 6.4f, 0f), .16f, .07f, 5, bark);
                        ScBlob(st, new Vector3(-2.7f, 5.4f, .9f), new Vector3(1.7f, 1.2f, 1.7f), 3, 6, .22f, 65, atop, abot, ScVA0, ScVA1, 2f, false);
                        ScBlob(st, new Vector3(2.8f, 5.6f, -.8f), new Vector3(1.7f, 1.2f, 1.7f), 3, 6, .22f, 66, atop, abot, ScVA0, ScVA1, 2f, false);
                        ScBlob(st, new Vector3(.3f, 5.8f, 2.7f), new Vector3(1.6f, 1.2f, 1.6f), 3, 6, .22f, 67, atop, abot, ScVA0, ScVA1, 2f, false);
                        ScBlob(st, new Vector3(-.2f, 6.0f, -2.6f), new Vector3(1.6f, 1.2f, 1.6f), 3, 6, .22f, 68, atop, abot, ScVA0, ScVA1, 2f, false);
                        ScBlob(st, new Vector3(.2f, 6.9f, 0f), new Vector3(1.8f, 1.3f, 1.8f), 3, 6, .22f, 69, atop, abot, ScVA0, ScVA1, 2f, false);
                        ScRing(st, new Vector3(.1f, 5.6f, 0f), 2.6f, 6, 1.1f, .9f, .3f, wh);
                    }
                    break;
                case 7:     // dense oval tree that reaches nearly to the ground
                    {
                        Color dtop = new Color(.92f, 1f, .92f), dbot = new Color(.48f, .58f, .48f);
                        ScPrism(st, new Vector3(0f, 0f, 0f), new Vector3(0f, 1.2f, 0f), .30f, .25f, 5, bark);
                        ScBlob(st, new Vector3(0f, 3.7f, 0f), new Vector3(2.4f, 3.5f, 2.3f), 4, 8, .15f, 71, dtop, dbot, ScVA0, ScVA1, 3f, false);
                        ScBlob(st, new Vector3(0f, 1.7f, 0f), new Vector3(2.5f, 1.8f, 2.5f), 3, 8, .18f, 72, dtop, dbot, ScVA0, ScVA1, 3f, false);
                        ScBlob(st, new Vector3(0f, 6.6f, 0f), new Vector3(1.5f, 1.7f, 1.5f), 3, 6, .2f, 73, dtop, dbot, ScVA0, ScVA1, 2f, false);
                        ScRing(st, new Vector3(0f, 3.5f, 0f), 2.2f, 7, 1.1f, 1.2f, .1f, wh);
                    }
                    break;
                default:    // 8: linden / rain tree: tall straight trunk, big yellow-green dome
                    {
                        Color ltop = new Color(1f, 1f, .78f), lbot = new Color(.66f, .72f, .50f);
                        ScPrism(st, new Vector3(0f, 0f, 0f), new Vector3(0f, 3.2f, 0f), .34f, .20f, 6, bark);
                        ScPrism(st, new Vector3(0f, 2.8f, 0f), new Vector3(-1.4f, 4.4f, .5f), .15f, .08f, 5, bark);
                        ScPrism(st, new Vector3(0f, 2.8f, 0f), new Vector3(1.4f, 4.6f, -.5f), .15f, .08f, 5, bark);
                        ScBlob(st, new Vector3(0f, 6.1f, 0f), new Vector3(3.0f, 3.0f, 3.0f), 4, 9, .15f, 81, ltop, lbot, ScVA0, ScVA1, 3f, false);
                        ScBlob(st, new Vector3(-1.9f, 5.1f, .7f), new Vector3(1.7f, 1.5f, 1.7f), 3, 7, .2f, 82, ltop, lbot, ScVA0, ScVA1, 2f, false);
                        ScBlob(st, new Vector3(1.9f, 5.4f, -.7f), new Vector3(1.7f, 1.5f, 1.7f), 3, 7, .2f, 83, ltop, lbot, ScVA0, ScVA1, 2f, false);
                        ScRing(st, new Vector3(0f, 5.8f, 0f), 3.0f, 6, 1.2f, 1.0f, .4f, wh);
                    }
                    break;
            }
        }

        static void ScBushExtra(SurfaceTool st, int v)
        {
            Color top = new Color(1f, 1f, .97f), bot = new Color(.58f, .66f, .58f), wh = Colors.White;
            if (v == 3)         // light flowering shrub: two lobes, yellow-green
            {
                Color lt = new Color(1f, 1f, .80f), lb = new Color(.65f, .72f, .50f);
                ScBlob(st, new Vector3(0f, .7f, 0f), new Vector3(1.0f, .8f, 1.0f), 3, 7, .22f, 91, lt, lb, ScVA0, ScVA1, 2f, false);
                ScBlob(st, new Vector3(.7f, .5f, .4f), new Vector3(.65f, .55f, .65f), 3, 6, .22f, 92, lt, lb, ScVA0, ScVA1, 1f, false);
                ScRing(st, new Vector3(0f, .8f, 0f), .9f, 4, .6f, .5f, .1f, wh);
            }
            else if (v == 4)    // long low hedge row, about 8 m long
            {
                for (int k = -1; k <= 1; k++)
                    ScBlob(st, new Vector3(k * 2.1f, .8f, 0f), new Vector3(1.55f, .85f, 1.0f), 3, 7, .2f, 94 + k, top, bot, ScVA0, ScVA1, 2f, false);
                ScRing(st, new Vector3(0f, .9f, 0f), 1.0f, 4, .7f, .5f, .3f, wh);
            }
            else                // 5: tall dense round shrub
            {
                Color dt = new Color(.92f, 1f, .92f), db = new Color(.50f, .60f, .50f);
                ScBlob(st, new Vector3(0f, 1.1f, 0f), new Vector3(1.0f, 1.2f, 1.0f), 3, 7, .2f, 96, dt, db, ScVA0, ScVA1, 2f, false);
                ScBlob(st, new Vector3(.5f, .6f, -.3f), new Vector3(.7f, .6f, .7f), 3, 6, .2f, 97, dt, db, ScVA0, ScVA1, 1f, false);
                ScRing(st, new Vector3(0f, 1.0f, 0f), .8f, 4, .6f, .8f, .5f, wh);
            }
        }

        // random points round the line: never closer than minTrack to any track of the graph (all tracks, sidings included) or than minStation to a station,
        // at least spacing apart, and gathered in groves (noise) with a few lone ones (groveBias)
        List<Vector3> ScScatterPoints(ulong seed, int target, int maxTries, float minTrack, float minStation, float rMin, float rMax, float spacing, float groveBias)
        {
            var pts = new List<Vector3>();
            if (trackPts.Count == 0 || sc == null) return pts;
            minTrack = Mathf.Min(minTrack, 11.5f);
            var samples = new Dictionary<long, List<Vector3>>();
            foreach (var e in sc.Graph.Edges.Values)
                for (float s = 0f; s <= e.Length; s += 6f)
                {
                    Vector3 p = e.PosAt(s); long key = ScKey(p.X, p.Z, 12f);
                    List<Vector3> l; if (!samples.TryGetValue(key, out l)) { l = new List<Vector3>(); samples[key] = l; }
                    l.Add(p);
                }
            var stp = new List<Vector3>();
            foreach (var stn in sc.Graph.Stations) if (stn != null && stn.Edge != null) stp.Add(stn.Edge.PosAt(Mathf.Clamp(stn.Offset, 0f, stn.Edge.Length)));
            var taken = new Dictionary<long, List<Vector3>>(); float cell = Mathf.Max(spacing, 1f);
            var rng = new RandomNumberGenerator { Seed = seed };
            for (int tries = 0; tries < maxTries && pts.Count < target; tries++)
            {
                var tp = trackPts[rng.RandiRange(0, trackPts.Count - 1)];
                float ang = rng.RandfRange(0f, Mathf.Tau), r = rMin + (rMax - rMin) * rng.Randf() * rng.Randf();
                var p = new Vector3(tp.X + Mathf.Cos(ang) * r, 0f, tp.Z + Mathf.Sin(ang) * r);
                if (ScNoise(p.X * .012f, p.Z * .012f, (int)seed) < .42f && rng.Randf() > groveBias) continue;
                int cx = Mathf.FloorToInt(p.X / 12f), cz = Mathf.FloorToInt(p.Z / 12f); bool bad = false;
                for (int dx = -1; dx <= 1 && !bad; dx++)
                    for (int dz = -1; dz <= 1 && !bad; dz++)
                    {
                        List<Vector3> l; if (!samples.TryGetValue(ScKeyI(cx + dx, cz + dz), out l)) continue;
                        foreach (var q in l) if (StrmDist(p, q) < minTrack) { bad = true; break; }
                    }
                if (bad) continue;
                foreach (var q in stp) if (StrmDist(p, q) < minStation) { bad = true; break; }
                if (bad) continue;
                int tx = Mathf.FloorToInt(p.X / cell), tz = Mathf.FloorToInt(p.Z / cell);
                for (int dx = -1; dx <= 1 && !bad; dx++)
                    for (int dz = -1; dz <= 1 && !bad; dz++)
                    {
                        List<Vector3> l; if (!taken.TryGetValue(ScKeyI(tx + dx, tz + dz), out l)) continue;
                        foreach (var q in l) if (StrmDist(p, q) < spacing) { bad = true; break; }
                    }
                if (bad) continue;
                List<Vector3> tl; long tk = ScKeyI(tx, tz); if (!taken.TryGetValue(tk, out tl)) { tl = new List<Vector3>(); taken[tk] = tl; }
                tl.Add(p); pts.Add(p);
            }
            return pts;
        }

        static int ScPick(RandomNumberGenerator rng, float[] w)
        {
            float h = rng.Randf(), acc = 0f;
            for (int k = 0; k < w.Length; k++) { acc += w[k]; if (h < acc) return k; }
            return w.Length - 1;
        }

        void ScBuildExtraTrees()
        {
            if (scTree == null || scLeafMat == null) return;
            var pts = ScScatterPoints(21UL, 1500, 60000, 11f, 200f, 12f, 160f, 7f, .12f);
            if (pts.Count == 0) return;
            var rng = new RandomNumberGenerator { Seed = 22 };
            float[] w = { .10f, .07f, .08f, .04f, .08f, .17f, .15f, .14f, .17f };
            float[] vs = { 1f, 1.05f, .78f, .8f, .95f, 1.1f, 1.05f, .95f, 1f };
            var cells = new Dictionary<long, List<ScInst>[]>();
            foreach (var p in pts)
            {
                int kind = ScPick(rng, w);
                float s = rng.RandfRange(.85f, 1.4f) * vs[kind];
                var basis = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(s * rng.RandfRange(.92f, 1.08f), s * rng.RandfRange(.90f, 1.15f), s * rng.RandfRange(.92f, 1.08f)));
                Color col = ScTint(new Color(rng.RandfRange(.10f, .24f), rng.RandfRange(.30f, .46f), .12f));
                long ck = ScKey(p.X, p.Z, 450f);
                List<ScInst>[] cl; if (!cells.TryGetValue(ck, out cl)) { cl = ScLists(ScTreeKinds); cells[ck] = cl; }
                cl[kind].Add(new ScInst { T = new Transform3D(basis, p), C = col });
            }
            foreach (var kv in cells)
                for (int v = 0; v < ScTreeKinds; v++) ScSpawn(scTree[v], scLeafMat, kv.Value[v], 1100f, true);
        }

        void ScBuildExtraBushes()
        {
            if (scBush == null || scLeafMat == null) return;
            var pts = ScScatterPoints(31UL, 2600, 60000, 8.5f, 120f, 8f, 110f, 3.5f, .18f);
            if (pts.Count == 0) return;
            var rng = new RandomNumberGenerator { Seed = 32 };
            float[] w = { .20f, .15f, .10f, .17f, .20f, .18f };
            var cells = new Dictionary<long, List<ScInst>[]>();
            foreach (var p in pts)
            {
                int kind = ScPick(rng, w);
                float s = kind == 4 ? rng.RandfRange(.9f, 1.3f) : rng.RandfRange(.9f, 1.7f);
                var basis = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(s, s * rng.RandfRange(.85f, 1.2f), s));
                Color col = ScTint(new Color(rng.RandfRange(.10f, .22f), rng.RandfRange(.32f, .46f), .12f));
                long ck = ScKey(p.X, p.Z, 450f);
                List<ScInst>[] cl; if (!cells.TryGetValue(ck, out cl)) { cl = ScLists(ScBushKinds); cells[ck] = cl; }
                cl[kind].Add(new ScInst { T = new Transform3D(basis, p), C = col });
            }
            foreach (var kv in cells)
                for (int v = 0; v < ScBushKinds; v++) ScSpawn(scBush[v], scLeafMat, kv.Value[v], 420f, true);
        }
    }
}
