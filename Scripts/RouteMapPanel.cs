using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Route map, top left of the driving screen: the stations of the run in travel order (start at the bottom, end at the top),
    // the train marker, distance left and an estimated time. The X button closes it, the pin button opens it again.
    //
    // NOTE FOR THE FUTURE: many more stations will come. The map is data driven (see Main.HudSetupRoute), so new stations need NO code change.
    // Only MaxShown stations are drawn at a time and the window follows the train, so long routes stay readable.
    public partial class RouteMapPanel : Control
    {
        public List<string> Names = new List<string>();   // station names in travel order, [0] = where the run starts
        public List<float> Km = new List<float>();         // km from the start of the run, same order ([0] = 0)
        public float TotalKm, ProgressKm, SpeedKmh, LimitKmh;
        public bool Open = true;
        public const int MaxShown = 6;
        static StyleBoxFlat panelStyle, chipStyle;

        float U { get { return Mathf.Clamp(Mathf.Min(Size.X / 1000f, Size.Y / 600f), .72f, 1.45f); } }

        public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; }
        public override void _Process(double delta) { if (IsVisibleInTree()) QueueRedraw(); }

        Rect2 PanelRect(float u) { return new Rect2(14f * u, 76f * u, 212f * u, 180f * u); }
        Rect2 CloseRect(float u) { var r = PanelRect(u); return new Rect2(r.End.X - 34f * u, r.Position.Y + 3f * u, 30f * u, 28f * u); }
        Rect2 PinRect(float u) { return new Rect2(14f * u, 76f * u, 46f * u, 46f * u); }

        // true when the point is on the map (or on its pin button), so the camera does not take the touch
        public bool Hit(Vector2 p) { float u = U; return Open ? PanelRect(u).HasPoint(p) : PinRect(u).HasPoint(p); }

        public override void _Input(InputEvent ev)
        {
            if (!IsVisibleInTree()) return;
            if (ev is InputEventScreenTouch t) { if (t.Pressed) Tap(t.Position); }
            else if (ev is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && mb.Pressed
                && !DisplayServer.IsTouchscreenAvailable() && !Input.IsEmulatingTouchFromMouse()) Tap(mb.Position);
        }

        void Tap(Vector2 p)
        {
            float u = U;
            if (Open) { if (CloseRect(u).Grow(6f * u).HasPoint(p)) { Open = false; GetViewport().SetInputAsHandled(); } }
            else if (PinRect(u).HasPoint(p)) { Open = true; GetViewport().SetInputAsHandled(); }
        }

        void Txt(string s, Vector2 pos, float size, Color c, bool bold = true, HorizontalAlignment al = HorizontalAlignment.Left, float width = -1f)
        {
            DrawString(bold ? UiFont.Bold : UiFont.Med, pos, s, al, width, Mathf.RoundToInt(size), c);
        }
        float W(string s, float size, bool bold = true)
        {
            return (bold ? UiFont.Bold : UiFont.Med).GetStringSize(s, HorizontalAlignment.Left, -1f, Mathf.RoundToInt(size)).X;
        }
        static string Trunc(string s, int max) { return s != null && s.Length > max ? s.Substring(0, max - 1) + "." : (s ?? ""); }

        static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
        }

        void DrawPin(Vector2 c, float r, Color col)
        {
            DrawCircle(c + new Vector2(0f, -r * .25f), r * .78f, col);
            DrawColoredPolygon(new[] { c + new Vector2(-r * .62f, r * .10f), c + new Vector2(r * .62f, r * .10f), c + new Vector2(0f, r * 1.05f) }, col);
            DrawCircle(c + new Vector2(0f, -r * .25f), r * .30f, new Color(.04f, .08f, .14f));
        }

        public override void _Draw()
        {
            float u = U;
            if (panelStyle == null) panelStyle = Ui.Panel(new Color(.04f, .08f, .14f, .88f), new Color(.93f, .70f, .25f, .45f), 14, 1, 0);
            if (chipStyle == null) chipStyle = Ui.Panel(new Color(.02f, .05f, .09f, .82f), new Color(1f, 1f, 1f, .10f), 6, 1, 0);

            if (!Open)
            {
                var pr0 = PinRect(u);
                DrawStyleBox(panelStyle, pr0);
                DrawPin(pr0.GetCenter() + new Vector2(0f, -2f * u), 13f * u, Ui.Gold);
                return;
            }

            var pr = PanelRect(u);
            DrawStyleBox(panelStyle, pr);
            DrawPin(new Vector2(pr.Position.X + 20f * u, pr.Position.Y + 17f * u), 10f * u, Ui.Gold);
            Txt("Route Map", new Vector2(pr.Position.X + 36f * u, pr.Position.Y + 23f * u), 15f * u, Colors.White);
            var cc = CloseRect(u).GetCenter();
            DrawLine(cc + new Vector2(-6f, -6f) * u, cc + new Vector2(6f, 6f) * u, Colors.White, 2.2f * u, true);
            DrawLine(cc + new Vector2(-6f, 6f) * u, cc + new Vector2(6f, -6f) * u, Colors.White, 2.2f * u, true);

            var map = new Rect2(pr.Position.X + 8f * u, pr.Position.Y + 34f * u, pr.Size.X - 16f * u, pr.Size.Y - 34f * u - 32f * u);
            DrawRect(map, new Color(.10f, .17f, .12f, .96f));
            for (float gy = map.Position.Y + 24f * u; gy < map.End.Y - 4f * u; gy += 24f * u)
                DrawLine(new Vector2(map.Position.X, gy), new Vector2(map.End.X, gy), new Color(1f, 1f, 1f, .05f), 1f);
            DrawRect(map, new Color(1f, 1f, 1f, .10f), false, 1f);

            int n = Names.Count;
            if (n < 2 || Km.Count != n)
                Txt("No route data", new Vector2(map.Position.X + 10f * u, map.GetCenter().Y), 12f * u, Ui.Dim, false);
            else DrawStations(map, u);

            // footer: distance left and estimated time
            float left = Mathf.Max(0f, TotalKm - ProgressKm);
            string ld = left < 1f ? Mathf.RoundToInt(left * 1000f) + " m" : left.ToString("0.0") + " km";
            string eta = left < .03f ? "Arrived" : "~ " + Mathf.Max(1, Mathf.CeilToInt(left / Mathf.Max(SpeedKmh, 40f) * 60f)) + " min";
            float fx = pr.Position.X + 10f * u, f1 = pr.End.Y - 20f * u, f2 = pr.End.Y - 7f * u, fs = 11f * u;
            Txt("Distance Left :", new Vector2(fx, f1), fs, Colors.White, false);
            Txt(ld, new Vector2(fx + W("Distance Left :", fs, false) + 5f * u, f1), fs, Ui.GoldHi);
            Txt("Time :", new Vector2(fx, f2), fs, Colors.White, false);
            Txt(eta, new Vector2(fx + W("Time :", fs, false) + 5f * u, f2), fs, Ui.GoldHi);
        }

        void DrawStations(Rect2 map, float u)
        {
            int n = Names.Count;
            float prog = Mathf.Clamp(ProgressKm, 0f, Mathf.Max(TotalKm, Km[n - 1]));
            int next = n - 1;
            for (int i = 0; i < n; i++) if (Km[i] > prog + .05f) { next = i; break; }
            int shown = Mathf.Min(n, MaxShown);
            int first = Mathf.Clamp(next - 1, 0, n - shown);     // window of stations that follows the train

            float top = map.Position.Y + 14f * u, bot = map.End.Y - 14f * u;
            var pts = new Vector2[shown];
            for (int j = 0; j < shown; j++)
            {
                float f = shown > 1 ? j / (float)(shown - 1) : 0f;
                pts[j] = new Vector2(map.Position.X + 26f * u + Mathf.Sin((first + j) * 1.3f) * 11f * u, Mathf.Lerp(bot, top, f));
            }

            const int Sub = 8;
            var path = new List<Vector2>();
            for (int j = 0; j < shown - 1; j++)
            {
                Vector2 p0 = pts[Mathf.Max(j - 1, 0)], p1 = pts[j], p2 = pts[j + 1], p3 = pts[Mathf.Min(j + 2, shown - 1)];
                for (int k = 0; k < Sub; k++) path.Add(CatmullRom(p0, p1, p2, p3, k / (float)Sub));
            }
            path.Add(pts[shown - 1]);

            // where the train is on that path
            float sp = 0f;
            if (prog >= Km[first + shown - 1]) sp = shown - 1;
            else if (prog > Km[first])
                for (int j = 0; j < shown - 1; j++)
                {
                    float k0 = Km[first + j], k1 = Km[first + j + 1];
                    if (prog >= k0 && prog <= k1) { sp = j + (k1 > k0 ? (prog - k0) / (k1 - k0) : 0f); break; }
                }
            float pf = sp * Sub;
            int pidx = Mathf.Clamp(Mathf.FloorToInt(pf), 0, path.Count - 2);
            Vector2 tp = path[pidx].Lerp(path[pidx + 1], Mathf.Clamp(pf - pidx, 0f, 1f));

            var done = new List<Vector2>(); for (int k = 0; k <= pidx; k++) done.Add(path[k]); done.Add(tp);
            var todo = new List<Vector2>(); todo.Add(tp); for (int k = pidx + 1; k < path.Count; k++) todo.Add(path[k]);
            DrawPolyline(todo.ToArray(), new Color(0f, 0f, 0f, .55f), 6f * u, true);
            DrawPolyline(todo.ToArray(), new Color(.26f, .56f, 1f), 3.4f * u, true);
            DrawPolyline(done.ToArray(), new Color(0f, 0f, 0f, .45f), 6f * u, true);
            DrawPolyline(done.ToArray(), new Color(.62f, .68f, .76f), 3.4f * u, true);

            float fs = 11.5f * u;
            for (int j = 0; j < shown; j++)
            {
                int idx = first + j; Vector2 p = pts[j];
                bool passed = Km[idx] < prog - .05f, isNext = idx == next && prog < Km[n - 1] - .05f;
                Color dot = idx == 0 ? new Color(.95f, .22f, .16f) : (idx == n - 1 ? new Color(.22f, .85f, .38f) : (isNext ? Ui.GoldHi : (passed ? new Color(.70f, .74f, .80f) : Colors.White)));
                float r = (idx == 0 || idx == n - 1) ? 7f * u : 5f * u;
                DrawCircle(p, r + 1.6f * u, new Color(1f, 1f, 1f, .92f));
                DrawCircle(p, r, dot);

                // v5.201: each station also shows its distance from the station before it
                string nm = Trunc(Names[idx], 17) + (idx > 0 ? "  " + (Km[idx] - Km[idx - 1]).ToString("0.0") + " km" : "");
                Color tc = isNext ? Ui.GoldHi : (passed ? new Color(.72f, .76f, .82f) : Colors.White);
                var lr = new Rect2(p.X + 11f * u, p.Y - 9f * u, W(nm, fs) + 10f * u, 18f * u);
                DrawStyleBox(chipStyle, lr);
                Txt(nm, new Vector2(lr.Position.X + 5f * u, p.Y + 4f * u), fs, tc);
            }

            // the train
            DrawCircle(tp, 6.5f * u, Colors.White);
            DrawCircle(tp, 4.2f * u, Ui.Gold);
        }
    }
}
