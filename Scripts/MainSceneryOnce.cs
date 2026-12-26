using Godot;

namespace TNBCY
{
    // v5.132: the scenery is built once.
    // Before, the old trees, shrubs and hedges were built (MainScenery2 / 3), rebuilt with more detail (MainScenery4 / 5 / 6) and then all replaced by the
    // Forest HD pack. The player saw the old trees at the start of a drive and paid for building them.
    // Now, when the Forest HD files are in the app:
    //   - the old tree, shrub and hedge shapes are empty (invisible) placeholders. Their positions are still made, so Forest HD plants in the same places.
    //   - the old detail passes for trees and shrubs are skipped. Grass, stones, rocks, palms and banana plants stay as before.
    //   - the palm is built once, in its final shape, and its leaf picture is painted on a background thread.
    //   - the Forest HD swap starts as soon as its models are loaded.
    // If the Forest HD files are missing, or anything here fails, the old scenery is built exactly as before.
    // Called first thing from NatureInit (MainNature.cs).
    public partial class Main
    {
        bool onceDone; int onceGrassTries, onceForestTries;
        System.Threading.Tasks.Task<byte[]> oncePalmTask;

        static bool OnceHas(FstDef[] defs)
        {
            foreach (var d in defs) if (ResourceLoader.Exists(FstDir + d.F + ".glb")) return true;
            return false;
        }

        // one triangle of zero size: a mesh that draws nothing but can still be told apart from the other variants
        static ArrayMesh OnceEmpty()
        {
            return BuildMesh(st =>
            {
                for (int i = 0; i < 3; i++) { st.SetColor(Colors.White); st.SetNormal(Vector3.Up); st.SetUV(Vector2.Zero); st.AddVertex(Vector3.Zero); }
            });
        }

        void SceneryOnce()
        {
            if (onceDone || scLeafMat != null) return;
            if (!OnceHas(FstTreeDefs) || !OnceHas(FstBushDefs) || !OnceHas(FstTallDefs)) return;

            // everything is made first and only then handed over, so a fault leaves the old path untouched
            var leaf = new StandardMaterial3D
            {
                AlbedoTexture = ScMakeAtlas(), VertexColorUseAsAlbedo = true, Roughness = 1f, Metallic = 0f,
                Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor, AlphaScissorThreshold = .45f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            };
            var rock = new StandardMaterial3D
            {
                AlbedoTexture = Sg4MakeRock(), VertexColorUseAsAlbedo = true, Roughness = .95f, Metallic = 0f, Uv1Triplanar = true, Uv1Scale = new Vector3(.6f, .6f, .6f),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            };
            var tree = new ArrayMesh[ScTreeKinds];
            for (int v = 0; v < ScTreeKinds; v++) tree[v] = v == 3 ? BuildMesh(st => Sg5PalmBuild(st)) : OnceEmpty();     // 3 = palm: it stays
            var bush = new ArrayMesh[ScBushKinds]; for (int v = 0; v < ScBushKinds; v++) bush[v] = OnceEmpty();
            var rocks = new ArrayMesh[3]; for (int v = 0; v < 3; v++) rocks[v] = ScRockMesh(v);
            var grass = ScGrassMesh();

            // old pine trees
            var pines = NatureData.Pines;
            var pineMesh = new ArrayMesh[pines.Length]; var pineMat = new StandardMaterial3D[pines.Length];
            for (int i = 0; i < pines.Length; i++) { pineMesh[i] = OnceEmpty(); pineMat[i] = new StandardMaterial3D(); }

            // old hedges and wild grass tufts of MainBushes.cs (the banana plants stay)
            var hedges = new ArrayMesh[] { OnceEmpty(), OnceEmpty(), OnceEmpty(), OnceEmpty(), BushMakeBanana(35), OnceEmpty() };

            scGrass = grass; scTree = tree; scBush = bush; scRock = rocks; scRockMat = rock;
            natMesh = pineMesh; natMat = pineMat; bshMesh = hedges;
            scLeafMat = leaf;
            onceDone = true;

            // the old detail passes are replaced by the short steps below (grass and stones only)
            sg4Scheduled = true; sg5Scheduled = true; sg6Scheduled = true; sg6Done = true;
            try { oncePalmTask = System.Threading.Tasks.Task.Run(() => OncePalmAtlas()); }
            catch (System.Exception ex) { GD.PrintErr("Palm atlas not started: " + ex.Message); }
            GetTree().CreateTimer(1.0).Timeout += OnceGrass;
            GetTree().CreateTimer(.2).Timeout += OnceForest;
        }

        static byte[] OncePalmAtlas()
        {
            var d = new byte[Sg5S * Sg5S * 4];
            Sg5Tile(d); Sg5Cluster(d); Sg5Band(d); Sg5Bark(d);
            return d;
        }

        // grass, weeds and flowers of MainScenery4.cs. The stones follow in their own step, so the two are not built in one long frame.
        void OnceGrass()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            ulong t = Time.GetTicksUsec();
            try { Sg4Grass(); } catch (System.Exception ex) { GD.PrintErr("Grass v5.104: " + ex.Message); }
            StartTimerAuto.Acc("scenery: grass", t);
            GetTree().CreateTimer(.15).Timeout += OnceStones;
        }

        // the stones of MainScenery4.cs
        void OnceStones()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            ulong t = Time.GetTicksUsec();
            try { Sg4Stones(); } catch (System.Exception ex) { GD.PrintErr("Stones: " + ex.Message); }
            sg4Done = true;
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Anchors: " + ex.Message); }
            StartTimerAuto.Acc("scenery: stones", t);
            GetTree().CreateTimer(.35).Timeout += OnceMeadow;
        }

        // the palm leaf picture and the meadow grass of MainScenery5.cs
        void OnceMeadow()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
            if (oncePalmTask != null && !oncePalmTask.IsCompleted && ++onceGrassTries < 100) { GetTree().CreateTimer(.2).Timeout += OnceMeadow; return; }
            ulong t = Time.GetTicksUsec();
            try
            {
                if (oncePalmTask != null && oncePalmTask.IsCompleted && !oncePalmTask.IsFaulted)
                {
                    var img = Image.CreateFromData(Sg5S, Sg5S, false, Image.Format.Rgba8, oncePalmTask.Result);
                    img.GenerateMipmaps();
                    scLeafMat.AlbedoTexture = ImageTexture.CreateFromImage(img);
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Palm atlas kept: " + ex.Message); }
            try { Sg5Grass(); } catch (System.Exception ex) { GD.PrintErr("Grass v5.109: " + ex.Message); }
            sg5Done = true;
            try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Anchors: " + ex.Message); }
            StartTimerAuto.Acc("scenery: meadow grass", t);
        }

        // starts the Forest HD swap as soon as its models are loaded (MainFeed.cs then runs it)
        void OnceForest()
        {
            if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || fstReady || fstDone) return;
            try
            {
                if (fstLoadIdx >= FstTotalDefs()) { fstReady = true; FstFinishLoad(); return; }
            }
            catch (System.Exception ex) { GD.PrintErr("Forest start: " + ex.Message); return; }
            if (++onceForestTries < 300) GetTree().CreateTimer(.2).Timeout += OnceForest;
        }
    }
}
