using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.122: the Trains section now opens with three choices (LOCOS, COACHES, FREIGHT). LOCOS and COACHES open a list of families
    // (WAP, WAG ... / ICF, LHB, special coaches); a family opens the 3D viewer with only its own models. FREIGHT is empty for now.
    //  * libLevel 0 = the three sections, 1 = the families of one section, 2 = the 3D viewer. BACK goes one step up.
    //  * Locos are sorted by the start of their name (WAP, WAG, anything else). Coaches are sorted by words in their id or name
    //    (see LibCoachFamily); everything that matches nothing is listed under OTHER / SPECIAL.
    public partial class FrontEnd
    {
        int libLevel;
        string libGroup = "", libCat = "";
        Label libSub;
        ScrollContainer libMenuScroll; VBoxContainer libMenu;
        readonly List<Control> libViewer = new List<Control>();

        // Called once at the end of BuildLibrary: the viewer parts that exist by then are kept in a list (shown only on level 2) and the menu is added.
        void LibMenuInit(Label sub, Button back)
        {
            libSub = sub;
            for (int i = 0; i < libScr.GetChildCount(); i++)
            {
                Node c = libScr.GetChild(i);
                if (i == 0 || c == sub || c == back) continue;      // child 0 is the title
                Control cc = c as Control;
                if (cc != null) libViewer.Add(cc);
            }
            libMenuScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, VerticalScrollMode = ScrollContainer.ScrollMode.Auto };
            Ui.Place(libMenuScroll, .5f, 0, .5f, 1, -330, 140, 330, -30);
            libScr.AddChild(libMenuScroll); TuneScroll(libMenuScroll);
            libMenu = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            libMenu.AddThemeConstantOverride("separation", 16);
            libMenuScroll.AddChild(libMenu);
        }

        // HOME > TRAINS
        void LibOpen()
        {
            LibShow(0, "", "");
            Open(libScr);
            LibApplyRender();
        }

        void LibBack()
        {
            if (libLevel == 2) LibShow(1, libGroup, "");
            else if (libLevel == 1) LibShow(0, "", "");
            else Open(home);
        }

        // the 3D picture only draws while the viewer is on screen
        void LibApplyRender()
        {
            if (pvVp != null) pvVp.RenderTargetUpdateMode = (libScr != null && libScr.Visible && libLevel == 2) ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        }

        void LibShow(int level, string group, string cat)
        {
            libLevel = level; libGroup = group; libCat = cat;
            if (libMenu == null) return;
            foreach (Control c in libViewer) c.Visible = level == 2;
            libMenuScroll.Visible = level < 2;
            if (level == 0) BuildSectionMenu();
            else if (level == 1) BuildFamilyMenu();
            else
            {
                pvSelKey = "";
                libSub.Text = LibFamilyTitle(group, cat) + "  -  drag to turn, pinch to zoom";
                RefreshPreviewList();
            }
            LibApplyRender();
        }

        Button LibMenuButton(string text, bool primary, System.Action act)
        {
            var b = Ui.MakeButton(text, 30, primary, new Vector2(0, 84));
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill; ListButton(b);
            if (act != null) b.Pressed += act; else b.Disabled = true;
            libMenu.AddChild(b);
            return b;
        }

        void LibHint(string text)
        {
            var l = Ui.MakeLabel(text, 20, Ui.Dim, false, HorizontalAlignment.Center);
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart; l.CustomMinimumSize = new Vector2(600, 0);
            libMenu.AddChild(l);
        }

        void BuildSectionMenu()
        {
            ClearBox(libMenu);
            libSub.Text = "Choose a section";
            Main main = FindMain();
            int nl = 0, nc = 0;
            foreach (string f in new[] { "WAP", "WAG", "OTHER" }) nl += LibLocos(main, f).Count;
            foreach (string f in new[] { "ICF", "LHB", "OTHER" }) nc += LibCoachCount(main, f);
            LibMenuButton("LOCOS  (" + nl + ")", true, () => LibShow(1, "locos", ""));
            LibMenuButton("COACHES  (" + nc + ")", true, () => LibShow(1, "coaches", ""));
            LibMenuButton("FREIGHT  (none yet)", false, () => LibShow(1, "freight", ""));
        }

        void BuildFamilyMenu()
        {
            ClearBox(libMenu);
            Main main = FindMain();
            if (libGroup == "locos")
            {
                libSub.Text = "Locos";
                foreach (string fam in new[] { "WAP", "WAG", "OTHER" })
                {
                    string f = fam; int n = LibLocos(main, f).Count;
                    if (n > 0) LibMenuButton(LibFamilyTitle("locos", f) + "  (" + n + ")", false, () => LibShow(2, "locos", f));
                }
                if (libMenu.GetChildCount() == 0) LibHint("No locos installed yet. Open DOWNLOADS and install the HD Models.");
            }
            else if (libGroup == "coaches")
            {
                libSub.Text = "Coaches";
                foreach (string fam in new[] { "ICF", "LHB", "OTHER" })
                {
                    string f = fam; int n = LibCoachCount(main, f);
                    if (n > 0) LibMenuButton(LibFamilyTitle("coaches", f) + "  (" + n + ")", false, () => LibShow(2, "coaches", f));
                }
                if (libMenu.GetChildCount() == 0) LibHint("No coaches installed yet. Open DOWNLOADS and install the HD Models.");
            }
            else
            {
                libSub.Text = "Freight";
                LibMenuButton("Freight locos  -  none yet", false, null);
                LibMenuButton("Freight wagons  -  none yet", false, null);
                LibHint("Freight locos and wagons will be added later.");
            }
        }

        static string LibFamilyTitle(string group, string fam)
        {
            if (fam == "OTHER") return group == "locos" ? "WAM / OTHER" : "OTHER / SPECIAL";
            return fam;
        }

        // the engines of one family: WAP, WAG, or anything else (WAM, EOG ...)
        List<LocoSpec> LibLocos(Main main, string fam)
        {
            var list = new List<LocoSpec>();
            if (main == null) return list;
            foreach (var l in main.PreviewLocosAll())
            {
                string n = (l.name ?? "").ToUpperInvariant();
                string f = n.StartsWith("WAP") ? "WAP" : (n.StartsWith("WAG") ? "WAG" : "OTHER");
                if (f == fam) list.Add(l);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return list;
        }

        // ICF, LHB (also Rajdhani, Humsafar, Shatabdi, Duranto) or OTHER, from words in the id and name
        static string LibCoachFamily(string text)
        {
            string s = (text ?? "").ToLowerInvariant();
            if (s.Contains("icf")) return "ICF";
            foreach (string k in new[] { "lhb", "rajdhani", "humsafar", "shatabdi", "duranto" })
                if (s.Contains(k)) return "LHB";
            return "OTHER";
        }

        List<ModelCoachSpec> LibModelCoaches(Main main, string fam)
        {
            var list = new List<ModelCoachSpec>();
            if (main == null) return list;
            foreach (var m in main.PreviewModelCoaches())
                if (LibCoachFamily(m.id + " " + m.name) == fam) list.Add(m);
            return list;
        }

        int LibCoachCount(Main main, string fam)
        {
            int n = LibModelCoaches(main, fam).Count;
            foreach (var s in CoachCatalog.All())
                if (LibCoachFamily(s.id + " " + s.shortName + " " + s.name) == fam) n += s.types.Count;
            return n;
        }
    }
}
