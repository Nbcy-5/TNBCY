using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.93: 3D body of the coaches that belong to a coach set (Data/coaches.json), for example the LHB Rajdhani coaches.
    // One mesh per coach type and livery, shared by every coach of that kind, so many coaches cost few draw calls.
    public partial class Main
    {
        ArrayMesh LhbCoachMesh(VehicleSpec v, float L)
        {
            string key = "setcoach|" + v.coachSet + "|" + v.coachLivery + "|" + v.coachType + "|" + L.ToString("0.0");
            ArrayMesh m; if (carMeshes.TryGetValue(key, out m)) return m;

            CoachSetSpec set = CoachCatalog.Get(v.coachSet);
            CoachTypeSpec ty = set != null ? set.FindType(v.coachType) : null;
            LiverySpec lv = set != null ? set.FindLivery(v.coachLivery) : null;
            if (lv == null && set != null) lv = set.DefaultLivery();
            if (lv == null) lv = new LiverySpec();
            Color body = lv.BodyColor(), stripe = lv.StripeColor(), roof = lv.RoofColor(), under = lv.UnderColor();
            string style = ty != null ? ty.style : "ac";
            int wn = ty != null ? ty.windows : 9;

            m = BuildMesh(st =>
            {
                var glass = new Color(.05f, .09f, .14f); var frame = new Color(.10f, .10f, .12f);
                var steel = new Color(.36f, .37f, .41f); var black = new Color(.06f, .06f, .07f); var rubber = new Color(.09f, .09f, .10f);
                float bh = 3.0f, b0 = 1.05f, cy = b0 + bh * .5f, top = b0 + bh;
                float bl = L - .7f, half = bl * .5f;                    // body length; the gangways fill the rest up to L

                // shell and roof
                BoxC(st, new Vector3(0f, cy, 0f), new Vector3(3.2f, bh, bl), body);
                BoxC(st, new Vector3(0f, top + .08f, 0f), new Vector3(2.9f, .16f, bl - .3f), roof);
                BoxC(st, new Vector3(0f, top + .20f, 0f), new Vector3(2.0f, .10f, bl - .8f), roof.Lightened(.08f));

                // gold stripes: a wide one under the windows, two thin ones
                BoxC(st, new Vector3(0f, b0 + bh * .40f, 0f), new Vector3(3.23f, .16f, bl * .998f), stripe);
                BoxC(st, new Vector3(0f, b0 + bh * .40f - .24f, 0f), new Vector3(3.23f, .05f, bl * .998f), stripe);
                BoxC(st, new Vector3(0f, top - .30f, 0f), new Vector3(3.23f, .05f, bl * .998f), stripe);

                // windows (AC coaches and pantry) or louvres (power car)
                float wy = b0 + bh * .64f;
                if (style == "power")
                {
                    int n = Mathf.Max(2, wn); float span = (half - 2.2f) * 2f, pitch = span / n;
                    for (int i = 0; i < n; i++)
                    {
                        float z = -span * .5f + pitch * (i + .5f);
                        foreach (float sx in new[] { -1f, 1f })
                        {
                            BoxC(st, new Vector3(sx * 1.61f, b0 + bh * .52f, z), new Vector3(.06f, 1.7f, pitch * .72f), frame);
                            for (int k = 0; k < 4; k++)
                                BoxC(st, new Vector3(sx * 1.645f, b0 + bh * .52f - .6f + k * .4f, z), new Vector3(.03f, .07f, pitch * .62f), black);
                        }
                    }
                }
                else
                {
                    int n = Mathf.Max(2, wn); float span = (half - 3.3f) * 2f, pitch = span / n;
                    float wl = Mathf.Min(1.05f, pitch * .66f), wh = style == "pantry" ? .55f : .78f;
                    for (int i = 0; i < n; i++)
                    {
                        float z = -span * .5f + pitch * (i + .5f);
                        foreach (float sx in new[] { -1f, 1f })
                        {
                            BoxC(st, new Vector3(sx * 1.605f, wy, z), new Vector3(.05f, wh + .12f, wl + .12f), frame);
                            BoxC(st, new Vector3(sx * 1.625f, wy, z), new Vector3(.04f, wh, wl), glass);
                        }
                    }
                    if (style == "pantry")      // vents of the kitchen
                        foreach (float sx in new[] { -1f, 1f })
                            BoxC(st, new Vector3(sx * 1.62f, b0 + bh * .20f, 0f), new Vector3(.05f, .35f, 3.0f), frame);
                }

                // doors at both ends of both sides
                foreach (float ez in new[] { -1f, 1f })
                    foreach (float sx in new[] { -1f, 1f })
                    {
                        float z = ez * (half - 1.1f);
                        BoxC(st, new Vector3(sx * 1.615f, b0 + 1.05f, z), new Vector3(.05f, 2.1f, 1.05f), body.Darkened(.28f));
                        BoxC(st, new Vector3(sx * 1.64f, b0 + 1.75f, z), new Vector3(.04f, .62f, .55f), glass);
                    }

                // roof equipment
                if (style == "power")
                {
                    BoxC(st, new Vector3(0f, top + .40f, -bl * .15f), new Vector3(2.2f, .6f, 6.0f), steel);
                    CylC(st, new Vector3(.7f, top + .90f, bl * .30f), .2f, .55f, 1, frame);
                    CylC(st, new Vector3(-.7f, top + .90f, bl * .30f), .2f, .55f, 1, frame);
                }
                else
                {
                    foreach (float rz in new[] { -bl * .22f, bl * .22f })      // roof mounted air-conditioning units
                    {
                        BoxC(st, new Vector3(0f, top + .30f, rz), new Vector3(1.8f, .30f, 2.8f), steel);
                        BoxC(st, new Vector3(0f, top + .47f, rz), new Vector3(1.4f, .06f, 2.4f), frame);
                    }
                }

                // ends: end wall, rubber gangway, centre buffer coupler
                foreach (float sd in new[] { -1f, 1f })
                {
                    BoxC(st, new Vector3(0f, cy, sd * (half + .02f)), new Vector3(3.1f, 2.8f, .12f), body.Darkened(.4f));
                    BoxC(st, new Vector3(0f, b0 + 1.3f, sd * (half + .17f)), new Vector3(2.0f, 2.5f, .36f), rubber);
                    BoxC(st, new Vector3(0f, b0 + 1.3f, sd * (half + .17f)), new Vector3(1.55f, 2.2f, .40f), black);
                    BoxC(st, new Vector3(0f, .98f, sd * (L * .5f - .06f)), new Vector3(.5f, .42f, .6f), steel);
                    BoxC(st, new Vector3(0f, .98f, sd * (L * .5f - .55f)), new Vector3(.32f, .30f, .6f), black);
                }

                // underframe: skirt, equipment box, water tanks, bogie frames (the wheels are separate, they turn)
                float eqHalf = Mathf.Max(1f, L * .37f - 2.4f);
                BoxC(st, new Vector3(0f, 1.0f, 0f), new Vector3(3.0f, .16f, bl * .92f), under);
                BoxC(st, new Vector3(0f, .98f, 0f), new Vector3(2.4f, .42f, eqHalf * 2f), under);
                CylC(st, new Vector3(-.75f, .85f, 0f), .28f, 1.8f, 2, steel);
                CylC(st, new Vector3(.75f, .85f, 0f), .28f, 1.8f, 2, steel);
                foreach (float bz in new[] { -L * .37f, L * .37f }) BogieFrame(st, bz, new[] { -1.25f, 1.25f }, RailTop + .4575f, .97f, .14f);
            });
            carMeshes[key] = m; return m;
        }
    }
}
