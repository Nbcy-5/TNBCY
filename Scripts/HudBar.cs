using Godot;

namespace TNBCY
{
    // Top information bar: speedometer and clock, drawn as glass chips.
    // v5.34: the speed limit and next stop chips were removed; the Train Information panel already shows them.
    public partial class HudBar : Control
    {
        public float SpeedKmh, LimitKmh;
        public string NextName = "", NextDist = "", Clock = "";      // NextName / NextDist are still filled by Main but no longer drawn
        static StyleBoxFlat chipStyle;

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
        }
    }
}
