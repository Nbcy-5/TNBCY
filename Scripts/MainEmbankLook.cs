using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.146 / APK 190: the embankment looks real. Everything here is added on top of MainEmbank.cs and MainBushes.cs (nothing of them is changed). Started by BushAuto (EmbExtraTick, twice a second).
    //  - The slope is covered with its own earth: red-brown laterite with patches of grass that get greener towards the foot. The edge of the level shoulder is a strip of grey gravel (the masts stand on it).
    //  - Poles and other single objects (masts, lamps, signs, huts) that stand on the lowered ground move down with the ground. Before, only the tree, bush and stone batches did, so poles beyond the shoulder floated.
    //    The scan goes on all the time, so pieces that the game builds later (when the train comes near) are lowered as well.
    //  - Hedges and banana plants on the slope sink a little into it (the low side of a bush no longer hangs in the air).
    //  - The Charlapalli to Ghatkesar stretch gets its hedge belts, wild grass and banana groups, the same as the first stretch.
    // v5.164 / APK 208: the slope of the first stretch (from the yard end to the road tunnel) is STONE PITCHED, as on a real city embankment: courses of dressed stone blocks with mortar joints,
    //    each block a little different, moss at the foot, and a short apron of the same stone along the toe. It is drawn by the same shader as the earth (vertex colour blue = 1 on the slope, the UV carries
    //    the distance along the line and down the slope), so it is no extra layer and cannot flicker; the joints are filtered by the pixel size and fade out with distance.
    // Every step is inside try / catch. If something fails, the earlier scene simply stays.
    public partial class Main
    {
        int embXLast, embXTick;
        bool embXFixDone, embXBushSeen, embXBushHadEmb;
        float embXPitchEnd = -1f;
        ShaderMaterial embXMat;
        readonly HashSet<ulong> embXSeen = new HashSet<ulong>();
        readonly HashSet<EmbPart> embXLook = new HashSet<EmbPart>();
        readonly HashSet<EmbPart> embXVeg = new HashSet<EmbPart>();
        readonly HashSet<string> embXErrs = new HashSet<string>();
        readonly List<Node> embXNodes = new List<Node>();

        // vertex colour: r = how far down the slope (0 top, 1 foot), g = 1 on the gravel shoulder, b = 1 where the slope is stone pitched. UV = (metres along the line, metres down the slope)
        const string EmbXShader = @"
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;
uniform sampler2D mud_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D macro_tex : filter_linear_mipmap, repeat_enable;
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
    vec2 uv = mod(wp.xz, 5000.0);
    vec3 t1 = texture(mud_tex, uv * 0.36).rgb;
    vec3 t2 = texture(mud_tex, uv * 0.06).rgb;
    vec3 m = texture(macro_tex, uv * 0.02).rgb;
    float fr = COLOR.r;
    float sh = COLOR.g;
    vec3 earth = t1 * (0.6 + 0.8 * t2) * vec3(1.9, 1.4, 1.0);
    float gr = smoothstep(0.30, 0.62, m.g * 0.75 + fr * 0.45 - 0.05);
    vec3 grass = vec3(0.10, 0.19, 0.035) * (0.65 + 0.7 * t2.g);
    vec3 col = mix(earth, grass, gr * 0.8);
    vec3 stone = vec3(0.34, 0.31, 0.27) * (0.5 + 1.1 * t1.r);
    col = mix(col, stone, sh);
    float pit = smoothstep(0.45, 0.6, COLOR.b);
    if (pit > 0.001) {
        vec2 g = UV / vec2(0.62, 0.30);
        float row = floor(g.y);
        g.x += fract(sin(row * 12.9898) * 43758.5453) + row * 0.5;
        vec2 cell = floor(g);
        vec2 f = fract(g);
        float hsh = fract(sin(dot(cell, vec2(12.9898, 78.233))) * 43758.5453);
        vec2 w = fwidth(g);
        float lx = 1.0 - smoothstep(0.035, 0.035 + w.x * 1.2 + 0.02, min(f.x, 1.0 - f.x));
        float ly = 1.0 - smoothstep(0.05, 0.05 + w.y * 1.2 + 0.02, min(f.y, 1.0 - f.y));
        float ln = max(lx, ly) * (1.0 - smoothstep(0.6, 1.4, max(w.x, w.y)));
        vec3 stn = mix(vec3(0.40, 0.36, 0.31), vec3(0.60, 0.56, 0.50), hsh) * (0.85 + 0.3 * t2.r);
        stn = mix(stn, vec3(0.13, 0.22, 0.07), smoothstep(0.3, 0.5, fr) * 0.55 * hsh);
        vec3 mor = vec3(0.50, 0.49, 0.46);
        col = mix(col, mix(stn, mor, ln), pit);
    }
    ALBEDO = col;
    ROUGHNESS = 0.97;
}";

        void EmbXErr(string what, System.Exception ex) { if (embXErrs.Add(what)) GD.PrintErr("Embankment " + what + ": " + ex.Message); }

        internal void EmbExtraTick()
        {
            if (!bshDone) { embXBushSeen = false; embXFixDone = false; embXVeg.Clear(); }
            else if (!embXBushSeen) { embXBushSeen = true; embXBushHadEmb = embReady && embParts.Count > 0; }
            if (!embReady || embParts.Count == 0)
            {
                if (embXLast != 0 || embXSeen.Count != 0 || embXNodes.Count != 0 || embXLook.Count != 0) EmbXReset();
                return;
            }
            try { EmbXLooks(); } catch (System.Exception ex) { EmbXErr("look", ex); }
            try { EmbXSinkScan(); } catch (System.Exception ex) { EmbXErr("poles", ex); }
            try { EmbXBushes(); } catch (System.Exception ex) { EmbXErr("bushes", ex); }
        }

        void EmbXReset()
        {
            foreach (var n in embXNodes) if (n != null && GodotObject.IsInstanceValid(n)) n.QueueFree();
            embXNodes.Clear(); embXSeen.Clear(); embXLook.Clear(); embXVeg.Clear();
            embXLast = 0; embXTick = 0; embXFixDone = false; embXPitchEnd = -1f;
        }

        // v5.164: how far along the line the stone pitching goes: up to 20 m past the road tunnel, or up to the km 3 post when there is no tunnel
        float EmbXPitchEndS()
        {
            try
            {
                var rc = new RouteCentre(sc.Graph);
                float t = SfTunnelS(rc);
                return t > 0f ? t + 20f : EmbDatum + 3000f;
            }
            catch (System.Exception ex) { EmbXErr("pitch end", ex); return EmbDatum + 3000f; }
        }

        // ------------------------------------------------------------------ earth slope and gravel shoulder
        void EmbXLooks()
        {
            if (embXMat == null)
            {
                var mt = RTMakeMudCement(256);
                embXMat = new ShaderMaterial { Shader = new Shader { Code = EmbXShader } };
                embXMat.SetShaderParameter("mud_tex", RTTexture(mt.Albedo, mt.Size, false));
                embXMat.SetShaderParameter("macro_tex", ProcTex.Macro());
            }
            foreach (var e in embParts)
            {
                if (!embXLook.Add(e)) continue;
                EmbXBuildLook(e);
                return;           // one stretch per tick, so the game does not stutter
            }
        }

        static void EmbXTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Color ca, Color cb, Color cc)
        {
            float cy = (b.Z - a.Z) * (c.X - b.X) - (b.X - a.X) * (c.Z - b.Z);
            if (cy > 0f) { Vector3 tp = b; b = c; c = tp; Vector3 tn = nb; nb = nc; nc = tn; Color tc = cb; cb = cc; cc = tc; }
            st.SetColor(ca); st.SetNormal(na); st.AddVertex(a);
            st.SetColor(cb); st.SetNormal(nb); st.AddVertex(b);
            st.SetColor(cc); st.SetNormal(nc); st.AddVertex(c);
        }

        // v5.164: the same with a UV for every corner (the stone pitching uses it)
        static void EmbXTriUv(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Color ca, Color cb, Color cc, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            float cy = (b.Z - a.Z) * (c.X - b.X) - (b.X - a.X) * (c.Z - b.Z);
            if (cy > 0f) { Vector3 tp = b; b = c; c = tp; Vector3 tn = nb; nb = nc; nc = tn; Color tc = cb; cb = cc; cc = tc; Vector2 tu = ub; ub = uc; uc = tu; }
            st.SetColor(ca); st.SetNormal(na); st.SetUV(ua); st.AddVertex(a);
            st.SetColor(cb); st.SetNormal(nb); st.SetUV(ub); st.AddVertex(b);
            st.SetColor(cc); st.SetNormal(nc); st.SetUV(uc); st.AddVertex(c);
        }

        void EmbXBuildLook(EmbPart e)
        {
            if (embXPitchEnd < 0f) embXPitchEnd = EmbXPitchEndS();
            float[] us = { -2.6f, -.6f, 0f, EmbSlope * .5f, EmbSlope, EmbSlope + 1.4f, EmbSlope + 2.6f };
            int m = us.Length; float uMax = us[m - 1];
            for (int first = 0; first + 1 < e.n; first += 250)
            {
                int last = Mathf.Min(e.n - 1, first + 250), cnt = last - first + 1;
                float sBase = e.s0 + first * EmbStep;
                var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
                bool any = false;
                for (int side = 0; side < 2; side++)
                {
                    var pts = new Vector3[cnt * m]; var nor = new Vector3[cnt * m]; var col = new Color[cnt * m]; var uvs = new Vector2[cnt * m]; var ok = new bool[cnt];
                    for (int k = 0; k < cnt; k++)
                    {
                        int i = first + k; float s = e.s0 + i * EmbStep, f = EmbFS(s, e.sa, e.sb);
                        ok[k] = f > .08f;
                        for (int j = 0; j < m; j++)
                        {
                            float u = us[j];
                            float lat = side == 0 ? e.hi[i] + u : e.lo[i] - u;
                            float dep = f * EmbProfile(Mathf.Max(u, 0f));
                            float ddu = u <= 0f ? 0f : f * (EmbProfile(u + .4f) - EmbProfile(Mathf.Max(u - .4f, 0f))) / .8f;
                            Vector3 p = e.pos[i] + e.rgt[i] * lat; p.Y = u <= 0f ? .012f : -.005f - dep;
                            Vector3 nn = (side == 0 ? e.rgt[i] : -e.rgt[i]) * ddu + Vector3.Up;
                            float gv = u <= -.6f ? 1f : (u >= 0f ? 0f : -u / .6f);
                            float pb = (u >= 0f && u <= EmbSlope + .001f && f > .6f && s <= embXPitchEnd) ? 1f : 0f;
                            pts[k * m + j] = p; nor[k * m + j] = nn.Normalized(); col[k * m + j] = new Color(Mathf.Clamp(u / uMax, 0f, 1f), gv, pb, 1f);
                            uvs[k * m + j] = new Vector2(s - sBase, u);
                        }
                    }
                    for (int k = 0; k + 1 < cnt; k++)
                    {
                        if (!ok[k] || !ok[k + 1]) continue;
                        for (int j = 0; j + 1 < m; j++)
                        {
                            int a = k * m + j, b = k * m + j + 1, c = (k + 1) * m + j + 1, d = (k + 1) * m + j;
                            EmbXTriUv(st, pts[a], pts[b], pts[c], nor[a], nor[b], nor[c], col[a], col[b], col[c], uvs[a], uvs[b], uvs[c]);
                            EmbXTriUv(st, pts[a], pts[c], pts[d], nor[a], nor[c], nor[d], col[a], col[c], col[d], uvs[a], uvs[c], uvs[d]);
                            any = true;
                        }
                    }
                }
                if (!any) continue;
                var mi = new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = embXMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 900f };
                AddChild(mi); embXNodes.Add(mi);
            }
        }

        // ------------------------------------------------------------------ poles and single objects go down with the ground
        int EmbXSinkMulti(MultiMeshInstance3D mmi, List<Aabb> zones)
        {
            if (mmi == null || mmi.Multimesh == null) return 0;
            if (!embSunk.Add(mmi.GetInstanceId())) return 0;
            var mm = mmi.Multimesh;
            if (mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D || mm.InstanceCount < 1) return 0;
            Vector3 off = mmi.Position;
            var ab = mmi.GetAabb();
            if (ab.Size.LengthSquared() > .0001f)
            {
                var g = new Aabb(ab.Position + off, ab.Size);
                if (!zones.Exists(z => g.Intersects(z))) return 0;
            }
            int moved = 0, cnt = mm.InstanceCount;
            for (int i = 0; i < cnt; i++)
            {
                Transform3D tr = mm.GetInstanceTransform(i);
                float d = EmbDepthAt(tr.Origin + off);
                if (d <= .003f) continue;
                tr.Origin = new Vector3(tr.Origin.X, tr.Origin.Y - d, tr.Origin.Z);
                mm.SetInstanceTransform(i, tr); moved++;
            }
            return moved;
        }

        int EmbXSinkNode(Node ch, List<Aabb> zones)
        {
            if (ch == null || !GodotObject.IsInstanceValid(ch)) return 0;
            var mmi = ch as MultiMeshInstance3D;
            if (mmi != null) return EmbXSinkMulti(mmi, zones);
            var mi = ch as MeshInstance3D;
            if (mi == null || mi.Mesh == null) return 0;
            if (!embXSeen.Add(mi.GetInstanceId())) return 0;
            if (mi.Mesh is PlaneMesh) return 0;
            Vector3 pos = mi.Position;
            if (pos.LengthSquared() < 4f) return 0;                 // a piece whose points are already world positions (node at 0,0,0) cannot be moved this way
            var ab = mi.GetAabb();
            if (ab.Size.X > 60f || ab.Size.Z > 60f) return 0;       // long pieces (track, walls) are not single objects
            bool inZone = false;
            foreach (var z in zones) if (z.HasPoint(pos)) { inZone = true; break; }
            if (!inZone) return 0;
            float d = EmbDepthAt(pos);
            if (d <= .003f) return 0;
            mi.Position = new Vector3(pos.X, pos.Y - d, pos.Z);
            return 1;
        }

        void EmbXSinkScan()
        {
            var zones = new List<Aabb>();
            foreach (var e in embParts) zones.Add(new Aabb(new Vector3(e.box.X, -60f, e.box.Y), new Vector3(e.box.Z, 120f, e.box.W)));
            int cc = GetChildCount(), moved = 0;
            if (cc < embXLast) embXLast = 0;
            int i0 = Mathf.Max(0, embXLast - 400), i1 = Mathf.Min(cc, embXLast + 500);
            for (int i = i0; i < i1; i++) moved += EmbXSinkNode(GetChild(i), zones);
            embXLast = i1;
            if (++embXTick % 8 == 0 && embXLast >= cc)
            {
                foreach (var tl in tlsTiles)
                    foreach (var gi in tl.Nodes)
                    {
                        var nd = gi as Node;
                        if (nd == null || !GodotObject.IsInstanceValid(nd) || nd.GetParent() != null) continue;
                        moved += EmbXSinkNode(nd, zones);
                    }
            }
            if (moved > 0)
            {
                try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { EmbXErr("anchors", ex); }
                GD.Print("Embankment: " + moved + " more poles and objects moved down with the ground");
            }
        }

        // ------------------------------------------------------------------ bushes on the slope
        // how far a bush must sink so that its downhill side does not hang in the air (0 on flat ground)
        float EmbXBushExtra(Vector3 p)
        {
            float d0 = EmbDepthAt(p), mx = d0, mn = d0;
            for (int k = 0; k < 4; k++)
            {
                Vector3 q = p + new Vector3(k == 0 ? .8f : (k == 1 ? -.8f : 0f), 0f, k == 2 ? .8f : (k == 3 ? -.8f : 0f));
                float dq = EmbDepthAt(q);
                if (dq > mx) mx = dq;
                if (dq < mn) mn = dq;
            }
            return Mathf.Clamp((mx - mn) * .5f, 0f, .35f);
        }

        // the hedges and banana plants that MainBushes.cs placed on the first stretch sink a little into the slope
        void EmbXBushFix()
        {
            int moved = 0;
            foreach (var n in bshNodes)
            {
                var mmi = n as MultiMeshInstance3D;
                if (mmi == null || !GodotObject.IsInstanceValid(mmi) || mmi.Multimesh == null) continue;
                var mm = mmi.Multimesh;
                if (ReferenceEquals(mm.Mesh, bshMesh[5])) continue;       // wild grass tufts stay as they are
                if (mm.TransformFormat != MultiMesh.TransformFormatEnum.Transform3D) continue;
                Vector3 off = mmi.Position; int cnt = mm.InstanceCount;
                for (int i = 0; i < cnt; i++)
                {
                    Transform3D tr = mm.GetInstanceTransform(i);
                    float ex = EmbXBushExtra(tr.Origin + off);
                    if (ex < .02f) continue;
                    tr.Origin = new Vector3(tr.Origin.X, tr.Origin.Y - ex, tr.Origin.Z);
                    mm.SetInstanceTransform(i, tr); moved++;
                }
            }
            if (moved > 0)
            {
                try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { EmbXErr("anchors", ex); }
                GD.Print("Embankment: " + moved + " bushes sunk into the slope");
            }
        }

        void EmbXBushes()
        {
            if (!bshDone || bshMesh == null || bshMat == null || sc == null || !ReferenceEquals(bshGraph, sc.Graph)) return;
            if (!embXFixDone) { embXFixDone = true; EmbXBushFix(); return; }
            int first = embXBushHadEmb ? 1 : 0;
            for (int i = first; i < embParts.Count; i++)
                if (embXVeg.Add(embParts[i])) { EmbXPartBushes(embParts[i], i); return; }
        }

        // hedge belts on the slope and at the foot, wild grass and banana groups for one stretch (the same as BushEmbankment in MainBushes.cs)
        void EmbXPartBushes(EmbPart e, int index)
        {
            var rng = new RandomNumberGenerator { Seed = 7146UL + (ulong)index };
            var grid = BwlTrackGrid(); var avoid = BushStacks(); var xings = BushCrossings();
            var items = new List<BushItem>(); var placed = new List<Vector3>();
            float sFrom = e.sa - 40f, sTo = e.sb + 40f;
            for (int side = 0; side < 2; side++)
            {
                for (int belt = 0; belt < 2; belt++)
                {
                    float s = sFrom + rng.RandfRange(0f, 7f); bool on = rng.Randf() < .7f; int left = rng.RandiRange(2, 8);
                    while (s < sTo)
                    {
                        if (left <= 0) { on = !on; left = on ? rng.RandiRange(3, 10) : rng.RandiRange(1, 3); }
                        left--;
                        float cur = s; s += 7.4f;
                        if (!on) continue;
                        int k = Mathf.Clamp(Mathf.RoundToInt((cur - e.s0) / EmbStep), 0, e.n - 1);
                        Vector3 d = e.dir[k], r = e.rgt[k];
                        float uo = belt == 0 ? rng.RandfRange(.8f, 2.0f) : rng.RandfRange(3.6f, 6.5f);
                        float lat = side == 0 ? e.hi[k] + uo : e.lo[k] - uo;
                        Vector3 p = e.pos[k] + r * lat; p.Y = 0f;
                        if (!BwlGridClear(grid, p, 3.8f) || BushNear(avoid, p, 8f) || BushNear(xings, p, 35f) || BushNear(placed, p, 5.5f)) continue;
                        Vector3 pg = p; pg.Y = -(EmbDepthAt(p) + EmbXBushExtra(p));
                        Basis bs = new Basis(Vector3.Up, rng.RandfRange(-.05f, .05f)) * Basis.LookingAt(d, Vector3.Up);
                        bs = bs * Basis.FromScale(new Vector3(rng.RandfRange(.95f, 1.2f), rng.RandfRange(.9f, 1.3f), 1f));
                        float g = rng.RandfRange(.86f, 1.12f);
                        items.Add(new BushItem { T = new Transform3D(bs, pg), Kind = rng.RandiRange(0, 3), C = new Color(g, g * 1.02f, g * .96f, 1f) });
                        placed.Add(p);
                    }
                }
                // wild grass on the shoulder, the slope and the foot of the slope
                for (float s = sFrom; s < sTo; s += 2.4f)
                {
                    if (rng.Randf() < .25f) continue;
                    int k = Mathf.Clamp(Mathf.RoundToInt((s - e.s0) / EmbStep), 0, e.n - 1);
                    float uo = rng.RandfRange(-.8f, 3.4f);
                    float lat = side == 0 ? e.hi[k] + uo : e.lo[k] - uo;
                    Vector3 p = e.pos[k] + e.rgt[k] * lat; p.Y = 0f;
                    if (!BwlGridClear(grid, p, 3.0f) || BushNear(avoid, p, 5f)) continue;
                    Vector3 pg = p; pg.Y = -EmbDepthAt(p);
                    float sz = rng.RandfRange(.8f, 1.5f), g = rng.RandfRange(.85f, 1.15f);
                    Basis bs = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(sz, sz * rng.RandfRange(.8f, 1.4f), sz));
                    items.Add(new BushItem { T = new Transform3D(bs, pg), Kind = 5, C = new Color(g, g, g, 1f) });
                }
                // banana groups out in the lowered field
                for (int gi = 0; gi < 7; gi++)
                {
                    float s = rng.RandfRange(e.sa - 20f, e.sb + 20f);
                    int k = Mathf.Clamp(Mathf.RoundToInt((s - e.s0) / EmbStep), 0, e.n - 1);
                    float uo = rng.RandfRange(6f, 24f);
                    float lat = side == 0 ? e.hi[k] + uo : e.lo[k] - uo;
                    Vector3 c = e.pos[k] + e.rgt[k] * lat; c.Y = 0f;
                    int cnt = rng.RandiRange(2, 4);
                    for (int q = 0; q < cnt; q++)
                    {
                        Vector3 p = c + new Vector3(rng.RandfRange(-2.2f, 2.2f), 0f, rng.RandfRange(-2.2f, 2.2f));
                        if (!BwlGridClear(grid, p, 6f) || BushNear(placed, p, 1.6f)) continue;
                        Vector3 pg = p; pg.Y = -EmbDepthAt(p);
                        float sz = rng.RandfRange(.85f, 1.25f), g = rng.RandfRange(.9f, 1.1f);
                        Basis bs = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(new Vector3(sz, sz * rng.RandfRange(.9f, 1.2f), sz));
                        items.Add(new BushItem { T = new Transform3D(bs, pg), Kind = 4, C = new Color(g, g, g, 1f) });
                        placed.Add(p);
                    }
                }
            }

            var cells = new Dictionary<long, List<BushItem>[]>();
            foreach (var it in items)
            {
                long ck = ScKey(it.T.Origin.X, it.T.Origin.Z, 450f);
                List<BushItem>[] cl;
                if (!cells.TryGetValue(ck, out cl)) { cl = new List<BushItem>[6]; for (int q = 0; q < 6; q++) cl[q] = new List<BushItem>(); cells[ck] = cl; }
                cl[it.Kind].Add(it);
            }
            int before = GetChildCount();
            foreach (var kv in cells)
                for (int q = 0; q < 6; q++)
                {
                    var l = kv.Value[q]; if (l.Count == 0) continue;
                    var mm = MM(bshMesh[q], bshMat, l.Count, q == 5 ? 220f : 450f, true);
                    for (int i = 0; i < l.Count; i++) { mm.SetInstanceTransform(i, l[i].T); mm.SetInstanceColor(i, l[i].C); }
                }
            for (int i = before; i < GetChildCount(); i++)
            {
                var ch = GetChild(i); bshNodes.Add(ch);
                if (ch is MultiMeshInstance3D) embSunk.Add(ch.GetInstanceId());       // already at the ground height
            }
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { EmbXErr("anchors", ex); }
            GD.Print("Embankment stretch " + (index + 1) + ": " + items.Count + " hedge pieces, grass tufts and banana plants");
        }
    }
}
