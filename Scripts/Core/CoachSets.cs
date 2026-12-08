using Godot;
using System.Collections.Generic;
using System.Text.Json;

namespace TNBCY
{
    // v5.93: reusable coach sets. A coach set (Data/coaches.json) describes one family of coaches: sizes, weights, liveries,
    // the coach types and the usual formation. Any train can use it by adding  "coachSet": "<id>"  to its entry in Data/trains.json
    // (optionally "coachLivery": "<livery id>"). No code change is needed to add more sets or to give a set to another train.
    public class LiverySpec
    {
        // body = the colour of the main band; lower = grey lower body and end caps (empty = single colour livery); stripe = yellow edge / plates (or the gold line)
        public string id = "", name = "", body = "#E52A2E", lower = "", stripe = "#F2E416", roof = "#A3A5A7", underframe = "#55504A";
        static Color Parse(string html, Color fallback) { return !string.IsNullOrEmpty(html) && Color.HtmlIsValid(html) ? Color.FromHtml(html) : fallback; }
        public bool TwoTone() { return !string.IsNullOrEmpty(lower); }
        public Color BodyColor() { return Parse(body, new Color(.9f, .16f, .18f)); }
        public Color LowerColor() { return Parse(lower, new Color(.56f, .57f, .58f)); }
        public Color StripeColor() { return Parse(stripe, new Color(.95f, .89f, .09f)); }
        public Color RoofColor() { return Parse(roof, new Color(.64f, .65f, .66f)); }
        public Color UnderColor() { return Parse(underframe, new Color(.33f, .31f, .29f)); }
    }

    public class CoachTypeSpec
    {
        public string id = "", label = "", name = "", style = "ac", desc = "";    // style: ac | power | pantry (decides how the coach side is drawn)
        public float massTonnes = 42f;
        public int windows = 9;
    }

    public class FormationEntry
    {
        public string type = "";
        public int count = 1;
        public bool filler;        // true = this entry takes up the coaches left over, so one set fits trains of any length
    }

    public class CoachSetSpec
    {
        public string id = "", name = "", shortName = "", family = "", desc = "", defaultLivery = "";
        public float lengthM = 23.5f, brakeForceKn = 58f, davisA = 25f, davisB = .5f, davisC = 4f, maxSpeedKmh = 130f, bogieCentreM;
        public int referenceCoaches = 22;
        public List<LiverySpec> liveries = new List<LiverySpec>();
        public List<CoachTypeSpec> types = new List<CoachTypeSpec>();
        public List<FormationEntry> formation = new List<FormationEntry>();

        public LiverySpec FindLivery(string liveryId)
        {
            if (string.IsNullOrEmpty(liveryId)) return null;
            foreach (var l in liveries) if (l != null && l.id == liveryId) return l;
            return null;
        }
        public LiverySpec DefaultLivery()
        {
            var l = FindLivery(defaultLivery);
            if (l == null && liveries.Count > 0) l = liveries[0];
            return l;
        }
        public CoachTypeSpec FindType(string typeId)
        {
            foreach (var t in types) if (t != null && t.id == typeId) return t;
            return null;
        }

        // The coach types of a train with 'total' coaches, front to back. Fixed entries keep their count, the filler entry takes the rest.
        public List<string> Expand(int total)
        {
            var list = new List<string>();
            int fixedN = 0;
            foreach (var f in formation) if (f != null && !f.filler) fixedN += Mathf.Max(0, f.count);
            int fill = Mathf.Max(0, total - fixedN);
            foreach (var f in formation)
            {
                if (f == null) continue;
                int n = f.filler ? fill : Mathf.Max(0, f.count);
                for (int k = 0; k < n; k++) list.Add(f.type);
            }
            while (list.Count > total) list.RemoveAt(list.Count / 2);                                  // short train: drop coaches from the middle
            while (list.Count < total && list.Count > 0) list.Insert(list.Count / 2, list[list.Count / 2]);   // no filler entry: repeat a middle coach
            return list;
        }
    }

    public class CoachSetList { public List<CoachSetSpec> coachSets = new List<CoachSetSpec>(); }

    public static class CoachCatalog
    {
        static readonly JsonSerializerOptions Opt = new JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true };

        // Read every time (small file), so a content update that arrives while the game runs is never hidden by an old copy.
        public static List<CoachSetSpec> All()
        {
            var result = new List<CoachSetSpec>();
            try
            {
                if (!Godot.FileAccess.FileExists("res://Data/coaches.json")) return result;
                using var f = Godot.FileAccess.Open("res://Data/coaches.json", Godot.FileAccess.ModeFlags.Read);
                if (f == null) return result;
                var list = JsonSerializer.Deserialize<CoachSetList>(f.GetAsText(), Opt);
                if (list != null && list.coachSets != null)
                    foreach (var s in list.coachSets) if (s != null && !string.IsNullOrEmpty(s.id)) result.Add(s);
            }
            catch (System.Exception ex) { GD.PrintErr("coaches.json: " + ex.Message); }
            return result;
        }

