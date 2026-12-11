using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Driver screen panels (route map top left, train information top right): building them and feeding them from the live game.
    //
    // NOTE FOR THE FUTURE: many more stations will come. The route map reads the route's "stations" and "stationKm"
    // from Data/routes.json, so add new stations there; no code change is needed here.
    public partial class Main : Node3D
    {
        RouteMapPanel hudRouteMap; TrainInfoPanel hudTrainInfo;
        string hudAiNo = "", hudAiName = "";     // number and name of the opposing (AI) service

        void HudBuildPanels(Control root)
        {
            hudRouteMap = new RouteMapPanel { Visible = false }; hudRouteMap.SetAnchorsPreset(Control.LayoutPreset.FullRect); root.AddChild(hudRouteMap);
            hudTrainInfo = new TrainInfoPanel { Visible = false }; hudTrainInfo.SetAnchorsPreset(Control.LayoutPreset.FullRect); root.AddChild(hudTrainInfo);
            AddChild(new HudRedrawGate { Bar = hudBar, Info = hudTrainInfo });      // performance: redraw only on change
            touch.ExtraBlocks = p => (hudRouteMap != null && hudRouteMap.Visible && hudRouteMap.Hit(p))      // a tap on a panel is not a camera drag
                || (hudTrainInfo != null && hudTrainInfo.Visible && hudTrainInfo.Hit(p));
        }

        // first word of a station name, lower case: "Secunderabad Jn" and "Secunderabad" match
        static string HudMapKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Trim().ToLowerInvariant();
            int i = s.IndexOf(' ');
            return i > 0 ? s.Substring(0, i) : s;
        }

        // called when a run starts: the map lists the route's stations in the order this train meets them
        void HudSetupRoute(RouteInfo route)
        {
            var names = new List<string>(); var kms = new List<float>(); float total = 0f;
            if (route != null && route.stations != null && route.stations.Count >= 2)
            {
                int n = route.stations.Count;
                bool haveKm = route.stationKm != null && route.stationKm.Count == n;
                float span = haveKm ? route.stationKm[n - 1] - route.stationKm[0] : (route.km > 0f ? route.km : n - 1);
                if (span <= 0f) span = n - 1;
                bool reverse = false;
                var origin = sc.Graph.Stations.Find(x => !x.Stop && x.Edge == sc.Train.FrontSeg.Edge);   // the platform this train starts at
                if (origin != null)
                {
                    string o = HudMapKey(origin.Name);
                    reverse = o == HudMapKey(route.stations[n - 1]) && o != HudMapKey(route.stations[0]);
                }
                total = span;
                for (int i = 0; i < n; i++)
                {
                    int src = reverse ? n - 1 - i : i;
                    float k = haveKm ? route.stationKm[src] - route.stationKm[0] : span * src / (n - 1);
                    names.Add(route.stations[src]);
                    kms.Add(reverse ? span - k : k);
                }
            }
            hudRouteMap.Names = names; hudRouteMap.Km = kms; hudRouteMap.TotalKm = total; hudRouteMap.Open = true;
            hudTrainInfo.TrainName = curConsistName ?? "";
        }

        // v5.33: metres from the front of the train to a signal, along the way the switches are set now (same walk as TrackGraph.NextSignal). -1 = not found.
        float HudDistTo(TSignal target)
        {
            if (target == null || sc == null) return -1f;
            var T = sc.Train; var e = T.FrontSeg.Edge; float acc = -T.FrontOffset;
            for (int hop = 0; hop < 24 && e != null; hop++)
            {
                if (e == target.Edge) return Mathf.Max(0f, acc + target.Offset);
                acc += e.Length;
                e = e.To.Outs.Count > 0 ? e.To.Outs[e.To.Sel] : null;
            }
            return -1f;
        }

        void HudUpdatePanels(float spd, float lim, string nsName, float nsDist, float km)
        {
            foreach (var tag in swTags.Values) if (tag.Visible) tag.Visible = false;      // the yellow switch names over the track are hidden
            if (hudRouteMap == null || hudTrainInfo == null || sc == null) return;
            var T = sc.Train;
            hudRouteMap.ProgressKm = km; hudRouteMap.SpeedKmh = spd; hudRouteMap.LimitKmh = lim;

            var s1 = sc.Graph.NextSignal(T.FrontSeg.Edge, T.FrontOffset);
            var s2 = s1 != null ? sc.Graph.NextSignal(s1.Edge, s1.Offset) : null;
            hudTrainInfo.NextAspect = s1 != null ? s1.Aspect : -1;
            hudTrainInfo.NextLimit = s1 != null ? Mathf.RoundToInt(sc.LimitKmh(s1.Edge)) : Mathf.RoundToInt(lim);
            hudTrainInfo.AfterAspect = s2 != null ? s2.Aspect : -1;
            hudTrainInfo.AfterLimit = s2 != null ? Mathf.RoundToInt(sc.LimitKmh(s2.Edge)) : 0;

            // distances in metres, counting down as the train moves; the limit shown is the one at that signal, so it shares the signal's distance
            hudTrainInfo.NextSigDist = HudDistTo(s1);
            hudTrainInfo.NextLimDist = s1 != null ? hudTrainInfo.NextSigDist : -1f;
            hudTrainInfo.AfterSigDist = HudDistTo(s2);
            hudTrainInfo.AfterLimDist = s2 != null ? hudTrainInfo.AfterSigDist : -1f;

            hudTrainInfo.FrontTrain = "Clear";     // only one other train exists and it comes from the front, on the other line
            // v5.117: the "Opposite Train" row is filled only by DriveOppositeInfo (MainDrive.cs); writing it here every frame made the name flicker against "None"

            hudTrainInfo.NextStation = nsDist < 0f ? "" : nsName;
            hudTrainInfo.NextStationDist = nsDist < 0f ? "" : Mathf.RoundToInt(nsDist) + " m";     // metres, like the signals
        }
    }
}
