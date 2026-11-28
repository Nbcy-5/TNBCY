using Godot;

namespace TNBCY
{
    // Train information, top right of the driving screen: next signal, next speed limit, trains in front and opposite,
    // the signal and limit after that, and the next station. Main.HudUpdatePanels fills it every frame from the live game.
    public partial class TrainInfoPanel : Control
    {
        public string TrainName = "", FrontTrain = "Clear", OppositeNo = "", OppositeName = "", OppositeLine = "", NextStation = "", NextStationDist = "";
        public int NextAspect = -1, AfterAspect = -1;      // 0 green, 1 yellow, 2 red, -1 no signal ahead
        public int NextLimit, AfterLimit;                   // km/h, 0 = unknown
        static StyleBoxFlat panelStyle, headStyle;

        static readonly Color Red = new Color(1f, .22f, .20f), Yellow = new Color(1f, .82f, .15f), Green = new Color(.25f, 1f, .40f);
        static readonly Color Label = new Color(.93f, .95f, .98f), Cyan = new Color(.30f, .85f, 1f);

        float U { get { return Mathf.Clamp(Mathf.Min(Size.X / 1000f, Size.Y / 600f), .72f, 1.45f); } }

        public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; }
        public override void _Process(double delta) { if (IsVisibleInTree()) QueueRedraw(); }

        void Txt(string s, Vector2 pos, float size, Color c, bool bold = true, HorizontalAlignment al = HorizontalAlignment.Left, float width = -1f)
        {
            DrawString(bold ? UiFont.Bold : UiFont.Med, pos, s, al, width, Mathf.RoundToInt(size), c);
        }
        float W(string s, float size, bool bold = true)
        {
            return (bold ? UiFont.Bold : UiFont.Med).GetStringSize(s, HorizontalAlignment.Left, -1f, Mathf.RoundToInt(size)).X;
        }
        string Fit(string s, float size, float maxW)
        {
            s = s ?? "";
            if (W(s, size) <= maxW) return s;
            while (s.Length > 1 && W(s + ".", size) > maxW) s = s.Substring(0, s.Length - 1);
            return s + ".";
        }

        void SignalRow(float baseY, float px, float vx, float u, int aspect)
        {
            if (aspect < 0) { Txt("None", new Vector2(vx, baseY), 12f * u, Ui.Dim, false); return; }
            Color c = aspect == 2 ? Red : (aspect == 1 ? Yellow : Green);
            var dc = new Vector2(px + 142f * u, baseY - 4.5f * u);
            DrawCircle(dc, 8.5f * u, Colors.White); DrawCircle(dc, 6.6f * u, new Color(.12f, .04f, .04f)); DrawCircle(dc, 4.3f * u, c);
            Txt(aspect == 2 ? "Red" : (aspect == 1 ? "Yellow" : "Green"), new Vector2(vx, baseY), 12f * u, c);
        }

        void LimitRow(float baseY, float px, float vx, float u, int limit)
        {
            if (limit <= 0) { Txt("--", new Vector2(vx, baseY), 12f * u, Ui.Dim, false); return; }
            var dc = new Vector2(px + 142f * u, baseY - 4.5f * u);
            DrawCircle(dc, 9f * u, new Color(.85f, .10f, .10f)); DrawCircle(dc, 6.9f * u, Colors.White);
            Txt(limit.ToString(), new Vector2(dc.X - 12f * u, dc.Y + 3f * u), 8.5f * u, new Color(.08f, .08f, .08f), true, HorizontalAlignment.Center, 24f * u);
            Txt(limit + " kmph", new Vector2(vx, baseY), 12f * u, Colors.White);
        }

