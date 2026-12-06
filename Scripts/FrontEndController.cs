using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Adds the CONTROLLER CENTRE button to the home screen menu (between RESUME SESSION and SETTINGS).
    // v5.107: the whole home menu (PLAY, TRAINS, RESUME SESSION, CONTROLLER CENTRE, SETTINGS and the new DOWNLOADS) becomes ONE horizontal row of cards:
    // all cards are visible at once and the row scrolls sideways when there are more. The DOWNLOADS card opens a second row with one card per extra pack.
    // If the new row cannot be built, the old vertical menu stays as it was.
    public partial class FrontEnd
    {
        HCardRow menuRow, dlRow; Control logoCtl, dlView; Label dlStatusL; Button dlRefreshB;
        System.Action dlHandler; Godot.Timer dlTimer;
        class DlUi { public PackItem item; public Label prog; public ProgressBar bar; }
        readonly List<DlUi> dlUis = new List<DlUi>();

        public void AddControllerButton(System.Action open)
        {
            if (home == null) return;
            VBoxContainer menu = null;
            foreach (var child in home.GetChildren())
            {
                menu = child as VBoxContainer;
                if (menu != null) break;
            }
            if (menu == null) return;
            var b = Ui.MakeButton("CONTROLLER CENTRE", 28, false, new Vector2(500, 74));
            menu.AddChild(b);
            menu.MoveChild(b, System.Math.Min(3, menu.GetChildCount() - 1));
            b.Pressed += open;
            try { BuildMenuRow(menu); }
            catch (System.Exception ex) { GD.PrintErr("menu row: " + ex.Message); }
        }

        // ------------------------------------------------------------- home menu as a row of cards
        void BuildMenuRow(VBoxContainer menu)
        {
            foreach (var c in home.GetChildren()) { if (c is TextureRect) { logoCtl = (Control)c; break; } }
            var btns = new List<Button>();
            foreach (var c in menu.GetChildren()) { var bb = c as Button; if (bb != null) btns.Add(bb); }
            if (btns.Count == 0) return;
            var dl = Ui.MakeButton("DOWNLOADS", 26, false, new Vector2(180, 200));
            dl.Pressed += ShowDownloadsView;
            btns.Add(dl);

            var row = new HCardRow();
            Ui.Place(row, 0, 0, 1, 1, 0, 250, 0, -130);
            BuildDownloadsView();

            foreach (var bn in btns)
            {
                bool play = bn.Text == "PLAY";
                var par = bn.GetParent(); if (par != null) par.RemoveChild(bn);
                bn.Text = bn.Text.Replace("RESUME SESSION", "RESUME\nSESSION").Replace("CONTROLLER CENTRE", "CONTROLLER\nCENTRE");
                bn.AddThemeFontSizeOverride("font_size", play ? 36 : 26);
                ListButton(bn);
                bn.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                bn.CustomMinimumSize = new Vector2(180, play ? 260 : 200);
                row.AddCard(bn);
            }
            home.AddChild(row); menuRow = row;
            if (resumeSub != null)
            {
                var rp = resumeSub.GetParent(); if (rp != null) rp.RemoveChild(resumeSub);
                resumeSub.HorizontalAlignment = HorizontalAlignment.Center;
                Ui.Place(resumeSub, 0, 1, 1, 1, 0, -130, 0, -100);
                home.AddChild(resumeSub);
            }
            menu.Visible = false;
            home.VisibilityChanged += () => { if (!home.Visible) ShowMenuView(); };
        }

        // ------------------------------------------------------------- DOWNLOADS screen
        void BuildDownloadsView()
        {
            dlView = new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
            dlView.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            home.AddChild(dlView);
            Label sub; Header(dlView, "DOWNLOADS", out sub); sub.Text = "Extra packs for the game  -  swipe sideways";
            BackButton(dlView, ShowMenuView);
            dlRefreshB = Ui.MakeButton("REFRESH", 22, false, new Vector2(170, 52));
            Ui.Place(dlRefreshB, 1, 0, 1, 0, -200, 26, -30, 78); dlView.AddChild(dlRefreshB);
            dlRefreshB.Pressed += () => PackStore.Refresh(this);
            dlRow = new HCardRow { MinCard = 300f, MaxCard = 380f };
            Ui.Place(dlRow, 0, 0, 1, 1, 0, 130, 0, -130); dlView.AddChild(dlRow);
            dlStatusL = Ui.MakeLabel("", 20, Ui.Dim, false, HorizontalAlignment.Center);
            dlStatusL.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            Ui.Place(dlStatusL, 0, 1, 1, 1, 60, -128, -60, -78); dlView.AddChild(dlStatusL);
            dlHandler = RebuildDownloads;
            dlTimer = new Godot.Timer { WaitTime = .25, Autostart = true };
            dlTimer.Timeout += TickDownloads; dlView.AddChild(dlTimer);
        }

        void ShowDownloadsView()
        {
            if (dlView == null) return;
            if (logoCtl != null) logoCtl.Visible = false;
            if (menuRow != null) menuRow.Visible = false;
            if (resumeSub != null) resumeSub.Visible = false;
            dlView.Visible = true;
            PackStore.Changed -= dlHandler; PackStore.Changed += dlHandler;
            RebuildDownloads();
            PackStore.Refresh(this);
        }

        void ShowMenuView()
        {
            if (dlView == null) return;
            dlView.Visible = false;
            PackStore.Changed -= dlHandler;
            if (logoCtl != null) logoCtl.Visible = true;
            if (menuRow != null) menuRow.Visible = true;
            if (resumeSub != null) resumeSub.Visible = true;
        }

        static string DlMb(double bytes) { return (bytes / 1048576.0).ToString("0"); }

        void RebuildDownloads()
        {
            if (!GodotObject.IsInstanceValid(this) || dlRow == null || !GodotObject.IsInstanceValid(dlRow)) { PackStore.Changed -= dlHandler; return; }
            dlRow.ClearCards(); dlUis.Clear();
            var items = PackStore.Items();
            foreach (var it in items) AddPackCard(it);
            dlRefreshB.Disabled = PackStore.Refreshing;
            string st = PackStore.Status;
            if (st.Length == 0 && items.Count == 0) st = "No downloads yet. Tap REFRESH.";
            dlStatusL.Text = st;
            TickDownloads();
        }

        void AddPackCard(PackItem it)
        {
            VBoxContainer v; var card = Card(new Vector2(300, 330), out v);
            string state = PackStore.State(it), err = PackStore.LastError(it.id);
            string tag = state == "busy" ? "DOWNLOADING" : state == "installed" ? "INSTALLED" : state == "update" ? "UPDATE AVAILABLE" : state == "needapp" ? "NEEDS A NEWER APP" : "NOT INSTALLED";
            v.AddChild(Ui.MakeLabel(tag, 15, state == "installed" ? new Color(.55f, 1f, .65f) : Ui.Gold, true));
            var name = Ui.MakeLabel(it.title, 28, Colors.White, true); name.AutowrapMode = TextServer.AutowrapMode.WordSmart; v.AddChild(name);
            var desc = Ui.MakeLabel(it.desc, 17, Ui.Dim); desc.AutowrapMode = TextServer.AutowrapMode.WordSmart; v.AddChild(desc);
            if (err.Length > 0 && state != "busy")
            {
                var e = Ui.MakeLabel("Failed: " + err, 16, new Color(1f, .55f, .45f)); e.AutowrapMode = TextServer.AutowrapMode.WordSmart; v.AddChild(e);
            }
            v.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
            var ui = new DlUi { item = it };
            if (state == "busy")
            {
                ui.prog = Ui.MakeLabel("Starting...", 17, Ui.GoldHi, true); v.AddChild(ui.prog);
                ui.bar = new ProgressBar { MinValue = 0, MaxValue = 100, ShowPercentage = false, CustomMinimumSize = new Vector2(10, 14) };
                ui.bar.AddThemeStyleboxOverride("background", Ui.Panel(new Color(.10f, .15f, .22f, 1f), new Color(0f, 0f, 0f, 0f), 7));
                ui.bar.AddThemeStyleboxOverride("fill", Ui.Panel(Ui.Gold, new Color(0f, 0f, 0f, 0f), 7));
                v.AddChild(ui.bar);
                var cancel = Ui.MakeButton("CANCEL", 18, false, new Vector2(0, 46)); ListButton(cancel);
                cancel.Pressed += () => PackStore.Cancel(it.id); v.AddChild(cancel);
            }
            else
            {
                if (it.bytes > 0) v.AddChild(Ui.MakeLabel(DlMb(it.bytes) + " MB", 18, Colors.White, true));
                string text = state == "installed" ? "INSTALLED" : state == "needapp" ? "UPDATE THE APP FIRST" : state == "update" ? "UPDATE" : err.Length > 0 ? "RETRY" : "DOWNLOAD";
                var main = Ui.MakeButton(text, 22, state == "get" || state == "update", new Vector2(0, 56)); ListButton(main);
                main.Disabled = state == "installed" || state == "needapp";
                main.Pressed += () =>
                {
                    string why = PackStore.Start(this, it);
                    if (why.Length > 0) dlStatusL.Text = "Download failed: " + why;
                };
                v.AddChild(main);
            }
            card.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            dlRow.AddCard(card); dlUis.Add(ui);
        }

        void TickDownloads()
        {
            if (dlView == null || !dlView.Visible) return;
            foreach (var ui in dlUis)
            {
                if (ui.bar == null || ui.prog == null) continue;
                double got, total;
                if (!PackStore.Progress(ui.item.id, out got, out total)) continue;
                if (total > 0)
                {
                    int pct = (int)Mathf.Clamp((float)(got / total * 100.0), 0f, 100f);
                    ui.bar.Value = pct; ui.prog.Text = pct + "%  -  " + DlMb(got) + " / " + DlMb(total) + " MB";
                }
                else ui.prog.Text = DlMb(got) + " MB";
            }
        }
    }
}
