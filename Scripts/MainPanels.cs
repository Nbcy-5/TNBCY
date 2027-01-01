using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // Driver screen panels (route map top left, train information top right): building them and feeding them from the live game.
    //
    // v5.201: distances belong to the train's own trip (where it starts to where it is going), measured along the track,
    // not to the length of the whole route. The two ends come from the train's "routeSection" in Data/trains.json
    // ("Moula Ali → Secunderabad Jn"). Stations in between come from the route's "stations" and "stationKm" in Data/routes.json.
    public partial class Main : Node3D
    {
        RouteMapPanel hudRouteMap; TrainInfoPanel hudTrainInfo;
        string hudAiNo = "", hudAiName = "";     // number and name of the opposing (AI) service

        float hudStartOdo, hudDestOdo; ulong hudTripNext; string hudDestKey = "";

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

        // Walks the track ahead the way the switches are set. Returns the odometer value at the end of the track, and fills
        // "marks" with the odometer value of each station ahead (a stop mark wins over a platform without a stop).
        float HudScanAhead(Dictionary<string, float> marks)
        {
            var T = sc.Train; var e = T.FrontSeg.Edge; float acc = T.Odo - T.FrontOffset;
            var seen = new HashSet<TEdge>(); var stops = new HashSet<string>();
            while (e != null && seen.Add(e))
            {
                foreach (var stn in sc.Graph.Stations)
                {
                    if (stn.Edge != e) continue;
                    float at = acc + stn.Offset;
                    if (at < T.Odo - 40f) continue;
                    string key = HudMapKey(stn.Name);
                    bool have = marks.TryGetValue(key, out float old);
                    if (stn.Stop) { if (!stops.Contains(key) || at < old) { marks[key] = at; stops.Add(key); } }
                    else if (!have) marks[key] = at;
                }
                acc += e.Length;
                e = e.To.Outs.Count > 0 ? e.To.Outs[e.To.Sel] : null;
            }
            return acc;
        }

        // called when a run starts (before a saved session is restored): the map lists this train's own stations
        void HudSetupRoute(RouteInfo route)
        {
            // v5.202: long messages wrap onto a second line between the two side panels instead of running under them
            toastL.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            Place(toastL, .3f, .3f, .7f, .3f, 0, 0, 0, 60);

            var names = new List<string>(); var kms = new List<float>();
            hudStartOdo = sc.Train.Odo; hudDestOdo = 0f; hudTripNext = 0; hudDestKey = "";
            var all = route != null ? route.stations : null;
            string from = "", to = "";
            var option = trainsList.Find(x => x != null && x.file == curConsist);
            string section = option != null ? option.routeSection ?? "" : "";
            int arrow = section.IndexOf('→');
            if (arrow > 0)
            {
                from = section.Substring(0, arrow).Trim();
                to = section.Substring(arrow + 1);
                int bracket = to.IndexOf('(');
                if (bracket >= 0) to = to.Substring(0, bracket);
                to = to.Trim();
            }
            if ((from.Length == 0 || to.Length == 0) && all != null && all.Count >= 2) { from = all[0]; to = all[all.Count - 1]; }
            if (from.Length > 0 && to.Length > 0)
            {
                hudDestKey = HudMapKey(to);
                var marks = new Dictionary<string, float>();
                float end = HudScanAhead(marks);
                hudDestOdo = marks.TryGetValue(hudDestKey, out float d) ? d : end;
                float total = Mathf.Max(.1f, (hudDestOdo - hudStartOdo) / 1000f);
                names.Add(from); kms.Add(0f);
                if (all != null && route.stationKm != null && route.stationKm.Count == all.Count)
                {
                    int a = all.FindIndex(x => HudMapKey(x) == HudMapKey(from)), b = all.FindIndex(x => HudMapKey(x) == hudDestKey);
                    if (a >= 0 && b >= 0 && a != b)
                    {
                        int step = b > a ? 1 : -1;
                        for (int i = a + step; i != b; i += step)
                        {
                            float frac = (route.stationKm[i] - route.stationKm[a]) / (route.stationKm[b] - route.stationKm[a]);
                            float k = marks.TryGetValue(HudMapKey(all[i]), out float m) ? (m - hudStartOdo) / 1000f : frac * total;
                            names.Add(all[i]); kms.Add(Mathf.Clamp(k, kms[kms.Count - 1], total));
                        }
                    }
                }
                names.Add(to); kms.Add(total);
            }
            hudRouteMap.Names = names; hudRouteMap.Km = kms; hudRouteMap.TotalKm = kms.Count > 0 ? kms[kms.Count - 1] : 0f; hudRouteMap.Open = true;
            hudTrainInfo.TrainName = curConsistName ?? "";
        }

        // once a second: the switches may have been changed, so measure the way to the destination again
        void HudTripMeasure()
        {
            if (hudDestKey.Length == 0 || Time.GetTicksMsec() < hudTripNext) return;
            hudTripNext = Time.GetTicksMsec() + 1000;
            var marks = new Dictionary<string, float>();
            float end = HudScanAhead(marks);
            if (marks.TryGetValue(hudDestKey, out float d)) hudDestOdo = d;
            else if (!(hudDestOdo > 0f && sc.Train.Odo >= hudDestOdo - 100f)) hudDestOdo = end;    // keep the mark once the train has reached it
            var kms = hudRouteMap.Km; int n = kms.Count;
            if (n < 2) return;
            float total = Mathf.Max(.1f, (hudDestOdo - hudStartOdo) / 1000f);
            kms[n - 1] = total; hudRouteMap.TotalKm = total;
            for (int i = 1; i < n - 1; i++) kms[i] = Mathf.Min(kms[i], total);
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
            HudTripMeasure();
            float done = Mathf.Max(0f, (T.Odo - hudStartOdo) / 1000f);
            hudRouteMap.ProgressKm = done; hudRouteMap.SpeedKmh = spd; hudRouteMap.LimitKmh = lim;

            // the bottom line is written by Main._Process with the route length: put this train's trip there instead
            float routeKm = sc.Net.routeLengthM / 1000f;
            if (routeKm > 0f && hudRouteMap.TotalKm > 0f)
                infoL.Text = infoL.Text.Replace(km.ToString("0.0") + " / " + routeKm.ToString("0.0") + " km",
                    done.ToString("0.0") + " / " + hudRouteMap.TotalKm.ToString("0.0") + " km");
            infoL.Text = infoL.Text.Replace("  Stop ", "  Braking ");      // v5.202: this figure is the braking distance, not the distance to the stop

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