        public override void _Draw()
        {
            float u = U, w = Size.X;
            if (panelStyle == null) panelStyle = Ui.Panel(new Color(.03f, .06f, .10f, .88f), new Color(.93f, .70f, .25f, .45f), 14, 1, 0);
            if (headStyle == null)
            {
                headStyle = new StyleBoxFlat { BgColor = new Color(.10f, .36f, .78f, .96f) };
                headStyle.CornerRadiusTopLeft = 13; headStyle.CornerRadiusTopRight = 13;
            }
            float pw = 290f * u, px = w - 14f * u - pw, py = 76f * u, hh = 28f * u, rh = 20f * u;
            float ph = hh + rh * 7f + 16f * u, vx = px + 156f * u, right = px + pw - 8f * u;
            DrawStyleBox(panelStyle, new Rect2(px, py, pw, ph));
            DrawStyleBox(headStyle, new Rect2(px + 1f, py + 1f, pw - 2f, hh));

            var ic = new Vector2(px + 17f * u, py + hh * .5f + 1f);
            DrawArc(ic, 9f * u, 0f, Mathf.Tau, 24, Colors.White, 1.6f * u, true);
            Txt("i", new Vector2(ic.X - 6f * u, ic.Y + 5f * u), 13f * u, Colors.White, true, HorizontalAlignment.Center, 12f * u);
            Txt("Train Information", new Vector2(px + 32f * u, py + 19f * u), 14f * u, Colors.White);
            Txt((TrainName ?? "").ToUpperInvariant(), new Vector2(px, py + 19f * u), 11.5f * u, Colors.White, true, HorizontalAlignment.Right, pw - 10f * u);

            float y0 = py + hh + 6f * u;
            float[] by = new float[7];
            for (int i = 0; i < 7; i++) by[i] = y0 + i * rh + (i >= 4 ? 6f * u : 0f) + 14f * u;
            string[] labels = { "Next Signal :", "Next Speed Limit :", "In Front Train :", "Opposite Train :", "After Next Signal :", "After Speed Limit :", "Next Station :" };
            for (int i = 0; i < 7; i++) Txt(labels[i], new Vector2(px + 10f * u, by[i]), 12f * u, Label, false);
            float dy = (by[3] + by[4]) * .5f - 8f * u;
            DrawLine(new Vector2(px + 8f * u, dy), new Vector2(px + pw - 8f * u, dy), new Color(1f, 1f, 1f, .16f), 1f);

            SignalRow(by[0], px, vx, u, NextAspect);
            LimitRow(by[1], px, vx, u, NextLimit);

            Txt(string.IsNullOrEmpty(FrontTrain) ? "Clear" : FrontTrain, new Vector2(vx, by[2]), 12f * u, new Color(.55f, .92f, .62f));

            if (string.IsNullOrEmpty(OppositeName)) Txt("None", new Vector2(vx, by[3]), 12f * u, Ui.Dim, false);
            else
            {
                float x = vx, fs = 11.5f * u;
                if (!string.IsNullOrEmpty(OppositeNo)) { Txt(OppositeNo, new Vector2(x, by[3]), fs, Cyan); x += W(OppositeNo, fs) + 5f * u; }
                string sfx = string.IsNullOrEmpty(OppositeLine) ? "" : "(" + OppositeLine + ")";
                float sw = sfx.Length > 0 ? W(sfx, 10f * u, false) + 4f * u : 0f;
                string nm = Fit(OppositeName, fs, right - x - sw);
                Txt(nm, new Vector2(x, by[3]), fs, Ui.GoldHi);
                if (sfx.Length > 0) Txt(sfx, new Vector2(x + W(nm, fs) + 4f * u, by[3]), 10f * u, Ui.Dim, false);
            }

            SignalRow(by[4], px, vx, u, AfterAspect);
            LimitRow(by[5], px, vx, u, AfterLimit);

            // next station: house icon, name and distance
            var hc = new Vector2(px + 142f * u, by[6] - 6f * u);
            DrawColoredPolygon(new[] { hc + new Vector2(-9f, -1f) * u, hc + new Vector2(0f, -8f) * u, hc + new Vector2(9f, -1f) * u }, Ui.Gold);
            DrawRect(new Rect2(hc.X - 7f * u, hc.Y - 1f * u, 14f * u, 9f * u), new Color(.96f, .93f, .86f));
            DrawRect(new Rect2(hc.X - 2f * u, hc.Y + 2.5f * u, 4f * u, 5.5f * u), new Color(.35f, .22f, .15f));
            string ns = string.IsNullOrEmpty(NextStation) ? "End of line" : NextStation;
            string dist = string.IsNullOrEmpty(NextStationDist) ? "" : "(" + NextStationDist + ")";
            float dw = dist.Length > 0 ? W(dist, 10f * u, false) + 4f * u : 0f;
            string nsFit = Fit(ns, 12f * u, right - vx - dw);
            Txt(nsFit, new Vector2(vx, by[6]), 12f * u, Ui.GoldHi);
            if (dist.Length > 0) Txt(dist, new Vector2(vx + W(nsFit, 12f * u) + 4f * u, by[6]), 10f * u, Ui.Dim, false);
        }
    }
}
