using Godot;

namespace TNBCY
{
    // v5.66: crossovers are easy to see. Every crossover between two tracks (the nine yard crossovers between tracks A-D and the
    // crossovers joining the Down and Up mains) gets orange marker posts along its length and a yellow crossover board on a pole at each end.
    // Only already existing, drawn crossover edges are marked; hidden links and hidden twins are never touched.
    public partial class Main
    {
        void RTXoverMarks()
        {
            if (sc == null || sc.Graph == null) return;
            int count = 0;
            try
            {
                var post = Mat(new Color(.95f, .50f, .06f));
                var pole = Mat(new Color(.20f, .21f, .23f));
                var board = Mat(new Color(.98f, .86f, .10f));
                foreach (var e in sc.Graph.Edges.Values)
                {
                    if (!e.Crossover || e.Length < 10f || e.Id.StartsWith("sc_xover_") || e.Id.StartsWith("xo_SC_")) continue;
                    count++;
                    for (float s = 8f; s < e.Length - 4f; s += 14f)
                    {
                        Vector3 d = e.DirAt(s);
                        Vector3 p = e.PosAt(s) + Right(d) * 2.1f;
                        Box(this, p + Vector3.Up * .5f, Basis.LookingAt(d, Vector3.Up), new Vector3(.22f, 1.0f, .22f), post);
                    }
                    for (int k = 0; k < 2; k++)
                    {
                        float t = k == 0 ? 2f : e.Length - 2f;
                        Vector3 d = e.DirAt(t);
                        Vector3 p = e.PosAt(t) + Right(d) * 2.4f;
                        Box(this, p + Vector3.Up * 1.3f, Basis.LookingAt(d, Vector3.Up), new Vector3(.16f, 2.6f, .16f), pole);
                        Box(this, p + Vector3.Up * 2.5f, Basis.LookingAt(d, Vector3.Up), new Vector3(1.4f, .6f, .08f), board);
                    }
                }
            }
            catch (System.Exception ex) { GD.PrintErr("Crossover markers not added: " + ex.Message); }
            GD.Print("Crossover markers on " + count + " crossovers");
        }
    }
}