        public static CoachSetSpec Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var s in All()) if (s.id == id) return s;
            return null;
        }

        static int Rgb(Color c) { return (Mathf.RoundToInt(c.R * 255f) << 16) | (Mathf.RoundToInt(c.G * 255f) << 8) | Mathf.RoundToInt(c.B * 255f); }

        // Puts the coaches of the set on a consist: the locomotive entries stay, the coach entries are replaced by the set's formation
        // (same number of coaches as the consist file has). Returns false when nothing was changed.
        public static bool Apply(ConsistSpec consist, string setId, string liveryId)
        {
            if (consist == null || consist.vehicles == null || string.IsNullOrEmpty(setId)) return false;
            var set = Get(setId);
            if (set == null) { GD.PushWarning("Coach set not found: " + setId); return false; }
            foreach (var v in consist.vehicles) if (v != null && v.coachSet == set.id) return false;      // already applied
            int total = 0;
            foreach (var v in consist.vehicles) if (v != null && !v.powered) total += System.Math.Max(1, v.count);
            if (total <= 0) return false;
            var codes = set.Expand(total);
            if (codes.Count == 0) return false;
            var lv = set.FindLivery(liveryId); if (lv == null) lv = set.DefaultLivery();

            var coaches = new List<VehicleSpec>();
            int i = 0;
            while (i < codes.Count)
            {
                int j = i; while (j < codes.Count && codes[j] == codes[i]) j++;
                coaches.Add(MakeVehicle(set, set.FindType(codes[i]), codes[i], j - i, lv));
                i = j;
            }
            var result = new List<VehicleSpec>(); bool inserted = false;
            foreach (var v in consist.vehicles)
            {
                if (v != null && !v.powered) { if (!inserted) { result.AddRange(coaches); inserted = true; } continue; }
                result.Add(v);
            }
            consist.vehicles = result;
            return true;
        }

        static VehicleSpec MakeVehicle(CoachSetSpec set, CoachTypeSpec ty, string code, int count, LiverySpec lv)
        {
            string tn = ty != null && !string.IsNullOrEmpty(ty.name) ? ty.name : code;
            return new VehicleSpec
            {
                name = (set.shortName + " " + tn).Trim(), count = count,
                massTonnes = ty != null && ty.massTonnes > 0f ? ty.massTonnes : 42f, lengthM = set.lengthM, brakeForceKn = set.brakeForceKn,
                davisA = set.davisA, davisB = set.davisB, davisC = set.davisC, maxSpeedKmh = set.maxSpeedKmh,
                colorRgb = lv != null ? Rgb(lv.BodyColor()) : 0xE52A2E, bogieCentreM = set.bogieCentreM,
                coachSet = set.id, coachType = code, coachLivery = lv != null ? lv.id : ""
            };
        }

        // One coach of the given type, for the 3D preview in the Trains section.
        public static VehicleSpec PreviewVehicle(CoachSetSpec set, string typeId, string liveryId)
        {
            var lv = set.FindLivery(liveryId); if (lv == null) lv = set.DefaultLivery();
            return MakeVehicle(set, set.FindType(typeId), typeId, 1, lv);
        }

        // "20 × LHB Rajdhani coaches (1 EOG, 1 H1, 4 A, 1 PC, 12 B, 1 EOG)" for the briefing.
        // v5.118: a train whose coaches are 3D model coaches lists them by name, e.g. "12 × coaches (1 Guard Coach SLR, 5 Express Passenger Compartment, ...)".
        public static string FormationText(ConsistSpec consist)
        {
            if (consist == null || consist.vehicles == null) return "";
            CoachSetSpec set = null; var parts = new List<string>(); int total = 0;
            foreach (var v in consist.vehicles)
            {
                if (v == null || v.powered || string.IsNullOrEmpty(v.coachSet)) continue;
                if (set == null) set = Get(v.coachSet);
                var ty = set != null ? set.FindType(v.coachType) : null;
                int n = System.Math.Max(1, v.count); total += n;
                parts.Add(n + " " + (ty != null && !string.IsNullOrEmpty(ty.label) ? ty.label : v.coachType));
            }
            if (parts.Count == 0)
            {
                int mt = 0; var mp = new List<string>();
                foreach (var v in consist.vehicles)
                {
                    if (v == null || v.powered) continue;
                    int n = System.Math.Max(1, v.count); mt += n;
                    mp.Add(n + " " + v.name);
                }
                bool anyModel = false;
                foreach (var v in consist.vehicles) if (v != null && !v.powered && !string.IsNullOrEmpty(v.modelCoach)) anyModel = true;
                if (!anyModel || mp.Count == 0) return "";
                return mt + " × coaches (" + string.Join(", ", mp) + ")";
            }
            return total + " × " + (set != null ? set.name : "coaches") + " (" + string.Join(", ", parts) + ")";
        }
    }
}
