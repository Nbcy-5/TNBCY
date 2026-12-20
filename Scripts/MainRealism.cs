using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Instances are grouped in 160 m cells; every cell is one MultiMeshInstance3D placed at the centre of its instances,
    // so the distance culling (VisibilityRangeEnd) measures from the right place.
    sealed class RzBatch
    {
        public readonly Mesh Mesh; public readonly Material Mat; public readonly bool Colors; public readonly float Vis;
        readonly Dictionary<long, List<Transform3D>> tf = new Dictionary<long, List<Transform3D>>();
        readonly Dictionary<long, List<Color>> cl = new Dictionary<long, List<Color>>();
        public int Count;
        public RzBatch(Mesh mesh, Material mat, bool colors, float vis) { Mesh = mesh; Mat = mat; Colors = colors; Vis = vis; }
        public void Add(Transform3D t, Color c)
        {
            long key = ((long)Mathf.FloorToInt(t.Origin.X / 160f) << 32) ^ (uint)Mathf.FloorToInt(t.Origin.Z / 160f);
            List<Transform3D> l;
            if (!tf.TryGetValue(key, out l)) { l = new List<Transform3D>(); tf[key] = l; cl[key] = new List<Color>(); }
            l.Add(t); cl[key].Add(c); Count++;
        }
        public void Build(Node parent, List<Node> made)
        {
            foreach (var kv in tf)
            {
                var list = kv.Value; var cols = cl[kv.Key];
                Vector3 c = Vector3.Zero; foreach (var t in list) c += t.Origin; c /= list.Count;
                var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = Colors, Mesh = Mesh, InstanceCount = list.Count };
                for (int i = 0; i < list.Count; i++)
                {
                    var t = list[i]; t.Origin -= c; mm.SetInstanceTransform(i, t);
                    if (Colors) mm.SetInstanceColor(i, cols[i]);
                }
                var mi = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = Mat, Position = c, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = Vis };
                parent.AddChild(mi); made.Add(mi);
            }
        }
    }

    struct RzMastInfo { public Vector3 Pos, Face; public string Text; }

    // v5.82 realism: day and night, seasons, weather (rain, fog, clouds, wet ground), lights near the player,
    // overhead line details (mast numbers, section insulators, neutral sections) and life on the platforms (passengers, clocks, vendors).
    // Everything is added from CcTick (MainController.cs) and each part runs inside its own try/catch, so a fault only leaves that part out.
    public partial class Main
    {
        Scenario rzSeen; bool rzReady;
        readonly RandomNumberGenerator rzRng = new RandomNumberGenerator();
        readonly List<Node> rzNodes = new List<Node>();
        Godot.Environment rzEnv; ProceduralSkyMaterial rzSkyMat;
        ShaderMaterial rzGroundMat, rzCloudMat, rzClockMat; int rzGroundTries;
        MeshInstance3D rzCloudMesh; Node3D rzRainRoot; GPUParticles3D rzRainP; AudioStreamPlayer rzRainSnd, rzThunderSnd;
        SpotLight3D rzHead; readonly OmniLight3D[] rzOmni = new OmniLight3D[4]; readonly Vector3[] rzOmniTo = new Vector3[4];
        readonly List<Vector3> rzLamps = new List<Vector3>();
        readonly List<RzMastInfo> rzMasts = new List<RzMastInfo>();
        readonly List<Node3D> rzPlates = new List<Node3D>(); readonly List<Label3D> rzPlateText = new List<Label3D>();
        readonly List<KeyValuePair<float, int>> rzNear = new List<KeyValuePair<float, int>>();
        readonly List<KeyValuePair<TEdge, float>> rzNs = new List<KeyValuePair<TEdge, float>>(); int rzInNs = -1;
        sealed class RzLeaf { public MultiMesh MM; public Color[] Orig; }
        readonly List<RzLeaf> rzLeaves = new List<RzLeaf>();
        float rzCloud, rzRain, rzFog, rzCloudT, rzRainT, rzFogT, rzWet, rzMud, rzRoll, rzFlash, rzBoltT = 10f, rzThunderT = -1f, rzWindX, rzWindY, rzDark;
        float rzSlow, rzT4, rzT1, rzTLamp, rzTPlate, rzTNs, rzRailRough = .6f, rzGravelRough = .9f; Color rzGravelCol = Colors.White; bool rzMatSaved;

        static readonly float[] RzRise = { 5.5f, 5.75f, 6.0f, 6.5f, 6.2f };
        static readonly float[] RzSet = { 18.75f, 18.6f, 18.1f, 17.9f, 18.4f };
        static readonly float[] RzSunMax = { 80f, 72f, 62f, 52f, 70f };
        static readonly float[] RzDry = { .8f, 0f, .35f, .45f, .25f };
        static readonly float[] RzLush = { 0f, 1f, .45f, 0f, .35f };
        static readonly float[] RzMorningFog = { .08f, .35f, .40f, .60f, .20f };
        static readonly float[][] RzW = {
            new[] { .55f, .25f, .12f, .05f, .03f }, new[] { .12f, .20f, .25f, .25f, .18f }, new[] { .35f, .30f, .15f, .12f, .08f },
            new[] { .55f, .25f, .15f, .05f, 0f }, new[] { .55f, .30f, .10f, .05f, 0f } };
        static readonly float[] RzCloudOf = { .05f, .40f, .85f, .90f, 1f };
        static readonly float[] RzRainOf = { 0f, 0f, 0f, .40f, 1f };
        static readonly int[] RzSettingState = { 0, 2, 3, 4, 0 };
        static readonly Color[] RzShirts = { new Color(.80f, .22f, .20f), new Color(.20f, .40f, .75f), new Color(.92f, .92f, .88f), new Color(.25f, .55f, .30f), new Color(.90f, .70f, .15f), new Color(.45f, .25f, .55f), new Color(.15f, .15f, .18f), new Color(.85f, .45f, .15f), new Color(.30f, .65f, .70f), new Color(.75f, .30f, .50f) };
        static readonly Color[] RzPants = { new Color(.12f, .14f, .25f), new Color(.30f, .30f, .32f), new Color(.52f, .46f, .34f), new Color(.08f, .08f, .09f), new Color(.35f, .15f, .15f) };
        static readonly Color[] RzSkin = { new Color(.55f, .38f, .27f), new Color(.45f, .30f, .20f), new Color(.62f, .45f, .33f), new Color(.38f, .26f, .18f), new Color(.50f, .34f, .24f) };

        static float RzSs(float a, float b, float x) { x = Mathf.Clamp((x - a) / (b - a), 0f, 1f); return x * x * (3f - 2f * x); }
        static Color RzDim(Color c, float k) { return new Color(c.R * k, c.G * k, c.B * k, 1f); }

        // ------------------------------------------------------------------ ground shader (the v89 ground plus wet, mud and season)
        const string RzGroundUniforms = "uniform float wet = 0.0; uniform float mud = 0.0; uniform float season_dry = 0.0; uniform float season_lush = 0.0; uniform vec3 season_tint = vec3(1.0);\n";
        const string RzGroundBlock = @"// v82 weather
    float rzp = mB.b * 0.55 + mC.g * 0.45;
    float rzdry = season_dry * (0.6 + 0.4 * cover);
    col = mix(col, mix(soilTan, straw, 0.55), rzdry * 0.55);
    col = mix(col, col * vec3(0.82, 1.10, 0.78), season_lush * cover);
    col *= season_tint;
    float mudMask = band(mB.g * 0.5 + mC.r * 0.5, 3.0, 0.5);
    vec3 mudCol = vec3(0.34, 0.22, 0.14) * (0.75 + 0.5 * dl1);
    col = mix(col, mudCol, mud * (0.30 + 0.60 * mudMask));
    col *= 1.0 - 0.25 * wet;
    float pud = smoothstep(0.50, 0.62, rzp) * smoothstep(0.35, 0.8, wet);
    col = mix(col, vec3(0.30, 0.32, 0.34), pud * 0.65);
    float rz_rough = mix(0.97, 0.80, wet);
    rz_rough = mix(rz_rough, 0.08, pud);
    SPECULAR = mix(0.15, 0.7, pud);
    ALBEDO = pow(col, vec3(2.2));";

        const string RzCloudShader = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled;
uniform float cover = 0.3;
uniform vec3 tint = vec3(1.0);
uniform float dark = 0.0;
uniform vec2 wind = vec2(0.0);
uniform vec2 center = vec2(0.0);
varying vec3 wp;
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
float h(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vn(vec2 p) { vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(h(i), h(i + vec2(1.0, 0.0)), f.x), mix(h(i + vec2(0.0, 1.0)), h(i + vec2(1.0, 1.0)), f.x), f.y); }
float fbm(vec2 p) { float a = 0.5; float s = 0.0; for (int i = 0; i < 5; i++) { s += a * vn(p); p = p * 2.03 + vec2(17.3, 9.1); a *= 0.5; } return s; }
void fragment() {
    vec2 p = wp.xz * 0.00055 + wind;
    float n = fbm(p);
    float d = smoothstep(0.64 - cover * 0.34, 0.82 - cover * 0.30, n) * smoothstep(0.0, 0.06, cover);
    float n2 = fbm(p + vec2(0.012, 0.007));
    float shade = clamp(0.62 + (n - n2) * 22.0, 0.35, 1.0);
    vec3 col = tint * mix(1.0, shade, 0.7);
    col *= 1.0 - dark * 0.55 * d;
    float r = length(wp.xz - center);
    float fade = 1.0 - smoothstep(900.0, 2100.0, r);
    ALBEDO = col;
    ALPHA = d * fade * 0.92;
}";

        const string RzClockShader = @"
shader_type spatial;
uniform float hrs = 10.0;
uniform float mins = 10.0;
uniform float glow = 0.0;
float seg(vec2 p, vec2 a, vec2 b, float w) { vec2 pa = p - a; vec2 ba = b - a; float t = clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0); return smoothstep(w, w * 0.6, length(pa - ba * t)); }
void fragment() {
    vec2 p = UV * 2.0 - 1.0; p.y = -p.y;
    float r = length(p);
    if (r > 1.0) discard;
    vec3 col = vec3(0.93, 0.93, 0.90);
    if (r > 0.88) col = vec3(0.06, 0.07, 0.09);
    float a = atan(p.x, p.y);
    float tick = step(0.78, r) * step(r, 0.88) * step(0.94, cos(a * 12.0));
    col = mix(col, vec3(0.05), tick);
    float ah = hrs / 12.0 * 6.2831853; float am = mins / 60.0 * 6.2831853;
    float h1 = seg(p, vec2(0.0), vec2(sin(ah), cos(ah)) * 0.48, 0.055);
    float m1 = seg(p, vec2(0.0), vec2(sin(am), cos(am)) * 0.74, 0.035);
    col = mix(col, vec3(0.04), max(h1, m1));
    col = mix(col, vec3(0.04), step(r, 0.05));
    ALBEDO = col; EMISSION = col * glow; ROUGHNESS = 0.6;
}";

        // ------------------------------------------------------------------ start of a drive
        void RzBegin()
        {
            rzReady = false; rzGroundMat = null; rzGroundTries = 0; rzNodes.Clear(); rzLamps.Clear(); rzMasts.Clear(); rzNs.Clear(); rzLeaves.Clear(); rzNear.Clear(); rzPlates.Clear(); rzPlateText.Clear(); rzInNs = -1;
            rzEnv = null; rzSkyMat = null; rzCloudMat = null; rzClockMat = null; rzMatSaved = false;
            rzRng.Randomize();
            WorldWeather.Season = WorldWeather.SeasonSetting >= 0 ? WorldWeather.SeasonSetting : (int)(rzRng.Randi() % 5u);
            if (!WorldWeather.Pin) WorldWeather.Hour = -1f;
            try
            {
                foreach (var ch in GetChildren()) if (ch is WorldEnvironment we && we.Environment != null) rzEnv = we.Environment;
                if (rzEnv != null && rzEnv.Sky != null) rzSkyMat = rzEnv.Sky.SkyMaterial as ProceduralSkyMaterial;
            }
            catch (System.Exception ex) { GD.PrintErr("Realism environment: " + ex.Message); }
            try { RzCollectLeaves(); RzApplyLeaves(); } catch (System.Exception ex) { GD.PrintErr("Realism trees: " + ex.Message); }
            try { RzBuildPlatforms(); } catch (System.Exception ex) { GD.PrintErr("Realism platforms: " + ex.Message); }
            try { RzBuildOhe(); } catch (System.Exception ex) { GD.PrintErr("Realism overhead line: " + ex.Message); }
            try { RzBuildSkyAndRain(); } catch (System.Exception ex) { GD.PrintErr("Realism sky: " + ex.Message); }
            try { RzBuildLights(); } catch (System.Exception ex) { GD.PrintErr("Realism lights: " + ex.Message); }
            try
            {
                if (matRail != null) { rzRailRough = matRail.Roughness; }
                if (matGravel != null) { rzGravelCol = matGravel.AlbedoColor; rzGravelRough = matGravel.Roughness; }
                rzMatSaved = true;
            }
            catch (System.Exception ex) { GD.PrintErr("Realism materials: " + ex.Message); }
            rzWet = 0f; rzMud = 0f; rzFlash = 0f; rzThunderT = -1f; rzBoltT = rzRng.RandfRange(6f, 18f);
            RzPickWeather(true);
            rzRoll = rzRng.RandfRange(240f, 540f);
            rzReady = true;
        }

        float RzClockHour()
        {
            int m = ScheduleStore.ParseTime(sc.Net.clockStart);
            return m >= 0 ? m / 60f : 12f;
        }

        // ------------------------------------------------------------------ every frame
        void RzTick(float dt)
        {
            if (sc != rzSeen) { rzSeen = sc; rzReady = false; if (sc != null) RzBegin(); }
            if (sc == null || !rzReady) return;
            if (paused) { if (raOk) RaRain(dt, 0f, true); else if (rzRainSnd != null) rzRainSnd.VolumeDb = -80f; return; }
            if (WorldWeather.Hour < 0f) WorldWeather.Hour = RzClockHour();
            float lapse = Mathf.Max(1f, WorldWeather.Lapse), dtw = dt * Mathf.Sqrt(lapse);
            WorldWeather.Hour += dt * lapse / 3600f; if (WorldWeather.Hour >= 24f) WorldWeather.Hour -= 24f;
            if (WorldWeather.Dirty) { WorldWeather.Dirty = false; RzSettingsChanged(); }

            rzRoll -= dt; if (rzRoll <= 0f) { RzPickWeather(false); rzRoll = rzRng.RandfRange(240f, 540f) / Mathf.Sqrt(lapse); }
            rzSlow += dt; if (rzSlow > 5f) { rzSlow = 0f; RzFogHousekeeping(); }
            rzCloud = Mathf.MoveToward(rzCloud, rzCloudT, dtw / 60f);
            rzRain = Mathf.MoveToward(rzRain, rzRainT, dtw / 40f);
            rzFog = Mathf.MoveToward(rzFog, rzFogT, dtw / 120f);

            // wet ground: rain soaks it quickly, mud builds up more slowly; both dry out again after the rain stops
            float wetCap = .30f + .70f * rzRain, mudCap = Mathf.Max(0f, rzRain - .25f) * 1.2f;
            if (rzRain > .05f)
            {
                if (rzWet < wetCap) rzWet = Mathf.Min(wetCap, rzWet + rzRain * dtw / 45f);
                if (rzMud < mudCap) rzMud = Mathf.Min(mudCap, rzMud + rzRain * dtw / 100f);
            }
            else
            {
                rzWet = Mathf.Max(0f, rzWet - dtw / 300f * (1f - .4f * rzCloud));
                rzMud = Mathf.Max(0f, rzMud - dtw / 840f);
            }

            // lightning in a storm
            if (rzRain > .7f)
            {
                rzBoltT -= dt;
                if (rzBoltT <= 0f) { rzFlash = 1f; rzThunderT = raThDelay = rzRng.RandfRange(.4f, 3.5f); rzBoltT = rzRng.RandfRange(7f, 22f); }
            }
            rzFlash = Mathf.Max(0f, rzFlash - dt * 4.5f);
            if (rzThunderT >= 0f)
            {
                rzThunderT -= dt;
                if (rzThunderT < 0f)
                {
                    rzThunderT = -1f;
                    if (!RaThunder(false) && rzThunderSnd != null) { rzThunderSnd.PitchScale = rzRng.RandfRange(.75f, 1.1f); rzThunderSnd.Play(); }
                }
            }

            RzLook(dt);
            CompassUpdate();      // v5.176: heading for the HUD compass chip (MainCompass.cs)
            RzLights(dt);

            rzT4 += dt; if (rzT4 > .25f) { rzT4 = 0f; RzTryGround(); RzApplyWet(); RzNeutralCheck(); }
            rzT1 += dt; if (rzT1 > 1f) { rzT1 = 0f; RzUpdateClocks(); RzStatus(); }
            rzTPlate += dt; if (rzTPlate > .5f) { rzTPlate = 0f; RzUpdatePlates(); }
        }

        void RzStatus()
        {
            WorldWeather.Rain = rzRain; WorldWeather.Fog = rzFog; WorldWeather.Cloud = rzCloud; WorldWeather.Wet = rzWet; WorldWeather.Mud = rzMud;
            WorldWeather.Look = rzFog > .35f ? "Fog" : (rzRain > .7f ? "Heavy rain" : (rzRain > .15f ? "Light rain" : (rzCloud > .7f ? "Overcast" : (rzCloud > .3f ? "Partly cloudy" : "Clear"))));
        }

        // ------------------------------------------------------------------ weather choice
        void RzPickWeather(bool snap)
        {
            int st = 0, se = Mathf.Clamp(WorldWeather.Season, 0, 4);
            if (WorldWeather.WeatherSetting >= 0) st = RzSettingState[Mathf.Clamp(WorldWeather.WeatherSetting, 0, 4)];
            else
            {
                float r = rzRng.Randf(), acc = 0f; var w = RzW[se];
                for (int i = 0; i < 5; i++) { acc += w[i]; st = i; if (r < acc) break; }
            }
            rzCloudT = RzCloudOf[st]; rzRainT = RzRainOf[st];
            RzFogDecision();
            if (snap)
            {
                rzCloud = rzCloudT; rzRain = rzRainT; rzFog = rzFogT;
                if (rzRain > .05f) { rzWet = Mathf.Max(rzWet, .55f * rzRain + .1f); rzMud = Mathf.Max(rzMud, .4f * rzRain); }
            }
        }

        bool RzMorning(float h) { int se = Mathf.Clamp(WorldWeather.Season, 0, 4); return h > RzRise[se] - 1.5f && h < RzRise[se] + 2.8f; }
        static bool RzMidnight(float h) { return h >= 23.2f || h < 3.2f; }

        void RzFogDecision()
        {
            float h = WorldWeather.Hour < 0f ? 12f : WorldWeather.Hour, t = 0f; int se = Mathf.Clamp(WorldWeather.Season, 0, 4);
            if (WorldWeather.WeatherSetting == 4) t = .9f;
            else if (WorldWeather.WeatherSetting < 0)
            {
                if (RzMorning(h) && rzRng.Randf() < RzMorningFog[se]) t = rzRng.RandfRange(.45f, 1f);
                else if (RzMidnight(h) && rzRng.Randf() < .22f) t = rzRng.RandfRange(.35f, .9f);
            }
            if (rzRainT > .3f) t = Mathf.Min(t, .25f);
            rzFogT = t;
        }

        void RzFogHousekeeping()
        {
            if (WorldWeather.WeatherSetting >= 0 || rzFogT <= 0f) return;
            float h = WorldWeather.Hour; if (!RzMorning(h) && !RzMidnight(h)) rzFogT = 0f;
        }

        void RzSettingsChanged()
        {
            if (WorldWeather.SeasonSetting >= 0) WorldWeather.Season = WorldWeather.SeasonSetting;
            try { RzApplyLeaves(); RzGroundSeason(); } catch (System.Exception ex) { GD.PrintErr("Realism season: " + ex.Message); }
            RzPickWeather(true);
            rzRoll = rzRng.RandfRange(240f, 540f);
        }

        // ------------------------------------------------------------------ trees follow the season
        void RzCollectLeaves()
        {
            foreach (var ch in GetChildren())
            {
                var mi = ch as MultiMeshInstance3D;
                if (mi == null || mi.Multimesh == null || !mi.Multimesh.UseColors) continue;
                var sm = mi.Multimesh.Mesh as SphereMesh; if (sm == null) continue;
                if (Mathf.Abs(sm.Radius - 2.1f) > .01f && Mathf.Abs(sm.Radius - .9f) > .01f) continue;      // tree crowns and bushes
                int n = mi.Multimesh.InstanceCount; var orig = new Color[n];
                for (int i = 0; i < n; i++) orig[i] = mi.Multimesh.GetInstanceColor(i);
                rzLeaves.Add(new RzLeaf { MM = mi.Multimesh, Orig = orig });
            }
        }

        static Color RzSeasonLeaf(Color c, int s)
        {
            switch (s)
            {
                case 0: return c.Lerp(new Color(.50f, .45f, .18f), .40f);
                case 1: return new Color(c.R * .78f, Mathf.Min(1f, c.G * 1.15f), c.B * .8f);
                case 2: return c.Lerp(new Color(.58f, .40f, .14f), .30f);
                case 3: return c.Lerp(new Color(.46f, .50f, .30f), .35f);
                default: return new Color(Mathf.Min(1f, c.R * 1.1f), Mathf.Min(1f, c.G * 1.2f), c.B * .9f);
            }
        }

        void RzApplyLeaves()
        {
            int s = Mathf.Clamp(WorldWeather.Season, 0, 4);
            foreach (var lf in rzLeaves)
                for (int i = 0; i < lf.Orig.Length; i++) lf.MM.SetInstanceColor(i, RzSeasonLeaf(lf.Orig[i], s));
        }

        // ------------------------------------------------------------------ ground
        void RzTryGround()
        {
            if (rzGroundMat != null || rzGroundTries > 60) return;
            rzGroundTries++;
            try
            {
                foreach (var ch in GetChildren())
                {
                    var mi = ch as MeshInstance3D;
                    if (mi == null || !(mi.Mesh is PlaneMesh)) continue;
                    var sm = mi.MaterialOverride as ShaderMaterial; if (sm == null || sm.Shader == null) continue;
                    string code = sm.Shader.Code;
                    if (code.Contains("// v82 weather")) { rzGroundMat = sm; RzGroundSeason(); return; }
                    if (!code.Contains("// v89 ground")) continue;
                    string c2 = GroundShaderV89.Replace("render_mode diffuse_lambert, specular_disabled;", "render_mode diffuse_lambert;")
                        .Replace("varying vec3 wp;", RzGroundUniforms + "varying vec3 wp;")
                        .Replace("ALBEDO = pow(col, vec3(2.2));", RzGroundBlock)
                        .Replace("ROUGHNESS = 0.97;", "ROUGHNESS = rz_rough;");
                    if (!c2.Contains("// v82 weather") || !c2.Contains("rz_rough")) { rzGroundTries = 999; return; }
                    var gm = new ShaderMaterial { Shader = new Shader { Code = c2 } };
                    gm.SetShaderParameter("grass_tex", sm.GetShaderParameter("grass_tex"));
                    gm.SetShaderParameter("dirt_tex", sm.GetShaderParameter("dirt_tex"));
                    gm.SetShaderParameter("macro_tex", sm.GetShaderParameter("macro_tex"));
                    mi.MaterialOverride = gm; rzGroundMat = gm; RzGroundSeason(); return;
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Realism ground: " + ex.Message); rzGroundTries = 999; }
        }

        void RzGroundSeason()
        {
            if (rzGroundMat == null) return;
            int s = Mathf.Clamp(WorldWeather.Season, 0, 4);
            Vector3[] tint = { new Vector3(1.02f, .98f, .90f), new Vector3(.92f, 1f, .92f), new Vector3(1f, .97f, .90f), new Vector3(.97f, .99f, 1.02f), new Vector3(1f, 1.02f, .95f) };
            rzGroundMat.SetShaderParameter("season_dry", RzDry[s]); rzGroundMat.SetShaderParameter("season_lush", RzLush[s]); rzGroundMat.SetShaderParameter("season_tint", tint[s]);
        }

        void RzApplyWet()
        {
            if (rzGroundMat != null) { rzGroundMat.SetShaderParameter("wet", rzWet); rzGroundMat.SetShaderParameter("mud", rzMud); }
            if (!rzMatSaved) return;
            if (matRail != null) matRail.Roughness = Mathf.Lerp(rzRailRough, .30f, rzWet);
            if (matGravel != null) { matGravel.AlbedoColor = RzDim(rzGravelCol, 1f - .33f * rzWet); matGravel.Roughness = Mathf.Lerp(rzGravelRough, .55f, rzWet); }
        }

        // ------------------------------------------------------------------ sun, moon, sky, fog, clouds, rain (every frame)
        void RzLook(float dt)
        {
            int se = Mathf.Clamp(WorldWeather.Season, 0, 4); float h = WorldWeather.Hour, rise = RzRise[se], set = RzSet[se], smax = RzSunMax[se];
            float elev, sunT = 0f, u = .5f;
            if (h >= rise && h <= set) { sunT = (h - rise) / (set - rise); elev = smax * Mathf.Sin(Mathf.Pi * sunT); }
            else { float len = 24f - (set - rise); u = (h > set ? h - set : h + 24f - set) / len; sunT = h > set ? 1f : 0f; elev = -45f * Mathf.Sin(Mathf.Pi * u); }
            float dayK = RzSs(-5f, 14f, elev), nightK = 1f - dayK, twi = Mathf.Clamp(1f - Mathf.Abs(elev) / 9f, 0f, 1f);
            float cl = rzCloud, rn = rzRain, fg = rzFog;
            rzDark = Mathf.Clamp(nightK + cl * .25f * dayK + fg * .2f, 0f, 1f);

            if (sun != null)
            {
                // v5.176: real directions. The route Secunderabad -> Ghatkesar runs along -Z = east, so +X is south. The light yaw 180 puts the sun in the east (-Z),
                // 90 in the south (+X) and 0 in the west (+Z): the sun rises in the east, stands in the south at noon and sets in the west; the moon rises in the east at dusk.
                float yawSun = 180f - 180f * sunT, yawMoon = 180f - 180f * u;
                sun.RotationDegrees = new Vector3(-(Mathf.Max(elev, 3f) * dayK + 42f * nightK), yawSun * dayK + yawMoon * nightK, 0f);
                float sunE = 1.15f * dayK * (1f - .78f * cl) * (1f - .25f * rn) * (1f - .5f * fg), moonE = .14f * nightK * (1f - .7f * cl);
                sun.LightEnergy = sunE + moonE + rzFlash * 2.2f;
                sun.LightColor = new Color(1f, .96f, .90f).Lerp(new Color(1f, .60f, .33f), twi).Lerp(new Color(.55f, .65f, 1f), nightK);
            }

            Color grey = new Color(.55f, .58f, .63f).Lerp(new Color(.27f, .29f, .33f), rn);
            float dayMul = .16f + .84f * dayK;
            Color top = new Color(.015f, .025f, .07f).Lerp(new Color(.20f, .44f, .82f), dayK).Lerp(new Color(.30f, .28f, .52f), twi * .55f);
            Color hor = new Color(.05f, .06f, .11f).Lerp(new Color(.80f, .85f, .90f), dayK).Lerp(new Color(.98f, .58f, .34f), twi * .8f);
            if (se == 0) hor = hor.Lerp(new Color(.85f, .80f, .70f), .25f * dayK);
            top = top.Lerp(RzDim(grey, dayMul), cl * .9f); hor = hor.Lerp(RzDim(grey, dayMul * 1.1f), cl * .92f);
            top = top.Lerp(new Color(.85f, .88f, 1f), rzFlash * .6f); hor = hor.Lerp(new Color(.85f, .88f, 1f), rzFlash * .6f);
            if (rzSkyMat != null)
            {
                rzSkyMat.SkyTopColor = top; rzSkyMat.SkyHorizonColor = hor; rzSkyMat.GroundHorizonColor = hor.Darkened(.15f);
                rzSkyMat.GroundBottomColor = new Color(.30f, .40f, .30f).Lerp(new Color(.02f, .03f, .025f), nightK).Lerp(RzDim(grey, .3f * dayMul), cl * .4f);
            }
            Color fc = new Color(.035f, .045f, .075f).Lerp(new Color(.74f, .79f, .85f), dayK).Lerp(new Color(.95f, .66f, .48f), twi * .35f);
            fc = fc.Lerp(RzDim(new Color(.60f, .62f, .65f), .28f + .72f * dayK), Mathf.Max(cl * .5f, fg * .5f));
            if (rzEnv != null)
            {
                rzEnv.FogLightColor = fc;
                rzEnv.FogDensity = .0009f + cl * .0004f + rn * .0022f + fg * .017f;
                rzEnv.FogSkyAffect = .55f + .4f * Mathf.Max(fg, rn);
                rzEnv.AmbientLightEnergy = Mathf.Lerp(.5f, 1f, dayK) * (1f - .22f * cl) + rzFlash * 1.2f;
                rzEnv.TonemapExposure = Mathf.Lerp(1.3f, 1.05f, dayK);
            }

            var camNode = GetViewport().GetCamera3D();
            Vector3 cp = camNode != null ? camNode.GlobalPosition : Vector3.Zero;
            if (rzCloudMat != null && rzCloudMesh != null)
            {
                rzWindX += dt * .0044f; rzWindY += dt * .0017f;
                Color ct = RzDim(new Color(1f, .98f, .95f), .12f + .88f * dayK).Lerp(RzDim(new Color(1f, .60f, .40f), .5f), twi * .6f * dayK);
                rzCloudMat.SetShaderParameter("cover", cl);
                rzCloudMat.SetShaderParameter("tint", new Vector3(ct.R, ct.G, ct.B));
                rzCloudMat.SetShaderParameter("dark", Mathf.Clamp(rn * .9f + cl * .25f, 0f, 1f));
                rzCloudMat.SetShaderParameter("wind", new Vector2(rzWindX, rzWindY));
                rzCloudMat.SetShaderParameter("center", new Vector2(cp.X, cp.Z));
                rzCloudMesh.Visible = cl > .02f; rzCloudMesh.Position = new Vector3(cp.X, 650f, cp.Z);
            }
            if (rzRainRoot != null && rzRainP != null)
            {
                rzRainRoot.Position = cp;
                bool em = rn > .04f; if (rzRainP.Emitting != em) rzRainP.Emitting = em;
                float ratio = Mathf.Clamp(rn, .05f, 1f); if (Mathf.Abs(rzRainP.AmountRatio - ratio) > .03f) rzRainP.AmountRatio = ratio;
            }
            if (raOk) RaRain(dt, rn, false);
            else if (rzRainSnd != null) rzRainSnd.VolumeDb = rn > .04f ? Mathf.LinearToDb(Mathf.Clamp(rn * .5f, .02f, .5f)) : -80f;
        }

        // ------------------------------------------------------------------ sky layers, rain and sounds (built once per drive)
        static AudioStreamWav RzNoise(int rate, float seconds, float lp, float gain, bool thunder, int seed)
        {
            int n = (int)(rate * seconds); var data = new byte[n * 2]; var rng = new RandomNumberGenerator { Seed = (ulong)seed }; float y = 0f;
            for (int i = 0; i < n; i++)
            {
                float x = rng.Randf() * 2f - 1f; y += lp * (x - y);
                float env = 1f;
                if (thunder) { float t = (float)i / n; env = Mathf.Exp(-3.2f * t) * (1f - Mathf.Exp(-t * 40f)) * (.6f + .4f * Mathf.Sin(t * 38f)); }
                short v = (short)(Mathf.Clamp(y * gain * env, -1f, 1f) * 30000f);
                data[i * 2] = (byte)(v & 0xff); data[i * 2 + 1] = (byte)((v >> 8) & 0xff);
            }
            return new AudioStreamWav { Data = data, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Stereo = false, LoopMode = thunder ? AudioStreamWav.LoopModeEnum.Disabled : AudioStreamWav.LoopModeEnum.Forward, LoopBegin = 0, LoopEnd = n };
        }

        void RzBuildSkyAndRain()
        {
            rzCloudMat = new ShaderMaterial { Shader = new Shader { Code = RzCloudShader } };
            rzCloudMesh = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(4400f, 4400f) }, MaterialOverride = rzCloudMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = new Vector3(0f, 650f, 0f), Visible = false };
            AddChild(rzCloudMesh); rzNodes.Add(rzCloudMesh);

            rzRainRoot = new Node3D(); AddChild(rzRainRoot); rzNodes.Add(rzRainRoot);
            var pm = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(18f, .5f, 18f),
                Direction = new Vector3(.12f, -1f, 0f), Spread = 3f, Gravity = new Vector3(0f, -12f, 0f), InitialVelocityMin = 16f, InitialVelocityMax = 22f
            };
            var qm = new QuadMesh { Size = new Vector2(.012f, .7f) };
            qm.Material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(.78f, .84f, .92f, .38f),
                BillboardMode = BaseMaterial3D.BillboardModeEnum.FixedY, CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
            rzRainP = new GPUParticles3D
            {
                Amount = 3200, Lifetime = 1.1, ProcessMaterial = pm, DrawPass1 = qm, Position = new Vector3(0f, 11f, 0f), Emitting = false, LocalCoords = false, Preprocess = 1.0,
                VisibilityAabb = new Aabb(new Vector3(-30f, -30f, -30f), new Vector3(60f, 60f, 60f))
            };
            rzRainRoot.AddChild(rzRainP);

            rzRainSnd = new AudioStreamPlayer { Stream = RzNoise(22050, 2f, .35f, 1.6f, false, 11), VolumeDb = -80f }; AddChild(rzRainSnd); rzNodes.Add(rzRainSnd); rzRainSnd.Play();
            rzThunderSnd = new AudioStreamPlayer { Stream = RzNoise(22050, 4f, .03f, 9f, true, 12), VolumeDb = -4f }; AddChild(rzThunderSnd); rzNodes.Add(rzThunderSnd);
            RaBuild();      // v5.87: recorded rain loops and thunder replace the synthetic ones when the files are in Assets/Audio/Rain
        }

        // ------------------------------------------------------------------ real lights, near the player only
        void RzBuildLights()
        {
            rzHead = new SpotLight3D { SpotRange = 140f, SpotAngle = 17f, SpotAttenuation = 1.2f, LightEnergy = 0f, LightColor = new Color(1f, .95f, .80f), ShadowEnabled = false, Visible = false };
            AddChild(rzHead); rzNodes.Add(rzHead);
            for (int i = 0; i < rzOmni.Length; i++)
            {
                var o = new OmniLight3D { OmniRange = i == 0 ? 9f : 16f, OmniAttenuation = 1.3f, LightEnergy = 0f, LightColor = i == 0 ? new Color(1f, .85f, .60f) : new Color(1f, .90f, .70f), ShadowEnabled = false, Visible = false };
                AddChild(o); rzNodes.Add(o); rzOmni[i] = o; rzOmniTo[i] = Vector3.Zero;
            }
        }

        bool RzPlayer(out Vector3 p, out Vector3 d)
        {
            p = Vector3.Zero; d = Vector3.Forward;
            if (sc == null || sc.Train == null) return false;
            var e = sc.Train.FrontSeg.Edge; if (e == null) return false;
            float s = Mathf.Clamp(sc.Train.FrontOffset, 0f, e.Length); p = e.PosAt(s); d = e.DirAt(s); return true;
        }

        void RzLights(float dt)
        {
            Vector3 pp, dd; if (!RzPlayer(out pp, out dd)) return;
            bool on = rzDark > .2f;
            if (rzHead != null)
            {
                rzHead.Visible = on; rzHead.LightEnergy = 3.5f * rzDark;
                if (on) rzHead.Transform = new Transform3D(Basis.LookingAt(dd, Vector3.Up), pp + Vector3.Up * 2.6f + dd * 2f);
            }
            if (rzOmni[0] != null) { rzOmni[0].Visible = on; rzOmni[0].LightEnergy = .9f * rzDark; if (on) rzOmni[0].Position = pp + Vector3.Up * 2.6f - dd * 2.5f; }
            rzTLamp += dt;
            if (rzTLamp > .3f)
            {
                rzTLamp = 0f;
                for (int k = 1; k < rzOmni.Length; k++) rzOmniTo[k] = Vector3.Zero;
                if (on)
                {
                    var best = new float[3] { 4900f, 4900f, 4900f }; var bi = new int[3] { -1, -1, -1 };
                    for (int i = 0; i < rzLamps.Count; i++)
                    {
                        float d2 = (rzLamps[i] - pp).LengthSquared();
                        for (int k = 0; k < 3; k++) if (d2 < best[k]) { for (int j = 2; j > k; j--) { best[j] = best[j - 1]; bi[j] = bi[j - 1]; } best[k] = d2; bi[k] = i; break; }
                    }
                    for (int k = 0; k < 3; k++) rzOmniTo[k + 1] = bi[k] >= 0 ? rzLamps[bi[k]] : Vector3.Zero;
                }
            }
            for (int k = 1; k < rzOmni.Length; k++)
            {
                var o = rzOmni[k]; if (o == null) continue;
                bool has = on && rzOmniTo[k] != Vector3.Zero;
                o.Visible = has; o.LightEnergy = has ? 1.8f * rzDark : 0f;
                if (has) o.Position = (o.Position - rzOmniTo[k]).LengthSquared() > 1600f ? rzOmniTo[k] : o.Position.Lerp(rzOmniTo[k], Mathf.Min(1f, dt * 8f));
            }
        }

        // ------------------------------------------------------------------ platforms: passengers, clocks, vendors
        void RzBuildPlatforms()
        {
            var P = fxPlat; int n = P.Count; if (n < 6) return;
            var rng = new RandomNumberGenerator { Seed = 82 };
            var vc = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .9f };
            rzClockMat = new ShaderMaterial { Shader = new Shader { Code = RzClockShader } };
            var bulbMat = new StandardMaterial3D { AlbedoColor = new Color(1f, .92f, .65f), EmissionEnabled = true, Emission = new Color(1f, .88f, .55f), EmissionEnergyMultiplier = 2.2f };
            var box = new BoxMesh { Size = Vector3.One };
            var bLegs = new RzBatch(box, vc, true, 230f);
            var bTorso = new RzBatch(new CapsuleMesh { Radius = .2f, Height = .8f, RadialSegments = 6, Rings = 2 }, vc, true, 230f);
            var bHead = new RzBatch(new SphereMesh { Radius = .12f, Height = .24f, RadialSegments = 6, Rings = 3 }, vc, true, 230f);
            var bStall = new RzBatch(box, vc, true, 220f);
            var bBulb = new RzBatch(box, bulbMat, false, 160f);
            var bClock = new RzBatch(new QuadMesh { Size = new Vector2(.95f, .95f) }, rzClockMat, false, 230f);
            Vector3 up = Vector3.Up; string[] stallNames = { "TEA / CHAI", "BOOKS", "WATER", "SNACKS", "FRUITS", "COLD DRINKS" };
            Color[] stallCols = { new Color(.75f, .20f, .18f), new Color(.15f, .40f, .70f), new Color(.20f, .55f, .30f), new Color(.92f, .75f, .18f), new Color(.85f, .85f, .80f) };

            void Person(Vector3 pos, Color shirt, bool vendor)
            {
                float s = rng.RandfRange(.92f, 1.06f); var yaw = new Basis(up, rng.Randf() * Mathf.Tau);
                bLegs.Add(Xf(yaw, pos + up * (.425f * s), new Vector3(.30f, .85f * s, .20f)), RzPants[rng.RandiRange(0, RzPants.Length - 1)]);
                bTorso.Add(Xf(yaw, pos + up * (1.17f * s), new Vector3(s, s, s)), shirt);
                bHead.Add(Xf(yaw, pos + up * (1.68f * s), new Vector3(s, s, s)), RzSkin[rng.RandiRange(0, RzSkin.Length - 1)]);
                if (!vendor && rng.Randf() < .25f) bStall.Add(Xf(yaw, pos + yaw.X * .4f + up * .15f, new Vector3(.45f, .30f, .25f)), RzShirts[rng.RandiRange(0, RzShirts.Length - 1)].Darkened(.3f));
            }

            for (int i = 0; i + 3 < n; i += 3)
            {
                Vector3 c = P[i], nx = P[i + 3], dv = nx - c; dv.Y = 0f; float dl = dv.Length();
                if (dl < 6f || dl > 14f || (P[i + 1] - c).Length() > 8f || (P[i + 2] - c).Length() > 8f) continue;
                if (PfFobZone(c)) continue;
                Vector3 d = dv / dl, rt = Right(d); float top = c.Y + SecTop;
                Vector3[] smp = { c, P[i + 1], P[i + 2] };
                if (i % 9 == 0) rzLamps.Add(new Vector3(c.X, top + 4.4f, c.Z));
                if (i % 36 == 0)       // a clock on a pole every 120 m
                {
                    Vector3 cp = new Vector3(c.X, top + 3.3f, c.Z);
                    bStall.Add(Xf(Basis.Identity, new Vector3(c.X, top + 1.5f, c.Z), new Vector3(.10f, 3.0f, .10f)), new Color(.15f, .16f, .18f));
                    bClock.Add(Xf(Basis.LookingAt(d, up), cp - d * .04f, Vector3.One), Colors.White);
                    bClock.Add(Xf(Basis.LookingAt(-d, up), cp + d * .04f, Vector3.One), Colors.White);
                    continue;
                }
                if (i % 27 == 6)       // a vendor stall every 90 m
                {
                    float fs = rng.Randf() < .5f ? 1f : -1f; Color col = stallCols[rng.RandiRange(0, stallCols.Length - 1)];
                    Vector3 sc0 = new Vector3(c.X, top, c.Z); var bd = Basis.LookingAt(d, up);
                    bStall.Add(Xf(bd, sc0 + rt * fs * .30f + up * .5f, new Vector3(.5f, 1.0f, 1.8f)), col);
                    bStall.Add(Xf(bd, sc0 + rt * fs * .30f + up * 1.03f, new Vector3(.7f, .06f, 1.9f)), new Color(.55f, .38f, .22f));
                    bStall.Add(Xf(bd, sc0 - rt * fs * .45f + up * 1.0f, new Vector3(.05f, 2.0f, 1.8f)), col.Darkened(.25f));
                    bStall.Add(Xf(bd, sc0 + rt * fs * .05f + up * 2.3f, new Vector3(1.4f, .06f, 2.1f)), stallCols[rng.RandiRange(0, stallCols.Length - 1)]);
                    for (int k = -1; k <= 1; k += 2) { bStall.Add(Xf(bd, sc0 + rt * fs * .65f + d * (k * .9f) + up * 1.15f, new Vector3(.05f, 2.3f, .05f)), new Color(.2f, .2f, .22f)); bStall.Add(Xf(bd, sc0 - rt * fs * .5f + d * (k * .9f) + up * 1.15f, new Vector3(.05f, 2.3f, .05f)), new Color(.2f, .2f, .22f)); }
                    for (int k = 0; k < 3; k++) bStall.Add(Xf(bd, sc0 + rt * fs * .30f + d * (-.5f + k * .5f) + up * 1.2f, new Vector3(.22f, .22f, .22f)), RzShirts[rng.RandiRange(0, RzShirts.Length - 1)]);
                    bBulb.Add(Xf(bd, sc0 + rt * fs * .45f + up * 2.15f, new Vector3(.12f, .12f, .12f)), Colors.White);
                    Person(sc0 - rt * fs * .15f, RzShirts[rng.RandiRange(0, RzShirts.Length - 1)], true);
                    var lab = new Label3D { Text = stallNames[rng.RandiRange(0, stallNames.Length - 1)], FontSize = 42, PixelSize = .004f, Modulate = Colors.White, OutlineSize = 8, OutlineModulate = Colors.Black, Billboard = BaseMaterial3D.BillboardModeEnum.Disabled, VisibilityRangeEnd = 70f };
                    AddChild(lab); lab.Transform = new Transform3D(Basis.LookingAt(-rt * fs, up), sc0 + rt * fs * .72f + up * 2.0f); rzNodes.Add(lab);
                    continue;
                }
                if (rng.Randf() < .30f)        // a group of waiting passengers
                {
                    int cnt = rng.RandiRange(2, 6);
                    for (int k = 0; k < cnt; k++)
                    {
                        Vector3 b = smp[rng.RandiRange(0, 2)] + d * rng.RandfRange(-4.5f, 4.5f) + rt * rng.RandfRange(-.5f, .5f);
                        Person(new Vector3(b.X, top, b.Z), RzShirts[rng.RandiRange(0, RzShirts.Length - 1)], false);
                    }
                }
            }
            bLegs.Build(this, rzNodes); bTorso.Build(this, rzNodes); bHead.Build(this, rzNodes); bStall.Build(this, rzNodes); bBulb.Build(this, rzNodes); bClock.Build(this, rzNodes);
        }

        void RzUpdateClocks()
        {
            if (rzClockMat == null) return;
            float h = WorldWeather.Hour; if (h < 0f) return;
            rzClockMat.SetShaderParameter("hrs", Mathf.PosMod(h, 12f));
            rzClockMat.SetShaderParameter("mins", (h - Mathf.Floor(h)) * 60f);
            rzClockMat.SetShaderParameter("glow", Mathf.Clamp(rzDark * .8f, 0f, .8f));
        }

        // ------------------------------------------------------------------ overhead line: mast numbers, section insulators, neutral sections
        void RzBoard(Vector3 pos, Vector3 face, string text, Color plate, Color ink, float w, float hgt)
        {
            var q = Basis.LookingAt(-face, Vector3.Up);
            Box(this, pos + Vector3.Up * 1.3f, q, new Vector3(.10f, 2.6f, .10f), Mat(new Color(.25f, .25f, .27f)));
            Box(this, pos + Vector3.Up * 2.6f, q, new Vector3(w, hgt, .05f), Mat(plate));
            var l = new Label3D { Text = text, FontSize = 30, PixelSize = .0035f, Modulate = ink, Billboard = BaseMaterial3D.BillboardModeEnum.Disabled, VisibilityRangeEnd = 300f };
            AddChild(l); l.Transform = new Transform3D(q, pos + Vector3.Up * 2.6f + face * .04f); rzNodes.Add(l);
        }

        void RzBuildOhe()
        {
            string[] ids = { "d0", "d1", "d2", "d3", "d4", "d5", "d6", "d7", "d8", "d9", "d10", "d11", "d12", "d13", "d14", "d15", "d16", "d17" };
            var start = new Dictionary<string, float>(); float acc = 0f;
            foreach (var id in ids) { TEdge ed; if (sc.Graph.Edges.TryGetValue(id, out ed)) { start[id] = acc; acc += ed.Length; } }
            foreach (var e in sc.Graph.Edges.Values)
            {
                if (e.Virtual) continue;
                float st0; bool known = start.TryGetValue(e.Id, out st0); int m = 0;
                for (float s = .5f * MastSpacing; s < e.Length; s += MastSpacing, m++)
                {
                    string text;
                    if (known) { float dist = Mathf.Max(0f, st0 + s - 765f); int km = (int)(dist / 1000f); text = km + "/" + ((int)((dist - km * 1000f) / MastSpacing) + 1); }
                    else text = e.Id.ToUpperInvariant() + "/" + (m + 1);
                    Vector3 r = Right(e.DirAt(s));
                    rzMasts.Add(new RzMastInfo { Pos = e.PosAt(s) - r * 3.5f + Vector3.Up * 3.4f, Face = r, Text = text });
                }
            }
            var plateMesh = new BoxMesh { Size = new Vector3(.55f, .32f, .02f) }; var plateMat = Mat(new Color(.95f, .95f, .90f));
            for (int i = 0; i < 24; i++)
            {
                var root = new Node3D { Visible = false }; AddChild(root);
                root.AddChild(new MeshInstance3D { Mesh = plateMesh, MaterialOverride = plateMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
                var lab = new Label3D { FontSize = 36, PixelSize = .0035f, Modulate = Colors.Black, Billboard = BaseMaterial3D.BillboardModeEnum.Disabled, Position = new Vector3(0f, 0f, .013f) };
                root.AddChild(lab); rzPlates.Add(root); rzPlateText.Add(lab); rzNodes.Add(root);
            }

            // one neutral section (phase break) on every long main-line piece, with section insulators at both ends and warning boards
            var white = Mat(new Color(.93f, .93f, .90f)); var pale = Mat(new Color(.70f, .78f, .90f));
            foreach (var e in sc.Graph.Edges.Values)
            {
                if (e.Virtual || e.Turnout || e.Length < 1500f) continue;
                float s = Mathf.Round(e.Length * .5f / MastSpacing) * MastSpacing;
                if (s < 450f || s > e.Length - 450f) continue;
                rzNs.Add(new KeyValuePair<TEdge, float>(e, s));
                Vector3 d0 = e.DirAt(s);
                Box(this, e.PosAt(s) + Vector3.Up * 6.25f, Basis.LookingAt(d0, Vector3.Up), new Vector3(.07f, .07f, 50f), pale);        // the dead (neutral) stretch of contact wire
                for (int k = -1; k <= 1; k += 2)
                {
                    float sk = s + k * 25f; Vector3 dk = e.DirAt(sk); var qk = Basis.LookingAt(dk, Vector3.Up); Vector3 pk = e.PosAt(sk);
                    Box(this, pk + Vector3.Up * 6.25f, qk, new Vector3(.12f, .12f, 2.6f), white);          // section insulator in the contact wire
                    Box(this, pk + Vector3.Up * 7.05f, qk, new Vector3(.20f, .20f, 1.4f), white);          // and in the catenary wire
                    for (int j = -1; j <= 1; j += 2) Box(this, pk + dk * (j * .8f) + Vector3.Up * 6.25f, qk, new Vector3(.2f, .2f, .12f), white);
                }
                // boards for both running directions: k = +1 trains run with the edge direction, k = -1 against it; every board faces the oncoming train
                Color yel = new Color(.95f, .80f, .10f), blk = new Color(.05f, .05f, .05f);
                float[] offs = { -420f, -60f, 60f }; string[] txt = { "NEUTRAL\nSECTION\nAHEAD", "OPEN\nDJ", "CLOSE\nDJ" };
                for (int k = 1; k >= -1; k -= 2)
                {
                    Vector3 face = -d0 * k; float lat = k > 0 ? 3.0f : 3.6f;
                    for (int j = 0; j < 3; j++)
                    {
                        float sp = s + k * offs[j];
                        RzBoard(e.PosAt(sp) - Right(e.DirAt(sp)) * lat, face, txt[j], yel, blk, j == 0 ? 1.3f : .9f, j == 0 ? .9f : .6f);
                    }
                }
            }
        }

        // the nearest mast number plates are shown on a few reusable plates (a plate on every mast would be thousands of nodes)
        void RzUpdatePlates()
        {
            if (rzPlates.Count == 0 || rzMasts.Count == 0) return;
            Vector3 pp, dd; if (!RzPlayer(out pp, out dd)) return;
            rzNear.Clear();
            for (int i = 0; i < rzMasts.Count; i++)
            {
                float d2 = (rzMasts[i].Pos - pp).LengthSquared();
                if (d2 < 22500f) rzNear.Add(new KeyValuePair<float, int>(d2, i));
            }
            rzNear.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int k = 0; k < rzPlates.Count; k++)
            {
                if (k >= rzNear.Count) { rzPlates[k].Visible = false; continue; }
                var mi = rzMasts[rzNear[k].Value];
                rzPlates[k].Visible = true; rzPlates[k].Transform = new Transform3D(Basis.LookingAt(-mi.Face, Vector3.Up), mi.Pos + mi.Face * .02f);
                rzPlateText[k].Text = mi.Text;
            }
        }

        // tells the driver when the train is inside a neutral section
        void RzNeutralCheck()
        {
            if (rzNs.Count == 0 || sc.Train == null) return;
            var t = sc.Train; var e = t.FrontSeg.Edge; int hit = -1;
            for (int i = 0; i < rzNs.Count; i++)
                if (rzNs[i].Key == e && Mathf.Abs(t.FrontOffset - rzNs[i].Value) < 25f) { hit = i; break; }
            if (hit != rzInNs)
            {
                if (hit >= 0) Toast("NEUTRAL SECTION - coast through", false, 4f);
                else if (rzInNs >= 0) Toast("Neutral section cleared", true, 2.5f);
                rzInNs = hit;
            }
        }
    }
}
