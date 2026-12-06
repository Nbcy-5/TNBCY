using Godot;

namespace TNBCY
{
    // v5.106: the in-game download of the HD models (assets.pck, see AssetPack.cs).
    //  * A small panel in the TOP-RIGHT corner of the menu screens, kept inside the screen (it follows the phone's safe area and the
    //    screen edge). It is hidden while driving, so it never covers the driver's panels.
    //  * Offer: button DOWNLOAD HD MODELS. Downloading: percentage, progress bar, MB done / MB total and CANCEL. Failed: RETRY.
    //  * The node is added to the scene root, so a download keeps running when the game scene is reloaded.
    //  * Nothing has to be restarted: models are loaded when a train is built or the Trains screen is opened.
    public partial class AssetPackManager : Node
    {
        enum St { Hidden, Offer, Downloading, Done, Failed }

        static AssetPackManager inst;
        St st = St.Hidden;
        Updater.Remote remote;
        HttpRequest http;
        string err = "";
        float doneT, probeT; bool menuShown;
        FrontEnd front;
        CanvasLayer layer; PanelContainer panel; VBoxContainer box;
        Button btn, cancelB; Label infoL, progL, sizeL; ProgressBar bar;

        // Called by the Updater when it has read version.json. Creates the manager once; later calls only pass on the new information.
        public static void Offer(Node from, Updater.Remote r)
        {
            if (from == null || r == null) return;
            if (inst == null || !GodotObject.IsInstanceValid(inst))
            {
                inst = new AssetPackManager { Name = "AssetPackManager" };
                inst.remote = r;
                from.GetTree().Root.CallDeferred("add_child", inst);
            }
            else inst.SetRemote(r);
        }

        void SetRemote(Updater.Remote r)
        {
            remote = r;
            if (panel == null || !IsInsideTree()) return;
            if (st == St.Hidden || st == St.Offer) { Decide(); Layout(); }
        }

        public override void _Ready()
        {
            BuildUi();
            ApplySafeArea();
            GetViewport().SizeChanged += ApplySafeArea;
            Decide(); Layout();
        }

        // the button is offered when the server has a pack that this app can use and the phone has none or an older one
        void Decide()
        {
            if (st == St.Downloading || st == St.Failed || st == St.Done) return;
            bool want = remote != null && !string.IsNullOrEmpty(remote.assetsUrl) && remote.assetsVersion > 0
                        && remote.assetsApk <= Updater.ApkVersion && AssetPack.InstalledVersion() < remote.assetsVersion;
            st = want ? St.Offer : St.Hidden;
        }

        // ------------------------------------------------------------------ screen
        void BuildUi()
        {
            layer = new CanvasLayer { Layer = 90 };
            AddChild(layer);
            panel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
            panel.AddThemeStyleboxOverride("panel", Ui.Panel(new Color(.05f, .09f, .15f, .94f), new Color(Ui.Gold.R, Ui.Gold.G, Ui.Gold.B, .85f), 16, 2, 8));
            panel.GrowHorizontal = Control.GrowDirection.Begin;      // the panel grows to the LEFT from the top-right corner, never off the screen
            panel.GrowVertical = Control.GrowDirection.End;
            layer.AddChild(panel);
            var m = new MarginContainer();
            m.AddThemeConstantOverride("margin_left", 12); m.AddThemeConstantOverride("margin_right", 12);
            m.AddThemeConstantOverride("margin_top", 10); m.AddThemeConstantOverride("margin_bottom", 10);
            panel.AddChild(m);
            box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 6); m.AddChild(box);

            btn = Ui.MakeButton("DOWNLOAD HD MODELS", 19, true, new Vector2(290, 50));
            btn.Pressed += OnButton; box.AddChild(btn);
            progL = Ui.MakeLabel("", 18, Ui.GoldHi, true, HorizontalAlignment.Left);
            progL.CustomMinimumSize = new Vector2(290, 0); box.AddChild(progL);
            bar = new ProgressBar { MinValue = 0, MaxValue = 100, ShowPercentage = false, CustomMinimumSize = new Vector2(290, 14) };
            bar.AddThemeStyleboxOverride("background", Ui.Panel(new Color(.10f, .15f, .22f, 1f), new Color(0f, 0f, 0f, 0f), 7));
            bar.AddThemeStyleboxOverride("fill", Ui.Panel(Ui.Gold, new Color(0f, 0f, 0f, 0f), 7));
            box.AddChild(bar);
            sizeL = Ui.MakeLabel("", 14, Ui.Dim, false); sizeL.CustomMinimumSize = new Vector2(290, 0); box.AddChild(sizeL);
            infoL = Ui.MakeLabel("", 14, Ui.Dim, false); infoL.AutowrapMode = TextServer.AutowrapMode.WordSmart; infoL.CustomMinimumSize = new Vector2(290, 0); box.AddChild(infoL);
            cancelB = Ui.MakeButton("CANCEL", 16, false, new Vector2(290, 40));
            cancelB.Pressed += OnCancel; box.AddChild(cancelB);
        }

        // Top-right corner, 16 px from the edges, plus the phone's own safe area (camera cut-out, rounded corners) on Android.
        void ApplySafeArea()
        {
            if (panel == null) return;
            float right = 0f, top = 0f;
            try
            {
                if (OS.GetName() == "Android")
                {
                    Vector2 vp = GetViewport().GetVisibleRect().Size;
                    Vector2I win = DisplayServer.WindowGetSize();
                    Rect2I safe = DisplayServer.GetDisplaySafeArea();
                    if (win.X > 0 && win.Y > 0 && vp.X > 0f && vp.Y > 0f)
                    {
                        float kx = vp.X / win.X, ky = vp.Y / win.Y;
                        right = Mathf.Clamp((win.X - (safe.Position.X + safe.Size.X)) * kx, 0f, 140f);
                        top = Mathf.Clamp(safe.Position.Y * ky, 0f, 140f);
                    }
                }
            }
            catch (System.Exception) { }
            float edge = 16f;
            Ui.Place(panel, 1, 0, 1, 0, -(edge + right), edge + top, -(edge + right), edge + top);
        }

