using Godot;
using System.Collections.Generic;

namespace TNBCY
{
    // v5.87 rain audio: recorded rain loops (light / medium / heavy) that crossfade with the rain level, plus recorded thunder.
    // The files live in Assets/Audio/Rain/ (rain_light, rain_medium, rain_heavy, thunder_1, thunder_2, thunder_3, all .ogg).
    // If a rain loop is missing the old synthetic rain in MainRealism.cs is used instead, so the game never loses its rain sound.
    // The loops are mastered about 20 dB below full scale, so rain stays behind the train running sound instead of covering it.
    public partial class Main
    {
        const string RaDir = "res://Assets/Audio/Rain/";
        static readonly string[] RaRainFiles = { "rain_light", "rain_medium", "rain_heavy" };
        static readonly string[] RaThunderFiles = { "thunder_1", "thunder_2", "thunder_3" };
        // rain level (0..1) at which each loop is heard: [from, fullFrom, fullTo, to]; light rain = .40, heavy rain = 1.0
        static readonly float[][] RaFade = { new[] { 0f, .35f, .40f, .70f }, new[] { .35f, .60f, .65f, .90f }, new[] { .65f, .95f, 9f, 9f } };
        static readonly float[] RaDb = { -2f, -1f, 0f };

        bool raOk; float raLvl, raDistT = 45f, raThDelay = 1f; int raLastThunder = -1;
        readonly AudioStreamPlayer[] raRain = new AudioStreamPlayer[3];
        readonly List<AudioStream> raThunder = new List<AudioStream>();

        void RaBuild()
        {
            raOk = false; raLvl = 0f; raThunder.Clear(); raDistT = 45f; raLastThunder = -1;
            try
            {
                var loops = new AudioStream[3];
                for (int i = 0; i < 3; i++)
                {
                    string p = RaDir + RaRainFiles[i] + ".ogg";
                    if (!ResourceLoader.Exists(p)) { GD.PushWarning("Rain audio: missing " + p + " (using the old synthetic rain)"); return; }
                    var st = GD.Load<AudioStream>(p); if (st == null) return;
                    if (st is AudioStreamOggVorbis ogg) ogg.Loop = true;
                    loops[i] = st;
                }
                foreach (var f in RaThunderFiles)
                {
                    string p = RaDir + f + ".ogg";
                    if (!ResourceLoader.Exists(p)) continue;
                    var st = GD.Load<AudioStream>(p); if (st != null) raThunder.Add(st);
                }
                for (int i = 0; i < 3; i++)
                {
                    var pl = new AudioStreamPlayer { Stream = loops[i], VolumeDb = -80f };
                    AddChild(pl); rzNodes.Add(pl); raRain[i] = pl;
                }
                if (rzRainSnd != null) rzRainSnd.Stop();      // the old synthetic rain is replaced
                raOk = true;
            }
            catch (System.Exception ex) { GD.PrintErr("Rain audio: " + ex.Message); raOk = false; }
        }

        // Every frame. rn = rain level 0..1. The loops fade in when rain starts and fade out when it stops (and while paused).
        void RaRain(float dt, float rn, bool silent)
        {
            if (!raOk) return;
            float target = silent ? 0f : Mathf.Clamp(rn, 0f, 1f);
            float tau = silent ? .15f : (target > raLvl ? 1.5f : 2.5f);
            raLvl += (target - raLvl) * (1f - Mathf.Exp(-dt / tau));
            if (target <= 0f && raLvl < .002f) raLvl = 0f;
            float k = Mathf.Lerp(.55f, 1f, raLvl);            // light rain is a little quieter overall
            for (int i = 0; i < 3; i++)
            {
                var p = raRain[i]; if (p == null) continue;
                float g = TrainSounds.FadeGain(RaFade[i], raLvl) * k;
                if (g > .004f)
                {
                    if (!p.Playing) p.Play((float)rzRng.Randf() * Mathf.Max(.1f, (float)p.Stream.GetLength()));   // start at a random point so the loops never line up
                    p.VolumeDb = Mathf.LinearToDb(g) + RaDb[i];
                }
                else if (p.Playing) p.Stop();
            }
            // now and then a far-off rumble while the rain is steady
            if (!silent && raLvl > .3f && raLvl < .72f && raThunder.Count > 0)
            {
                raDistT -= dt;
                if (raDistT <= 0f) { raDistT = rzRng.RandfRange(55f, 130f); RaThunder(true); }
            }
        }

        // Plays a recorded thunder clip with random pitch and volume; never the same clip twice in a row.
        // A long gap between the flash and the bang means the storm is far away: quieter and deeper.
        bool RaThunder(bool distant)
        {
            if (!raOk || raThunder.Count == 0) return false;
            int idx = 0;
            do { idx = rzRng.RandiRange(0, raThunder.Count - 1); } while (raThunder.Count > 1 && idx == raLastThunder);
            raLastThunder = idx;
            float far = distant ? 1f : Mathf.Clamp((raThDelay - .4f) / 3.1f, 0f, 1f);
            var p = new AudioStreamPlayer
            {
                Stream = raThunder[idx],
                VolumeDb = Mathf.Lerp(-1f, -9f, far) + (distant ? -4f : 0f),
                PitchScale = Mathf.Lerp(rzRng.RandfRange(.95f, 1.08f), rzRng.RandfRange(.80f, .92f), far)
            };
            AddChild(p); p.Finished += () => p.QueueFree(); p.Play();
            return true;
        }
    }
}
