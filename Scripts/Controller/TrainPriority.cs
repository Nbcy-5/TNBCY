using Godot;
using System.Collections.Generic;
using System.Text.Json;

namespace TNBCY
{
    // v5.90: how important a train is. The table lives in Data/train_priority.json (27 categories, 100 = Accident Relief Train ... 5 = Shunting).
    // A train gets its priority from, in this order:
    //   1. "priority" (a number) or "category" (a name from the table) written on its entry in Data/trains.json,
    //   2. a keyword of the table found in its "kind" (trains.json), then in its name,
    //   3. the default value (45).
    // A new kind of train needs NO code: add a category with keywords to Data/train_priority.json, or write "priority" / "category" on the train in trains.json.
    public class PriorityRule { public string category = ""; public int value = 45; public List<string> keywords = new List<string>(); }

    public class PrioritySettings
    {
        public int defaultValue = 45;
        public float agingPerMinute = 2f, agingCap = 30f;       // a waiting train gains this much priority per minute, at most agingCap
        public float delayPerMinute = 0.5f, delayCap = 10f;     // a late train gains this much per minute of delay, at most delayCap
    }

    public class PriorityFile
    {
        public PrioritySettings settings = new PrioritySettings();
        public List<PriorityRule> categories = new List<PriorityRule>();
    }

    // only the fields of Data/trains.json that matter for priority (every other field is ignored)
    public class TrainPrioEntry { public string file = "", name = "", kind = "", category = ""; public int trainNumber, priority; }
    public class TrainPrioFile { public List<TrainPrioEntry> trains = new List<TrainPrioEntry>(); }

    public static class TrainPriority
    {
        static readonly JsonSerializerOptions Opt = new JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true };
        static bool loaded;
        static List<PriorityRule> rules = new List<PriorityRule>();
        static List<TrainPrioEntry> entries = new List<TrainPrioEntry>();
        public static PrioritySettings Settings = new PrioritySettings();

        static PriorityRule R(string cat, int val, params string[] kw)
        {
            var r = new PriorityRule { category = cat, value = val };
            r.keywords.AddRange(kw);
            return r;
        }

        // used when Data/train_priority.json cannot be read
        static List<PriorityRule> Defaults()
        {
            return new List<PriorityRule>
            {
                R("Accident Relief Train (ART)", 100, "accident relief", "relief train"),
                R("VVIP / Presidential Special", 95, "vvip", "presidential"),
                R("Rajdhani Express", 90, "rajdhani"),
                R("Vande Bharat Express", 88, "vande bharat", "vande"),
                R("Shatabdi Express", 86, "shatabdi"),
                R("Duronto Express", 84, "duronto"),
                R("Superfast Express", 80, "superfast", "super fast"),
                R("Garib Rath Express", 75, "garib rath", "garibrath"),
                R("Tejas Express", 74, "tejas"),
                R("Humsafar Express", 72, "humsafar"),
                R("Premium Special Express", 70, "premium"),
                R("Fast Express", 65, "fast express"),
                R("Mail / Express", 60, "mail", "express"),
                R("Intercity Express", 55, "intercity express"),
                R("Jan Shatabdi Express", 53, "jan shatabdi"),
                R("Double Decker Express", 52, "double decker"),
                R("Passenger Express", 45, "passenger express"),
                R("MEMU", 42, "memu"),
                R("DEMU", 40, "demu"),
                R("Local Passenger", 35, "local passenger", "passenger"),
                R("Suburban Local", 30, "suburban", "mmts", "local"),
                R("Military Special", 28, "military"),
                R("Parcel Express", 25, "parcel"),
                R("Goods / Freight Train", 20, "goods", "freight", "container", "coal"),
                R("Empty Rake Movement", 15, "empty rake", "empty stock", "empty"),
                R("Departmental / Maintenance Train", 10, "departmental", "maintenance", "inspection", "tower wagon"),
                R("Shunting Movement", 5, "shunt")
            };
        }

        public static void Load()
        {
            loaded = true;
            rules = null; entries = new List<TrainPrioEntry>(); Settings = new PrioritySettings();
            try
            {
                using var f = Godot.FileAccess.Open("res://Data/train_priority.json", Godot.FileAccess.ModeFlags.Read);
                var pf = JsonSerializer.Deserialize<PriorityFile>(f.GetAsText(), Opt);
                if (pf != null)
                {
                    if (pf.settings != null) Settings = pf.settings;
                    if (pf.categories != null && pf.categories.Count > 0) rules = pf.categories;
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Train priorities: table not loaded, built-in table used: " + ex.Message); }
            if (rules == null) rules = Defaults();
            try
            {
                using var g = Godot.FileAccess.Open("res://Data/trains.json", Godot.FileAccess.ModeFlags.Read);
                var tf = JsonSerializer.Deserialize<TrainPrioFile>(g.GetAsText(), Opt);
                if (tf != null && tf.trains != null) entries = tf.trains;
            }
            catch (System.Exception ex) { GD.PrintErr("Train priorities: trains.json not read: " + ex.Message); }
        }

        static void EnsureLoaded() { if (!loaded) Load(); }

        static PriorityRule ByCategory(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var r in rules)
                if (string.Equals(r.category, name, System.StringComparison.OrdinalIgnoreCase)) return r;
            return null;
        }

        // the rule with the longest keyword found in the text ("Superfast Express" finds Superfast, not Mail / Express)
        static PriorityRule Match(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string low = text.ToLowerInvariant();
            PriorityRule best = null; int bestLen = 0;
            foreach (var r in rules)
            {
                if (r.keywords == null) continue;
                foreach (var k in r.keywords)
                {
                    if (string.IsNullOrEmpty(k)) continue;
                    string kl = k.ToLowerInvariant();
                    if (kl.Length > bestLen && low.Contains(kl)) { best = r; bestLen = kl.Length; }
                }
            }
            return best;
        }

        // The base priority of a train (0..100) and the category it was put in.
        public static int Resolve(string file, int trainNumber, string name, out string category)
        {
            EnsureLoaded();
            TrainPrioEntry o = null;
            foreach (var x in entries)
                if ((trainNumber > 0 && x.trainNumber == trainNumber) || (!string.IsNullOrEmpty(file) && x.file == file)) { o = x; break; }
            if (o != null)
            {
                if (o.priority > 0) { category = string.IsNullOrEmpty(o.category) ? "Custom priority" : o.category; return o.priority; }
                var rc = ByCategory(o.category);
                if (rc != null) { category = rc.category; return rc.value; }
                var rk = Match(o.kind);
                if (rk != null) { category = rk.category; return rk.value; }
            }
            var rn = Match(name);
            if (rn != null) { category = rn.category; return rn.value; }
            category = "Unclassified";
            return Settings.defaultValue;
        }

        // Priority used when two trains want the same track: the base value, plus a bonus for every minute the train has waited (so a low-priority train never waits for ever) and for every minute it is late.
        public static float Effective(int baseValue, float waitS, int delayMin)
        {
            EnsureLoaded();
            float aging = Mathf.Min(Settings.agingCap, Mathf.Max(0f, waitS) / 60f * Settings.agingPerMinute);
            float late = Mathf.Min(Settings.delayCap, Mathf.Max(0, delayMin) * Settings.delayPerMinute);
            return baseValue + aging + late;
        }
    }
}
