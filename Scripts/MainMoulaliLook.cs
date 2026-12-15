using Godot;

namespace TNBCY
{
    // v5.149 scenery helpers accidentally omitted when the look pass was split out.
    // Kept separate from MainMoulali.cs so the station's track and gameplay code is untouched.
    public partial class Main
    {
        StandardMaterial3D MlyWeather(Color baseColor, float weathering)
        {
            return new StandardMaterial3D
            {
                AlbedoColor = baseColor,
                Roughness = Mathf.Clamp(0.88f + weathering * 0.025f, 0.88f, 1f),
                Metallic = 0f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
        }

        void MlyBoxM(Vector3 center, Vector3 size, Material material, float tiltX = 0f)
        {
            Basis rot = Mathf.Abs(tiltX) > 1e-4f ? new Basis(Vector3.Right, tiltX) : Basis.Identity;
            var mi = Box(this, center, rot, size, material);
            mi.VisibilityRangeEnd = 1800f;
        }

        void MlyWalls()
        {
            float wz0 = MlyZ0 + 150f, wz1 = MlyZ1 - 120f;
            float len = wz0 - wz1, cz = (wz0 + wz1) * .5f;
            var cement = MlyWeather(MlyCement, 1.6f);
            MlyBoxM(new Vector3(-268.5f, 1.5f, cz), new Vector3(.3f, 3.0f, len), cement);
            MlyBoxM(new Vector3(-221.2f, 1.8f, cz), new Vector3(.3f, 3.6f, len), cement);
        }

        void MlyFootbridge()
        {
            // Two separated FOBs along the platforms. Each has a covered deck,
            // support columns, handrails and sloping stair flights down to both platforms.
            MlyFootbridgeAt((MlyZ0 + MlyZ1) * .5f - 145f);
            MlyFootbridgeAt((MlyZ0 + MlyZ1) * .5f + 145f);
        }

        void MlyFootbridgeAt(float zf)
        {
            float xW = -261.5f, xE = -228.2f, deckY = 6.6f, platTop = 1.44f;
            float cx = (xW + xE) * .5f, span = xE - xW + 3.6f;
            var conc = MlyWeather(new Color(.58f, .57f, .54f), .8f);
            var steel = MlyWeather(new Color(.30f, .32f, .35f), .6f);
            var roof = MlyWeather(new Color(.20f, .34f, .52f), .4f);
            MlyBoxM(new Vector3(cx, deckY, zf), new Vector3(span, .35f, 3.2f), conc);
            MlyBoxM(new Vector3(cx, deckY + .75f, zf - 1.5f), new Vector3(span, 1.0f, .1f), steel);
            MlyBoxM(new Vector3(cx, deckY + .75f, zf + 1.5f), new Vector3(span, 1.0f, .1f), steel);
            MlyBoxM(new Vector3(cx, deckY + 3.1f, zf), new Vector3(span, .15f, 4.0f), roof);
            for (float x = xW - 1.5f; x <= xE + 1.6f; x += 9f)
            {
                MlyBoxM(new Vector3(x, deckY + 1.6f, zf - 1.7f), new Vector3(.15f, 3.0f, .15f), steel);
                MlyBoxM(new Vector3(x, deckY + 1.6f, zf + 1.7f), new Vector3(.15f, 3.0f, .15f), steel);
            }
            foreach (float px in new[] { xW, xE })
            {
                MlyBoxM(new Vector3(px, deckY * .5f, zf - 1.3f), new Vector3(.5f, deckY, .5f), conc);
                MlyBoxM(new Vector3(px, deckY * .5f, zf + 1.3f), new Vector3(.5f, deckY, .5f), conc);
                foreach (float sg in new[] { 1f, -1f })
                {
                    float run = 14f, rise = deckY - platTop;
                    float ang = Mathf.Atan2(rise, run), stairLen = Mathf.Sqrt(run * run + rise * rise);
                    MlyBoxM(new Vector3(px, (deckY + platTop) * .5f, zf + sg * (1.6f + run * .5f)),
                        new Vector3(2.4f, .25f, stairLen), conc, sg * ang);
                    // Treads along the sloping flight, kept light-weight as individual narrow slabs.
                    for (int step = 0; step < 12; step++)
                    {
                        float f = (step + .5f) / 12f;
                        float y = deckY - rise * f;
                        float z = zf + sg * (1.6f + run * f);
                        MlyBoxM(new Vector3(px, y, z), new Vector3(2.35f, .07f, .42f), conc);
                    }
                }
            }
        }

        void MlyTank()
        {
            float x = -262f, z = -7735f;
            var leg = MlyWeather(new Color(.38f, .36f, .34f), 1.2f);
            var tankC = MlyWeather(new Color(.50f, .52f, .55f), 1.8f);
            var capC = MlyWeather(new Color(.34f, .36f, .38f), 1.4f);
            foreach (float dx in new[] { -2.6f, 2.6f })
                foreach (float dz in new[] { -2.6f, 2.6f })
                    MlyBoxM(new Vector3(x + dx, 4.5f, z + dz), new Vector3(.4f, 9f, .4f), leg);
            MlyBoxM(new Vector3(x, 9.2f, z), new Vector3(6.4f, .4f, 6.4f), leg);
            var body = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 3.2f, BottomRadius = 3.2f, Height = 5f, RadialSegments = 24 },
                MaterialOverride = tankC
            };
            AddChild(body); body.Position = new Vector3(x, 11.9f, z); body.VisibilityRangeEnd = 2000f;
            var cap = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = .1f, BottomRadius = 3.4f, Height = 1.2f, RadialSegments = 24 },
                MaterialOverride = capC
            };
            AddChild(cap); cap.Position = new Vector3(x, 15f, z); cap.VisibilityRangeEnd = 2000f;
            MlyBoxM(new Vector3(x + 3.4f, 5.5f, z), new Vector3(.15f, 11f, .8f), leg);
        }
    }
}
