using Godot;
using System.Globalization;

namespace TNBCY
{
    // Top information bar: speedometer and clock, drawn as glass chips.
    // v5.34: the speed limit and next stop chips were removed; the Train Information panel already shows them.
    // v5.81: a third chip shows the distance from the front of the train to the platform stop mark ahead (StopShow / StopDist), to help stop accurately.
    // v5.95: the stop mark chip now starts after the CAM button (it used to sit underneath it).
    // v5.176: a compass chip after the CAM button shows which way the front of the train heads (Heading, filled by CompassUpdate in MainCompass.cs).
    public partial class HudBar : Control
    {
        public float SpeedKmh, LimitKmh;
        public string NextName = "", NextDist = "", Clock = "";      // NextName / NextDist are still filled by Main but no longer drawn
        public bool StopShow;            // v5.81: show the stop mark chip
        public float StopDist;           // metres from the front of the train to the stop mark; negative = the train is past it
        public float Heading;            // v5.176: bearing in degrees clockwise from north (the route Secunderabad -> Ghatkesar runs east = 90)
        public bool HeadingOk;           // v5.176: show the compass chip
        static StyleBoxFlat chipStyle;
        static readonly string[] CompassNames = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        float U { get { return Mathf.Clamp(Mathf.Min(Size.X / 1000f, Size.Y / 600f), .72f, 1.45f); } }

        public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; }
        public override void _Process(double delta) { if (Visible) QueueRedraw(); }

        void Txt(string s, Vector2 pos, float size, Color c, bool bold = true, HorizontalAlignment al = HorizontalAlignment.Left, float width = -1f)
        {
            DrawString(bold ? UiFont.Bold : UiFont.Med, pos, s, al, width, Mathf.RoundToInt(size), c);
        }

        void Chip(Rect2 r)
        {
            if (chipStyle == null) chipStyle = Ui.Panel(new Color(.05f, .09f, .15f, .80f), new Color(.93f, .70f, .25f, .40f), 14, 1, 0);
            DrawStyleBox(chipStyle, r);
        }

