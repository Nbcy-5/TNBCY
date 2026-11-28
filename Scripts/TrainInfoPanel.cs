using Godot;

namespace TNBCY
{
    // "Train Information" panel (top right): next signal, speed limits, trains around, next station.
    // Pure drawing + data; Main.FillHud (MainHudInfo.cs) fills the fields every frame.
    public class TrainInfoPanel
    {
        public string TrainName = "TNBCY EXPRESS";
        public int NextSig = -1, AfterSig = -1;                 // -1 none, 0 green, 1 yellow, 2 red
        public int NextLimit, AfterLimit;
        public bool HasFront, HasOpp;
        public string FrontNo = "", FrontName = "", OppNo = "", OppName = "", OppLine = "";
        public string StationName = "", StationDist = "";

        static readonly string[] AspectText = { "Green", "Yellow", "Red" };
        static readonly Color[] AspectCol = { new Color(.20f, .90f, .42f), new Color(1f, .80f, .20f), new Color(1f, .33f, .28f) };

        void Dot(CanvasItem ci, Vector2 c, int aspect, float k)
        {
            Color col = aspect >= 0 ? AspectCol[aspect] : new Color(.45f, .48f, .52f);
            ci.DrawCircle(c, 14f * k, col);
            ci.DrawCircle(c, 5f * k, new Color(1f, 1f, 1f, .92f));
        }

        void Sign(CanvasItem ci, Vector2 c, int lim, float k)
        {
            ci.DrawCircle(c, 17f * k, new Color(.85f, .10f, .10f)); ci.DrawCircle(c, 12.5f * k, Colors.White);
            HudLayout.Text(ci, lim.ToString(), new Vector2(c.X - 17f * k, c.Y + 5f * k), 13f * k, new Color(.08f, .08f, .08f), true, HorizontalAlignment.Center, 34f * k);
        }

