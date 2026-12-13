using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.136: signals (and their location boxes; from v5.137 also km posts, speed / gradient posts and station boards) work like the 2 km route tiles: taken out of the scene when the camera is far,
    // put back before they are near. Beyond 900 m the post is not drawn and beyond 600 m the unlit lenses are not drawn;
    // the lit lamp stays visible until the signal itself is taken out. The signals keep working: aspects are held in their materials.
    public partial class Main
    {
        const float SgIn = 2600f, SgOut = 2900f, SgPostEnd = 900f, SgPlateEnd = 500f, SgLensFar = 600f;

        class SgUnit
        {
            public Node3D Root; public Vector3 Pos; public bool On = true;
            public readonly List<MeshInstance3D> Lenses = new List<MeshInstance3D>();
            public readonly Dictionary<GeometryInstance3D, Node3D> Anch = new Dictionary<GeometryInstance3D, Node3D>();   // label anchors while out of the scene
        }
        readonly List<SgUnit> sgUnits = new List<SgUnit>();
        bool sgReady; ulong sgLast;

        public void SgTick()
        {
            if (sc == null || cam == null || sigMats.Count == 0) return;
            if (!sgReady) { sgReady = true; SgCollect(); TreeExiting += SgFreeDetached; }
            ulong now = Time.GetTicksMsec(); if (now - sgLast < 250) return; sgLast = now;
            Vector3 c = cam.GlobalPosition;
            foreach (var u in sgUnits)
            {
                if (!GodotObject.IsInstanceValid(u.Root)) continue;
                float d = new Vector2(u.Pos.X - c.X, u.Pos.Z - c.Z).Length();
                bool want = u.On ? d < SgOut : d < SgIn;
                if (want != u.On) SgSet(u, want);
                if (!u.On) continue;
                foreach (var l in u.Lenses)
                {
                    var m = l.MaterialOverride as StandardMaterial3D;
                    bool lit = m != null && (m.EmissionEnabled || System.Math.Max(m.AlbedoColor.R, System.Math.Max(m.AlbedoColor.G, m.AlbedoColor.B)) > .45f);
                    bool show = lit || d < SgLensFar;
                    if (l.Visible != show) l.Visible = show;
                }
            }
        }

        void SgCollect()
        {
            foreach (var ch in GetChildren())
            {
                var root = ch as Node3D;
                if (root == null || root.GetClass() != "Node3D" || root.GetChildCount() == 0) continue;
                SgUnit u = null;
                foreach (var part in root.GetChildren())
                {
                    var mi = part as MeshInstance3D; if (mi == null || mi.Mesh == null) continue;
                    bool post = mi.Mesh == fxSigMesh, box = mi.Mesh == fxLocMesh || mi.Mesh == fxLocHazMesh
                        || mi.Mesh == fxKmMesh || mi.Mesh == fxSignMesh || mi.Mesh == fxGradMesh || mi.Mesh == fxStationMesh;   // v5.137: posts and boards too
                    if (post || box) { u = new SgUnit { Root = root, Pos = root.GlobalPosition }; if (post) mi.VisibilityRangeEnd = SgPostEnd; break; }
                }
                if (u == null) continue;
                foreach (var part in root.GetChildren())
                {
                    var mi = part as MeshInstance3D; if (mi == null || mi.Mesh == null) continue;
                    if (mi.Mesh == fxLensMesh) u.Lenses.Add(mi);
                    else if (mi.Mesh == fxMarkPlate) mi.VisibilityRangeEnd = SgPlateEnd;
                }
                sgUnits.Add(u);
            }
        }

        void SgSet(SgUnit u, bool on)
        {
            u.On = on;
            if (on)
            {
                if (u.Root.GetParent() == null) AddChild(u.Root);
                foreach (var a in u.Anch) visibilityAnchors[a.Key] = a.Value;
                u.Anch.Clear();
                return;
            }
            foreach (var part in u.Root.GetChildren())
            {
                var g = part as GeometryInstance3D; Node3D a;
                if (g != null && visibilityAnchors.TryGetValue(g, out a)) { u.Anch[g] = a; visibilityAnchors.Remove(g); }
            }
            if (u.Root.GetParent() == this) RemoveChild(u.Root);
        }

        void SgFreeDetached()
        {
            foreach (var u in sgUnits)
                if (GodotObject.IsInstanceValid(u.Root) && u.Root.GetParent() == null) u.Root.QueueFree();
        }
    }
}
