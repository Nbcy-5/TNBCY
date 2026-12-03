using Godot;

namespace TNBCY
{
    // v5.85: rusty cast iron for frogs and diamond crossings.
    // Before, the cast crossings had a grey polished top and a shiny material, so they looked like grey plastic blocks.
    // Now every frog and diamond is drawn in dull, patchy rust: dark brown pits, brown iron and orange rust, mixed by noise on the world position.
    //  - RTRustColor / RTTriRust: the rust colour of a point, and a triangle coloured with it (used by MainDiamondCrossings.cs).
    //  - RTRustMaterial: one dull, non-metallic material shared by all of them (no sky reflection, so nothing looks grey or glossy).
    //  - RTRustFrogs: the single frogs at turnouts are built in MainRealTrack.cs; this pass finds their meshes once the track is finished
    //    and recolours them the same way. Everything is inside try/catch: a fault leaves a frog in its old colours.
    public partial class Main
    {
        static StandardMaterial3D rtRustMat;

        static StandardMaterial3D RTRustMaterial()
        {
            if (rtRustMat == null)
                rtRustMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Metallic = 0f, Roughness = .94f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            return rtRustMat;
        }

        // kind 0 = top face (worn, a little browner), 1 = side face (darker), 2 = thin steel bar
        static Color RTRustColor(Vector3 p, int kind)
        {
            float broad = RTNoise(p.X * 1.3f, p.Z * 1.3f, 61, 5101);
            float fine = RTNoise(p.X * 9f + 5.3f, p.Z * 9f + 1.7f, 61, 5102);
            float pit = RTHash(Mathf.FloorToInt(p.X * 55f), Mathf.FloorToInt(p.Z * 55f), 5103);
            Color deep = new Color(.17f, .09f, .055f), mid = new Color(.36f, .19f, .095f), hot = new Color(.56f, .29f, .11f);
            float t = Mathf.Clamp(.10f + .80f * broad + .35f * (fine - .5f), 0f, 1f);
            Color c = t < .5f ? deep.Lerp(mid, t * 2f) : mid.Lerp(hot, (t - .5f) * 2f);
            if (kind == 0) c = c.Lerp(new Color(.40f, .28f, .20f), .22f);
            else if (kind == 1) c = new Color(c.R * .82f, c.G * .82f, c.B * .82f, 1f);
            else c = c.Lerp(new Color(.38f, .26f, .19f), .15f);
            if (pit > .94f) c = c.Lerp(deep, .6f);
            return new Color(c.R, c.G, c.B, 1f);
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
            GD.Print("Rusty iron frogs: " + done);
        }
    }
}