        public void Draw(CanvasItem ci, Vector2 s)
        {
            float k = HudLayout.K(s); Rect2 r = HudLayout.Info(s);
            float x0 = r.Position.X, y0 = r.Position.Y;
            Color white = Colors.White, gold = new Color(1f, .80f, .22f), cyan = new Color(.30f, .90f, 1f);

            HudLayout.Box(ci, r, HudLayout.Glass, HudLayout.Edge, 14f * k, 1.4f * k);
            var head = new Rect2(x0, y0, r.Size.X, 45f * k);
            HudLayout.Box(ci, head, new Color(.10f, .17f, .28f, .96f), new Color(0f, 0f, 0f, 0f), 14f * k, 0f);
            ci.DrawRect(new Rect2(x0, y0 + 22f * k, r.Size.X, 23f * k), new Color(.10f, .17f, .28f, .96f));
            var ic = new Vector2(x0 + 30f * k, y0 + 22f * k);
            ci.DrawArc(ic, 13f * k, 0f, Mathf.Tau, 24, new Color(.55f, .75f, 1f), 2.2f * k, true);
            HudLayout.Text(ci, "i", new Vector2(ic.X - 13f * k, ic.Y + 8f * k), 22f * k, new Color(.55f, .75f, 1f), true, HorizontalAlignment.Center, 26f * k);
            HudLayout.Text(ci, "Train Information", new Vector2(x0 + 58f * k, y0 + 31f * k), 25f * k, white);
            string tn = TrainName ?? "";
            float tw = HudLayout.TextW(tn, 19f * k);
            HudLayout.Text(ci, tn, new Vector2(r.End.X - 14f * k - Mathf.Min(tw, 190f * k), y0 + 30f * k), 19f * k, new Color(.85f, .92f, 1f), true, HorizontalAlignment.Left, 190f * k);

            float lx = x0 + 16f * k, ix = x0 + 211f * k, vx = x0 + 252f * k;
            float fs = 20f * k;
            // rows (centre y relative to the panel top, as in the screenshot)
            float y1 = y0 + 67f * k, y2 = y0 + 102f * k, y3 = y0 + 137f * k, y4 = y0 + 170f * k, y5 = y0 + 215f * k, y6 = y0 + 251f * k, y7 = y0 + 286f * k;

            HudLayout.Text(ci, "Next Signal :", new Vector2(lx, y1 + 7f * k), fs, white);
            Dot(ci, new Vector2(ix, y1), NextSig, k);
            HudLayout.Text(ci, NextSig >= 0 ? AspectText[NextSig] : "None", new Vector2(vx, y1 + 7f * k), fs, NextSig >= 0 ? AspectCol[NextSig] : new Color(.6f, .65f, .7f));

            HudLayout.Text(ci, "Next Speed Limit :", new Vector2(lx, y2 + 7f * k), fs, white);
            Sign(ci, new Vector2(ix, y2), NextLimit, k);
            HudLayout.Text(ci, NextLimit + " kmph", new Vector2(vx, y2 + 7f * k), fs, white);

            HudLayout.Text(ci, "In Front Train :", new Vector2(lx, y3 + 7f * k), fs, white);
            if (HasFront)
            {
                HudLayout.Text(ci, FrontNo, new Vector2(x0 + 194f * k, y3 + 7f * k), fs, gold);
                HudLayout.Text(ci, FrontName, new Vector2(vx + 8f * k, y3 + 7f * k), fs, gold);
            }
            else HudLayout.Text(ci, "Line clear", new Vector2(x0 + 194f * k, y3 + 7f * k), fs, new Color(.6f, .72f, .8f), false);

            HudLayout.Text(ci, "Opposite Train :", new Vector2(lx, y4 + 7f * k), fs, white);
            if (HasOpp)
            {
                float nx = x0 + 194f * k;
                string a = (OppNo + " " + OppName).Trim();
                HudLayout.Text(ci, a, new Vector2(nx, y4 + 7f * k), 17f * k, cyan);
                HudLayout.Text(ci, "(" + OppLine + ")", new Vector2(nx + HudLayout.TextW(a, 17f * k) + 8f * k, y4 + 7f * k), 13f * k, white, false);
            }
            else HudLayout.Text(ci, "None", new Vector2(x0 + 194f * k, y4 + 7f * k), fs, new Color(.6f, .72f, .8f), false);

            ci.DrawLine(new Vector2(lx, y0 + 191f * k), new Vector2(r.End.X - 16f * k, y0 + 191f * k), new Color(1f, 1f, 1f, .22f), 1.2f * k);

            HudLayout.Text(ci, "After Next Signal :", new Vector2(lx, y5 + 7f * k), fs, white);
            Dot(ci, new Vector2(ix, y5), AfterSig, k);
            HudLayout.Text(ci, AfterSig >= 0 ? AspectText[AfterSig] : "None", new Vector2(vx, y5 + 7f * k), fs, AfterSig >= 0 ? AspectCol[AfterSig] : new Color(.6f, .65f, .7f));

            HudLayout.Text(ci, "After Speed Limit :", new Vector2(lx, y6 + 7f * k), fs, white);
            Sign(ci, new Vector2(ix, y6), AfterLimit, k);
            HudLayout.Text(ci, AfterLimit + " kmph", new Vector2(vx, y6 + 7f * k), fs, white);

            HudLayout.Text(ci, "Next Station :", new Vector2(lx, y7 + 7f * k), fs, white);
            var hc = new Vector2(ix, y7 + 2f * k);
            ci.DrawColoredPolygon(new[] { hc + new Vector2(-16f, -3f) * k, hc + new Vector2(0f, -15f) * k, hc + new Vector2(16f, -3f) * k }, Ui.Gold);
            ci.DrawRect(new Rect2(hc.X - 12f * k, hc.Y - 3f * k, 24f * k, 15f * k), new Color(.96f, .93f, .86f));
            ci.DrawRect(new Rect2(hc.X - 3.5f * k, hc.Y + 3f * k, 7f * k, 9f * k), new Color(.35f, .22f, .15f));
            string sn = StationName ?? "";
            if (sn.Length > 20) sn = sn.Substring(0, 19) + ".";
            HudLayout.Text(ci, sn, new Vector2(vx - 12f * k, y7 + 7f * k), 19f * k, gold);
            HudLayout.Text(ci, StationDist, new Vector2(vx - 12f * k + HudLayout.TextW(sn, 19f * k) + 6f * k, y7 + 7f * k), 14f * k, white, false);
        }
    }
}
