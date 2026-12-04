using Godot;

namespace TNBCY
{
    // v5.85: rusty cast iron for frogs and diamond crossings.
    // v5.88: the frogs and diamond crossings now look exactly like the rails. They were a separate dark brown / orange rust that did not match the track.
    //  - They use the SAME material as the rails (matRail: same shine, same world-space rust texture), so the rust patches run on from the rail onto the crossing.
    //  - RTRustColor gives the SAME vertex colours as RailExtrude (MainWorld.cs): worn grey steel tread on top, rail-brown on the sides.
    //  - RTTriRust: a triangle coloured with it (used by MainDiamondCrossings.cs).
    //  - RTRustMaterial: returns matRail (set in RTV28Init, MainTrackV28.cs). Only if that was not set it falls back to a dull plain iron material.
    //  - RTRustFrogs: the single frogs at turnouts are built in MainRealTrack.cs; this pass finds their meshes once the track is finished
    //    and recolours them the same way. Everything is inside try/catch: a fault leaves a frog in its old colours.
    public partial class Main
    {
        static StandardMaterial3D rtRustMat;      // v5.88: this is matRail once the track materials are made (RTV28Init), so crossings and rails share one material

        static StandardMaterial3D RTRustMaterial()
        {
            if (rtRustMat == null)
                rtRustMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Metallic = .2f, Roughness = .62f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            return rtRustMat;
        }

        // kind 0 = top face (worn steel tread), 1 = side face (rail-brown), 2 = thin steel bar (the gauge face of a rail head)
        // v5.88: the base colours are the rail colours from RailExtrude; only a very small patchy variation is added.
        static Color RTRustColor(Vector3 p, int kind)
        {
            Color c = kind == 0 ? new Color(.36f, .34f, .33f) : (kind == 1 ? new Color(.30f, .21f, .16f) : new Color(.34f, .31f, .29f));
            float fine = RTNoise(p.X * 9f + 5.3f, p.Z * 9f + 1.7f, 61, 5102);
            float k = .95f + .10f * fine;
            float pit = RTHash(Mathf.FloorToInt(p.X * 55f), Mathf.FloorToInt(p.Z * 55f), 5103);
            if (pit > .97f) k *= .86f;
            return new Color(c.R * k, c.G * k, c.B * k, 1f);
        }

        static void RTTriRust(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 nn, int kind)
        {
            st.SetColor(RTRustColor(a, kind)); st.SetNormal(nn); st.AddVertex(a);
            st.SetColor(RTRustColor(b, kind)); st.SetNormal(nn); st.AddVertex(b);
            st.SetColor(RTRustColor(c, kind)); st.SetNormal(nn); st.AddVertex(c);
        }

        // Recolours the single frogs (RTAddFrog in MainRealTrack.cs). Their mesh is the only vertex-coloured mesh with metallic 0.2 and roughness 0.55.
        void RTRustFrogs()
        {
            int done = 0;
            foreach (var ch in GetChildren())
            {
                var mi = ch as MeshInstance3D;
                if (mi == null) continue;
                var m = mi.MaterialOverride as StandardMaterial3D;
                var am = mi.Mesh as ArrayMesh;
                if (m == null || am == null || m == rtRustMat) continue;
                if (!m.VertexColorUseAsAlbedo || Mathf.Abs(m.Metallic - .2f) > .001f || Mathf.Abs(m.Roughness - .55f) > .001f) continue;
                if (am.GetSurfaceCount() != 1) continue;
                try
                {
                    var arrays = am.SurfaceGetArrays(0);
                    var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    var norms = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                    if (verts.Length == 0 || norms.Length != verts.Length) continue;
                    var cols = new Color[verts.Length];
                    for (int i = 0; i < verts.Length; i++) cols[i] = RTRustColor(verts[i], norms[i].Y > .9f ? 0 : 1);
                    arrays[(int)Mesh.ArrayType.Color] = Variant.From(cols);
                    var nm = new ArrayMesh();
                    nm.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                    mi.Mesh = nm; mi.MaterialOverride = RTRustMaterial(); done++;
                }
                catch (System.Exception ex) { GD.PrintErr("Rusty frog not applied: " + ex.Message); }
            }
            GD.Print("Rail-coloured iron frogs: " + done);
        }
    }
}
