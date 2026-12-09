using Godot;

namespace TNBCY
{
    // v5.85: rusty cast iron for frogs and diamond crossings.
    // v5.88: tried the rail material (matRail) on them. Its rust texture turns a wide flat crossing top orange-brown, while the thin rails only look grey.
    // v5.89: frogs and diamond crossings are now drawn exactly like the rails look from the driver's seat: the same matte steel grey as the distant rail
    //        strips (rtFarRail in MainRealTrack.cs, colour .40 .39 .36), no rust texture, no shine. So a crossing has the same colour at every distance.
    //  - RTRustColor / RTTriRust: the colour of a point and a triangle coloured with it (used by MainDiamondCrossings.cs). Only a very small variation.
    //  - RTRustMaterial: one matte vertex-coloured material (rtCrossMat) shared by all of them.
    //  - RTRustFrogs: the single frogs at turnouts are built in MainRealTrack.cs; this pass finds their meshes once the track is finished
    //    and recolours them the same way. Everything is inside try/catch: a fault leaves a frog in its old colours.
    public partial class Main
    {
        static StandardMaterial3D rtRustMat;      // set to matRail in RTV28Init (MainTrackV28.cs); only used here to skip the rail meshes
        static StandardMaterial3D rtCrossMat;

        static StandardMaterial3D RTRustMaterial()
        {
            if (rtCrossMat == null)
                rtCrossMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Metallic = 0f, Roughness = 1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            return rtCrossMat;
        }

        // kind 0 = top face, 1 = side face (a little darker), 2 = thin steel bar
        static Color RTRustColor(Vector3 p, int kind)
        {
            Color c = kind == 0 ? new Color(.40f, .39f, .36f) : (kind == 1 ? new Color(.29f, .27f, .24f) : new Color(.38f, .37f, .34f));
            float fine = RTNoise(p.X * 9f + 5.3f, p.Z * 9f + 1.7f, 61, 5102);
            float k = .97f + .06f * fine;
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
                if (m == null || am == null || m == rtRustMat || m == rtCrossMat) continue;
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
                catch (System.Exception ex) { GD.PrintErr("Rail-coloured frog not applied: " + ex.Message); }
            }
            GD.Print("Rail-coloured iron frogs: " + done);
        }
    }
}
