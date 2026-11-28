using Godot;
using System.Collections.Generic;
using System.Globalization;

namespace TNBCY
{
    // Feeds the Route Map and Train Information panels (drawn by HudBar) from the running game.
    // Kept in its own file so Main.cs stays untouched.
    //
    // FUTURE: many more stations will come. The Route Map reads its stations from Data/routes.json
    // ("stations" + "stationKm" of the selected route), so a longer route needs NO code change here:
    // add the names and km marks (in route order, first station = km of the first name) and, for the
    // live train marker, make sure each name matches a station name in the network file
    // (the text before the " (CODE)" is compared).
    public partial class Main
    {
        string hudRouteKey = "";
        readonly List<string> hudNames = new List<string>();
        readonly List<float> hudKm = new List<float>();
        float[] hudChain;                 // distance along the line (m) of every route station, null = not found in the network
        bool hudOldLabelsHidden;

        static string HudF1(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
        static string HudStrip(string n) { if (n == null) return ""; int i = n.IndexOf(" ("); return i > 0 ? n.Substring(0, i) : n; }
        static string HudShortTrain(string n)
        {
            if (string.IsNullOrEmpty(n)) return "";
            n = n.Replace(" Express", " Exp.");
            return n.Length > 14 ? n.Substring(0, 13) + "." : n;
        }

        // The route runs along -Z, so "chainage" = -Z in metres.
        static float HudChainOf(Train t) { Vector3 p, d; t.PointAt(t.Odo, out p, out d); return -p.Z; }

        void BuildHudRoute(RouteInfo route)
        {
            hudNames.Clear(); hudKm.Clear(); hudChain = null;
            if (route == null || route.stations == null || route.stations.Count < 2) return;
            int n = route.stations.Count;
            for (int i = 0; i < n; i++)
            {
                hudNames.Add(route.stations[i]);
                hudKm.Add(route.stationKm != null && route.stationKm.Count == n ? route.stationKm[i] : route.km * i / (float)(n - 1));
            }
            var ch = new float[n];
            for (int i = 0; i < n; i++)
            {
                bool found = false;
                foreach (var st in sc.Graph.Stations)
                {
                    if (st.Name == null || !st.Name.StartsWith(hudNames[i])) continue;
                    ch[i] = -st.Edge.PosAt(st.Offset).Z; found = true; break;
                }
                if (!found) return;
                if (i > 0 && ch[i] <= ch[i - 1]) return;      // not in route order along the line: fall back to the odometer
            }
            hudChain = ch;
        }

        float HudKmNow(bool down, Train T)
        {
            int n = hudKm.Count;
            if (hudChain != null)
            {
                float c = HudChainOf(T);
                if (c <= hudChain[0]) return hudKm[0];
                for (int i = 1; i < n; i++)
                    if (c <= hudChain[i]) return Mathf.Lerp(hudKm[i - 1], hudKm[i], (c - hudChain[i - 1]) / Mathf.Max(1f, hudChain[i] - hudChain[i - 1]));
                return hudKm[n - 1];
            }
            float run = T.Odo / 1000f;
            return Mathf.Clamp(down ? hudKm[0] + run : hudKm[n - 1] - run, hudKm[0], hudKm[n - 1]);
        }

        // limit that applies after the next change of speed limit, and the one after that
        void HudLimitsAhead(out int next, out int after)
        {
            var e = sc.Train.FrontSeg.Edge; float lim = sc.LimitKmh(e);
            next = Mathf.RoundToInt(lim); after = next; int found = 0;
            for (int hop = 0; hop < 14 && e != null; hop++)
            {
                var nd = e.To; e = nd.Outs.Count > 0 ? nd.Outs[nd.Sel] : null;
                if (e == null) break;
                float l = sc.LimitKmh(e);
                if (Mathf.Abs(l - lim) < .5f) continue;
                if (found == 0) { next = Mathf.RoundToInt(l); after = next; found = 1; lim = l; }
                else { after = Mathf.RoundToInt(l); break; }
            }
        }

        public void FillHud(HudBar bar)
        {
            if (sc == null || touch == null) return;
            var T = sc.Train; var g = sc.Graph;
            if (!hudOldLabelsHidden)        // the screenshot has no text lines under the top bar: the panels replace them
            {
                var clear = new Color(1f, 1f, 1f, 0f);
                if (nextL != null) nextL.Modulate = clear;
                if (infoL != null) infoL.Modulate = clear;
                if (aiL != null) aiL.Modulate = clear;
                hudOldLabelsHidden = true;
            }
            bool down = T.FrontSeg.Edge.Dir != 'U';
            float spd = T.Speed * 3.6f;

            // ---- Route Map
            string key = curRoute + "|" + curConsist;
            if (key != hudRouteKey) { hudRouteKey = key; BuildHudRoute(routesList.Find(r => r.id == curRoute)); }
            var m = bar.Map; m.Names.Clear(); m.Fracs.Clear();
            int n = hudNames.Count;
            if (n >= 2)
            {
                float k0 = hudKm[0], k1 = hudKm[n - 1], span = Mathf.Max(.1f, k1 - k0), now = HudKmNow(down, T);
                for (int j = 0; j < n; j++)
                {
                    int i = down ? j : n - 1 - j;
                    m.Names.Add(hudNames[i]);
                    m.Fracs.Add(down ? (hudKm[i] - k0) / span : (k1 - hudKm[i]) / span);
                }
                m.Progress = Mathf.Clamp(down ? (now - k0) / span : (k1 - now) / span, 0f, 1f);
                float left = Mathf.Max(0f, down ? k1 - now : now - k0);
                m.DistLeft = left < 1f ? Mathf.RoundToInt(left * 1000f) + " m" : HudF1(left) + " km";
                m.Eta = left < .05f ? "Arrived" : "~ " + Mathf.CeilToInt(left / Mathf.Max(spd, 40f) * 60f) + " min";
            }

            // ---- Train Information
            var f = bar.Info;
            var s1 = g.NextSignal(T.FrontSeg.Edge, T.FrontOffset);
            f.NextSig = s1 == null ? -1 : s1.Aspect;
            var s2 = s1 == null ? null : g.NextSignal(s1.Edge, s1.Offset);
            f.AfterSig = s2 == null ? -1 : s2.Aspect;
            int nl, al; HudLimitsAhead(out nl, out al); f.NextLimit = nl; f.AfterLimit = al;

            var mine = trainsList.Find(x => x != null && x.file == curConsist);
            f.TrainName = mine != null && !string.IsNullOrEmpty(mine.name) ? mine.name.ToUpperInvariant() : "TNBCY EXPRESS";

            f.HasFront = false; f.HasOpp = false;
            var ai = sc.AiTrain;
            if (ai != null)
            {
                var other = trainsList.Find(x => x != null && !string.IsNullOrEmpty(x.file) && x.file != curConsist);
                string no = other != null && other.trainNumber > 0 ? other.trainNumber.ToString("D5") : "";
                string nm = other != null ? HudShortTrain(other.name) : "Train";
                bool same = ai.FrontSeg.Edge.Dir == T.FrontSeg.Edge.Dir;
                if (same)
                {
                    float mc = HudChainOf(T), ac = HudChainOf(ai);
                    if (down ? ac > mc : ac < mc) { f.HasFront = true; f.FrontNo = no; f.FrontName = nm; }
                }
                else { f.HasOpp = true; f.OppNo = no; f.OppName = nm; f.OppLine = down ? "UP Line" : "DOWN Line"; }
            }

            string sn; float sd; NextStop(out sn, out sd);
            f.StationName = HudStrip(sn);
            f.StationDist = sd < 0f ? "" : (sd < 1000f ? "(" + Mathf.RoundToInt(sd) + " m)" : "(" + (sd < 10000f ? HudF1(sd / 1000f) : Mathf.RoundToInt(sd / 1000f).ToString()) + " km)");
        }
    }
}
