using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // "Route Map" panel (top left). It is DATA DRIVEN: it draws whatever stations the route lists in Data/routes.json
    // (names + stationKm), so when many more stations are added to a route the map grows with no code change.
    // With many stations only the terminals, the stations next to the train and an even spread get a name label,
    // so the map stays readable. Main.FillHud (MainHudInfo.cs) fills the fields every frame.
    public class RouteMapPanel
    {
        public readonly List<string> Names = new List<string>();   // in travel order: Names[0] = where the train starts (bottom), last = destination (top)
        public readonly List<float> Fracs = new List<float>();     // 0..1 position of each station along the trip
        public float Progress;                                      // 0..1 where the train is
        public string DistLeft = "", Eta = "";

        static float Hash(int i, int j)
        {
            unchecked
            {
                int n = i * 374761393 + j * 668265263; n = (n ^ (n >> 13)) * 1274126177;
                return ((n ^ (n >> 16)) & 0xffff) / 65535f;
            }
        }

        static float Smooth(float t) { return t * t * (3f - 2f * t); }

        public void Draw(CanvasItem ci, Vector2 s)
        {
            float k = HudLayout.K(s); Rect2 r = HudLayout.Map(s);
            Color white = Colors.White;
            HudLayout.Box(ci, r, HudLayout.Glass, HudLayout.Edge, 14f * k, 1.4f * k);

            // header: pin, title, close (X) / reopen (+)
            var pin = new Vector2(r.Position.X + 26f * k, r.Position.Y + 25f * k);
            ci.DrawArc(pin, 9f * k, 0f, Mathf.Tau, 20, Ui.Gold, 2.4f * k, true);
            ci.DrawCircle(pin, 3.2f * k, Ui.Gold);
            ci.DrawColoredPolygon(new[] { pin + new Vector2(-7f, 6f) * k, pin + new Vector2(7f, 6f) * k, pin + new Vector2(0f, 17f) * k }, Ui.Gold);
            HudLayout.Text(ci, "Route Map", new Vector2(r.Position.X + 52f * k, r.Position.Y + 34f * k), 25f * k, white);
            var xc = new Vector2(r.End.X - 28f * k, r.Position.Y + 24f * k);
            if (HudLayout.MapOpen)
            {
                ci.DrawLine(xc + new Vector2(-10f, -10f) * k, xc + new Vector2(10f, 10f) * k, white, 3f * k, true);
                ci.DrawLine(xc + new Vector2(-10f, 10f) * k, xc + new Vector2(10f, -10f) * k, white, 3f * k, true);
            }
            else
            {
                ci.DrawLine(xc + new Vector2(-10f, 0f) * k, xc + new Vector2(10f, 0f) * k, white, 3f * k, true);
                ci.DrawLine(xc + new Vector2(0f, -10f) * k, xc + new Vector2(0f, 10f) * k, white, 3f * k, true);
                return;
            }

            // terrain (fixed pseudo-random patches, so it never flickers)
            var m = new Rect2(r.Position.X + 8f * k, r.Position.Y + 46f * k, r.Size.X - 16f * k, r.Size.Y - 46f * k - 40f * k);
            ci.DrawRect(m, new Color(.17f, .26f, .15f));
            int cols = 12, rows = 12;
            for (int i = 0; i < cols; i++)
                for (int j = 0; j < rows; j++)
                {
                    float h = Hash(i, j); Color c;
                    if (h < .30f) c = new Color(.22f, .33f, .17f, .70f);
                    else if (h < .55f) c = new Color(.30f, .38f, .21f, .60f);
                    else if (h < .75f) c = new Color(.36f, .31f, .22f, .55f);
                    else if (h < .90f) c = new Color(.46f, .46f, .44f, .45f);
                    else c = new Color(.12f, .20f, .13f, .70f);
                    ci.DrawRect(new Rect2(m.Position.X + i * m.Size.X / cols, m.Position.Y + j * m.Size.Y / rows, m.Size.X / cols + 1f, m.Size.Y / rows + 1f), c);
                }

            int n = Names.Count;
            if (n >= 2 && Fracs.Count == n)
            {
                float top = m.Position.Y + 26f * k, bottom = m.End.Y - 26f * k;
                float xl = m.Position.X + m.Size.X * .22f, xr = m.Position.X + m.Size.X * .58f;
                System.Func<float, Vector2> P = t => new Vector2(Mathf.Lerp(xl, xr, Smooth(Mathf.Clamp(t, 0f, 1f))), Mathf.Lerp(bottom, top, Mathf.Clamp(t, 0f, 1f)));

                // line: part already driven is dimmer, what is left is bright
                int seg = 48; float prog = Mathf.Clamp(Progress, 0f, 1f);
                for (int i = 0; i < seg; i++)
                {
                    float t0 = i / (float)seg, t1 = (i + 1) / (float)seg;
                    Color lc = t1 <= prog ? new Color(.30f, .48f, .78f, .75f) : new Color(.35f, .68f, 1f);
                    ci.DrawLine(P(t0), P(t1), new Color(0f, 0f, 0f, .35f), 7f * k, true);
                    ci.DrawLine(P(t0), P(t1), lc, 4.2f * k, true);
                }

                // which station is nearest the train (labels around it are always shown)
                int near = 0; float bd = 9f;
                for (int i = 0; i < n; i++) { float d = Mathf.Abs(Fracs[i] - prog); if (d < bd) { bd = d; near = i; } }
                bool many = n > 7; float dotR = n > 12 ? 5f : 7.5f;
                for (int i = 0; i < n; i++)
                {
                    Vector2 p = P(Fracs[i]);
                    bool ends = i == 0 || i == n - 1;
                    if (!ends)
                    {
                        ci.DrawCircle(p, (dotR + 2.5f) * k, white); ci.DrawCircle(p, (dotR - .5f) * k, new Color(.25f, .55f, .95f));
                    }
                    bool label = ends || !many || Mathf.Abs(i - near) <= 1 || i % 3 == 0;
                    if (!label) continue;
                    string txt = Names[i]; if (txt.Length > 16) txt = txt.Substring(0, 15) + ".";
                    float fsz = 18f * k, tw = HudLayout.TextW(txt, fsz);
                    float lx = p.X + 16f * k; if (lx + tw + 12f * k > m.End.X - 4f * k) lx = p.X - 16f * k - tw - 12f * k;
                    HudLayout.Box(ci, new Rect2(lx, p.Y - 14f * k, tw + 14f * k, 28f * k), new Color(.03f, .07f, .13f, .85f), new Color(1f, 1f, 1f, .16f), 8f * k, 1f * k);
                    HudLayout.Text(ci, txt, new Vector2(lx + 7f * k, p.Y + 6f * k), fsz, i == n - 1 ? new Color(.55f, 1f, .65f) : white);
                }
                // start (red) and destination (green) markers drawn last, on top
                Vector2 ps = P(Fracs[0]), pe = P(Fracs[n - 1]);
                ci.DrawCircle(ps, 12.5f * k, white); ci.DrawCircle(ps, 9.5f * k, new Color(.92f, .15f, .15f));
                ci.DrawCircle(pe, 12.5f * k, white); ci.DrawCircle(pe, 9.5f * k, new Color(.15f, .80f, .35f));

                // the train
                Vector2 pt = P(prog), pa = P(Mathf.Min(1f, prog + .02f)); Vector2 dir = (pa - pt); dir = dir.LengthSquared() < .0001f ? new Vector2(0f, -1f) : dir.Normalized();
                Vector2 nrm = new Vector2(-dir.Y, dir.X);
                ci.DrawCircle(pt, 11f * k, new Color(0f, 0f, 0f, .45f));
                ci.DrawColoredPolygon(new[] { pt + dir * 11f * k, pt - dir * 7f * k + nrm * 8f * k, pt - dir * 7f * k - nrm * 8f * k }, new Color(1f, .82f, .25f));
            }
            else HudLayout.Text(ci, "No route data", new Vector2(m.Position.X, m.Position.Y + m.Size.Y * .5f), 18f * k, new Color(.8f, .85f, .9f), false, HorizontalAlignment.Center, m.Size.X);

            // north arrow
            var na = new Vector2(m.End.X - 26f * k, m.Position.Y + m.Size.Y * .42f);
            HudLayout.Text(ci, "N", new Vector2(na.X - 12f * k, na.Y - 14f * k), 18f * k, white, true, HorizontalAlignment.Center, 24f * k);
            ci.DrawColoredPolygon(new[] { na + new Vector2(0f, -10f) * k, na + new Vector2(-9f, 14f) * k, na + new Vector2(0f, 8f) * k, na + new Vector2(9f, 14f) * k }, new Color(.95f, .97f, 1f));

            // footer: distance left | time
            var fr = new Rect2(r.Position.X + 1f * k, r.End.Y - 40f * k, r.Size.X - 2f * k, 39f * k);
            ci.DrawRect(fr, new Color(.02f, .05f, .09f, .92f));
            float fy = fr.Position.Y + 26f * k, fx = r.Position.X + 14f * k, fsz2 = 17f * k;
            string a1 = "Distance Left : ", a2 = DistLeft, a3 = "  |  ", a4 = "Time : ", a5 = Eta;
            HudLayout.Text(ci, a1, new Vector2(fx, fy), fsz2, white); fx += HudLayout.TextW(a1, fsz2);
            HudLayout.Text(ci, a2, new Vector2(fx, fy), fsz2, white); fx += HudLayout.TextW(a2, fsz2);
            HudLayout.Text(ci, a3, new Vector2(fx, fy), fsz2, new Color(.6f, .68f, .78f), false); fx += HudLayout.TextW(a3, fsz2, false);
            HudLayout.Text(ci, a4, new Vector2(fx, fy), fsz2, white); fx += HudLayout.TextW(a4, fsz2);
            HudLayout.Text(ci, a5, new Vector2(fx, fy), fsz2, Ui.GoldHi);
        }
    }
}
