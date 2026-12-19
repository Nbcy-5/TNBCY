using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.159: the town around Moula Ali.
    //  - A medium station building on the Up side (platform 2, east), because the Down side (west) has the loco shed and the yard. It stands between the two foot over bridges,
    //    half on platform 2 against its back wall and half outside it: a verandah on columns over the platform, the station name on the tower and on the verandah,
    //    windows and doors, a flat roof with parapet and water tanks, and a portico with steps and a paved forecourt on the road side.
    //  - Both ends of the station (the throats and the stretch behind the platform walls, z -6330 to -9380) get: a road with kerbs, footpath, worn centre line and street lamps,
    //    electric poles with cross arms and wires, a boundary of nine kinds of walls and fences (the kinds of MainSecFences.cs) and houses, flats, shops, sheet roof huts and godowns in many colours.
    //  - East side: road east of the platform wall line, two rows of buildings. West side: behind the yard (x = -322) for the yard stretch, and next to the wall line (x = -268.5) south of the yard.
    // SCENERY RULES (SCENERY_RULES.txt): only beside the tracks (every row is within 60 m of a track), never between tracks (ScnBetweenTracks on every fence piece and house),
    // on the ground (EmbDepthAt), small groups with a visibility range, built over several ticks (MlyTick -> MtTownStep) so there is no hitch.
    // v5.161: build fix (the Godot C# property is VertexColorIsSrgb, not VertexColorIsSRGB).
    // v5.165 / APK 209: the town looks more real.
    //  - ROADS: built from flat strips that never overlap (no shimmer far away: the old centre line lay 1.5 cm above the asphalt and the pieces overlapped), with dusty edges, darker worn wheel tracks,
    //    edge lines, a dashed centre line, and a zebra crossing in front of the station entrance.
    //  - HOUSES: a weathering shader (MtHouseShader): every house has its own tint, damp and moss at the foot, rain streaks, dirty roofs. Side windows, air conditioner boxes and roof dishes on the houses,
    //    and signboards with text on the shops (Label3D, visible up to 110 m).
    //  - Trees, parked autos and bikes and a row of autos on the station forecourt: MainMoulaliLife.cs (stage 6 of MtTownStep).
    // Everything is inside try / catch.
    public partial class Main
    {
        sealed class MtZone { public float Bx, D, Rn, Z0, Z1, FrontA, FrontB; public float[][] Fence, NoHouse; public int Seed; }

        bool mtEnabled; int mtStage;
        List<MtZone> mtZones;
        ArrayMesh[] mtHouseMesh, mtFenceMesh; StandardMaterial3D mtMat, mtRoadMat; ShaderMaterial mtFenceMat, mtHouseMat;

        // lateral edges of the 13 strips of the road (metres from the near edge) and how dark each one is: 0 and 12 dusty edges, 1 and 11 edge lines, 6 the dashed centre line, 3 and 9 worn wheel tracks
        static readonly float[] MtBandO = { 0f, .35f, .5f, .9f, 1.5f, 2.2f, 2.92f, 3.08f, 3.8f, 4.5f, 5.1f, 5.5f, 5.65f, 6f };
        static readonly float[] MtBandK = { 1f, 1f, 1f, .8f, 1f, 1f, 1f, 1f, 1f, .8f, 1f, 1f, 1f };
        const float MtZebraA = -7261f, MtZebraB = -7264f;       // the zebra crossing in front of the station entrance (zone 0 only)

        // weathered houses: vertex colour (sRGB) plus per-house tint, damp and moss at the foot, rain streaks, dirty roofs
        const string MtHouseShader = @"
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;
varying vec3 wp;
varying vec3 wn;
varying float seed;
void vertex() {
    wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
    seed = fract(sin(dot(MODEL_MATRIX[3].xz, vec2(12.9898, 78.233))) * 43758.5453);
}
float hs(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
float vn(vec2 p) { vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hs(i), hs(i + vec2(1.0, 0.0)), f.x), mix(hs(i + vec2(0.0, 1.0)), hs(i + vec2(1.0, 1.0)), f.x), f.y); }
void fragment() {
    vec3 c0 = COLOR.rgb;
    vec3 lin = mix(pow((c0 + 0.055) / 1.055, vec3(2.4)), c0 / 12.92, step(c0, vec3(0.04045)));
    float up = step(0.7, abs(wn.y));
    float vert = 1.0 - up;
    float u = abs(wn.x) > abs(wn.z) ? wp.z : wp.x;
    float y = wp.y;
    float n1 = vn(vec2(u * 1.7, y * 1.7));
    vec3 c = lin * (0.88 + 0.22 * seed) * (0.92 + 0.16 * n1);
    float st = vn(vec2(u * 4.0, y * 0.18 + seed * 10.0));
    c = mix(c, c * vec3(0.62, 0.60, 0.56), smoothstep(0.55, 0.85, st) * 0.55 * vert);
    float damp = (1.0 - smoothstep(0.0, 1.1 + seed * 0.6, y)) * vert;
    c = mix(c, c * vec3(0.52, 0.56, 0.46), damp * 0.7);
    float moss = (1.0 - smoothstep(0.2, 0.8, y)) * smoothstep(0.45, 0.7, vn(vec2(u * 5.0, y * 4.0))) * vert;
    c = mix(c, vec3(0.10, 0.20, 0.06), moss * 0.6);
    c = mix(c, c * vec3(0.70, 0.68, 0.62), up * 0.55 * vn(wp.xz * 0.6));
    ALBEDO = c;
    ROUGHNESS = 0.95;
}";

        // ------------------------------------------------------------------ tick
        void MtTownStep()
        {
            if (!mtEnabled || mtStage >= 6) return;
            int s = mtStage++;
            try
            {
                if (s == 0) { MtInit(); MtStation(); }
                else if (s == 1) MtZoneBuild(mtZones[0]);
                else if (s == 2) MtZoneHouses(mtZones[0]);
                else if (s == 3) { MtZoneBuild(mtZones[1]); MtZoneHouses(mtZones[1]); }
                else if (s == 4) { MtZoneBuild(mtZones[2]); MtZoneHouses(mtZones[2]); }
                else if (s == 5) MtLife();
                try { RefreshVisibilityAnchors(); } catch (System.Exception) { }
                if (s == 5) GD.Print("Moula Ali town built: station building, roads, lamps, poles, fences, houses, trees and vehicles at both ends");
            }
            catch (System.Exception ex) { GD.PrintErr("Moula Ali town step " + s + ": " + ex.Message); }
        }

        void MtInit()
        {
            mtMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = .92f };
            mtRoadMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = .93f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            mtHouseMat = new ShaderMaterial { Shader = new Shader { Code = MtHouseShader } };
            mtFenceMat = new ShaderMaterial { Shader = new Shader { Code = SfShader } };
            mtFenceMesh = new ArrayMesh[SfStyles];
            for (int i = 0; i < SfStyles; i++) mtFenceMesh[i] = SfMake(i);
            // six kinds of buildings in four colour schemes each
            Color[] wall = { new Color(.89f, .84f, .68f), new Color(.93f, .82f, .45f), new Color(.62f, .76f, .86f), new Color(.90f, .66f, .66f), new Color(.66f, .84f, .72f),
                             new Color(.88f, .58f, .32f), new Color(.92f, .91f, .88f), new Color(.70f, .70f, .68f), new Color(.72f, .66f, .86f), new Color(.62f, .34f, .26f) };
            Color[] acc = { new Color(.15f, .36f, .70f), new Color(.50f, .16f, .16f), new Color(.14f, .50f, .30f), new Color(.88f, .50f, .12f), new Color(.30f, .22f, .50f), new Color(.75f, .15f, .20f) };
            mtHouseMesh = new ArrayMesh[24];
            var r = new System.Random(5159);
            for (int t = 0; t < 6; t++)
                for (int v = 0; v < 4; v++)
                {
                    Color w = wall[r.Next(wall.Length)], a = acc[r.Next(acc.Length)];
                    Color trim = r.Next(2) == 0 ? new Color(.94f, .93f, .90f) : a;
                    mtHouseMesh[t * 4 + v] = MtHouse(t, w, trim, a, 100 + t * 10 + v);
                }
            mtZones = new List<MtZone>
            {
                new MtZone { Bx = -221.2f, D = 1f, Rn = 9.5f, Z0 = -6330f, Z1 = -9380f, FrontA = 17.7f, FrontB = 34f, Seed = 11,
                             Fence = new[] { new[] { -6330f, -6858f }, new[] { -7806f, -9380f } }, NoHouse = new[] { new[] { -7210f, -7335f } } },
                new MtZone { Bx = -322f, D = -1f, Rn = 7.3f, Z0 = -6330f, Z1 = -7530f, FrontA = 15.5f, FrontB = float.NaN, Seed = 23,
                             Fence = new[] { new[] { -6330f, -7530f } }, NoHouse = new float[0][] },
                new MtZone { Bx = -268.5f, D = -1f, Rn = 7.3f, Z0 = -7545f, Z1 = -9380f, FrontA = 15.5f, FrontB = 34f, Seed = 37,
                             Fence = new[] { new[] { -7806f, -9380f } }, NoHouse = new float[0][] }
            };
        }

        // ------------------------------------------------------------------ small mesh helpers
        static void MtB(SurfaceTool st, float x0, float x1, float y0, float y1, float z0, float z1, Color c)
        {
            MlyAddBox(st, new Vector3((x0 + x1) * .5f, (y0 + y1) * .5f, (z0 + z1) * .5f), new Vector3(x1 - x0, y1 - y0, z1 - z0), c);
        }

        static Color MtK(Color c, float k) { return new Color(Mathf.Min(1f, c.R * k), Mathf.Min(1f, c.G * k), Mathf.Min(1f, c.B * k)); }

        // a window on a face that looks towards +x (x = the wall surface): frame, glass and a sill
        static void MtWin(SurfaceTool st, float x, float y, float z, float w, float h, Color dark, Color frame)
        {
            MtB(st, x, x + .08f, y - h * .5f - .07f, y + h * .5f + .07f, z - w * .5f - .07f, z + w * .5f + .07f, frame);
            MtB(st, x + .08f, x + .10f, y - h * .5f, y + h * .5f, z - w * .5f, z + w * .5f, dark);
            MtB(st, x, x + .22f, y - h * .5f - .13f, y - h * .5f - .05f, z - w * .5f - .12f, z + w * .5f + .12f, frame);
        }

        // v5.165: a window on a side face that looks towards sgn * z (the face plane is at z), at x
        static void MtSideWin(SurfaceTool st, float x, float y, float z, float w, float h, float sgn, Color dark, Color frame)
        {
            float a = z, b = z + sgn * .08f, c2 = z + sgn * .10f, d = z + sgn * .22f;
            MtB(st, x - w * .5f - .07f, x + w * .5f + .07f, y - h * .5f - .07f, y + h * .5f + .07f, Mathf.Min(a, b), Mathf.Max(a, b), frame);
            MtB(st, x - w * .5f, x + w * .5f, y - h * .5f, y + h * .5f, Mathf.Min(b, c2), Mathf.Max(b, c2), dark);
            MtB(st, x - w * .5f - .12f, x + w * .5f + .12f, y - h * .5f - .13f, y - h * .5f - .05f, Mathf.Min(a, d), Mathf.Max(a, d), frame);
        }

        // v5.165: a satellite dish on a short pole on the roof
        static void MtDish(SurfaceTool st, float x, float y, float z, Color pole, Color dish)
        {
            MtB(st, x - .05f, x + .05f, y, y + 1.1f, z - .05f, z + .05f, pole);
            MlyAddBox(st, new Vector3(x, y + 1.25f, z), new Vector3(.1f, .9f, .9f), new Basis(Vector3.Back, .5f), dish);
        }

        // parapet round a flat roof (top of the roof slab at y)
        static void MtParapet(SurfaceTool st, float x0, float x1, float y, float z0, float z1, Color c)
        {
            MtB(st, x1 - .2f, x1 + .02f, y, y + .5f, z0, z1, c);
            MtB(st, x0 - .02f, x0 + .2f, y, y + .5f, z0, z1, c);
            MtB(st, x0, x1, y, y + .5f, z0 - .02f, z0 + .2f, c);
            MtB(st, x0, x1, y, y + .5f, z1 - .2f, z1 + .02f, c);
        }

        // gable roof with its ridge along z; the body spans x from -D to 0 (the front face is at x = 0), the walls end at height H
        static void MtGable(SurfaceTool st, float D, float W, float H, float rise, Color roof, Color wall)
        {
            float half = D * .5f + .35f, ang = Mathf.Atan2(rise, half), L = Mathf.Sqrt(half * half + rise * rise), rx = -D * .5f;
            MlyAddBox(st, new Vector3(rx + half * .5f, H + rise * .5f + .03f, 0f), new Vector3(L, .07f, W + .5f), new Basis(Vector3.Back, -ang), roof);
            MlyAddBox(st, new Vector3(rx - half * .5f, H + rise * .5f + .03f, 0f), new Vector3(L, .07f, W + .5f), new Basis(Vector3.Back, ang), roof);
            MtB(st, rx - .1f, rx + .1f, H + rise, H + rise + .08f, -W * .5f - .25f, W * .5f + .25f, MtK(roof, .8f));
            for (int j = 0; j < 5; j++)
            {
                float wj = D * (1f - (j + .5f) / 5f) * .98f, y0 = H + j * rise / 5f, y1 = H + (j + 1) * rise / 5f;
                MtB(st, rx - wj * .5f, rx + wj * .5f, y0, y1, -W * .5f - .02f, -W * .5f + .2f, wall);
                MtB(st, rx - wj * .5f, rx + wj * .5f, y0, y1, W * .5f - .2f, W * .5f + .02f, wall);
            }
        }

        // ------------------------------------------------------------------ the houses (front face at x = 0, body towards -x, centred on z = 0, standing on y = 0)
        static ArrayMesh MtHouse(int type, Color wall, Color trim, Color acc, int seed)
        {
            var st = MlyStart(); var r = new System.Random(seed);
            Color dark = new Color(.14f, .17f, .21f), frame = new Color(.86f, .85f, .82f), door = new Color(.32f, .20f, .12f), tank = new Color(.07f, .08f, .09f),
                  slab = new Color(.62f, .61f, .58f), grey = new Color(.55f, .57f, .60f), rust = new Color(.55f, .30f, .22f), acBox = new Color(.86f, .86f, .84f), dishC = new Color(.88f, .88f, .86f);
            switch (type)
            {
                case 0:       // one floor, flat roof, a water tank on top
                {
                    float D = 8f, W = 8.6f, H = 3.3f, zd = -W * .5f + 1.5f;
                    MtB(st, -D, 0f, 0f, H, -W * .5f, W * .5f, wall);
                    MtB(st, -D - .03f, .03f, 0f, .55f, -W * .5f - .03f, W * .5f + .03f, trim);
                    MtB(st, -D - .2f, .35f, H, H + .2f, -W * .5f - .2f, W * .5f + .2f, slab);
                    MtParapet(st, -D - .1f, .1f, H + .2f, -W * .5f - .1f, W * .5f + .1f, wall);
                    MtB(st, 0f, .08f, 0f, 2.15f, zd - .55f, zd + .55f, door);
                    MtB(st, 0f, .9f, 2.45f, 2.55f, zd - .85f, zd + .85f, acc);
                    MtWin(st, 0f, 1.75f, .6f, 1.2f, 1.1f, dark, frame); MtWin(st, 0f, 1.75f, 2.9f, 1.2f, 1.1f, dark, frame);
                    foreach (float sg in new[] { -1f, 1f }) { MtSideWin(st, -2.6f, 1.75f, sg * W * .5f, 1.2f, 1.1f, sg, dark, frame); MtSideWin(st, -5.4f, 1.75f, sg * W * .5f, 1.2f, 1.1f, sg, dark, frame); }
                    MtB(st, -4.6f, -3.4f, H + .2f, H + 1.5f, 1f, 2.2f, tank);
                    MtB(st, -D + .4f, -D + 2.2f, H + .2f, H + 2.4f, W * .5f - 2.4f, W * .5f - .4f, wall);
                    MtB(st, -D + .3f, -D + 2.3f, H + 2.4f, H + 2.55f, W * .5f - 2.5f, W * .5f - .3f, slab);
                    MtDish(st, -6.4f, H + .2f, -W * .5f + 1f, grey, dishC);
                    break;
                }
                case 1:       // two floors with a balcony
                {
                    float D = 8f, W = 9f, H = 6.6f, zd = -W * .5f + 1.6f;
                    MtB(st, -D, 0f, 0f, H, -W * .5f, W * .5f, wall);
                    MtB(st, -D - .03f, .03f, 0f, .55f, -W * .5f - .03f, W * .5f + .03f, trim);
                    MtB(st, -D - .03f, .12f, 3.2f, 3.45f, -W * .5f - .03f, W * .5f + .03f, trim);
                    MtB(st, -D - .2f, .35f, H, H + .2f, -W * .5f - .2f, W * .5f + .2f, slab);
                    MtParapet(st, -D - .1f, .1f, H + .2f, -W * .5f - .1f, W * .5f + .1f, trim);
                    MtB(st, 0f, .08f, 0f, 2.15f, zd - .55f, zd + .55f, door);
                    MtWin(st, 0f, 1.75f, 1.2f, 1.2f, 1.1f, dark, frame); MtWin(st, 0f, 1.75f, 3.4f, 1.2f, 1.1f, dark, frame);
                    MtB(st, 0f, 1.3f, 3.45f, 3.62f, 0.2f, W * .5f - .3f, slab);                                                 // balcony slab
                    MtB(st, 1.2f, 1.26f, 3.62f, 4.5f, .2f, W * .5f - .3f, acc);                                                 // balcony rail
                    MtB(st, 0f, 1.26f, 3.62f, 4.5f, .2f, .26f, acc); MtB(st, 0f, 1.26f, 3.62f, 4.5f, W * .5f - .36f, W * .5f - .3f, acc);
                    MtB(st, 0f, .08f, 3.62f, 5.7f, 1.2f, 2.5f, dark);                                                           // balcony door
                    MtWin(st, 0f, 5.1f, -2.4f, 1.2f, 1.1f, dark, frame); MtWin(st, 0f, 5.1f, -.4f, 1.2f, 1.1f, dark, frame);
                    MtB(st, 0f, .42f, 4.55f, 4.95f, -4.0f, -3.4f, acBox); MtB(st, .42f, .45f, 4.6f, 4.9f, -3.95f, -3.45f, dark);      // air conditioner box with its grille
                    foreach (float sg in new[] { -1f, 1f }) { MtSideWin(st, -2.6f, 1.75f, sg * W * .5f, 1.2f, 1.1f, sg, dark, frame); MtSideWin(st, -5.4f, 1.75f, sg * W * .5f, 1.2f, 1.1f, sg, dark, frame);
                                                              MtSideWin(st, -2.6f, 5.1f, sg * W * .5f, 1.2f, 1.1f, sg, dark, frame); MtSideWin(st, -5.4f, 5.1f, sg * W * .5f, 1.2f, 1.1f, sg, dark, frame); }
                    MtB(st, -5f, -3.8f, H + .2f, H + 1.5f, -1.5f, -.3f, tank);
                    MtB(st, -D + .4f, -D + 2.2f, H + .2f, H + 2.4f, -W * .5f + .4f, -W * .5f + 2.2f, wall);
                    MtB(st, -D + .3f, -D + 2.3f, H + 2.4f, H + 2.55f, -W * .5f + .3f, -W * .5f + 2.3f, slab);
                    MtDish(st, -6.6f, H + .2f, W * .5f - 1f, grey, dishC);
                    break;
                }
                case 2:       // a row of three shops with shutters, signboards and awnings
                {
                    float D = 7f, W = 9.6f, H = 3.8f;
                    Color[] sign = { acc, trim, new Color(.85f, .72f, .20f) };
                    Color[] awn = { new Color(.15f, .36f, .70f), new Color(.78f, .20f, .20f), new Color(.14f, .50f, .30f) };
                    MtB(st, -D, 0f, 0f, H, -W * .5f, W * .5f, wall);
                    MtB(st, -D - .2f, .35f, H, H + .2f, -W * .5f - .2f, W * .5f + .2f, slab);
                    MtParapet(st, -D - .1f, .1f, H + .2f, -W * .5f - .1f, W * .5f + .1f, wall);
                    for (int k = 0; k < 3; k++)
                    {
                        float zc = -3.2f + k * 3.2f;
                        MtB(st, 0f, .07f, 0f, 2.6f, zc - 1.35f, zc + 1.35f, grey);
                        for (int rb = 1; rb < 6; rb++) MtB(st, .07f, .09f, rb * .43f, rb * .43f + .04f, zc - 1.35f, zc + 1.35f, MtK(grey, .75f));
                        MtB(st, 0f, .22f, 2.6f, 2.8f, zc - 1.4f, zc + 1.4f, MtK(grey, .8f));
                        MtB(st, 0f, .14f, 3.0f, 3.7f, zc - 1.5f, zc + 1.5f, sign[k]);
                        MtB(st, 0f, 1.1f, 2.9f, 2.96f, zc - 1.5f, zc + 1.5f, awn[(k + r.Next(3)) % 3]);
                    }
                    MtB(st, -3.6f, -2.4f, H + .2f, H + 1.4f, 2f, 3.2f, tank);
                    break;
                }
                case 3:       // flats: ground and three floors, balconies on every floor
                {
                    float D = 9f, W = 14f, H = 12.4f;
                    MtB(st, -D, 0f, 0f, H, -W * .5f, W * .5f, wall);
                    MtB(st, -D - .03f, .03f, 0f, .6f, -W * .5f - .03f, W * .5f + .03f, trim);
                    MtB(st, -D - .2f, .35f, H, H + .25f, -W * .5f - .2f, W * .5f + .2f, slab);
                    MtParapet(st, -D - .1f, .1f, H + .25f, -W * .5f - .1f, W * .5f + .1f, trim);
                    for (int k = 0; k < 4; k++)
                    {
                        float zb = -5.25f + k * 3.5f;
                        for (int f = 0; f < 4; f++)
                        {
                            float y0 = f * 3.1f;
                            MtWin(st, 0f, y0 + 1.9f, zb, 1.3f, 1.2f, dark, frame);
                            if (f >= 1)
                            {
                                MtB(st, 0f, 1.2f, y0, y0 + .16f, zb - 1.4f, zb + 1.4f, slab);
                                MtB(st, 1.14f, 1.2f, y0 + .16f, y0 + 1.05f, zb - 1.4f, zb + 1.4f, acc);
                            }
                        }
                    }
                    foreach (float sg in new[] { -1f, 1f })
                        for (int f = 0; f < 4; f++) { MtSideWin(st, -3f, f * 3.1f + 1.9f, sg * W * .5f, 1.3f, 1.2f, sg, dark, frame); MtSideWin(st, -6f, f * 3.1f + 1.9f, sg * W * .5f, 1.3f, 1.2f, sg, dark, frame); }
                    MtB(st, 0f, .08f, 0f, 2.2f, -.65f, .65f, door);
                    MtB(st, -4.5f, -3.3f, H + .25f, H + 1.55f, -4f, -2.6f, tank); MtB(st, -4.5f, -3.3f, H + .25f, H + 1.55f, 2.6f, 4f, tank);
                    MtB(st, -D + .4f, -D + 2.6f, H + .25f, H + 2.6f, -1.2f, 1.2f, wall);
                    MtDish(st, -6.5f, H + .25f, 6f, grey, dishC);
                    break;
                }
                case 4:       // a small house with a sheet roof
                {
                    float D = 6f, W = 7f, H = 2.7f, zd = -W * .5f + 1.4f;
                    MtB(st, -D, 0f, 0f, H, -W * .5f, W * .5f, wall);
                    MtB(st, -D - .03f, .03f, 0f, .45f, -W * .5f - .03f, W * .5f + .03f, trim);
                    MtB(st, 0f, .08f, 0f, 2.05f, zd - .5f, zd + .5f, door);
                    MtWin(st, 0f, 1.6f, 1.2f, 1.1f, 1.0f, dark, frame);
                    MtWin(st, 0f, 1.6f, 2.8f, 1.1f, 1.0f, dark, frame);
                    foreach (float sg in new[] { -1f, 1f }) MtSideWin(st, -3f, 1.6f, sg * W * .5f, 1.1f, 1.0f, sg, dark, frame);
                    MtGable(st, D, W, H, .95f, r.Next(2) == 0 ? rust : grey, wall);
                    MtB(st, -D + .6f, -D + 1.1f, H + .3f, H + 1.7f, -W * .5f + 1f, -W * .5f + 1.5f, MtK(wall, .7f));      // chimney
                    break;
                }
                default:      // a godown with a large door
                {
                    float D = 9f, W = 16f, H = 5f;
                    MtB(st, -D, 0f, 0f, H, -W * .5f, W * .5f, wall);
                    MtB(st, -D - .03f, .03f, 0f, .7f, -W * .5f - .03f, W * .5f + .03f, trim);
                    MtB(st, 0f, .1f, 0f, 3.8f, -2.2f, 2.2f, grey);
                    for (int rb = 1; rb < 9; rb++) MtB(st, .1f, .12f, rb * .42f, rb * .42f + .05f, -2.2f, 2.2f, MtK(grey, .72f));
                    MtB(st, 0f, .3f, 3.8f, 4.1f, -2.4f, 2.4f, MtK(grey, .8f));
                    for (int k = 0; k < 4; k++) MtWin(st, 0f, 4.0f, -6f + k * 4f + (k >= 2 ? 4f : 0f), 1.4f, .6f, dark, frame);
                    MtGable(st, D, W, H, 1.4f, r.Next(2) == 0 ? grey : rust, wall);
                    break;
                }
            }
            return st.Commit();
        }

        // ------------------------------------------------------------------ roads, lamps, poles, fences
        void MtZoneBuild(MtZone zn)
        {
            MtRoad(zn); MtLamps(zn); MtPoles(zn); MtFences(zn);
        }

        static void MtStrip(SurfaceTool st, float x0, float x1, float za, float ya, float zb, float yb, Color c)
        {
            SoQuad(st, new Vector3(x0, ya, za), new Vector3(x1, ya, za), new Vector3(x1, yb, zb), new Vector3(x0, yb, zb), Vector3.Up, c);
        }

        // one run of road between za and zb (za > zb), top at ya and yb. Every strip lies in one plane and none overlaps another.
        void MtRoadRun(SurfaceTool st, MtZone zn, float near, float za, float zb, float ya, float yb, System.Random rng, bool zebra)
        {
            float g = .17f + .035f * (float)rng.NextDouble();
            Color asp = new Color(g, g, g * 1.03f, 1f), sand = new Color(.46f, .42f, .35f, 1f), line = new Color(.84f, .84f, .76f, 1f);
            bool lineL = rng.NextDouble() > .15, lineR = rng.NextDouble() > .15, d1 = rng.NextDouble() > .1, d2 = rng.NextDouble() > .1;
            if (zebra)
            {
                for (int q = 0; q < 12; q++)
                    MtStrip(st, near + zn.D * q * .5f, near + zn.D * (q + 1) * .5f, za, ya, zb, yb, q % 2 == 0 ? line : asp);
                return;
            }
            for (int b = 0; b + 1 < MtBandO.Length; b++)
            {
                float x0 = near + zn.D * MtBandO[b], x1 = near + zn.D * MtBandO[b + 1], k = MtBandK[b];
                Color c = new Color(asp.R * k, asp.G * k, asp.B * k, 1f);
                if (b == 0 || b == 12) c = asp.Lerp(sand, .55f);
                if (b == 1) c = lineL ? line : asp;
                if (b == 11) c = lineR ? line : asp;
                if (b == 6)
                {
                    float[] f = { 0f, .1f, .4f, .6f, .9f, 1f };
                    for (int s = 0; s < 5; s++)
                    {
                        bool on = (s == 1 && d1) || (s == 3 && d2);
                        MtStrip(st, x0, x1, Mathf.Lerp(za, zb, f[s]), Mathf.Lerp(ya, yb, f[s]), Mathf.Lerp(za, zb, f[s + 1]), Mathf.Lerp(ya, yb, f[s + 1]), on ? line : asp);
                    }
                    continue;
                }
                MtStrip(st, x0, x1, za, ya, zb, yb, c);
            }
        }

        void MtRoad(MtZone zn)
        {
            float roadW = 6f, near = zn.Bx + zn.D * zn.Rn, cen = near + zn.D * roadW * .5f, far = near + zn.D * roadW, pieceL = 10f;
            Color kerb = new Color(.64f, .62f, .58f), foot = new Color(.55f, .53f, .50f);
            int n = Mathf.FloorToInt((zn.Z0 - zn.Z1) / pieceL), cnt = 0;
            var rng = new System.Random(7000 + zn.Seed);
            SurfaceTool st = null;
            for (int i = 0; i < n; i++)
            {
                float za = zn.Z0 - i * pieceL, zb = za - pieceL, zm = (za + zb) * .5f;
                float ga = -EmbDepthAt(new Vector3(cen, 0f, za)), gb = -EmbDepthAt(new Vector3(cen, 0f, zb)), gm = -EmbDepthAt(new Vector3(cen, 0f, zm));
                float ya = ga + .07f, yb = gb + .07f;
                if (st == null) { st = MlyStart(); cnt = 0; }
                if (zn.D > 0f && za >= MtZebraA && zb <= MtZebraB)
                {
                    float t1 = (za - MtZebraA) / pieceL, t2 = (za - MtZebraB) / pieceL;
                    float y1 = Mathf.Lerp(ya, yb, t1), y2 = Mathf.Lerp(ya, yb, t2);
                    MtRoadRun(st, zn, near, za, MtZebraA, ya, y1, rng, false);
                    MtRoadRun(st, zn, near, MtZebraA, MtZebraB, y1, y2, rng, true);
                    MtRoadRun(st, zn, near, MtZebraB, zb, y2, yb, rng, false);
                }
                else MtRoadRun(st, zn, near, za, zb, ya, yb, rng, false);
                MlyAddBox(st, new Vector3(near - zn.D * .125f, gm + .1f, zm), new Vector3(.25f, .2f, pieceL + .1f), kerb);
                MlyAddBox(st, new Vector3(far + zn.D * .125f, gm + .1f, zm), new Vector3(.25f, .2f, pieceL + .1f), kerb);
                MlyAddBox(st, new Vector3(far + zn.D * 1.35f, gm + .08f, zm), new Vector3(2.2f, .16f, pieceL + .1f), foot);
                if (++cnt >= 12) { MlyCommit(st, mtRoadMat, 900f); st = null; }
            }
            if (st != null) MlyCommit(st, mtRoadMat, 900f);
        }

        void MtLamps(MtZone zn)
        {
            var lamps = new List<Transform3D>();
            Vector3 ax = new Vector3(zn.D, 0f, 0f);
            var bs = new Basis(ax, Vector3.Up, ax.Cross(Vector3.Up).Normalized());
            for (float z = zn.Z0 - 15f; z > zn.Z1 + 5f; z -= 30f)
            {
                if (zn.D > 0f && z < -7248f && z > -7276f) continue;          // not in front of the station entrance
                Vector3 p = new Vector3(zn.Bx + zn.D * (zn.Rn - .7f), 0f, z); p.Y = -EmbDepthAt(p);
                lamps.Add(new Transform3D(bs, p));
            }
            ScnSpawnLamps(lamps, scnLampsBs);
        }

        static void MtWire(SurfaceTool st, Vector3 a, Vector3 b, Color c)
        {
            Vector3 d = b - a; float L = d.Length(); if (L < .01f) return;
            MlyAddBox(st, (a + b) * .5f, new Vector3(.035f, .035f, L), Basis.LookingAt(d / L, Vector3.Up), c);
        }

        void MtPoles(MtZone zn)
        {
            Color pc = new Color(.58f, .57f, .54f), arm = new Color(.30f, .31f, .33f), ins = new Color(.50f, .30f, .20f), wire = new Color(.05f, .05f, .06f);
            float px = zn.Bx + zn.D * (zn.Rn + 6.5f);
            var ps = new List<Vector3>();
            for (float z = zn.Z0 - 20f; z > zn.Z1 + 5f; z -= 38f) { var p0 = new Vector3(px, 0f, z); p0.Y = -EmbDepthAt(p0); ps.Add(p0); }
            SurfaceTool st = null; int cnt = 0;
            for (int i = 0; i < ps.Count; i++)
            {
                if (st == null) { st = MlyStart(); cnt = 0; }
                Vector3 p = ps[i];
                MlyAddBox(st, p + new Vector3(0f, 4.4f, 0f), new Vector3(.24f, 8.8f, .24f), pc);
                MlyAddBox(st, p + new Vector3(0f, 8.4f, 0f), new Vector3(2.4f, .12f, .12f), arm);
                for (int w = -1; w <= 1; w++)
                {
                    Vector3 top = p + new Vector3(w * 1.0f, 8.55f, 0f);
                    MlyAddBox(st, top - new Vector3(0f, .07f, 0f), new Vector3(.08f, .16f, .08f), ins);
                    if (i + 1 < ps.Count)
                    {
                        Vector3 q = ps[i + 1] + new Vector3(w * 1.0f, 8.55f, 0f);
                        Vector3 m = (top + q) * .5f - new Vector3(0f, .5f, 0f);
                        MtWire(st, top, m, wire); MtWire(st, m, q, wire);
                    }
                }
                if (++cnt >= 8) { MlyCommit(st, mtMat, 700f); st = null; }
            }
            if (st != null) MlyCommit(st, mtMat, 700f);
        }

        void MtFences(MtZone zn)
        {
            var rng = new RandomNumberGenerator { Seed = (ulong)(6159 + zn.Seed) };
            Vector3 ax = new Vector3(zn.D, 0f, 0f);
            var bs = new Basis(ax, Vector3.Up, ax.Cross(Vector3.Up).Normalized());
            var cells = new Dictionary<long, List<Transform3D>[]>();
            foreach (var rg in zn.Fence)
            {
                int cur = -1, left = 0, last = -1;
                for (float z = rg[0] - 5f; z > rg[1] + 4f; z -= 10f)
                {
                    if (left <= 0)
                    {
                        if (rng.Randf() < .06f) { cur = -1; left = rng.RandiRange(1, 3); }
                        else { int sty; do { sty = rng.RandiRange(0, SfStyles - 1); } while (sty == last); last = sty; cur = sty; left = rng.RandiRange(6, 14); }
                    }
                    left--;
                    if (cur < 0) continue;
                    Vector3 pos = new Vector3(zn.Bx, 0f, z); pos.Y = -EmbDepthAt(pos);
                    if (ScnBetweenTracks(pos, ax, bs.Z, 60f)) continue;
                    long key = ScKey(pos.X, pos.Z, 450f);
                    List<Transform3D>[] arr;
                    if (!cells.TryGetValue(key, out arr)) { arr = new List<Transform3D>[SfStyles]; for (int i = 0; i < SfStyles; i++) arr[i] = new List<Transform3D>(); cells[key] = arr; }
                    arr[cur].Add(new Transform3D(bs, pos));
                }
            }
            foreach (var kv in cells)
                for (int s = 0; s < SfStyles; s++)
                {
                    var l = kv.Value[s]; if (l.Count == 0) continue;
                    var mm = MM(mtFenceMesh[s], mtFenceMat, l.Count, 600f);
                    for (int i = 0; i < l.Count; i++) mm.SetInstanceTransform(i, l[i]);
                }
        }

        // ------------------------------------------------------------------ houses
        void MtZoneHouses(MtZone zn)
        {
            MtHouseRow(zn, zn.FrontA, zn.Seed * 7 + 1, false);
            if (!float.IsNaN(zn.FrontB)) MtHouseRow(zn, zn.FrontB, zn.Seed * 7 + 2, true);
        }

        static readonly string[] MtShopNames = { "KIRANA", "TEA STALL", "MEDICAL", "TAILOR", "SWEETS", "FANCY", "BAKERY", "HOTEL", "STORES", "SALON", "MOBILES", "PAN SHOP" };

        // v5.165: the three shop signboards of a shop row get a name (the board is at local x = .14, y = 3.0 to 3.7, z = -3.2, 0, 3.2; dsg = D of the zone, so the text looks at the road)
        void MtShopSigns(Transform3D tf, float dsg, System.Random rng)
        {
            for (int k = 0; k < 3; k++)
            {
                Vector3 p = tf * new Vector3(.17f, 3.35f, -3.2f + k * 3.2f);
                var l = new Label3D { Text = MtShopNames[rng.Next(MtShopNames.Length)], FontSize = 40, PixelSize = .0095f, Modulate = new Color(.98f, .96f, .88f), OutlineModulate = new Color(.05f, .05f, .06f), OutlineSize = 8, Shaded = false, DoubleSided = false };
                AddChild(l); l.Position = p; l.RotationDegrees = new Vector3(0f, -90f * dsg, 0f); l.VisibilityRangeEnd = 110f;
            }
        }

        void MtHouseRow(MtZone zn, float front, int seed, bool rowB)
        {
            var rng = new System.Random(seed);
            float[] widths = { 8.6f, 9f, 9.6f, 14f, 7f, 16f };
            float[] weights = { .28f, .22f, .10f, .10f, .20f, .10f };
            var cells = new Dictionary<(long, int), List<Transform3D>>();
            Vector3 toRoad = new Vector3(-zn.D, 0f, 0f), along = new Vector3(0f, 0f, -zn.D);
            float z = zn.Z0 - 6f - rng.Next(0, 10);
            while (z > zn.Z1 + 10f)
            {
                double rv = rng.NextDouble(), acc = 0; int type = 5;
                for (int t = 0; t < 6; t++) { acc += weights[t]; if (rv <= acc) { type = t; break; } }
                float sz = .92f + .2f * (float)rng.NextDouble(), sx = .92f + .16f * (float)rng.NextDouble(), sy = .9f + .2f * (float)rng.NextDouble();
                float wd = widths[type] * sz, zc = z - wd * .5f;
                bool skip = rng.NextDouble() < (rowB ? .35 : .18);
                foreach (var nh in zn.NoHouse) if (zc < nh[0] && zc > nh[1]) skip = true;
                Vector3 pos = new Vector3(zn.Bx + zn.D * front, 0f, zc);
                if (!skip && EmbDepthAt(pos) < 1.5f && !ScnBetweenTracks(pos, new Vector3(zn.D, 0f, 0f), new Vector3(0f, 0f, 1f), 60f))
                {
                    pos.Y = -EmbDepthAt(pos);
                    int v = rng.Next(0, 4);
                    var tf = new Transform3D(new Basis(toRoad * sx, Vector3.Up * sy, along * sz), pos);
                    var key = (ScKey(pos.X, pos.Z, 300f), type * 4 + v);
                    List<Transform3D> l; if (!cells.TryGetValue(key, out l)) { l = new List<Transform3D>(); cells[key] = l; }
                    l.Add(tf);
                    if (type == 2) MtShopSigns(tf, zn.D, rng);
                }
                z -= wd + 3f + (float)rng.NextDouble() * 11f;
            }
            foreach (var kv in cells)
            {
                var l = kv.Value;
                var mm = MM(mtHouseMesh[kv.Key.Item2], mtHouseMat, l.Count, 450f);
                for (int i = 0; i < l.Count; i++) mm.SetInstanceTransform(i, l[i]);
            }
        }

        // ------------------------------------------------------------------ the station building
        void MtLabel(string text, Vector3 pos, float yawDeg, int fontSize, Color col)
        {
            var l = new Label3D { Text = text, FontSize = fontSize, PixelSize = .01f, Modulate = col, Shaded = false, DoubleSided = false, OutlineSize = 0 };
            AddChild(l); l.Position = pos; l.RotationDegrees = new Vector3(0f, yawDeg, 0f); l.VisibilityRangeEnd = 350f;
        }

        void MtStation()
        {
            const float xF = -227.0f, xR = -218.6f, zc = -7262f, len = 44f, fl = 1.5f, wh = 4.4f;
            float xc = (xF + xR) * .5f, dep = xR - xF, roofTop = fl + wh + .28f;
            var cream = MlyWeather(new Color(.88f, .80f, .60f), .5f, -1000f, .5f, .4f);
            var plinth = MlyWeather(new Color(.50f, .48f, .44f), .6f, -1000f, .4f, .6f);
            var maroonM = MlyWeather(new Color(.46f, .17f, .15f), .3f, -1000f, .3f, .3f);
            var roofM = MlyWeather(new Color(.50f, .49f, .47f), .4f, -1000f, .6f, .5f);
            MlyBoxM(new Vector3(xc, fl * .5f, zc), new Vector3(dep + .5f, fl, len + .6f), plinth, 900f);                   // plinth: platform level, half on platform 2 and half outside its wall
            MlyBoxM(new Vector3(xc, fl + wh * .5f, zc), new Vector3(dep, wh, len), cream, 900f);                           // walls
            MlyBoxM(new Vector3(xc, fl + .3f, zc), new Vector3(dep + .1f, .6f, len + .1f), maroonM, 900f);                 // maroon band at the foot
            MlyBoxM(new Vector3(xc, fl + wh + .14f, zc), new Vector3(dep + .7f, .28f, len + .7f), roofM, 900f);            // flat roof
            MlyBoxM(new Vector3(xc, roofTop + 1.4f, zc), new Vector3(dep - 1.2f, 2.8f, 12f), cream, 900f);                  // tower over the middle
            MlyBoxM(new Vector3(xc, roofTop + 2.95f, zc), new Vector3(dep - .4f, .3f, 12.8f), roofM, 900f);
            MlyBoxM(new Vector3(xc, roofTop + .5f, zc), new Vector3(dep - 1.1f, .4f, 12.1f), maroonM, 900f);

            Color cr = new Color(.88f, .80f, .60f), mr = new Color(.46f, .17f, .15f), dark = new Color(.14f, .17f, .21f), frame = new Color(.86f, .85f, .82f), woodC = new Color(.34f, .21f, .12f);
            Color roofG = new Color(.52f, .53f, .55f), conc = new Color(.64f, .62f, .58f);
            var st = MlyStart();
            // parapet round the roof
            MtParapet(st, xF - .35f, xR + .35f, roofTop, zc - len * .5f - .35f, zc + len * .5f + .35f, cr);
            // windows and doors on both faces (the faces look towards -x on the platform side, +x on the road side)
            float[] wz = { -20f, -15f, -10f, 10f, 15f, 20f };
            foreach (float dz in wz)
            {
                MtWinFace(st, xF, fl + 2.3f, zc + dz, 1.5f, 1.5f, -1f, dark, frame);
                MtWinFace(st, xR, fl + 2.3f, zc + dz, 1.5f, 1.5f, 1f, dark, frame);
                MtB(st, xF - .5f, xF, fl + 3.2f, fl + 3.28f, zc + dz - 1f, zc + dz + 1f, mr);      // sunshade over each platform window
            }
            foreach (float dz in new[] { -3.2f, 3.2f })
            {
                MtB(st, xF - .1f, xF, fl, fl + 2.4f, zc + dz - .8f, zc + dz + .8f, woodC);       // doors to the waiting hall and the offices
                MtB(st, xF - .06f, xF - .04f, fl + 2.4f, fl + 2.9f, zc + dz - .8f, zc + dz + .8f, dark);
            }
            MtB(st, xF - .12f, xF, fl + 1.0f, fl + 2.4f, zc - 8f, zc - 5.2f, dark);               // booking window
            MtB(st, xF - .2f, xF - .1f, fl + .9f, fl + 1.0f, zc - 8.1f, zc - 5.1f, frame);
            // verandah on the platform: roof, fascia and columns
            MtB(st, xF - 2.6f, xF, fl + 3.4f, fl + 3.62f, zc - len * .5f - .5f, zc + len * .5f + .5f, roofG);
            MtB(st, xF - 2.72f, xF - 2.6f, fl + 3.2f, fl + 3.7f, zc - len * .5f - .5f, zc + len * .5f + .5f, mr);
            for (int i = 0; i < 9; i++)
            {
                float z = zc - 20.5f + i * 5.125f;
                MtB(st, xF - 2.5f, xF - 2.2f, fl, fl + 3.4f, z - .15f, z + .15f, cr);
                MtB(st, xF - 2.6f, xF - 2.1f, fl, fl + .35f, z - .25f, z + .25f, conc);
            }
            // portico on the road side: floor, roof, columns and steps
            MtB(st, xR, xR + 2.8f, 0f, fl, zc - 5f, zc + 5f, conc);
            MtB(st, xR, xR + 2.9f, fl + 3.4f, fl + 3.62f, zc - 5.2f, zc + 5.2f, cr);
            MtB(st, xR + 2.8f, xR + 2.9f, fl + 3.1f, fl + 3.7f, zc - 5.2f, zc + 5.2f, mr);
            foreach (float dz in new[] { -4.5f, -1.8f, 1.8f, 4.5f })
                MtB(st, xR + 2.35f, xR + 2.75f, fl, fl + 3.4f, zc + dz - .2f, zc + dz + .2f, cr);
            MtB(st, xR, xR + .1f, fl, fl + 2.6f, zc - 1.2f, zc + 1.2f, woodC);
            for (int k = 0; k < 5; k++) { float top = fl - (k + 1) * .25f; MtB(st, xR + 2.8f + k * .35f, xR + 3.15f + k * .35f, 0f, top, zc - 4.3f, zc + 4.3f, conc); }
            MtB(st, xR + 4.55f, xR + 6.9f, 0f, .08f, zc - 26f, zc + 26f, new Color(.56f, .54f, .50f));      // paved forecourt up to the road
            // the tower: sign panels
            MtB(st, xc - (dep - 1.2f) * .5f - .14f, xc - (dep - 1.2f) * .5f, roofTop + .8f, roofTop + 2.3f, zc - 4.8f, zc + 4.8f, new Color(.06f, .30f, .16f));
            MtB(st, xc + (dep - 1.2f) * .5f, xc + (dep - 1.2f) * .5f + .14f, roofTop + .8f, roofTop + 2.3f, zc - 4.8f, zc + 4.8f, new Color(.06f, .30f, .16f));
            // two water tanks and a stair head on the roof
            MtB(st, xc - 1.2f, xc + 1.2f, roofTop, roofTop + .5f, zc - 18f, zc - 15.8f, conc);
            MtB(st, xc - 1.2f, xc + 1.2f, roofTop, roofTop + .5f, zc + 15.8f, zc + 18f, conc);
            MtB(st, xc - 1.5f, xc + 1.5f, roofTop, roofTop + 2.3f, zc + 9f, zc + 12f, cr);
            MtB(st, xc - 1.7f, xc + 1.7f, roofTop + 2.3f, roofTop + 2.5f, zc + 8.8f, zc + 12.2f, roofG);
            MlyCommit(st, mtMat, 900f);

            var tankMat = new StandardMaterial3D { AlbedoColor = new Color(.07f, .08f, .09f), Roughness = .6f };
            foreach (float dz in new[] { -16.9f, 16.9f })
            {
                var tk = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = .95f, BottomRadius = .95f, Height = 1.5f, RadialSegments = 16 }, MaterialOverride = tankMat };
                AddChild(tk); tk.Position = new Vector3(xc, roofTop + .5f + .75f, zc + dz); tk.VisibilityRangeEnd = 600f;
            }
            Color white = new Color(.96f, .96f, .94f);
            MtLabel("MOULA ALI", new Vector3(xc - (dep - 1.2f) * .5f - .16f, roofTop + 1.55f, zc), -90f, 110, white);
            MtLabel("MOULA ALI", new Vector3(xc + (dep - 1.2f) * .5f + .16f, roofTop + 1.55f, zc), 90f, 110, white);
            MtLabel("MOULA ALI", new Vector3(xF - 2.76f, fl + 3.45f, zc), -90f, 60, white);
        }

        // a window on a face that looks towards sgn * x (the face plane is at x)
        static void MtWinFace(SurfaceTool st, float x, float y, float z, float w, float h, float sgn, Color dark, Color frame)
        {
            float a = x, b = x + sgn * .08f, c2 = x + sgn * .10f, d = x + sgn * .22f;
            MtB(st, Mathf.Min(a, b), Mathf.Max(a, b), y - h * .5f - .07f, y + h * .5f + .07f, z - w * .5f - .07f, z + w * .5f + .07f, frame);
            MtB(st, Mathf.Min(b, c2), Mathf.Max(b, c2), y - h * .5f, y + h * .5f, z - w * .5f, z + w * .5f, dark);
            MtB(st, Mathf.Min(a, d), Mathf.Max(a, d), y - h * .5f - .13f, y - h * .5f - .05f, z - w * .5f - .12f, z + w * .5f + .12f, frame);
        }
    }
}
