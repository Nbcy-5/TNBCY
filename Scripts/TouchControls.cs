using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Touch HUD controls laid out like the reference screenshot: brake lever (bottom left), power lever (bottom right)
    // and one bottom row FWD - NEUTRAL - REV - PANTO - VCB - HORN - EMERGENCY. The information panels are drawn by HudBar.
    // Public members intentionally match the previous TouchControls API.
    public partial class TouchControls : Control
    {
        public bool Enabled = true, Emergency, Diesel, ShowCoachButtons, PantoUp, Breaker;
        public int Notch, BrakeStep = 1, Reverser, CamMode;
        public string SwitchLabel = "No switch";
        public bool HudVisible = true;                      // false = only the small eye button is shown
        public System.Action OnMenu, OnHudToggle;
        public System.Action OnHorn, OnSwitch, OnPrevCoach, OnNextCoach, OnPantoToggle, OnBreakerToggle;

        public static readonly string[] CamNames = { "Cab", "Chase", "Nose", "Side", "Top", "Free" };
        static readonly string[] BrakeNames = { "REL", "RUN", "MIN", "50%", "75%", "FULL", "EMG" };     // text on the handle
        static readonly string[] ScaleNames = { "P21", "5KM", "MIN", "50%", "75%", "FULL", "EMG" };     // scale printed beside the lever
        public float Throttle { get { return Notch / 8f; } }
        public float BrakeValue
        {
            get
            {
                if (BrakeStep < 2) return 0f;
                if (BrakeStep > 5) return 1f;
                return BrakeStep == 2 ? .2f : (BrakeStep == 3 ? .45f : (BrakeStep == 4 ? .7f : 1f));
            }
        }

        float k, brakeTopY, brakeBottomY, brakeX, powerTopY, powerBottomY, powerX;
        Rect2 brakeZone, powerZone, barZone, camBtn, coachLeft, coachRight, eyeBtn, menuBtn, mapBtn;
        Rect2[] bar = new Rect2[7];
        readonly Dictionary<int, int> pointerOwners = new Dictionary<int, int>();

        void LayoutControls()
        {
            Vector2 s = Size; k = HudLayout.K(s);
            brakeZone = HudLayout.BrakePanel(s);
            brakeTopY = brakeZone.Position.Y + 56f * k; brakeBottomY = brakeZone.Position.Y + 275f * k; brakeX = brakeZone.Position.X + 56f * k;
            powerZone = HudLayout.PowerPanel(s);
            powerTopY = powerZone.Position.Y + 57f * k; powerBottomY = powerZone.Position.Y + 305f * k; powerX = powerZone.Position.X + 105f * k;
            barZone = HudLayout.Bar(s); bar = HudLayout.BarButtons(s);
            camBtn = HudLayout.CamBtn(s); coachLeft = HudLayout.CoachLeft(s); coachRight = HudLayout.CoachRight(s);
            eyeBtn = HudLayout.EyeBtn(s); menuBtn = HudLayout.MenuBtn(s); mapBtn = HudLayout.MapToggle(s);
        }

        float BrakeY(int step) { return brakeBottomY - step * (brakeBottomY - brakeTopY) / 6f; }
        float PowerY(int notch) { return powerBottomY - notch * (powerBottomY - powerTopY) / 8f; }

        public bool Blocks(Vector2 p)
        {
            if (!Enabled) return false;
            LayoutControls();
            if (eyeBtn.Grow(6f * k).HasPoint(p)) return true;
            if (!HudVisible) return false;
            if (menuBtn.Grow(6f * k).HasPoint(p) || mapBtn.Grow(6f * k).HasPoint(p)) return true;
            if (brakeZone.HasPoint(p) || powerZone.HasPoint(p) || barZone.Grow(6f * k).HasPoint(p) || camBtn.Grow(5f * k).HasPoint(p)) return true;
            return ShowCoachButtons && (coachLeft.HasPoint(p) || coachRight.HasPoint(p));
        }

        public void ForceEmergency()
        {
            Emergency = true;
            BrakeStep = 6;
            Notch = 0;
        }

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            SetProcess(true);
        }

        public override void _Process(double delta)
        {
            if (Enabled) QueueRedraw();
        }

        public override void _Input(InputEvent ev)
        {
            if (!Enabled) return;

            if (ev is InputEventScreenTouch t)
            {
                if (t.Pressed) PointerDown(t.Index, t.Position);
                else pointerOwners.Remove(t.Index);
            }
            else if (ev is InputEventScreenDrag d) PointerMove(d.Index, d.Position);
            else if (!DisplayServer.IsTouchscreenAvailable() && !Input.IsEmulatingTouchFromMouse())   // PC mouse; the touch emulation already covers it, so a click was counted twice
            {
                if (ev is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
                {
                    if (mb.Pressed) PointerDown(100, mb.Position);
                    else pointerOwners.Remove(100);
                }
                else if (ev is InputEventMouseMotion mm && pointerOwners.ContainsKey(100))
                    PointerMove(100, mm.Position);
            }
        }

        void PointerDown(int id, Vector2 p)
        {
            LayoutControls();
            pointerOwners[id] = 0;
            if (eyeBtn.Grow(6f * k).HasPoint(p)) { HudVisible = !HudVisible; Buzz(); if (OnHudToggle != null) OnHudToggle(); return; }
            if (!HudVisible) return;
            if (menuBtn.Grow(6f * k).HasPoint(p)) { Buzz(); if (OnMenu != null) OnMenu(); return; }
            if (mapBtn.Grow(6f * k).HasPoint(p)) { HudLayout.MapOpen = !HudLayout.MapOpen; Buzz(); return; }

            if (brakeZone.HasPoint(p)) { pointerOwners[id] = 1; SetBrake(p.Y); return; }
            if (powerZone.HasPoint(p)) { pointerOwners[id] = 2; SetPower(p.Y); return; }

            for (int i = 0; i < 3; i++)
                if (bar[i].Grow(5f * k).HasPoint(p))
                {
                    Reverser = i == 0 ? 1 : (i == 1 ? 0 : -1);
                    Buzz();
                    return;
                }
            for (int i = 3; i < 7; i++)
                if (bar[i].Grow(5f * k).HasPoint(p)) { Press(i - 3); return; }

            if (camBtn.Grow(4f * k).HasPoint(p)) { CamMode = (CamMode + 1) % CamNames.Length; Buzz(); return; }

            if (ShowCoachButtons)
            {
                if (coachLeft.HasPoint(p)) { OnPrevCoach?.Invoke(); Buzz(); }
                else if (coachRight.HasPoint(p)) { OnNextCoach?.Invoke(); Buzz(); }
            }
        }

        void PointerMove(int id, Vector2 p)
        {
            int owner;
            if (!pointerOwners.TryGetValue(id, out owner)) return;
            if (owner == 1) SetBrake(p.Y);
            else if (owner == 2) SetPower(p.Y);
        }

        static void Buzz() { if (Settings.Haptics > 0) Input.VibrateHandheld(8, Settings.HapticK); }

        void SetBrake(float y)
        {
            int step = Mathf.Clamp(Mathf.RoundToInt((brakeBottomY - y) / (brakeBottomY - brakeTopY) * 6f), 0, 6);
            if (step == BrakeStep) return;
            BrakeStep = step;
            Emergency = step == 6;
            if (step == 6) Notch = 0;
            Buzz();
        }

        void SetPower(float y)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt((powerBottomY - y) / (powerBottomY - powerTopY) * 8f), 0, 8);
            if (n != Notch) { Notch = n; Buzz(); }
        }

        // 0 PANTO, 1 VCB, 2 HORN, 3 EMERGENCY
        void Press(int i)
        {
            Buzz();
            if (i == 0) OnPantoToggle?.Invoke();
            else if (i == 1) { if (!Diesel) OnBreakerToggle?.Invoke(); }
            else if (i == 2) OnHorn?.Invoke();
            else
            {
                if (Emergency) { Emergency = false; BrakeStep = 5; }
                else ForceEmergency();
            }
        }

        void Label(string value, Vector2 pos, float size, Color color, HorizontalAlignment align = HorizontalAlignment.Left, float width = -1f)
        {
            HudLayout.Text(this, value, pos, size, color, true, align, width);
        }

        void Button(Rect2 r, string title, string subtitle, Color bg)
        {
            HudLayout.Box(this, r, bg, new Color(1f, 1f, 1f, .20f), 11f * k, 1.4f * k);
            float fs = (title.Length > 7 ? 24f : 28f) * k;
            float cy = r.Position.Y + r.Size.Y * .5f;
            if (subtitle.Length == 0) Label(title, new Vector2(r.Position.X, cy + fs * .36f), fs, Colors.White, HorizontalAlignment.Center, r.Size.X);
            else
            {
                Label(title, new Vector2(r.Position.X, cy - 2f * k), fs * .93f, Colors.White, HorizontalAlignment.Center, r.Size.X);
                HudLayout.Text(this, subtitle, new Vector2(r.Position.X, cy + 21f * k), 19f * k, new Color(.92f, .95f, 1f), false, HorizontalAlignment.Center, r.Size.X);
            }
        }

        void DrawEyeMenu()
        {
            float a = HudVisible ? 1f : .55f;
            HudLayout.Box(this, eyeBtn, new Color(.03f, .06f, .10f, .86f * a), HudLayout.Edge, 14f * k, 1.4f * k);
            Vector2 c = eyeBtn.GetCenter(); float r = 15f * k; Color col = new Color(.96f, .97f, 1f, a);
            DrawArc(c + new Vector2(0f, r * .62f), r * 1.3f, Mathf.DegToRad(215f), Mathf.DegToRad(325f), 14, col, 2.8f * k, true);
            DrawArc(c - new Vector2(0f, r * .62f), r * 1.3f, Mathf.DegToRad(35f), Mathf.DegToRad(145f), 14, col, 2.8f * k, true);
            DrawCircle(c, r * .40f, col);
            if (!HudVisible) DrawLine(c + new Vector2(-r, r), c + new Vector2(r, -r), new Color(1f, .35f, .3f, a), 3f * k, true);
            if (!HudVisible) return;
            HudLayout.Box(this, menuBtn, new Color(.03f, .06f, .10f, .86f), HudLayout.Edge, 14f * k, 1.4f * k);
            Vector2 m = menuBtn.GetCenter();
            for (int i = -1; i <= 1; i++) DrawLine(m + new Vector2(-14f * k, i * 10f * k), m + new Vector2(14f * k, i * 10f * k), Colors.White, 3.2f * k, true);
        }

        public override void _Draw()
        {
            if (!Enabled) return;
            LayoutControls();
            DrawEyeMenu();
            if (!HudVisible) return;

            float fs = 20f * k;
            Color white = new Color(.96f, .97f, 1f);
            Color green = new Color(.25f, .85f, .42f);
            Color red = new Color(.92f, .20f, .16f);
            Color track = new Color(.07f, .09f, .12f, .96f);

            // ---- Brake lever: EMG at the top ... P21 at the bottom, red fill rising with the brake
            HudLayout.Box(this, brakeZone, HudLayout.Glass, HudLayout.Edge, 14f * k, 1.4f * k);
            int bp = BrakeStep >= 5 ? 100 : (BrakeStep == 4 ? 75 : (BrakeStep == 3 ? 50 : (BrakeStep == 2 ? 20 : 0)));
            Label("BRAKE " + (Emergency ? "EMG" : bp + "%"), new Vector2(brakeZone.Position.X, brakeZone.Position.Y + 30f * k), 21f * k, white, HorizontalAlignment.Center, brakeZone.Size.X);
            HudLayout.Box(this, new Rect2(brakeX - 9f * k, brakeTopY - 16f * k, 18f * k, brakeBottomY - brakeTopY + 32f * k), track, new Color(0f, 0f, 0f, 0f), 8f * k, 0f);
            for (int i = 1; i < BrakeStep; i++)
            {
                float y0 = BrakeY(i + 1) + 2f * k, y1 = BrakeY(i) - 2f * k;
                DrawRect(new Rect2(brakeX - 5f * k, y0, 10f * k, y1 - y0), new Color(.55f, .12f, .10f).Lerp(new Color(1f, .30f, .22f), i / 5f));
            }
            for (int i = 0; i <= 6; i++)
            {
                float y = BrakeY(i);
                Color c = i == 6 ? red : (i <= 1 ? green : white);
                DrawLine(new Vector2(brakeX + 15f * k, y), new Vector2(brakeX + 32f * k, y), c, 2.2f * k);
                Label(ScaleNames[i], new Vector2(brakeX + 40f * k, y + fs * .36f), fs, c);
            }
            float by = BrakeY(BrakeStep);
            HudLayout.Box(this, new Rect2(brakeX - 32f * k, by - 18f * k, 64f * k, 36f * k), Emergency ? red : new Color(.96f, .52f, .10f), new Color(1f, 1f, 1f, .35f), 9f * k, 1.4f * k);
            Label(BrakeNames[BrakeStep], new Vector2(brakeX - 32f * k, by + fs * .36f), fs, Colors.White, HorizontalAlignment.Center, 64f * k);

            // ---- Power lever: 8 at the top ... 0, green fill rising with the notch
            HudLayout.Box(this, powerZone, HudLayout.Glass, HudLayout.Edge, 14f * k, 1.4f * k);
            Label("POWER " + Mathf.RoundToInt(Notch * 12.5f) + "%", new Vector2(powerZone.Position.X, powerZone.Position.Y + 30f * k), 21f * k, white, HorizontalAlignment.Center, powerZone.Size.X);
            HudLayout.Box(this, new Rect2(powerX - 9f * k, powerTopY - 16f * k, 18f * k, powerBottomY - powerTopY + 32f * k), track, new Color(0f, 0f, 0f, 0f), 8f * k, 0f);
            for (int i = 0; i < Notch; i++)
            {
                float y0 = PowerY(i + 1) + 2f * k, y1 = PowerY(i) - 2f * k;
                DrawRect(new Rect2(powerX - 5f * k, y0, 10f * k, y1 - y0), new Color(.18f, .62f, .30f).Lerp(new Color(.55f, .95f, .35f), i / 7f));
            }
            for (int i = 0; i <= 8; i++)
            {
                float y = PowerY(i);
                DrawLine(new Vector2(powerX - 36f * k, y), new Vector2(powerX - 14f * k, y), white, 2f * k);
                Label(i.ToString(), new Vector2(powerX - 78f * k, y + fs * .36f), fs, white, HorizontalAlignment.Right, 36f * k);
            }
            float py = PowerY(Notch);
            HudLayout.Box(this, new Rect2(powerX - 33f * k, py - 18f * k, 66f * k, 36f * k), new Color(1f, .76f, .18f), new Color(1f, 1f, 1f, .35f), 9f * k, 1.4f * k);
            Label(Notch == 0 ? "NO" : "N" + Notch, new Vector2(powerX - 33f * k, py + fs * .36f), fs, Colors.Black, HorizontalAlignment.Center, 66f * k);

            // ---- bottom row
            HudLayout.Box(this, barZone, new Color(.03f, .06f, .10f, .90f), HudLayout.Edge, 16f * k, 1.4f * k);
            string[] rev = { "FWD", "NEUTRAL", "REV" };
            int selected = Reverser == 1 ? 0 : (Reverser == 0 ? 1 : 2);
            Color navy = HudLayout.Navy, on = new Color(.08f, .70f, .30f);
            for (int i = 0; i < 3; i++) Button(bar[i], rev[i], "", i == selected ? on : navy);

            bool running = PantoUp;
            Button(bar[3], Diesel ? "ENGINE" : "PANTO", Diesel ? (running ? "(running)" : "(stopped)") : (running ? "(raised)" : "(lowered)"), running ? new Color(.08f, .50f, .28f) : navy);
            Button(bar[4], "VCB", Diesel ? "(not fitted)" : (Breaker ? "(closed)" : "(open)"), Breaker && !Diesel ? new Color(.08f, .50f, .28f) : navy);
            Button(bar[5], "HORN", "(sound horn)", navy);
            Button(bar[6], Emergency ? "RELEASE" : "EMERGENCY", Emergency ? "release brake" : "apply brake", Emergency ? new Color(.55f, .16f, .13f) : new Color(.86f, .12f, .12f));

            // camera: small chip above the bar (the reference has none, but the game needs it)
            HudLayout.Box(this, camBtn, new Color(.03f, .06f, .10f, .80f), HudLayout.Edge, 10f * k, 1.2f * k);
            Label("CAMERA: " + CamNames[CamMode], new Vector2(camBtn.Position.X, camBtn.Position.Y + 23f * k), 16f * k, white, HorizontalAlignment.Center, camBtn.Size.X);

            if (ShowCoachButtons)
            {
                Button(coachLeft, "< COACH", "", new Color(.12f, .20f, .28f));
                Button(coachRight, "COACH >", "", new Color(.12f, .20f, .28f));
            }
        }
    }
}
