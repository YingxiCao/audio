using UnityEngine;

namespace Part3.Snowball
{
    /// <summary>
    /// Procedural audio for building a snowman.
    /// An original music-box loop is available as a fallback for a recorded track.
    /// A pop marks a decoration snapping into place.
    /// A chime marks completion.
    /// </summary>
    public static class SnowmanSfx
    {
        static AudioClip s_MusicBox, s_Pop, s_Chime;

        static int SampleRate
        {
            get
            {
                int sr = AudioSettings.outputSampleRate;
                return sr > 0 ? sr : 48000;
            }
        }

        // ─────────────────────────────────────────────────────────────
        // Original music-box loop: C, G, Am and F arpeggios, eight notes per bar.
        // ─────────────────────────────────────────────────────────────
        public static AudioClip MusicBoxLoop
        {
            get
            {
                if (s_MusicBox == null) s_MusicBox = BuildMusicBox();
                return s_MusicBox;
            }
        }

        static AudioClip BuildMusicBox()
        {
            int sr = SampleRate;
            const float bpm = 96f;
            float eighth = 60f / bpm / 2f;
            const int bars = 4;
            int stepsPerBar = 8;
            float duration = bars * stepsPerBar * eighth;
            int n = Mathf.CeilToInt(duration * sr);
            var data = new float[n];

            // Chord tones in MIDI note numbers.
            int[][] chords =
            {
                new[] { 72, 76, 79, 84 },   // C
                new[] { 71, 74, 79, 83 },   // G
                new[] { 72, 76, 81, 84 },   // Am
                new[] { 72, 77, 81, 84 },   // F
            };
            int[] bass = { 48, 43, 45, 41 };
            int[] pattern = { 0, 1, 2, 3, 2, 1, 2, 3 };

            for (int bar = 0; bar < bars; bar++)
            {
                float barStart = bar * stepsPerBar * eighth;
                AddBell(data, sr, Midi(bass[bar]), barStart, 1.6f, 0.22f);

                for (int s = 0; s < stepsPerBar; s++)
                {
                    float t0 = barStart + s * eighth;
                    int note = chords[bar][pattern[s]];
                    AddBell(data, sr, Midi(note), t0, 0.9f, s == 0 ? 0.30f : 0.22f);
                }
            }

            // Fade the loop boundaries to prevent clicks.
            int fade = Mathf.Min(n / 50, sr / 50);
            for (int i = 0; i < fade; i++)
            {
                float g = (float)i / fade;
                data[i] *= g;
                data[n - 1 - i] *= g;
            }

            Normalize(data, 0.7f);
            var clip = AudioClip.Create("SnowmanMusicBox_Original", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ─────────────────────────────────────────────────────────────

        public static AudioClip Pop
        {
            get
            {
                if (s_Pop == null)
                {
                    int sr = SampleRate;
                    int n = Mathf.CeilToInt(0.09f * sr);
                    var d = new float[n];
                    float phase = 0f;
                    for (int i = 0; i < n; i++)
                    {
                        float t = (float)i / sr;
                        float f = Mathf.Lerp(1100f, 520f, t / 0.09f);
                        phase += 2f * Mathf.PI * f / sr;
                        d[i] = Mathf.Sin(phase) * Mathf.Exp(-t / 0.025f) * Mathf.Clamp01(t / 0.002f);
                    }
                    Normalize(d, 0.8f);
                    s_Pop = AudioClip.Create("SnowmanPop", n, 1, sr, false);
                    s_Pop.SetData(d, 0);
                }
                return s_Pop;
            }
        }

        public static AudioClip Chime
        {
            get
            {
                if (s_Chime == null)
                {
                    int sr = SampleRate;
                    float dur = 1.8f;
                    int n = Mathf.CeilToInt(dur * sr);
                    var d = new float[n];
                    int[] notes = { 84, 88, 91, 96 };
                    for (int k = 0; k < notes.Length; k++)
                        AddBell(d, sr, Midi(notes[k]), k * 0.11f, 1.4f, 0.35f);
                    Normalize(d, 0.85f);
                    s_Chime = AudioClip.Create("SnowmanChime", n, 1, sr, false);
                    s_Chime.SetData(d, 0);
                }
                return s_Chime;
            }
        }

        // ─────────────────────────────────────────────────────────────

        static float Midi(int note) => 440f * Mathf.Pow(2f, (note - 69) / 12f);

        /// <summary>Generate a bell tone from a fundamental and exponentially decaying harmonics.</summary>
        static void AddBell(float[] data, int sr, float freq, float start, float decay, float gain)
        {
            int i0 = Mathf.Max(0, Mathf.FloorToInt(start * sr));
            int len = Mathf.Min(data.Length - i0, Mathf.CeilToInt(decay * 3f * sr));
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Exp(-t / (decay * 0.35f)) * Mathf.Clamp01(t / 0.003f);
                float w = 2f * Mathf.PI * freq * t;
                float s = Mathf.Sin(w) + 0.35f * Mathf.Sin(2f * w) * Mathf.Exp(-t / 0.15f)
                        + 0.12f * Mathf.Sin(3.01f * w) * Mathf.Exp(-t / 0.08f);
                data[i0 + i] += s * env * gain;
            }
        }

        static void Normalize(float[] data, float peak)
        {
            float max = 0f;
            for (int i = 0; i < data.Length; i++) max = Mathf.Max(max, Mathf.Abs(data[i]));
            if (max <= 1e-5f) return;
            float g = peak / max;
            for (int i = 0; i < data.Length; i++) data[i] *= g;
        }
    }
}
