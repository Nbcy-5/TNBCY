using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.165 / APK 209: life in the Moula Ali town (stage 6 of MtTownStep, MainMoulaliTown.cs).
    //  - Trees along the footpath of every road, two between every two electric poles (a short trunk and three green crowns, all instanced), some missing.
    //  - Parked auto rickshaws (yellow, green, blue) and motorbikes (black, red, silver) along the roads, and a row of autos and bikes on the paved forecourt of the station.
    // SCENERY RULES: only beside the tracks (the roads of the zones), on the ground (EmbDepthAt), small groups with a visibility range (450 m cells). Everything is inside try / catch.
    public partial class Main
    {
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

        void MtTrees()
        {
            var rng = new RandomNumberGenerator { Seed = 6165 };
            var tc = new Dictionary<long, List<Transform3D>>(); var lc = new Dictionary<long, List<KeyValuePair<Transform3D, Color>>>();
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
                        MtTreeAdd(tc, lc, p, rng);
                    }
            }
            var trunkMesh = MtToArray(new CylinderMesh { TopRadius = .12f, BottomRadius = .2f, Height = 1f, RadialSegments = 8 });
            var leafMesh = MtToArray(new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 10, Rings = 6 });
            var trunkMat = new StandardMaterial3D { AlbedoColor = new Color(.30f, .20f, .12f), Roughness = 1f };
            var leafMat = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = 1f };
            int trees = 0;
            foreach (var kv in tc)
            {
                var l = kv.Value; var mm = MM(trunkMesh, trunkMat, l.Count, 400f);
                for (int i = 0; i < l.Count; i++) mm.SetInstanceTransform(i, l[i]);
                trees += l.Count;
            }
            foreach (var kv in lc)
            {
                var l = kv.Value; var mm = MM(leafMesh, leafMat, l.Count, 400f, true);
                for (int i = 0; i < l.Count; i++) { mm.SetInstanceTransform(i, l[i].Key); mm.SetInstanceColor(i, l[i].Value); }
            }
            GD.Print("Moula Ali: " + trees + " trees along the roads");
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