        // 1.2 km, 345 m, and one decimal inside the last 30 m so the last metres can be judged
        static string FmtStop(float d)
        {
            float a = Mathf.Abs(d);
            string s;
            if (a >= 1000f) s = (a / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " km";
            else if (a < 30f) s = a.ToString("0.0", CultureInfo.InvariantCulture) + " m";
            else s = Mathf.RoundToInt(a) + " m";
            return d < -0.5f ? "+" + s : s;
        }

        public override void _Draw()
        {
            float u = U, y = 10f * u, h = 44f * u, gap = 6f * u, x = 14f * u;
            // Compact top row: speedometer and clock match the CAM button height.
            float wSpeed = 76f * u, wTime = 112f * u;
            float k = 1f;
            float fs = 10f * u;

            // ---- speed
            var r = new Rect2(x, y, wSpeed, h); Chip(r);
            bool over = SpeedKmh > LimitKmh + 3f;
            var c = new Vector2(x + 14f * u, y + h * .52f); float rad = 11f * u;
            DrawArc(c, rad, Mathf.DegToRad(135f), Mathf.DegToRad(405f), 40, new Color(1f, 1f, 1f, .18f), 2.4f * u, true);
            float frac = Mathf.Clamp(SpeedKmh / 140f, 0f, 1f);
            Color arc = over ? new Color(1f, .35f, .30f) : (frac > .75f ? new Color(1f, .75f, .2f) : new Color(.35f, .9f, .5f));
            if (frac > .01f) DrawArc(c, rad, Mathf.DegToRad(135f), Mathf.DegToRad(135f + 270f * frac), 40, arc, 4f * u, true);
            float na = Mathf.DegToRad(135f + 270f * frac);
            DrawLine(c, c + new Vector2(Mathf.Cos(na), Mathf.Sin(na)) * (rad - 3f * u), Colors.White, 2.2f * u, true);
            DrawCircle(c, 3.2f * u, Ui.Gold);
            Txt(Mathf.RoundToInt(SpeedKmh).ToString(), new Vector2(x + 30f * u, y + h * .55f), 18f * u, over ? new Color(1f, .45f, .4f) : Colors.White);
            Txt("km/h", new Vector2(x + 30f * u, y + h * .84f), 8f * u, Ui.Dim, false);
            x += wSpeed + gap;

            // ---- clock
            r = new Rect2(x, y, wTime, h); Chip(r);
            var cc = new Vector2(x + 14f * u, y + h * .5f);
            DrawArc(cc, 10f * u, 0f, Mathf.Tau, 28, Ui.Gold, 2f * u, true);
            DrawLine(cc, cc + new Vector2(0f, -7f * u), Colors.White, 1.6f * u, true); DrawLine(cc, cc + new Vector2(5f * u, 2f * u), Colors.White, 1.6f * u, true);
            Txt("TIME", new Vector2(x + 29f * u, y + h * .38f), 8f * u, Ui.Dim, false);
            Txt(Clock, new Vector2(x + 29f * u, y + h * .76f), fs, Colors.White);
            x += wTime + gap;

            // v5.95: the CAM button (TouchControls.cs) sits here, 72 wide, right after the clock; the chips after it start behind it
            x += 72f * u + gap;

            // ---- v5.176: compass. The small ring turns so that its red tip points to north; the text gives the heading of the front of the train.
            if (HeadingOk)
            {
                float wComp = 104f * u;
                r = new Rect2(x, y, wComp, h); Chip(r);
                var cm = new Vector2(x + 16f * u, y + h * .5f); float cr = 11f * u;
                DrawArc(cm, cr, 0f, Mathf.Tau, 28, new Color(1f, 1f, 1f, .30f), 1.8f * u, true);
                float nAng = Mathf.DegToRad(-Heading);
                var nv = new Vector2(Mathf.Sin(nAng), -Mathf.Cos(nAng));      // screen up = the way the train heads, so north is at -Heading
                DrawLine(cm, cm - nv * (cr - 5f * u), Colors.White, 1.8f * u, true);
                DrawLine(cm, cm + nv * (cr - 1.5f * u), new Color(1f, .35f, .30f), 2.6f * u, true);
                DrawCircle(cm, 2.2f * u, Ui.Gold);
                int deg = Mathf.RoundToInt(Heading) % 360;
                string nm = CompassNames[((int)Mathf.Round(Heading / 45f)) % 8];
                Txt("HEADING", new Vector2(x + 33f * u, y + h * .38f), 7.5f * u, Ui.Dim, false);
                Txt(nm + " " + deg + "\u00B0", new Vector2(x + 33f * u, y + h * .78f), 14f * u, Colors.White);
                x += wComp + gap;
            }

            // ---- v5.81: distance to the platform stop mark (green inside 12 m, amber inside 100 m, red once the mark is passed)
            if (StopShow)
            {
                float wStop = 132f * u;
                r = new Rect2(x, y, wStop, h); Chip(r);
                bool past = StopDist < -0.5f;
                Color sc = past ? new Color(1f, .40f, .35f) : (StopDist <= 12f ? new Color(.35f, .95f, .5f) : (StopDist <= 100f ? new Color(1f, .78f, .25f) : Colors.White));
                // a small stop-mark post: a bar with a cross piece on top
                DrawRect(new Rect2(x + 13f * u, y + h * .26f, 3f * u, h * .48f), sc);
                DrawRect(new Rect2(x + 8f * u, y + h * .26f, 13f * u, 3.4f * u), sc);
                Txt(past ? "PAST STOP MARK" : "TO STOP MARK", new Vector2(x + 28f * u, y + h * .38f), 7.5f * u, Ui.Dim, false);
                Txt(FmtStop(StopDist), new Vector2(x + 28f * u, y + h * .80f), 16f * u, sc);
            }
        }
    }
}