        static string Mb(double bytes) { return (bytes / 1048576.0).ToString("0"); }

        void Layout()
        {
            if (panel == null) return;
            bool offer = st == St.Offer || st == St.Failed, down = st == St.Downloading;
            btn.Visible = offer; btn.Text = st == St.Failed ? "RETRY DOWNLOAD" : "DOWNLOAD HD MODELS";
            progL.Visible = down || st == St.Done; bar.Visible = down; sizeL.Visible = down; cancelB.Visible = down; infoL.Visible = offer;
            if (st == St.Offer)
            {
                string size = remote != null && remote.assetsBytes > 0 ? Mb(remote.assetsBytes) + " MB. " : "";
                infoL.Text = size + "Until then trains use simple models. Wi-Fi is best.";
                infoL.AddThemeColorOverride("font_color", Ui.Dim);
            }
            else if (st == St.Failed)
            {
                infoL.Text = "Download failed: " + err + ". Tap to try again.";
                infoL.AddThemeColorOverride("font_color", new Color(1f, .55f, .45f));
            }
            else if (st == St.Downloading)
            {
                progL.Text = "Downloading HD models  0%"; bar.Value = 0; sizeL.Text = "";
                progL.AddThemeColorOverride("font_color", Ui.GoldHi);
            }
            else if (st == St.Done)
            {
                progL.Text = "HD models installed. Open TRAINS again to see them.";
                progL.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                progL.AddThemeColorOverride("font_color", new Color(.55f, 1f, .65f));
            }
        }

        // ------------------------------------------------------------------ frame
        public override void _Process(double delta)
        {
            if (panel == null) return;
            float dt = (float)delta;
            probeT -= dt;
            if (probeT <= 0f) { probeT = .35f; menuShown = MenuVisible(); }
            bool show = menuShown && st != St.Hidden;
            if (panel.Visible != show) panel.Visible = show;
            if (st == St.Downloading) UpdateProgress();
            else if (st == St.Done && show)
            {
                doneT -= dt;
                if (doneT <= 0f) { st = St.Hidden; Layout(); }
            }
        }

        // true while the home / route / train / settings screens are showing (not while loading or driving)
        bool MenuVisible()
        {
            if (front != null && GodotObject.IsInstanceValid(front)) return front.IsVisibleInTree();
            front = FindFront(GetTree().CurrentScene, 0);
            return front != null && front.IsVisibleInTree();
        }

        static FrontEnd FindFront(Node n, int depth)
        {
            if (n == null || depth > 5) return null;
            foreach (Node c in n.GetChildren())
            {
                if (c is FrontEnd f) return f;
                var r = FindFront(c, depth + 1);
                if (r != null) return r;
            }
            return null;
        }

        // ------------------------------------------------------------------ download
        void OnButton()
        {
            if (st != St.Offer && st != St.Failed) return;
            if (remote == null || string.IsNullOrEmpty(remote.assetsUrl)) return;
            AssetPack.DeletePart();
            http = new HttpRequest { Timeout = 0, UseThreads = true, AcceptGzip = false, DownloadFile = AssetPack.PartPath, DownloadChunkSize = 262144 };
            AddChild(http);
            http.RequestCompleted += OnDone;
            Error e = http.Request(remote.assetsUrl);
            if (e != Error.Ok) { http.RequestCompleted -= OnDone; http.QueueFree(); http = null; Fail("could not start (" + e + ")"); return; }
            st = St.Downloading; Layout();
        }

        void OnCancel()
        {
            if (st != St.Downloading) return;
            if (http != null && GodotObject.IsInstanceValid(http))
            {
                http.RequestCompleted -= OnDone;
                http.CancelRequest();
                http.QueueFree();
            }
            http = null;
            AssetPack.DeletePart();
            st = St.Hidden; Decide(); Layout();
        }

        void UpdateProgress()
        {
            if (http == null || !GodotObject.IsInstanceValid(http)) return;
            double got = http.GetDownloadedBytes();
            double body = http.GetBodySize();
            double total = remote != null && remote.assetsBytes > 0 ? remote.assetsBytes : (body > 0 ? body : 0);
            if (total > 0)
            {
                int pct = (int)Mathf.Clamp((float)(got / total * 100.0), 0f, 100f);
                progL.Text = "Downloading HD models  " + pct + "%";
                bar.Value = pct;
                sizeL.Text = Mb(got) + " / " + Mb(total) + " MB";
            }
            else sizeL.Text = Mb(got) + " MB";
        }

        void OnDone(long result, long code, string[] headers, byte[] body)
        {
            if (http != null) { http.RequestCompleted -= OnDone; http.QueueFree(); http = null; }
            if (result != 0) { Fail(Why(result)); return; }
            if (code != 200) { Fail("server answered " + code); return; }
            string bad = AssetPack.InstallPart(remote.assetsVersion, remote.assetsBytes);
            if (bad.Length > 0) { Fail(bad); return; }
            st = St.Done; doneT = 7f; Layout();
        }

        void Fail(string why)
        {
            err = why; st = St.Failed;
            AssetPack.DeletePart();
            Layout();
        }

        static string Why(long r)
        {
            if (r >= 2 && r <= 6) return "no connection";
            if (r == 11) return "not enough storage space";
            if (r == 13) return "timed out";
            return "error " + r;
        }
    }
}
