using Godot;

namespace TNBCY
{
    // v5.82: shared weather and time-of-day settings. The Controller Centre WEATHER tab writes them, MainRealism.cs (Main) reads them every frame.
    public static class WorldWeather
    {
        public static readonly string[] Seasons = { "Summer", "Monsoon", "Autumn", "Winter", "Spring" };
        public static readonly string[] Conditions = { "Clear", "Cloudy", "Light rain", "Heavy rain", "Fog" };
        public static readonly float[] PresetHours = { -1f, 5.5f, 9f, 12f, 18f, 22f, 1f };
        public static readonly string[] PresetNames = { "AUTO (train clock)", "Dawn 05:30", "Morning 09:00", "Noon 12:00", "Evening 18:00", "Night 22:00", "Midnight 01:00" };

        public static int SeasonSetting = -1;      // -1 = random each drive, 0..4 = fixed
        public static int WeatherSetting = -1;     // -1 = random (changes by itself), 0 clear, 1 cloudy, 2 light rain, 3 heavy rain, 4 fog
        public static bool Pin;                    // true = the time of day was chosen by hand and is kept for the next drives
        public static int TimePreset;              // index in PresetHours
        public static float Hour = -1f;            // world hour 0..24; -1 = take it from the train clock at the start of the drive
        public static float Lapse = 1f;            // 1 = real time, 10 and 60 = time lapse
        public static bool Dirty;                  // settings changed: Main re-applies them

        // read-only status written by Main
        public static int Season;
        public static float Rain, Fog, Cloud, Wet, Mud;
        public static string Look = "";

        public static string HourText()
        {
            if (Hour < 0f) return "train clock";
            int hh = (int)Hour; int mm = (int)((Hour - hh) * 60f);
            return hh.ToString("00") + ":" + mm.ToString("00");
        }

        public static string Summary()
        {
            string s = HourText() + "   -   " + Seasons[Mathf.Clamp(Season, 0, 4)] + "   -   " + (string.IsNullOrEmpty(Look) ? "Clear" : Look);
            if (Wet > .12f) s += Mud > .25f ? "   -   wet and muddy ground" : "   -   wet ground";
            return s;
        }
    }

    // Controller Centre tab: pick the time of day, how fast time runs, the season and the weather (or leave them random).
    public class WeatherModule : ControllerModule
    {
        public override string Id { get { return "weather"; } }
        public override string Title { get { return "WEATHER"; } }
        public override string Hint { get { return "Time of day, season and weather"; } }

        static void Section(VBoxContainer v, string title, string[] names, System.Func<int, bool> isOn, System.Action<int> pick, ControllerContext ctx)
        {
            v.AddChild(CcUi.Text(title, 20, Ui.GoldHi, true));
            var f = CcUi.Flow(); v.AddChild(f);
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                var b = CcUi.Btn(names[i], isOn(i), 190, 17);
                b.Pressed += () => { pick(k); ctx.Rebuild(); };
                f.AddChild(b);
            }
        }

        public override void Build(VBoxContainer host, ControllerContext ctx)
        {
            VBoxContainer v; var card = CcUi.Card(out v); host.AddChild(card);
            v.AddChild(CcUi.Text("NOW", 22, Ui.GoldHi, true));
            v.AddChild(CcUi.Text(ctx.Sc != null ? WorldWeather.Summary() : "Starts with the next drive. The choices below are kept.", 20, Colors.White));
            v.AddChild(CcUi.Text("Day and night follow the 24 hour clock. The season sets sunrise, sunset, the colour of the ground and the trees, and how often it rains or fogs. Fog comes early in the morning and sometimes at midnight; rain leaves the ground wet and muddy for a while.", 16, Ui.Dim));

            Section(v, "TIME OF DAY", WorldWeather.PresetNames, i => WorldWeather.TimePreset == i, i =>
            {
                WorldWeather.TimePreset = i; WorldWeather.Pin = i > 0; WorldWeather.Hour = WorldWeather.PresetHours[i];
            }, ctx);
            Section(v, "SPEED OF TIME", new[] { "Real time x1", "x10", "x60 (a day in 24 min)" },
                i => Mathf.Abs(WorldWeather.Lapse - new[] { 1f, 10f, 60f }[i]) < .5f, i => WorldWeather.Lapse = new[] { 1f, 10f, 60f }[i], ctx);
            var sn = new string[6]; sn[0] = "Random"; for (int i = 0; i < 5; i++) sn[i + 1] = WorldWeather.Seasons[i];
            Section(v, "SEASON", sn, i => WorldWeather.SeasonSetting == i - 1, i => { WorldWeather.SeasonSetting = i - 1; WorldWeather.Dirty = true; }, ctx);
            var wn = new string[6]; wn[0] = "Auto (random)"; for (int i = 0; i < 5; i++) wn[i + 1] = WorldWeather.Conditions[i];
            Section(v, "WEATHER", wn, i => WorldWeather.WeatherSetting == i - 1, i => { WorldWeather.WeatherSetting = i - 1; WorldWeather.Dirty = true; }, ctx);
        }
    }
}
