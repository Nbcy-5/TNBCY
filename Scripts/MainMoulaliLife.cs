using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.165 / APK 209: life in the Moula Ali town (stage 6 of MtTownStep, MainMoulaliTown.cs).
    //  - Trees along the footpath of every road, two between every two electric poles, some missing.
    //  - Parked auto rickshaws (yellow, green, blue) and motorbikes (black, red, silver) along the roads, and a row of autos and bikes on the paved forecourt of the station.
    // SCENERY RULES: only beside the tracks (the roads of the zones), on the ground (EmbDepthAt), small groups with a visibility range (450 m cells). Everything is inside try / catch.
    //
    // FIX (trees): the street trees were three plain green spheres on a stick, so they looked nothing like the real trees of the rest of the route. They are now planted
    // with the Forest HD models (the same real trees as everywhere else, the smaller varieties so they suit a street). They are planted when the Forest HD models are loaded
    // (MtTreeTick, called from MlyTick); the plain spheres are only a fallback when the model files are missing.
    // FIX (plants on the road): the Forest HD scenery (trees, shrubs, hedges, weeds, grass) and the old palms knew nothing about the Moula Ali roads, so bushes and grass could
    // stand on the asphalt and the footpath. MtOnRoad() says where the roads are; MainLazyForest.cs (LfAdd) drops every Forest HD plant on a road, and MtClearJob removes
    // the palms and any old plants there.
    public partial class Main
    {
        // the three road zones of MainMoulaliTown.cs (MtInit): wall x, side (+1 east, -1 west), road distance from the wall, z from, z to
        static readonly float[][] MtRoadZones =
        {
            new[] { -221.2f, 1f, 9.5f, -6330f, -9380f },
            new[] { -322f, -1f, 7.3f, -6330f, -7530f },
            new[] { -268.5f, -1f, 7.3f, -7545f, -9380f }
        };
        const float MtRoadW = 6f, MtRoadMargin = 4.0f;      // road width, and how far the footpath and a safety margin reach beyond the far kerb

        List<Vector3> mtTreePts; bool mtTreesDone, mtTreeBypass; int mtTreeWait, mtClean;

        // true when (x, z) is on a Moula Ali road, its kerbs, its footpath or just beside them (nothing may grow there)
        internal static bool MtOnRoad(float x, float z)
        {
            if (!MoulaliStation.Applied) return false;
            foreach (var q in MtRoadZones)
            {
                if (z > q[3] + 4f || z < q[4] - 4f) continue;
                float near = q[0] + q[1] * q[2], far = near + q[1] * MtRoadW;
                float lo, hi;
                if (q[1] > 0f) { lo = near - 1.5f; hi = far + MtRoadMargin; }
                else { lo = far - MtRoadMargin; hi = near + 1.5f; }
                if (x >= lo && x <= hi) return true;
            }
            return false;
        }

        // an auto rickshaw: forward = +x, width along z. body = the colour of the lower body
        static ArrayMesh MtAutoMesh(Color body)
        {
            var st = MlyStart();
            Color blk = new Color(.08f, .08f, .09f), glass = new Color(.20f, .26f, .30f), seat = new Color(.14f, .10f, .08f), tyre = new Color(.06f, .06f, .06f);
            foreach (float zz in new[] { -.62f, .62f }) MtB(st, -1.15f, -.65f, 0f, .5f, zz - .08f, zz + .08f, tyre);       // rear wheels
            MtB(st, .85f, 1.35f, 0f, .5f, -.08f, .08f, tyre);                                                           // front wheel
            MtB(st, -1.3f, .5f, .3f, .85f, -.65f, .65f, body);                                                          // lower body
            MtB(st, .5f, 1.35f, .3f, 1.05f, -.35f, .35f, body);                                                         // nose
            MtB(st, .45f, .5f, .95f, 1.6f, -.4f, .4f, glass);                                                           // windscreen
            MtB(st, -1.2f, -.2f, .85f, 1.15f, -.6f, .6f, seat);                                                         // seat
            MtB(st, -1.35f, .5f, 1.6f, 1.72f, -.72f, .72f, blk);                                                        // roof
            foreach (float zz in new[] { -.66f, .66f }) { MtB(st, .4f, .46f, 1.15f, 1.6f, zz - .03f, zz + .03f, blk); MtB(st, -1.3f, -1.24f, 1.15f, 1.6f, zz - .03f, zz + .03f, blk); }
            MtB(st, -1.32f, -1.28f, 1.15f, 1.6f, -.66f, .66f, blk);                                                     // rear panel
            MtB(st, .62f, .68f, 1.05f, 1.35f, -.04f, .04f, blk);                                                        // handlebar post
            return st.Commit();
        }

        // a motorbike: forward = +x
        static ArrayMesh MtBikeMesh(Color c)
        {
            var st = MlyStart();
            Color blk = new Color(.07f, .07f, .08f), chrome = new Color(.70f, .72f, .74f);
            MtB(st, -.95f, -.35f, 0f, .6f, -.05f, .05f, blk);                                                           // rear wheel
            MtB(st, .45f, 1.05f, 0f, .6f, -.05f, .05f, blk);                                                            // front wheel
            MtB(st, -.5f, .35f, .45f, .75f, -.12f, .12f, c);                                                            // tank and body
            MtB(st, -.9f, -.15f, .75f, .86f, -.13f, .13f, blk);                                                         // seat
            MtB(st, .3f, .4f, .75f, 1.1f, -.04f, .04f, chrome);                                                         // fork
            MtB(st, .28f, .42f, 1.08f, 1.14f, -.38f, .38f, blk);                                                        // handlebar
            MtB(st, .42f, .5f, .85f, 1.0f, -.1f, .1f, chrome);                                                          // headlight
            return st.Commit();
        }

        // a primitive mesh (cylinder, sphere) as a plain ArrayMesh
        static ArrayMesh MtToArray(Mesh m)
        {
            var a = new ArrayMesh();
            a.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, m.SurfaceGetArrays(0));
            return a;
        }

        // the old plain tree (only used when the Forest HD model files are missing)
        void MtTreeAdd(Dictionary<long, List<Transform3D>> tc, Dictionary<long, List<KeyValuePair<Transform3D, Color>>> lc, Vector3 p, RandomNumberGenerator rng)
        {
            float h = rng.RandfRange(3.0f, 4.2f), r = rng.RandfRange(1.9f, 2.6f), t = rng.Randf();
            long key = ScKey(p.X, p.Z, 450f);
            List<Transform3D> tl; if (!tc.TryGetValue(key, out tl)) { tl = new List<Transform3D>(); tc[key] = tl; }
            tl.Add(new Transform3D(Basis.FromScale(new Vector3(1f, h, 1f)), p + new Vector3(0f, h * .5f, 0f)));
            List<KeyValuePair<Transform3D, Color>> ll; if (!lc.TryGetValue(key, out ll)) { ll = new List<KeyValuePair<Transform3D, Color>>(); lc[key] = ll; }
            Vector3[] cen = { new Vector3(0f, h + r * .35f, 0f), new Vector3(r * .55f, h + r * .05f, r * .25f), new Vector3(-r * .5f, h - r * .05f, -r * .35f) };
            float[] scl = { 1f, .72f, .68f };
            for (int i = 0; i < 3; i++)
            {
                float k = rng.RandfRange(.85f, 1.12f);
                Color col = new Color((.10f + .08f * t) * k, (.30f + .14f * t) * k, (.07f + .03f * t) * k, 1f);
                var b = Basis.FromScale(new Vector3(r * scl[i], r * scl[i] * .85f, r * scl[i]));
                ll.Add(new KeyValuePair<Transform3D, Color>(new Transform3D(b, p + cen[i]), col));
            }
        }

        // works out where the street trees stand (two between every two poles, some missing). They are planted later by MtTreeTick.
        void MtTrees()
        {
            var rng = new RandomNumberGenerator { Seed = 6165 };
            var pts = new List<Vector3>();
            foreach (var zn in mtZones)
            {
                float xT = zn.Bx + zn.D * (zn.Rn + 7.3f);
                for (float z0 = zn.Z0 - 20f; z0 > zn.Z1 + 20f; z0 -= 38f)
                    foreach (float off in new[] { 12.7f, 25.3f })
                    {
                        float z = z0 - off;
                        if (z < zn.Z1 + 6f) continue;
                        if (rng.Randf() < .22f) continue;
                        if (zn.D > 0f && z < -7225f && z > -7300f) continue;            // station entrance
                        var p = new Vector3(xT, 0f, z);
                        if (EmbDepthAt(p) > 1.5f) continue;
                        p.Y = -EmbDepthAt(p);
                        pts.Add(p);
                    }
            }
            mtTreePts = pts; mtTreesDone = false; mtTreeWait = 0;
            GD.Print("Moula Ali: " + pts.Count + " street trees planned (real Forest HD trees once the models are loaded)");
        }

        // fallback: the plain trees of v5.165 (no Forest HD model files)
        void MtTreesPlain()
        {
            if (mtTreePts == null) return;
            var rng = new RandomNumberGenerator { Seed = 6166 };
            var tc = new Dictionary<long, List<Transform3D>>(); var lc = new Dictionary<long, List<KeyValuePair<Transform3D, Color>>>();
            foreach (var p in mtTreePts) MtTreeAdd(tc, lc, p, rng);
            var trunkMesh = MtToArray(new CylinderMesh { TopRadius = .12f, BottomRadius = .2f, Height = 1f, RadialSegments = 8 });
            var leafMesh = MtToArray(new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 10, Rings = 6 });
            var trunkMat = new StandardMaterial3D { AlbedoColor = new Color(.30f, .20f, .12f), Roughness = 1f };
            var leafMat = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = 1f };
            foreach (var kv in tc)
            {
                var l = kv.Value; var mm = MM(trunkMesh, trunkMat, l.Count, 400f);
                for (int i = 0; i < l.Count; i++) mm.SetInstanceTransform(i, l[i]);
            }
            foreach (var kv in lc)
            {
                var l = kv.Value; var mm = MM(leafMesh, leafMat, l.Count, 400f, true);
                for (int i = 0; i < l.Count; i++) { mm.SetInstanceTransform(i, l[i].Key); mm.SetInstanceColor(i, l[i].Value); }
            }
            GD.Print("Moula Ali: " + mtTreePts.Count + " plain trees along the roads (Forest HD models not available)");
        }

        // the street trees as real Forest HD trees (the smaller varieties), planted as a sliced job like the rest of the Forest HD scenery
        IEnumerable<int> MtRealTrees()
        {
            var cands = new List<int>();
            for (int i = 0; i < fstTree.Count; i++) if (fstTree[i].D.H1 <= 14f) cands.Add(i);
            if (cands.Count == 0) for (int i = 0; i < fstTree.Count; i++) cands.Add(i);
            var cells = new Dictionary<long, List<FstG>[]>(); int n = 0;
            foreach (var p in mtTreePts)
            {
                float h1 = FstH(p, 5.3f, 401), h2 = FstH(p, 3.1f, 402), h3 = FstH(p, 7.9f, 403), h4 = FstH(p, 9.7f, 405);
                int mi = cands[Mathf.Min(cands.Count - 1, (int)(h1 * cands.Count))];
                FstModel m = fstTree[mi];
                float s = Mathf.Lerp(m.D.H0, m.D.H1, h2) / m.H;
                float maxS = 5.5f / (m.HalfW * .92f);                  // a street tree: its crown is not wider than about 11 m
                if (s > maxS) s = maxS;
                float wd = .92f + .16f * h4;
                var bs = new Basis(Vector3.Up, Mathf.Tau * h4) * Basis.FromScale(new Vector3(s * wd, s * (.94f + .14f * h1), s * wd));
                FstPut(cells, fstTree.Count, ScKey(p.X, p.Z, 450f), mi, new Transform3D(bs, new Vector3(p.X, p.Y - .1f, p.Z)), FstTint(h3, h1, .86f, 1.06f));
                n++;
                if ((n & 31) == 0) yield return 0;
            }
            mtTreeBypass = true;          // these trees stand on the footpath on purpose: MainLazyForest.cs must not drop them as road plants
            try { foreach (var step in FstSpawnSliced(cells, fstTree, FstTreeRange, null)) yield return step; }
            finally { mtTreeBypass = false; }
            GD.Print("Moula Ali: " + n + " real street trees planted");
        }

        // takes the palms and any other old plant (the ones the Forest HD swap has not replaced) off the roads, by shrinking them to nothing (the same mark the swap already skips).
        // It pauses by time (after about 3 ms of work), also while it is only skipping other objects, so it causes no long freeze.
        IEnumerable<int> MtClearJob()
        {
            var meshes = new List<Mesh>();
            if (scTree != null) foreach (var m in scTree) meshes.Add(m);
            if (scBush != null) foreach (var m in scBush) meshes.Add(m);
            if (natMesh != null) foreach (var m in natMesh) meshes.Add(m);
            if (bshMesh != null) foreach (var m in bshMesh) meshes.Add(m);
            var kids = GetChildren(); int step = 0, gone = 0;
            ulong t0 = Time.GetTicksUsec();
            for (int k = 0; k < kids.Count; k++)
            {
                if ((k & 31) == 0 && Time.GetTicksUsec() - t0 > 3000) { yield return 0; t0 = Time.GetTicksUsec(); }
                var mi = kids[k].AsGodotObject() as MultiMeshInstance3D;
                if (mi == null || !GodotObject.IsInstanceValid(mi) || mi.Multimesh == null || mi.Multimesh.Mesh == null) continue;
                if (!meshes.Contains(mi.Multimesh.Mesh)) continue;
                var mm = mi.Multimesh; if (mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D) continue;
                int cnt = mm.InstanceCount;
                for (int i = 0; i < cnt; i++)
                {
                    if ((++step & 63) == 0 && Time.GetTicksUsec() - t0 > 3000)
                    {
                        yield return 0; t0 = Time.GetTicksUsec();
                        if (!GodotObject.IsInstanceValid(mi)) break;
                    }
                    Transform3D t = mm.GetInstanceTransform(i);
                    if (t.Basis.Y.LengthSquared() < .0001f) continue;
                    Vector3 o = t.Origin;
                    if (MtOnRoad(o.X, o.Z)) { mm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.Zero), o)); gone++; }
                }
            }
            if (gone > 0) GD.Print("Moula Ali: " + gone + " plants taken off the roads");
        }

        // called twice a second from MlyTick
        internal void MtTreeTick()
        {
            if (!MoulaliStation.Applied) return;
            mtClean++;
            if (mtTreePts != null && !mtTreesDone)
            {
                mtTreeWait++;
                if (fstReady && fstTree.Count > 0) { if (fstQueue.Count == 0) { mtTreesDone = true; FstEnqueue(MtRealTrees()); } }
                else if ((fstDone && fstTree.Count == 0) || mtTreeWait > 900) { mtTreesDone = true; MtTreesPlain(); }
            }
            if (mtClean == 40 || mtClean == 140 || mtClean == 360 || mtClean == 800) FstEnqueue(MtClearJob());
        }

        void MtVehicles()
        {
            var rng = new RandomNumberGenerator { Seed = 7165 };
            Color[] ac = { new Color(.93f, .75f, .10f), new Color(.10f, .45f, .25f), new Color(.15f, .30f, .65f) };
            Color[] bc = { new Color(.12f, .12f, .13f), new Color(.70f, .12f, .12f), new Color(.60f, .62f, .65f) };
            var am = new ArrayMesh[3]; var bm = new ArrayMesh[3];
            var acell = new Dictionary<long, List<Transform3D>>[3]; var bcell = new Dictionary<long, List<Transform3D>>[3];
            for (int i = 0; i < 3; i++) { am[i] = MtAutoMesh(ac[i]); bm[i] = MtBikeMesh(bc[i]); acell[i] = new Dictionary<long, List<Transform3D>>(); bcell[i] = new Dictionary<long, List<Transform3D>>(); }
            int autos = 0, bikes = 0;

            void Put(Dictionary<long, List<Transform3D>>[] cells, Vector3 p, float yaw)
            {
                int v = rng.RandiRange(0, 2);
                long key = ScKey(p.X, p.Z, 450f);
                List<Transform3D> l; if (!cells[v].TryGetValue(key, out l)) { l = new List<Transform3D>(); cells[v][key] = l; }
                l.Add(new Transform3D(new Basis(Vector3.Up, yaw), p));
            }

            foreach (var zn in mtZones)
            {
                float xa = zn.Bx + zn.D * (zn.Rn + 4.6f), xb = zn.Bx + zn.D * (zn.Rn + 5.75f);
                for (float z = zn.Z0 - 30f - rng.RandfRange(0f, 40f); z > zn.Z1 + 20f; z -= rng.RandfRange(70f, 140f))
                {
                    if (zn.D > 0f && z < -7225f && z > -7300f) continue;
                    var p = new Vector3(xa, 0f, z); if (EmbDepthAt(p) > 1.5f) continue;
                    p.Y = -EmbDepthAt(p) + .07f;
                    Put(acell, p, (rng.Randf() < .5f ? 1f : -1f) * Mathf.Pi * .5f); autos++;
                }
                for (float z = zn.Z0 - 50f - rng.RandfRange(0f, 30f); z > zn.Z1 + 20f; z -= rng.RandfRange(35f, 80f))
                {
                    if (zn.D > 0f && z < -7225f && z > -7300f) continue;
                    var p = new Vector3(xb, 0f, z); if (EmbDepthAt(p) > 1.5f) continue;
                    p.Y = -EmbDepthAt(p) + .07f;
                    Put(bcell, p, (rng.Randf() < .5f ? 1f : -1f) * Mathf.Pi * .5f); bikes++;
                }
            }
            // the paved forecourt in front of the station (x -214.05 to -211.7, top at .08)
            const float zcS = -7262f, xFc = -212.9f;
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 5; i++)
                {
                    float z = zcS + side * (9f + i * 3.9f);
                    if (rng.Randf() < .2f) continue;
                    if (rng.Randf() < .7f) { Put(acell, new Vector3(xFc + rng.RandfRange(-.2f, .2f), .08f, z), (side < 0 ? 1f : -1f) * Mathf.Pi * .5f + rng.RandfRange(-.1f, .1f)); autos++; }
                    else { Put(bcell, new Vector3(xFc + rng.RandfRange(-.3f, .3f), .08f, z), Mathf.Pi * .5f); bikes++; }
                }
            var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = .8f };
            for (int v = 0; v < 3; v++)
            {
                foreach (var kv in acell[v]) { var l = kv.Value; var mm = MM(am[v], mat, l.Count, 400f); for (int i = 0; i < l.Count; i++) mm.SetInstanceTransform(i, l[i]); }
                foreach (var kv in bcell[v]) { var l = kv.Value; var mm = MM(bm[v], mat, l.Count, 300f); for (int i = 0; i < l.Count; i++) mm.SetInstanceTransform(i, l[i]); }
            }
            GD.Print("Moula Ali: " + autos + " autos and " + bikes + " bikes parked");
        }

        void MtLife()
        {
            try { MtTrees(); } catch (System.Exception ex) { GD.PrintErr("Moula Ali trees: " + ex.Message); }
            try { MtVehicles(); } catch (System.Exception ex) { GD.PrintErr("Moula Ali vehicles: " + ex.Message); }
        }
    }
}
