using Godot;

namespace TNBCY
{
    // Train information, top right of the driving screen: next signal, next speed limit, trains in front and opposite,
    // the signal and limit after that, and the next station. Main.HudUpdatePanels fills it every frame from the live game.
    // v5.33: the signal, limit and station rows also show the distance left in metres (counting down live),
    // and the header has a minimise button (- / +): tap the title bar to fold the panel down to its header and tap again to open it.
    // v5.82: "In Front Train" shows the number, name and distance of a train ahead on the same line (yellow, red inside 400 m).
    // v5.100: "Opposite Train" also shows the distance to the oncoming train; the panel is a little wider so the name and the distance fit.
    public partial class TrainInfoPanel : Control
    {
        public string TrainName = "", FrontTrain = "Clear", OppositeNo = "", OppositeName = "", OppositeLine = "", NextStation = "", NextStationDist = "";
        public string FrontNo = "", FrontName = "";       // v5.82: the train ahead on the same line (empty name = clear)
        public float FrontDist = -1f;                      // v5.82: metres to its rear, < 0 = not known
        public float OppositeDist = -1f;                   // v5.100: metres to the front of the oncoming train, < 0 = not known
        public int NextAspect = -1, AfterAspect = -1;      // 0 green, 1 yellow, 2 red, -1 no signal ahead
        public int NextLimit, AfterLimit;                   // km/h, 0 = unknown
        public float NextSigDist = -1f, NextLimDist = -1f, AfterSigDist = -1f, AfterLimDist = -1f;   // metres to go, < 0 = not known
        public bool Minimized;                              // true = only the title bar is shown
        static StyleBoxFlat panelStyle, headStyle, headMinStyle;

        const float HeadH = 28f, RowH = 20f;
        static readonly Color Red = new Color(1f, .22f, .20f), Yellow = new Color(1f, .82f, .15f), Green = new Color(.25f, 1f, .40f);
        static readonly Color Label = new Color(.93f, .95f, .98f), Cyan = new Color(.30f, .85f, 1f);

        float U { get { return Mathf.Clamp(Mathf.Min(Size.X / 1000f, Size.Y / 600f), .72f, 1.45f); } }

        public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; }
        public override void _Process(double delta) { if (IsVisibleInTree()) QueueRedraw(); }

        Rect2 PanelRect(float u)
        {
            float pw = 372f * u, h = HeadH * u + (Minimized ? 0f : RowH * u * 7f + 16f * u);
            return new Rect2(Size.X - 14f * u - pw, 76f * u, pw, h);
        }
        Rect2 HeaderRect(float u) { var r = PanelRect(u); return new Rect2(r.Position.X, r.Position.Y, r.Size.X, HeadH * u); }

