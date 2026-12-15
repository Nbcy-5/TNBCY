using Godot;

namespace TNBCY
{
    // v5.145 build fix. The embankment (MainEmbank.cs) is now a list of stretches (embParts), and the old single-stretch fields were removed.
    // MainBushes.cs (BushEmbankment) still reads them, which stopped the build ("embN / embSa / embSb / embS0 / embPos / embDir / embRgt / embLo / embHi does not exist").
    // These read-only properties give the FIRST stretch (km 2.6 to 5.0), so the hedge belt there compiles and behaves exactly as before.
    // TODO: make BushEmbankment loop over embParts so the second stretch (Charlapalli to Ghatkesar) gets hedges, grass and banana groups too.
    public partial class Main
    {
        EmbPart EmbFirst { get { return embParts.Count > 0 ? embParts[0] : null; } }
        int embN { get { var p = EmbFirst; return p == null ? 0 : p.n; } }
        float embSa { get { var p = EmbFirst; return p == null ? 0f : p.sa; } }
        float embSb { get { var p = EmbFirst; return p == null ? 0f : p.sb; } }
        float embS0 { get { var p = EmbFirst; return p == null ? 0f : p.s0; } }
        Vector3[] embPos { get { var p = EmbFirst; return p == null ? null : p.pos; } }
        Vector3[] embDir { get { var p = EmbFirst; return p == null ? null : p.dir; } }
        Vector3[] embRgt { get { var p = EmbFirst; return p == null ? null : p.rgt; } }
        float[] embLo { get { var p = EmbFirst; return p == null ? null : p.lo; } }
        float[] embHi { get { var p = EmbFirst; return p == null ? null : p.hi; } }
    }
}
