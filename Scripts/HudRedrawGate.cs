using Godot;

namespace TNBCY
{
    // Performance: the three HUD panels used to be redrawn every frame (many text measurements and draw calls each time).
    // They are now redrawn only when something they show has changed. The drawing code itself is untouched, so they look the same.
    public partial class HudRedrawGate : Node
    {
        public HudBar Bar;
        public TrainInfoPanel Info;
        int barKey, infoKey;

        public override void _Process(double delta)
        {
            if (Bar != null && GodotObject.IsInstanceValid(Bar) && Bar.IsVisibleInTree())
            {
                Bar.SetProcess(false);
                var h = new System.HashCode();
                h.Add(Bar.Size);
                h.Add(Mathf.RoundToInt(Bar.SpeedKmh * 10f)); h.Add(Mathf.RoundToInt(Bar.SpeedKmh));
                h.Add(Bar.SpeedKmh > Bar.LimitKmh + 3f); h.Add(Bar.Clock);
                h.Add(Bar.StopShow); h.Add(Mathf.RoundToInt(Bar.StopDist * 10f)); h.Add(Bar.StopDist < -0.5f);
                h.Add(Bar.HeadingOk); h.Add(Mathf.RoundToInt(Bar.Heading));      // v5.176: compass chip
                int k = h.ToHashCode();
                if (k != barKey) { barKey = k; Bar.QueueRedraw(); }
            }
            if (Info != null && GodotObject.IsInstanceValid(Info) && Info.IsVisibleInTree())
            {
                Info.SetProcess(false);
                var h = new System.HashCode();
                h.Add(Info.Size); h.Add(Info.Minimized); h.Add(Info.TrainName);
                h.Add(Info.FrontTrain); h.Add(Info.FrontNo); h.Add(Info.FrontName); h.Add(Mathf.RoundToInt(Info.FrontDist));
                h.Add(Info.OppositeNo); h.Add(Info.OppositeName); h.Add(Info.OppositeLine); h.Add(Mathf.RoundToInt(Info.OppositeDist));
                h.Add(Info.NextStation); h.Add(Info.NextStationDist);
                h.Add(Info.NextAspect); h.Add(Info.AfterAspect); h.Add(Info.NextLimit); h.Add(Info.AfterLimit);
                h.Add(Mathf.RoundToInt(Info.NextSigDist)); h.Add(Mathf.RoundToInt(Info.NextLimDist));
                h.Add(Mathf.RoundToInt(Info.AfterSigDist)); h.Add(Mathf.RoundToInt(Info.AfterLimDist));
                int k = h.ToHashCode();
                if (k != infoKey) { infoKey = k; Info.QueueRedraw(); }
            }
        }
    }
}
