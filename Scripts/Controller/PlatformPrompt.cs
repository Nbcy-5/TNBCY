using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    public class PromptOption
    {
        public string Key = "", Label = "", Note = "";
        public bool Free, Chosen, Recommended;
    }

    public class PromptModel
    {
        public string Title = "", Sub = "", Warn = "";
        public bool ChooseMode = true, CanChange;
        public List<PromptOption> Options = new List<PromptOption>();

        // everything except the distance line, so the buttons are only rebuilt when something real changes
        public string Signature()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(Title).Append('|').Append(Warn).Append('|').Append(ChooseMode).Append('|').Append(CanChange);
            foreach (var o in Options)
                sb.Append('|').Append(o.Key).Append(':').Append(o.Label).Append(':').Append(o.Free).Append(':').Append(o.Note).Append(':').Append(o.Chosen).Append(':').Append(o.Recommended);
            return sb.ToString();
        }
    }

    // The "choose your platform" panel shown while driving. It does not pause the game and lets every touch outside the panel through.
    // v5.34: compact panel (buttons side by side). Once a platform is chosen it folds down to one small chip with a CHANGE button.
    // v5.81: that chip hides itself ChipMs after the platform was chosen (it used to stay until the station was passed).
    public partial class PlatformPrompt : Control
    {
        public System.Action<string> OnChoose;
        public System.Action OnChange;
        PanelContainer panel; Label titleL, subL; VBoxContainer list; string sig = "", chipId = "";
        ulong chipSince;
        const ulong ChipMs = 5000;       // how long the "PLATFORM: ..." chip stays after you choose (milliseconds)

        public void Setup()
        {
            MouseFilter = MouseFilterEnum.Ignore; SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, Visible = false };
            Ui.Place(panel, .5f, 0, .5f, 0, 0, 78, 0, 78);       // zero width: the panel takes the size of its content and grows both ways from the centre
            panel.GrowHorizontal = GrowDirection.Both; panel.GrowVertical = GrowDirection.End;
            panel.AddThemeStyleboxOverride("panel", Ui.Panel(new Color(.04f, .08f, .14f, .94f), new Color(Ui.Gold.R, Ui.Gold.G, Ui.Gold.B, .85f), 14, 2, 6));
            AddChild(panel);
            var m = new MarginContainer();
            m.AddThemeConstantOverride("margin_left", 12); m.AddThemeConstantOverride("margin_right", 12);
            m.AddThemeConstantOverride("margin_top", 6); m.AddThemeConstantOverride("margin_bottom", 8);
            panel.AddChild(m);
            var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 4); m.AddChild(box);
            titleL = Ui.MakeLabel("", 16, Ui.GoldHi, true, HorizontalAlignment.Center); box.AddChild(titleL);
            subL = Ui.MakeLabel("", 13, Ui.Dim, false, HorizontalAlignment.Center); box.AddChild(subL);
            list = new VBoxContainer(); list.AddThemeConstantOverride("separation", 6); box.AddChild(list);
        }

        public void ShowModel(PromptModel m)
        {
            if (panel == null) return;
            if (!m.ChooseMode)
            {
                // v5.81: the small chip folds away a few seconds after the platform was chosen; a new choice starts the time again
                string id = m.Title + "|" + (m.Options.Count > 0 ? m.Options[0].Key : "");
                if (id != chipId) { chipId = id; chipSince = Godot.Time.GetTicksMsec(); }
                if (Godot.Time.GetTicksMsec() - chipSince >= ChipMs) { HideModel(); return; }
            }
            else chipId = "";
            panel.Visible = true;
            titleL.Visible = m.ChooseMode; subL.Visible = m.ChooseMode;      // folded chip: no title or distance line
            titleL.Text = m.Title; subL.Text = m.Sub;
            string s = m.Signature();
            if (s == sig) return;
            sig = s;
            panel.CustomMinimumSize = new Vector2(m.ChooseMode ? 360f : 0f, 0f);
            foreach (var c in list.GetChildren()) { list.RemoveChild(c); c.QueueFree(); }
            if (!string.IsNullOrEmpty(m.Warn))
            {
                var w = CcUi.Text(m.Warn, 15, CcUi.Bad, true); w.HorizontalAlignment = HorizontalAlignment.Center; list.AddChild(w);
            }
            var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 8); list.AddChild(row);
            if (m.ChooseMode)
            {
                foreach (var o in m.Options)
                {
                    string st = "";
                    if (!o.Free) { int sp = o.Note.IndexOf(' '); st = " - " + (sp > 0 ? o.Note.Substring(0, sp) : o.Note); }
                    var b = Ui.MakeButton(o.Label + st, 16, o.Recommended, new Vector2(0, 40));
                    b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                    b.Disabled = !o.Free;
                    string key = o.Key;
                    b.Pressed += () => { if (OnChoose != null) OnChoose(key); };
                    row.AddChild(b);
                }
            }
            else
            {
                string chosen = m.Options.Count > 0 ? m.Options[0].Label : "";
                var l = Ui.MakeLabel("PLATFORM: " + chosen, 16, CcUi.Good, true, HorizontalAlignment.Left);
                l.VerticalAlignment = VerticalAlignment.Center; l.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(l);
                if (m.CanChange)
                {
                    var ch = Ui.MakeButton("CHANGE", 14, false, new Vector2(96, 34));
                    ch.Pressed += () => { if (OnChange != null) OnChange(); };
                    row.AddChild(ch);
                }
            }
        }

        public void HideModel()
        {
            if (panel != null && panel.Visible) { panel.Visible = false; sig = ""; }
        }
    }
}
