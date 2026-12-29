using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TNBCY
{
    // The bush build of MainBushes.cs, spread over many frames: it used to run in one go and froze the game for most of a second.
    // Same meshes, same random numbers, same distance limits. BushAuto calls BushTickSliced (BushTick / BushBuild in MainBushes.cs
    // are no longer called; change the bush build here).
    public partial class Main
    {
        // the embankment used to be called from inside the bush tick; it has its own step, so that it is timed by itself
        internal void BushEmbStep()
        {
            if (sc == null || sc.Graph == null || !secDone) return;
            try { EmbTickSliced(); } catch (System.Exception ex) { embGiveUp = true; GD.PrintErr("Embankment tick: " + ex.Message); }
        }

        internal void BushTickSliced()
        {
            try
            {
                if (sc == null || sc.Graph == null || !secDone) return;
                if (bshGraph != null && !ReferenceEquals(bshGraph, sc.Graph)) { BushClear(); bshDone = false; bshWait = 0; bshEmbWait = 0; }
                if (bshDone) return;
                if (!embReady && !embGiveUp && ++bshEmbWait < 240) return;         // the lowered ground at km 3.0 to 3.5 comes first
                if (!(bwlBuilt && bwlPlanted) && ++bshWait < 240) return;         // wait for the yard clutter
                bshDone = true; bshGraph = sc.Graph;
                BushBuildSteps(sc.Graph);
            }
            catch (System.Exception ex) { bshDone = true; GD.PrintErr("Bushes: " + ex.Message); }
        }

        // waits for the next frame; false = the drive was left or the route changed, so stop
        async Task<bool> BushFrame(object graph)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            return GodotObject.IsInstanceValid(this) && IsInsideTree() && sc != null && ReferenceEquals(sc.Graph, graph);
        }

        async void BushBuildSteps(object graph)
        {
            try
            {
                if (bshMesh == null)
                {
                    // one mesh per frame; the array is only set once it is complete
                    var meshes = new ArrayMesh[6];
                    for (int i = 0; i < 6; i++)
                    {
                        meshes[i] = i < 4 ? BushMakePiece2(i, 31 + i) : (i == 4 ? BushMakeBanana(35) : BushMakeTuft(36));
                        if (!await BushFrame(graph)) return;
                    }
                    bshMesh = meshes;
                }
                if (bshMat == null)
                    bshMat = new StandardMaterial3D { AlbedoColor = Colors.White, VertexColorUseAsAlbedo = true, Roughness = 1f, Metallic = 0f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };

                var grid = BwlTrackGrid();
                if (!await BushFrame(graph)) return;
                var allPool = new List<TEdge>();
                foreach (var ed in sc.Graph.Edges.Values)
                    if (ed != null && ed.Length > 40f && !(ed.Id != null && ed.Id.StartsWith("r~", System.StringComparison.Ordinal))) allPool.Add(ed);
                var stn = new List<Vector3>(); bool hasPc = false; Vector3 pc = Vector3.Zero;
                foreach (var st in sc.Graph.Stations)
                {
                    if (st == null || st.Edge == null || st.Edge.Virtual) continue;
                    Vector3 q = st.Edge.PosAt(Mathf.Clamp(st.Offset, 0f, st.Edge.Length)); q.Y = 0f; stn.Add(q);
                    if (!hasPc && RTIsSec(st)) { hasPc = true; pc = q; }
                }
                var nearPool = hasPc ? BwlNearEdges(pc, 1500f) : new List<TEdge>();
                var avoid = BushStacks(); var xings = BushCrossings();
                if (!await BushFrame(graph)) return;

                var rng = new RandomNumberGenerator { Seed = 6119 };
                var items = new List<BushItem>(); var placed = new List<Vector3>();
                for (int done = 0; done < 70; done += 10)
                {
                    BushRuns(true, nearPool, 10, hasPc, pc, grid, stn, avoid, xings, rng, items, placed);
                    if (!await BushFrame(graph)) return;
                }
                for (int done = 0; done < 80; done += 10)
                {
                    BushRuns(false, allPool, 10, hasPc, pc, grid, stn, avoid, xings, rng, items, placed);
                    if (!await BushFrame(graph)) return;
                }
                try { BushEmbankment(rng, grid, avoid, xings, items, placed); } catch (System.Exception ex) { GD.PrintErr("Embankment bushes: " + ex.Message); }
                if (!await BushFrame(graph)) return;
                try { BushBananas(allPool, 26, hasPc, pc, grid, stn, avoid, xings, rng, items, placed); } catch (System.Exception ex) { GD.PrintErr("Banana groups: " + ex.Message); }
                if (!await BushFrame(graph)) return;

                var cells = new Dictionary<long, List<BushItem>[]>();
                foreach (var it in items)
                {
                    long ck = ScKey(it.T.Origin.X, it.T.Origin.Z, 450f);
                    List<BushItem>[] cl;
                    if (!cells.TryGetValue(ck, out cl)) { cl = new List<BushItem>[6]; for (int k = 0; k < 6; k++) cl[k] = new List<BushItem>(); cells[ck] = cl; }
                    cl[it.Kind].Add(it);
                }
                foreach (var kv in cells)
                {
                    int before = GetChildCount();
                    for (int k = 0; k < 6; k++)
                    {
                        var l = kv.Value[k]; if (l.Count == 0) continue;
                        var mm = MM(bshMesh[k], bshMat, l.Count, k == 5 ? 220f : 450f, true);
                        for (int i = 0; i < l.Count; i++) { mm.SetInstanceTransform(i, l[i].T); mm.SetInstanceColor(i, l[i].C); }
                    }
                    // marked straight away, so that the embankment does not lower them again in a later frame
                    for (int i = before; i < GetChildCount(); i++)
                    {
                        var ch = GetChild(i); bshNodes.Add(ch);
                        if (ch is MultiMeshInstance3D) embSunk.Add(ch.GetInstanceId());
                    }
                    if (!await BushFrame(graph)) return;
                }
                try { RefreshVisibilityAnchors(); } catch (System.Exception ex) { GD.PrintErr("Bush anchors: " + ex.Message); }
                GD.Print("Bushes: " + items.Count + " pieces (hedges, banana plants, wild grass)");
            }
            catch (System.Exception ex) { GD.PrintErr("Bushes: " + ex.Message); }
        }
    }
}
