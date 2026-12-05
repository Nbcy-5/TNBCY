using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Side view of a locomotive and a row of coaches painted in a coach set's livery (Select Train screen).
    // Fit = true squeezes the whole row into the control's width.
    public partial class CoachGlyph : Control
    {
        public CoachSetSpec Set; public LiverySpec Livery; public List<string> Codes = new List<string>(); public bool Fit = true;
        public const float FixedCoachW = 72f, FixedLocoW = 104f, Gap = 5f;

        public float NaturalWidth() { return 24f + FixedLocoW + (Codes.Count) * (FixedCoachW + Gap); }

        public override void _Draw()
        {
            if (Livery == null) return;
            int n = Codes.Count; float h = Size.Y, gap = Gap;
            float cw = Fit ? (Size.X - 20f - gap * n) / (n + 1.6f) : FixedCoachW;
            cw = Mathf.Max(cw, 6f);
            float lw = Fit ? cw * 1.6f : FixedLocoW;
            float ch = Mathf.Min(h * .62f, cw * .72f + 8f), y = h * .5f - ch * .5f - 6f, x = 10f;
            Color body = Livery.BodyColor(), stripe = Livery.StripeColor(), roof = Livery.RoofColor(), under = Livery.UnderColor();
            bool two = Livery.TwoTone(); Color lower = two ? Livery.LowerColor() : body;
            DrawLine(new Vector2(0f, y + ch + 9f), new Vector2(Size.X, y + ch + 9f), new Color(1f, 1f, 1f, .35f), 2f, true);

            DrawBody(x, y, lw, ch, body.Darkened(.12f), lower, two, stripe, roof, under, true, "", 0, "ac");     // locomotive
            x += lw + gap;
            for (int i = 0; i < n; i++)
            {
                CoachTypeSpec ty = Set != null ? Set.FindType(Codes[i]) : null;
                DrawBody(x, y, cw, ch, body, lower, two, stripe, roof, under, false, ty != null ? ty.label : "", ty != null ? ty.windows : 8, ty != null ? ty.style : "ac");
                x += cw + gap;
            }
        }

        void DrawBody(float x, float y, float w, float h, Color body, Color lower, bool two, Color stripe, Color roof, Color under, bool loco, string label, int windows, string style)
        {
            DrawRect(new Rect2(x, y, w, h), body);
            if (two) DrawRect(new Rect2(x, y + h * .74f, w, h * .26f), lower);                      // grey lower body
            DrawRect(new Rect2(x + 1f, y - h * .09f, w - 2f, h * .10f), roof);                       // roof
            if (!two) DrawRect(new Rect2(x, y + h * .60f, w, Mathf.Max(2f, h * .09f)), stripe);      // gold line (single colour liveries)
            DrawRect(new Rect2(x + 2f, y + h * .90f, w - 4f, h * .10f), under);                      // underframe
            float wy = y + h * .22f, wh = h * .30f;
            if (loco)
            {
                DrawRect(new Rect2(x + w * .08f, wy, w * .20f, wh), new Color(.04f, .05f, .07f));      // cab window
                for (int k = 0; k < 4; k++) DrawRect(new Rect2(x + w * (.38f + k * .14f), wy, w * .09f, wh), under);   // louvres
            }
            else if (style == "power")
            {
                int lv = 4; float lw = (w - 10f) / lv;
                for (int k = 0; k < lv; k++) DrawRect(new Rect2(x + 5f + k * lw + 1f, wy - 1f, lw - 3f, wh + 6f), under);
            }
            else
            {
                int c = Mathf.Clamp(windows, 3, 12); float ww = (w - 14f) / c;
                for (int k = 0; k < c; k++) DrawRect(new Rect2(x + 7f + k * ww + ww * .12f, wy, ww * .76f, style == "pantry" ? wh * .7f : wh), new Color(.04f, .05f, .07f));
            }
            float r = Mathf.Max(2f, h * .09f);                                                     // wheels
            DrawCircle(new Vector2(x + w * .22f, y + h + 4f), r, new Color(.12f, .12f, .14f));
            DrawCircle(new Vector2(x + w * .78f, y + h + 4f), r, new Color(.12f, .12f, .14f));
            if (!loco && label.Length > 0 && w >= 40f)
                DrawString(UiFont.Bold, new Vector2(x, y + h * .70f), label, HorizontalAlignment.Center, w, 12, two ? new Color(.98f, .98f, .98f) : stripe);
        }
    }
}
