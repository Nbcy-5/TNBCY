using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.107: a horizontal row of cards. All cards are made as wide as the screen allows so that they are ALL visible at once (between MinCard and MaxCard).
    // When there are more cards than fit, the row scrolls sideways by dragging a finger, and small dots show which card you are at.
    // Used for the home menu and the DOWNLOADS screen; a new card is just one more AddCard call.
    public partial class HCardRow : Control
    {
        public float Gap = 18f, MinCard = 180f, MaxCard = 340f, SidePad = 30f;
        ScrollContainer sc; CenterContainer center; HBoxContainer row, dots;
        readonly List<Control> cards = new List<Control>();
        readonly List<TextureRect> dotRects = new List<TextureRect>();
        ImageTexture dotOn, dotOff;

        public int Count { get { return cards.Count; } }

        public HCardRow()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            sc = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever, VerticalScrollMode = ScrollContainer.ScrollMode.Disabled };
            Ui.Place(sc, 0, 0, 1, 1, SidePad, 0, -SidePad, -34); AddChild(sc);
            try { sc.Set("scroll_deadzone", 16); } catch (System.Exception) { }
            center = new CenterContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill }; sc.AddChild(center);
            row = new HBoxContainer(); row.AddThemeConstantOverride("separation", (int)Gap); center.AddChild(row);
            dots = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore, Visible = false };
            dots.AddThemeConstantOverride("separation", 10);
            Ui.Place(dots, 0, 1, 1, 1, 0, -26, 0, -4); AddChild(dots);
            dotOn = Ui.Dot(14, Ui.Gold); dotOff = Ui.Dot(14, new Color(.62f, .70f, .78f, .45f));
            Resized += Relayout;
            try { sc.GetHScrollBar().ValueChanged += (double v) => UpdateDots(); } catch (System.Exception) { }
        }

        public void AddCard(Control c)
        {
            cards.Add(c); row.AddChild(c); Relayout();
        }

        public void ClearCards()
        {
            foreach (var c in cards)
                if (GodotObject.IsInstanceValid(c)) { row.RemoveChild(c); c.QueueFree(); }
            cards.Clear(); UpdateDots();
        }

        public void Relayout()
        {
            try
            {
                int n = cards.Count; if (n == 0) { UpdateDots(); return; }
                float avail = Size.X - SidePad * 2f; if (avail <= 10f) return;
                float w = Mathf.Clamp((avail - Gap * (n - 1)) / n, MinCard, MaxCard);
                foreach (var c in cards) c.CustomMinimumSize = new Vector2(w, c.CustomMinimumSize.Y);
                Callable.From(UpdateDots).CallDeferred();      // the row has its new size one frame later
            }
            catch (System.Exception) { }
        }

        void UpdateDots()
        {
            try
            {
                if (!GodotObject.IsInstanceValid(this) || sc == null) return;
                bool scrolls = cards.Count > 1 && row.GetCombinedMinimumSize().X > sc.Size.X + 1f;
                dots.Visible = scrolls;
                if (!scrolls) return;
                if (dotRects.Count != cards.Count)
                {
                    foreach (var d in dotRects) { dots.RemoveChild(d); d.QueueFree(); }
                    dotRects.Clear();
                    for (int i = 0; i < cards.Count; i++)
                    {
                        var r = new TextureRect { Texture = dotOff, CustomMinimumSize = new Vector2(14, 14), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = MouseFilterEnum.Ignore };
                        dots.AddChild(r); dotRects.Add(r);
                    }
                }
                var hb = sc.GetHScrollBar(); double range = hb.MaxValue - hb.Page;
                int cur = range > 1.0 ? (int)System.Math.Round(hb.Value / range * (cards.Count - 1)) : 0;
                for (int i = 0; i < dotRects.Count; i++) dotRects[i].Texture = i == cur ? dotOn : dotOff;
            }
            catch (System.Exception) { }
        }
    }
}
