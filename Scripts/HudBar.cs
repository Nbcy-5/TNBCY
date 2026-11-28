using Godot;

namespace TNBCY
{
    // The whole on-screen information HUD, laid out like the reference screenshot:
    // top chips (speed, limit, next stop, clock), Route Map (top left) and Train Information (top right).
    // The lever / button controls are drawn by TouchControls.
    public partial class HudBar : Control
    {
        public float SpeedKmh, LimitKmh;
        public string NextName = "", NextDist = "", Clock = "";
        public readonly RouteMapPanel Map = new RouteMapPanel();
        public readonly TrainInfoPanel Info = new TrainInfoPanel();
        Main main;

        public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; FindMain(); }

        void FindMain()
        {
            Node n = GetParent();
            while (n != null && !(n is Main)) n = n.GetParent();
            main = n as Main;
        }

        public override void _Process(double delta)
        {
            if (!Visible) return;
            if (main == null) FindMain();
            if (main != null) main.FillHud(this);
            QueueRedraw();
        }

        static string Trunc(string s, int max) { return s != null && s.Length > max ? s.Substring(0, max - 1) + "." : (s ?? ""); }

        void Chip(Rect2 r, float k) { HudLayout.Box(this, r, HudLayout.Chip, HudLayout.Edge, 14f * k, 1.2f * k); }

        public override void _Draw()
        {
            Vector2 s = Size; float k = HudLayout.K(s);
            float x = 15f * k, y = 14f * k, h = 73f * k, gap = 17f * k;
            float wSpeed = 262f * k, wLimit = 235f * k, wNext = 371f * k, wTime = 230f * k;
            float total = wSpeed + wLimit + wNext + wTime + gap * 3f, avail = s.X - x - (78f * 2f + 26f + 16f + 14f) * k;
            float f = Mathf.Min(1f, avail / total);
            wSpeed *= f; wLimit *= f; wNext *= f; wTime *= f; gap *= f;
            float tf = Mathf.Max(.8f, f);
            Color white = Colors.White, dim = new Color(.80f, .86f, .93f);

            // ---- speed
            var r = new Rect2(x, y, wSpeed, h); Chip(r, k);
            bool over = SpeedKmh > LimitKmh + 3f;
            var c = new Vector2(x + 46f * k * f, y + h * .52f); float rad = 27f * k;
            DrawArc(c, rad, Mathf.DegToRad(135f), Mathf.DegToRad(405f), 40, new Color(1f, 1f, 1f, .20f), 4f * k, true);
            float frac = Mathf.Clamp(SpeedKmh / 140f, 0f, 1f);
            Color arc = over ? new Color(1f, .35f, .30f) : (frac > .75f ? new Color(1f, .75f, .2f) : new Color(.95f, .75f, .25f));
            if (frac > .01f) DrawArc(c, rad, Mathf.DegToRad(135f), Mathf.DegToRad(135f + 270f * frac), 40, arc, 4f * k, true);
            float na = Mathf.DegToRad(135f + 270f * frac);
            DrawLine(c, c + new Vector2(Mathf.Cos(na), Mathf.Sin(na)) * (rad - 4f * k), white, 2.4f * k, true);
            DrawCircle(c, 3.6f * k, Ui.Gold);
            HudLayout.Text(this, Mathf.RoundToInt(SpeedKmh).ToString(), new Vector2(x + 88f * k * f, y + h * .60f), 42f * k * tf, over ? new Color(1f, .45f, .4f) : white);
            HudLayout.Text(this, "km/h", new Vector2(x + 88f * k * f, y + h * .88f), 20f * k * tf, dim, false);
            x += wSpeed + gap;

            // ---- limit sign
            r = new Rect2(x, y, wLimit, h); Chip(r, k);
            var sc = new Vector2(x + 41f * k * f, y + h * .5f);
            DrawCircle(sc, 29f * k, new Color(.85f, .10f, .10f)); DrawCircle(sc, 22f * k, white);
            HudLayout.Text(this, Mathf.RoundToInt(LimitKmh).ToString(), new Vector2(sc.X - 29f * k, sc.Y + 8f * k), 22f * k, new Color(.08f, .08f, .08f), true, HorizontalAlignment.Center, 58f * k);
            HudLayout.Text(this, "SPEED LIMIT", new Vector2(x + 92f * k * f, y + h * .40f), 19f * k * tf, dim, false);
            HudLayout.Text(this, Mathf.RoundToInt(LimitKmh) + " km/h", new Vector2(x + 92f * k * f, y + h * .78f), 28f * k * tf, white);
            x += wLimit + gap;

            // ---- next stop
            r = new Rect2(x, y, wNext, h); Chip(r, k);
            var hc = new Vector2(x + 42f * k * f, y + h * .55f);
            DrawColoredPolygon(new[] { hc + new Vector2(-26f, -6f) * k, hc + new Vector2(0f, -24f) * k, hc + new Vector2(26f, -6f) * k }, Ui.Gold);
            DrawRect(new Rect2(hc.X - 20f * k, hc.Y - 6f * k, 40f * k, 26f * k), new Color(.96f, .93f, .86f));
            DrawRect(new Rect2(hc.X - 6f * k, hc.Y + 4f * k, 12f * k, 16f * k), new Color(.35f, .22f, .15f));
            HudLayout.Text(this, "NEXT STOP", new Vector2(x + 86f * k * f, y + h * .33f), 19f * k * tf, dim, false);
            HudLayout.Text(this, Trunc(NextName, 22), new Vector2(x + 86f * k * f, y + h * .63f), 26f * k * tf, Ui.GoldHi);
            HudLayout.Text(this, NextDist, new Vector2(x + 86f * k * f, y + h * .92f), 21f * k * tf, white, false);
            x += wNext + gap;

            // ---- clock
            r = new Rect2(x, y, wTime, h); Chip(r, k);
            var cc = new Vector2(x + 42f * k * f, y + h * .5f);
            DrawArc(cc, 22f * k, 0f, Mathf.Tau, 28, Ui.Gold, 3f * k, true);
            DrawLine(cc, cc + new Vector2(0f, -14f * k), white, 2.4f * k, true); DrawLine(cc, cc + new Vector2(10f * k, 4f * k), white, 2.4f * k, true);
            HudLayout.Text(this, "TIME", new Vector2(x + 84f * k * f, y + h * .38f), 19f * k * tf, dim, false);
            HudLayout.Text(this, Clock, new Vector2(x + 84f * k * f, y + h * .80f), 30f * k * tf, white);

            Map.Draw(this, s);
            Info.Draw(this, s);
        }
    }
}