        // true when the point is on the panel, so the camera does not take the touch
        public bool Hit(Vector2 p) { float u = U; return PanelRect(u).Grow(4f * u).HasPoint(p); }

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
            if (HeaderRect(u).Grow(4f * u).HasPoint(p)) { Minimized = !Minimized; GetViewport().SetInputAsHandled(); }
        }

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

        // distance left in metres (kilometres from 10 km), right aligned at the end of the row
        void Dist(float baseY, float right, float u, float metres)
        {
            if (metres < 0f) return;
            string s = metres >= 10000f ? (metres / 1000f).ToString("0.0") + " km" : Mathf.RoundToInt(metres) + " m";
            Txt(s, new Vector2(right - 70f * u, baseY), 12f * u, Cyan, true, HorizontalAlignment.Right, 70f * u);
        }

        void SignalRow(float baseY, float px, float vx, float right, float u, int aspect, float metres)
        {
            if (aspect < 0) { Txt("None", new Vector2(vx, baseY), 12f * u, Ui.Dim, false); return; }
            Color c = aspect == 2 ? Red : (aspect == 1 ? Yellow : Green);
            var dc = new Vector2(px + 142f * u, baseY - 4.5f * u);
            DrawCircle(dc, 8.5f * u, Colors.White); DrawCircle(dc, 6.6f * u, new Color(.12f, .04f, .04f)); DrawCircle(dc, 4.3f * u, c);
            Txt(aspect == 2 ? "Red" : (aspect == 1 ? "Yellow" : "Green"), new Vector2(vx, baseY), 12f * u, c);
            Dist(baseY, right, u, metres);
        }

        void LimitRow(float baseY, float px, float vx, float right, float u, int limit, float metres)
        {
            if (limit <= 0) { Txt("--", new Vector2(vx, baseY), 12f * u, Ui.Dim, false); return; }
            var dc = new Vector2(px + 142f * u, baseY - 4.5f * u);
            DrawCircle(dc, 9f * u, new Color(.85f, .10f, .10f)); DrawCircle(dc, 6.9f * u, Colors.White);
            Txt(limit.ToString(), new Vector2(dc.X - 12f * u, dc.Y + 3f * u), 8.5f * u, new Color(.08f, .08f, .08f), true, HorizontalAlignment.Center, 24f * u);
            Txt(limit + " kmph", new Vector2(vx, baseY), 12f * u, Colors.White);
            Dist(baseY, right, u, metres);
        }

        public override void _Draw()
        {
            float u = U;
            if (panelStyle == null) panelStyle = Ui.Panel(new Color(.03f, .06f, .10f, .88f), new Color(.93f, .70f, .25f, .45f), 14, 1, 0);
            if (headStyle == null)
            {
                headStyle = new StyleBoxFlat { BgColor = new Color(.10f, .36f, .78f, .96f) };
                headStyle.CornerRadiusTopLeft = 13; headStyle.CornerRadiusTopRight = 13;
            }
            if (headMinStyle == null)
            {
                headMinStyle = new StyleBoxFlat { BgColor = new Color(.10f, .36f, .78f, .96f) };
                headMinStyle.SetCornerRadiusAll(13);
            }
            var pr = PanelRect(u);
            float pw = pr.Size.X, px = pr.Position.X, py = pr.Position.Y, hh = HeadH * u, rh = RowH * u;
            float vx = px + 156f * u, right = px + pw - 8f * u;
            DrawStyleBox(panelStyle, pr);
            DrawStyleBox(Minimized ? headMinStyle : headStyle, new Rect2(px + 1f, py + 1f, pw - 2f, hh));

            var ic = new Vector2(px + 17f * u, py + hh * .5f + 1f);
            DrawArc(ic, 9f * u, 0f, Mathf.Tau, 24, Colors.White, 1.6f * u, true);
            Txt("i", new Vector2(ic.X - 6f * u, ic.Y + 5f * u), 13f * u, Colors.White, true, HorizontalAlignment.Center, 12f * u);
            Txt("Train Information", new Vector2(px + 32f * u, py + 19f * u), 13f * u, Colors.White);
            float nameMax = pw - 38f * u - (32f * u + W("Train Information", 13f * u)) - 8f * u;
            Txt(Fit((TrainName ?? "").ToUpperInvariant(), 11f * u, nameMax), new Vector2(px, py + 19f * u), 11f * u, Colors.White, true, HorizontalAlignment.Right, pw - 38f * u);

            // minimise button: "-" while open, "+" while folded (the whole title bar is the touch area)
            var bc = new Vector2(px + pw - 20f * u, py + hh * .5f + 1f);
            DrawCircle(bc, 10f * u, new Color(1f, 1f, 1f, .22f));
            DrawLine(bc + new Vector2(-5f, 0f) * u, bc + new Vector2(5f, 0f) * u, Colors.White, 2.2f * u, true);
            if (Minimized) DrawLine(bc + new Vector2(0f, -5f) * u, bc + new Vector2(0f, 5f) * u, Colors.White, 2.2f * u, true);
            if (Minimized) return;

            float y0 = py + hh + 6f * u;
            float[] by = new float[7];
            for (int i = 0; i < 7; i++) by[i] = y0 + i * rh + (i >= 4 ? 6f * u : 0f) + 14f * u;
            string[] labels = { "Next Signal :", "Next Speed Limit :", "In Front Train :", "Opposite Train :", "After Next Signal :", "After Speed Limit :", "Next Station :" };
            for (int i = 0; i < 7; i++) Txt(labels[i], new Vector2(px + 10f * u, by[i]), 12f * u, Label, false);
            float dy = (by[3] + by[4]) * .5f - 8f * u;
            DrawLine(new Vector2(px + 8f * u, dy), new Vector2(px + pw - 8f * u, dy), new Color(1f, 1f, 1f, .16f), 1f);

            SignalRow(by[0], px, vx, right, u, NextAspect, NextSigDist);
            LimitRow(by[1], px, vx, right, u, NextLimit, NextLimDist);

            if (!string.IsNullOrEmpty(FrontName))
            {
                // a train ahead on the same line: number, name and the distance to its rear (red when it is close)
                float fx = vx, ffs = 11.5f * u, fdw = FrontDist >= 0f ? 58f * u : 0f;
                if (!string.IsNullOrEmpty(FrontNo)) { Txt(FrontNo, new Vector2(fx, by[2]), ffs, Cyan); fx += W(FrontNo, ffs) + 5f * u; }
                Txt(Fit(FrontName, ffs, right - fx - fdw), new Vector2(fx, by[2]), ffs, (FrontDist >= 0f && FrontDist < 400f) ? Red : Yellow);
                Dist(by[2], right, u, FrontDist);
            }
            else Txt(string.IsNullOrEmpty(FrontTrain) ? "Clear" : FrontTrain, new Vector2(vx, by[2]), 12f * u, new Color(.55f, .92f, .62f));

            if (string.IsNullOrEmpty(OppositeName)) Txt("None", new Vector2(vx, by[3]), 12f * u, Ui.Dim, false);
            else
            {
                // the train coming towards us on the other line: number, name, (line) and the distance to its front
                float x = vx, fs = 11.5f * u, odw = OppositeDist >= 0f ? 58f * u : 0f;
                if (!string.IsNullOrEmpty(OppositeNo)) { Txt(OppositeNo, new Vector2(x, by[3]), fs, Cyan); x += W(OppositeNo, fs) + 5f * u; }
                string sfx = string.IsNullOrEmpty(OppositeLine) ? "" : "(" + OppositeLine + ")";
                float sw = sfx.Length > 0 ? W(sfx, 10f * u, false) + 4f * u : 0f;
                string nm = Fit(OppositeName, fs, right - x - sw - odw);
                Txt(nm, new Vector2(x, by[3]), fs, Ui.GoldHi);
                if (sfx.Length > 0) Txt(sfx, new Vector2(x + W(nm, fs) + 4f * u, by[3]), 10f * u, Ui.Dim, false);
                Dist(by[3], right, u, OppositeDist);
            }

            SignalRow(by[4], px, vx, right, u, AfterAspect, AfterSigDist);
            LimitRow(by[5], px, vx, right, u, AfterLimit, AfterLimDist);

            // next station: house icon, name and distance in metres
            var hc = new Vector2(px + 142f * u, by[6] - 6f * u);
            DrawColoredPolygon(new[] { hc + new Vector2(-9f, -1f) * u, hc + new Vector2(0f, -8f) * u, hc + new Vector2(9f, -1f) * u }, Ui.Gold);
            DrawRect(new Rect2(hc.X - 7f * u, hc.Y - 1f * u, 14f * u, 9f * u), new Color(.96f, .93f, .86f));
            DrawRect(new Rect2(hc.X - 2f * u, hc.Y + 2.5f * u, 4f * u, 5.5f * u), new Color(.35f, .22f, .15f));
            string ns = string.IsNullOrEmpty(NextStation) ? "End of line" : NextStation;
            string dist = NextStationDist ?? "";
            float dw = dist.Length > 0 ? W(dist, 12f * u) + 8f * u : 0f;
            Txt(Fit(ns, 12f * u, right - vx - dw), new Vector2(vx, by[6]), 12f * u, Ui.GoldHi);
            if (dist.Length > 0) Txt(dist, new Vector2(right - 70f * u, by[6]), 12f * u, Cyan, true, HorizontalAlignment.Right, 70f * u);
        }
    }
}
