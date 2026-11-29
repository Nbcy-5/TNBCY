using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Cab view shows the real cab interior that is built into the WAP-7 loco models (photo panels, handles, gauges).
    // v5.46: the eye is raised well above the dash (the dash top used to be level with the eye, so only sky showed through the windows),
    // which brings the window openings down over the track and scenery. The model's glass, slatted and transparent window surfaces are cleared.
    // Locos without an interior (WAP-4, EOG-1, box-built locos) keep the built-in cab, lowered a little for the same reason.
    //
    // To tune the view: CabModelEyeUp bigger = windows lower on the screen and more track visible (too big and the roof shows);
    // CabModelPitch more negative = look further down.
    public partial class Main
    {
        const float CabModelEyeUp = .38f;       // metres the eye is raised inside the model cab
        const float CabModelPitch = -.04f;      // radians; negative looks down
        const float CabBuiltinDrop = .10f;      // metres the built-in cab (dash and frame) is lowered, so more track shows above the dash

        readonly List<KeyValuePair<MeshInstance3D, int>> cabGlass = new List<KeyValuePair<MeshInstance3D, int>>();
        Node3D cabGlassOwner; bool cabGlassOn;

        static bool CabNameExcluded(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            s = s.ToLowerInvariant();
            return s.Contains("fan") || s.Contains("wheel");
        }

        // material names that mean glass, a window blind or a slatted screen
        static bool CabIsGlassName(string s)
        {
            if (string.IsNullOrEmpty(s) || CabNameExcluded(s)) return false;
            s = s.ToLowerInvariant();
            return s.Contains("glass") || s.Contains("windscreen") || s.Contains("windshield") || s.Contains("window")
                || s.Contains("louver") || s.Contains("louvre") || s.Contains("grill") || s.Contains("visor");
        }

        // mesh node names (only used for meshes with a single surface); window frames are not hidden
        static bool CabIsGlassNode(string s)
        {
            if (string.IsNullOrEmpty(s) || CabNameExcluded(s)) return false;
            s = s.ToLowerInvariant();
            return s.Contains("glass") || s.Contains("windscreen") || s.Contains("windshield")
                || s.Contains("louver") || s.Contains("louvre") || s.Contains("grill") || s.Contains("visor");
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
                string nodeName = mi.Name.ToString();
                for (int s = 0; s < cnt; s++)
                {
                    var mat = mi.Mesh.SurfaceGetMaterial(s);
                    string nm = mat != null ? (mat.ResourceName ?? "") : "";
                    bool clear = CabIsGlassName(nm);
                    if (!clear && cnt == 1 && CabIsGlassNode(nodeName)) clear = true;
                    if (!clear)
                    {
                        var bm = mat as BaseMaterial3D;       // see-through materials (glass, slatted screens made with an alpha texture)
                        if (bm != null && bm.Transparency != BaseMaterial3D.TransparencyEnum.Disabled && !CabNameExcluded(nm)) clear = true;
                    }
                    if (clear) cabGlass.Add(new KeyValuePair<MeshInstance3D, int>(mi, s));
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
