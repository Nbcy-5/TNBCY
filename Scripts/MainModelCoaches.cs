using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.103: coach models that come as .glb files (Assets/Coaches), listed in Data/model_coaches.json.
    // v5.118: a vehicle of a consist can name one of them with "modelCoach" (see VehicleSpec) and the train is then drawn with that 3D model.
    // They are also shown in the Trains section so they can be looked at.
    [System.Serializable]
    public class ModelCoachSpec
    {
        public string id = "";
        public string name = "";
        public string model = "";                  // file name (without .glb) in Assets/Coaches
        public string kind = "coach";              // free text: coach, guard van ...
        public float lengthM = 23.5f;              // length of the coach after scaling (for the camera distance)
        public float modelScale = 1f;              // uniform scale applied to the model
        public float modelRotYDeg;                 // turn about the up axis in degrees (90 = a model whose length is along X)
        public List<float> modelOffset = new List<float>();   // [x, y, z] in metres, applied after the turn and the scale
    }

    public class ModelCoachList { public List<ModelCoachSpec> coaches = new List<ModelCoachSpec>(); }

    public partial class Main
    {
        readonly List<ModelCoachSpec> modelCoachList = new List<ModelCoachSpec>();
        readonly Dictionary<string, ModelCoachSpec> modelCoachCat = new Dictionary<string, ModelCoachSpec>();

        void LoadModelCoaches()
        {
            if (modelCoachList.Count > 0) return;
            try
            {
                var lst = LoadJson<ModelCoachList>("res://Data/model_coaches.json");
                if (lst != null && lst.coaches != null)
                    foreach (var c in lst.coaches)
                        if (c != null && !string.IsNullOrEmpty(c.id) && !string.IsNullOrEmpty(c.model) && !modelCoachCat.ContainsKey(c.id)) { modelCoachList.Add(c); modelCoachCat[c.id] = c; }
            }
            catch (System.Exception ex) { GD.PrintErr("model_coaches.json: " + ex.Message); }
        }

        // Trains section: the coach models whose file really is in the project (or in the downloaded HD models pack).
        internal List<ModelCoachSpec> PreviewModelCoaches()
        {
            LoadModelCoaches();
            var list = new List<ModelCoachSpec>();
            foreach (var c in modelCoachList)
                if (ResourceLoader.Exists("res://Assets/Coaches/" + c.model + ".glb")) list.Add(c);
            return list;
        }

        // Trains section: every loco of the catalogue, also those kept out of the random pick (randomPool false).
        // v5.106: an engine whose model file is not installed yet (the HD models are an in-game download) is left out of the list.
        internal List<LocoSpec> PreviewLocosAll()
        {
            LoadLocoCatalog();
            var list = new List<LocoSpec>();
            foreach (var l in locoCat.Values)
            {
                if (!ResourceLoader.Exists("res://Assets/Locos/" + l.model + ".glb")) continue;
                list.Add(l);
            }
            return list;
        }

        // v5.118: one coach of a train drawn with its 3D model (same model, turn and offset as in the Trains section).
        // Returns null when the id is unknown or the model file is not installed yet (HD models pack), so the train falls back to the built-in coach and always runs.
        internal Node3D BuildModelCoachCar(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            LoadModelCoaches();
            ModelCoachSpec s; if (!modelCoachCat.TryGetValue(id, out s)) return null;
            if (!ResourceLoader.Exists("res://Assets/Coaches/" + s.model + ".glb")) return null;
            return PreviewModelCoachNode(id);
        }

        internal Node3D PreviewModelCoachNode(string id)
        {
            LoadModelCoaches();
            ModelCoachSpec s; if (string.IsNullOrEmpty(id) || !modelCoachCat.TryGetValue(id, out s)) return null;
            PackedScene ps = null;
            try { ps = GD.Load<PackedScene>("res://Assets/Coaches/" + s.model + ".glb"); }
            catch (System.Exception ex) { GD.PrintErr("coach model: " + ex.Message); }
            if (ps == null) return null;
            var inst = ps.Instantiate() as Node3D; if (inst == null) return null;
            var holder = new Node3D();
            var lift = new Node3D { Position = new Vector3(0f, RailTop, 0f) };
            holder.AddChild(lift); lift.AddChild(inst);
            try
            {
                float k = s.modelScale > .00001f ? s.modelScale : 1f;
                inst.Basis = new Basis(Vector3.Up, Mathf.DegToRad(s.modelRotYDeg)).Scaled(new Vector3(k, k, k));
                if (s.modelOffset != null && s.modelOffset.Count >= 3) inst.Position = new Vector3(s.modelOffset[0], s.modelOffset[1], s.modelOffset[2]);
            }
            catch (System.Exception ex) { GD.PrintErr("coach model transform: " + ex.Message); }
            try { FitCoachWheels(holder, inst, s); }       // v5.124: turning wheels on the rails
            catch (System.Exception ex) { GD.PrintErr("coach wheels: " + ex.Message); }
            try { BatchCoach(lift, id); }                  // fewer draw calls (MainBatchCoaches.cs)
            catch (System.Exception ex) { GD.PrintErr("coach batch: " + ex.Message); }
            return holder;
        }
    }
}
