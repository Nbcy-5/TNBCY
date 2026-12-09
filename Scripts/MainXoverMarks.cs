using Godot;

namespace TNBCY
{
    // v5.85: the orange marker posts and yellow crossover boards (added in v5.66) are removed everywhere:
    // crossovers, intersections and diamond crossings no longer have any orange or yellow markers.
    // The method stays (it is called from RTV28Init in MainTrackV28.cs) but draws nothing.
    public partial class Main
    {
        void RTXoverMarks()
        {
            GD.Print("Crossover markers: none drawn (removed in v5.85)");
        }
    }
}
