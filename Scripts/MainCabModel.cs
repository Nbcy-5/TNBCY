using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.45: Cab view shows the real cab interior that is built into the WAP-7 loco models (photo panels, handles, gauges).
    // The windscreen glass of the model is cleared so the outside scenery shows, and the eye sits a little higher and looks a little
    // down, so more of the track in front of the loco is seen. Locos without an interior (WAP-4, EOG-1, box-built locos) keep the
    // built-in cab, which is lowered a little for the same reason.
    public partial class Main
    {
        const float CabModelEyeUp = .10f;       // metres the eye is raised inside the model cab
        const float CabModelPitch = -.07f;      // radians; negative looks down
        const float CabBuiltinDrop = .10f;      // metres the built-in cab (dash and frame) is lowered, so more track shows above the dash

        readonly List<KeyValuePair<MeshInstance3D, int>> cabGlass = new List<KeyValuePair<MeshInstance3D, int>>();
        Node3D cabGlassOwner; bool cabGlassOn;

        static bool CabIsGlassName(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            s = s.ToLowerInvariant();
            return s.Contains("glass") || s.Contains("windscreen") || s.Contains("windshield") || s.Contains("window");
        }

        // True when the player's loco is a WAP-7 model that carries its own cab interior.
        bool CabModelActive()
        {
            if (sc == null || playerVis == null || playerVis.Cars.Count == 0 || sc.Train.Cars.Count == 0) return false;
            var node = playerVis.Cars[0];
            if (node == null || node is MeshInstance3D) return false;      // box-built loco: no interior
            var spec = sc.Train.Cars[0].Spec;
            return spec != null && !string.IsNullOrEmpty(spec.model) && spec.model.StartsWith("wap7");
        }

        void CabCollectGlass(Node n)
        {
            if (n is MeshInstance3D mi && mi.Mesh != null)
            {
                int cnt = mi.Mesh.GetSurfaceCount();
                for (int s = 0; s < cnt; s++)
                {
                    var mat = mi.Mesh.SurfaceGetMaterial(s);
                    string nm = mat != null ? mat.ResourceName : "";
                    if (CabIsGlassName(nm)) cabGlass.Add(new KeyValuePair<MeshInstance3D, int>(mi, s));
                }
            }
            foreach (Node ch in n.GetChildren()) CabCollectGlass(ch);
        }

        // Clears (on = true) or restores (on = false) the glass surfaces of the player's loco model. Only does work when the state changes.
        void CabModelApply(bool on)
        {
            if (playerVis == null || playerVis.Cars.Count == 0) return;
            var node = playerVis.Cars[0];
            if (node == null) return;
            if (node != cabGlassOwner) { cabGlass.Clear(); cabGlassOn = false; cabGlassOwner = node; CabCollectGlass(node); }
            if (on == cabGlassOn) return;
            cabGlassOn = on;
            foreach (var kv in cabGlass)
                if (IsInstanceValid(kv.Key)) kv.Key.SetSurfaceOverrideMaterial(kv.Value, on ? HideMat() : null);
        }
    }
}
