using Godot;

namespace TNBCY
{
    // v5.98: safety net for loco models that have NO textures (WAP-4 LGD: every material in the .glb is plain white).
    // The HD finish (MainLocoHD.cs) paints them, but it is skipped on the Fast graphics level and leaves a surface white if it
    // cannot read it. Any surface that is still plain white after the HD pass gets a simple painted colour here, by the part it is
    // (windows, black iron under the floor, body shell, roof equipment, grey steel). Colours come from Data/loco_paint.json.
    // Textured models (WAP-7) and surfaces that already have their own material are never touched. Runs inside try/catch.
    public partial class Main
    {
        void LocoPaintFallback(Node root, LocoSpec ls)
        {
            if (root == null || ls == null) return;
            LoadLocoPaints();
            LocoPaint paint;
            if (!locoPaints.TryGetValue(ls.id, out paint)) paint = new LocoPaint();
            FbWalk(root, paint);
            root.AddChild(new LocoWheelFitter { Owner3D = this, Spec = ls });     // v5.124
        }

        static bool FbPlain(BaseMaterial3D m)
        {
            if (m == null || m.AlbedoTexture != null) return false;
            if (m.Transparency != BaseMaterial3D.TransparencyEnum.Disabled || m.EmissionEnabled) return false;
            Color c = m.AlbedoColor;
            return c.R > .8f && c.G > .8f && c.B > .8f;
        }

        static StandardMaterial3D FbMat(Color c, float rough, float metal)
        {
            return new StandardMaterial3D { AlbedoColor = c, Roughness = rough, Metallic = metal, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        }

        void FbWalk(Node n, LocoPaint paint)
        {
            if (n is MeshInstance3D mi && mi.Mesh != null)
            {
                int cnt = mi.Mesh.GetSurfaceCount();
                for (int s = 0; s < cnt; s++)
                {
                    try
                    {
                        if (mi.GetSurfaceOverrideMaterial(s) != null) continue;
                        var src = mi.Mesh.SurfaceGetMaterial(s) as BaseMaterial3D;
                        if (!FbPlain(src)) continue;
                        string nm = (src.ResourceName ?? "").ToLowerInvariant();
                        if (nm.Contains("wheel") || nm.Contains("interior") || nm.Contains("glass") || nm.Contains("window") || nm.Contains("windshield") || nm.Contains("visor")
                            || nm.Contains("lamp") || nm.Contains("light") || nm.Contains("beam") || nm.Contains("louver") || nm.Contains("louvre") || nm.Contains("grill")) continue;
                        Aabb box; int tris;
                        if (!HdSurfaceBounds(mi.Mesh, s, out box, out tris)) continue;
                        float h = box.Size.Y, len = box.Size.Z, wid = box.Size.X, y0 = box.Position.Y, y1 = y0 + h;
                        StandardMaterial3D m;
                        if (tris <= 70 && wid > 1.4f && h > .3f) m = FbMat(new Color(.015f, .03f, .04f), .05f, 0f);                         // windows
                        else if (y1 <= 1.35f) m = FbMat(new Color(.05f, .05f, .055f), .75f, .35f);                                          // bogies, frames, equipment under the floor
                        else if (len > 12f && h > 2f) m = FbMat(HexCol(paint.body, new Color(.18f, .49f, .23f)), .40f, 0f);                // body shell
                        else if (y0 >= 2.5f) m = FbMat(HexCol(paint.roof, new Color(.9f, .9f, .88f)), .60f, .10f);                          // roof equipment
                        else if (len > 6f && h > 1.2f) m = FbMat(HexCol(paint.body, new Color(.18f, .49f, .23f)), .40f, 0f);               // other body panels
                        else m = FbMat(new Color(.2f, .2f, .21f), .50f, .60f);                                                              // dull grey steel
                        mi.SetSurfaceOverrideMaterial(s, m);
                    }
                    catch (System.Exception ex) { GD.PrintErr("loco paint fallback: " + ex.Message); }
                }
            }
            foreach (Node ch in n.GetChildren()) FbWalk(ch, paint);
        }
    }
}
