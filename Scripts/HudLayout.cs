using Godot;

namespace TNBCY
{
    // Shared layout for the driving HUD. Every size is written in "reference pixels" of the target screenshot
    // (941 px tall) and multiplied by K(), so the whole HUD scales with the screen height.
    public static class HudLayout
    {
        public static bool MapOpen = true;                 // Route Map panel open / collapsed (the X button toggles it)
        static readonly StyleBoxFlat box = new StyleBoxFlat();

        public static float K(Vector2 s) { return Mathf.Clamp(s.Y / 941f, .55f, 1.8f); }

        public static Rect2 EyeBtn(Vector2 s) { float k = K(s); return new Rect2(s.X - 16f * k - 78f * k, 14f * k, 78f * k, 70f * k); }
        public static Rect2 MenuBtn(Vector2 s) { float k = K(s); return new Rect2(s.X - 16f * k - 78f * k - 26f * k - 78f * k, 14f * k, 78f * k, 70f * k); }

        public static Rect2 Map(Vector2 s) { float k = K(s); return new Rect2(14f * k, 108f * k, 336f * k, (MapOpen ? 350f : 46f) * k); }
        // open: the X in the header; collapsed: the whole header is the button that opens it again
        public static Rect2 MapToggle(Vector2 s) { var r = Map(s); float k = K(s); return MapOpen ? new Rect2(r.End.X - 58f * k, r.Position.Y, 58f * k, 50f * k) : r; }

        public static Rect2 Info(Vector2 s) { float k = K(s); float w = 452f * k; return new Rect2(s.X - w - 16f * k, 96f * k, w, 305f * k); }

        public static Rect2 BrakePanel(Vector2 s) { float k = K(s); return new Rect2(16f * k, s.Y - 457f * k, 176f * k, 286f * k); }
        public static Rect2 PowerPanel(Vector2 s) { float k = K(s); return new Rect2(s.X - 16f * k - 164f * k, s.Y - 511f * k, 164f * k, 342f * k); }

        public static Rect2 Bar(Vector2 s)
        {
            float k = K(s); float w = Mathf.Min(1237f * k, s.X - 420f * k);
            return new Rect2(s.X * .5f - w * .5f, s.Y - 116f * k, w, 76f * k);
        }

        // FWD, NEUTRAL, REV, PANTO, VCB, HORN, EMERGENCY - one row inside the bottom bar
        public static Rect2[] BarButtons(Vector2 s)
        {
            float k = K(s); var bar = Bar(s);
            float[] wd = { 144f, 145f, 144f, 152f, 150f, 175f, 170f }; float gap = 19f, total = gap * 6f;
            for (int i = 0; i < wd.Length; i++) total += wd[i];
            float f = (bar.Size.X - 36f * k) / (total * k);
            var res = new Rect2[7]; float x = bar.Position.X + 18f * k;
            for (int i = 0; i < 7; i++)
            {
                res[i] = new Rect2(x, bar.Position.Y + 6f * k, wd[i] * k * f, 64f * k);
                x += (wd[i] + gap) * k * f;
            }
            return res;
        }

        public static Rect2 CamBtn(Vector2 s) { float k = K(s); var bar = Bar(s); return new Rect2(s.X * .5f - 85f * k, bar.Position.Y - 42f * k, 170f * k, 34f * k); }
        public static Rect2 CoachLeft(Vector2 s) { float k = K(s); return new Rect2(s.X * .5f - 240f * k, 100f * k, 110f * k, 42f * k); }
        public static Rect2 CoachRight(Vector2 s) { float k = K(s); return new Rect2(s.X * .5f + 130f * k, 100f * k, 110f * k, 42f * k); }

        // ---- drawing helpers (call only from inside a _Draw)
        public static void Box(CanvasItem ci, Rect2 r, Color bg, Color border, float radius, float borderW)
        {
            box.BgColor = bg; box.BorderColor = border;
            box.SetCornerRadiusAll(Mathf.Max(0, Mathf.RoundToInt(radius)));
            box.SetBorderWidthAll(borderW <= 0f ? 0 : Mathf.Max(1, Mathf.RoundToInt(borderW)));
            ci.DrawStyleBox(box, r);
        }

        public static void Text(CanvasItem ci, string s, Vector2 baseline, float size, Color c, bool bold = true, HorizontalAlignment al = HorizontalAlignment.Left, float width = -1f)
        {
            ci.DrawString(bold ? UiFont.Bold : UiFont.Med, baseline, s ?? "", al, width, Mathf.Max(8, Mathf.RoundToInt(size)), c);
        }

        public static float TextW(string s, float size, bool bold = true)
        {
            return (bold ? UiFont.Bold : UiFont.Med).GetStringSize(s ?? "", HorizontalAlignment.Left, -1f, Mathf.Max(8, Mathf.RoundToInt(size))).X;
        }

        public static readonly Color Edge = new Color(.58f, .70f, .90f, .32f);
        public static readonly Color Glass = new Color(.03f, .07f, .13f, .88f);
        public static readonly Color Chip = new Color(.05f, .10f, .20f, .90f);
        public static readonly Color Navy = new Color(.06f, .15f, .33f);
    }
}
