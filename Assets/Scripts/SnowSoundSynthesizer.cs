// ============================================================
//  SnowSoundSynthesizer.cs  — v5 (Fluffy Fresh Snow & Discrete Ice Cracks)
//
//  WHAT CHANGED FROM v4:
//  ① Fresh / Loose Snow (low density & low compaction):
//     - Longer, fluffier compression curve (~0.34s).
//     - Added soft "Porous Puff" texture (gentle air rushing out of fluffy pores).
//     - Preserved audible micro-grain pops even at low density so fresh snow
//       still has crisp, delicate granular texture instead of sounding too flat.
//  ② Ice Break / Hard Crust (high compaction > 0.65):
//     - Reduced continuous friction rustle at high compaction so it no longer
//       sounds "too continuous/smooth".
//     - Added Discrete Ice Crack impulses: 2–5 irregular, sharp broadband
//       snaps (3–10ms decay, up to 4800Hz) simulating a brittle ice crust
//       fracturing into pieces ("ka-cha!").
//     - Still zero sine waves and zero high-Q resonance → no metallic ringing.
// ============================================================

using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class SnowSoundSynthesizer : MonoBehaviour
{
    // ════════════════════════════════════════════════════════
    //  Physical Parameters (set by UI sliders)
    // ════════════════════════════════════════════════════════

    [Header("── Physical Parameters ───────────────────────")]
    [Range(-30f, 0f)]   public float temperature  = -10f;
    [Range(50f, 550f)]  public float density      = 300f;
    [Range(0f, 0.30f)]  public float moisture     = 0.05f;
    [Range(0f, 1f)]     public float crystalSize  = 0.3f;
    [Range(0f, 1f)]     public float compaction   = 0.5f;

    // ════════════════════════════════════════════════════════
    //  Debug Mix Controls (tune live in Inspector)
    // ════════════════════════════════════════════════════════

    [Header("── Debug: Layer Mix (tune at runtime) ────────")]
    [Tooltip("Warm compression rustle of snow grains shifting")]
    [Range(0f, 2f)] public float frictionMix  = 1.0f;

    [Tooltip("Irregular micro-bursts of ice crystal clusters snapping")]
    [Range(0f, 2f)] public float grainMix     = 1.2f;

    [Tooltip("Fluffy porous air rushing out (active on loose/fresh snow)")]
    [Range(0f, 2f)] public float fluffAirMix  = 1.0f;

    [Tooltip("Sharp discrete brittle cracks (active on hard crust / ice)")]
    [Range(0f, 2f)] public float iceCrackMix  = 1.2f;

    [Tooltip("Wet slushy low-end squish when moisture is high")]
    [Range(0f, 2f)] public float squelchMix   = 1.0f;

    // ════════════════════════════════════════════════════════
    //  Computed Audio Parameters
    // ════════════════════════════════════════════════════════

    private float masterVolume   = 0.6f;
    private float stepDuration   = 0.22f;
    private float densNorm       = 0.5f;

    // Friction & Fluff
    private float frictionCutoff = 700f;
    private float frictionScale  = 1.0f;   // Lowered at very high compaction so ice isn't "continuous"
    private float fluffGain      = 0.0f;   // Higher on loose/fresh snow

    // Granular Micro-Fractures
    private float grainCutoff    = 1400f;
    private float grainDensity   = 0.015f;
    private float grainAmount    = 1.0f;
    private float burstDecay     = 0.985f;

    // Discrete Ice Cracks (high compaction)
    private float iceCrackGain   = 0.0f;   // Active when compaction > 0.65
    private float iceCrackProb   = 0.0005f;
    private float iceCrackDecay  = 0.965f;

    // Squelch
    private float squelchCutoff  = 260f;
    private float squelchGain    = 0.0f;

    // Cold squeak
    private float squeakAmount   = 0.0f;

    // ════════════════════════════════════════════════════════
    //  DSP State (audio thread only)
    // ════════════════════════════════════════════════════════

    private sealed class BiquadFilter
    {
        private double b0, b1, b2, a1, a2;
        private double state1, state2;

        public void SetLowpass(float cutoff, float rate) => Configure(cutoff, rate, false);
        public void SetHighpass(float cutoff, float rate) => Configure(cutoff, rate, true);

        private void Configure(float cutoff, float rate, bool highpass)
        {
            // Second-order Butterworth response. Keep cutoff below Nyquist.
            double frequency = System.Math.Min(0.499, System.Math.Max(0.000001, cutoff / System.Math.Max(1.0, rate)));
            double angle = 2.0 * System.Math.PI * frequency;
            double cosine = System.Math.Cos(angle);
            double alpha = System.Math.Sin(angle) / System.Math.Sqrt(2.0);
            double scale = 1.0 / (1.0 + alpha);
            b0 = 0.5 * (highpass ? 1.0 + cosine : 1.0 - cosine) * scale;
            b1 = (highpass ? -2.0 : 2.0) * b0;
            b2 = b0;
            a1 = -2.0 * cosine * scale;
            a2 = (1.0 - alpha) * scale;
        }

        public float Process(float input)
        {
            double output = b0 * input + state1;
            state1 = b1 * input - a1 * output + state2;
            state2 = b2 * input - a2 * output;
            return (float)output;
        }

        public void Reset()
        {
            state1 = state2 = 0.0;
        }
    }

    private BiquadFilter frictionLpFilter = new BiquadFilter();
    private BiquadFilter fluffHpFilter    = new BiquadFilter();
    private BiquadFilter fluffLpFilter    = new BiquadFilter();
    private BiquadFilter grainLpFilter    = new BiquadFilter();
    private BiquadFilter grainHpFilter    = new BiquadFilter();
    private BiquadFilter iceHpFilter      = new BiquadFilter();
    private BiquadFilter iceLpFilter      = new BiquadFilter();
    private BiquadFilter squelchLpFilter  = new BiquadFilter();

    private float pink0, pink1, pink2;

    // Granular cluster modulation
    private float clusterTarget   = 0.5f;
    private float clusterCurrent  = 0.5f;
    private int   clusterCounter  = 0;
    private int   clusterInterval = 400;

    // Micro-burst & Ice-crack envelopes
    private float burstEnv        = 0f;
    private float crackEnv        = 0f;
    private int   crackCooldown   = 0;     // Prevents cracks from merging into a continuous buzz

    private float stepTime = 9999f;
    private volatile bool needsParamUpdate = false;

    private float sampleRate;
    private System.Random rng = new System.Random(42);
    private AudioSource audioSource;

    // ════════════════════════════════════════════════════════
    //  Unity Lifecycle
    // ════════════════════════════════════════════════════════

    void Awake()
    {
        sampleRate  = AudioSettings.outputSampleRate;
        audioSource = GetComponent<AudioSource>();

        AudioClip silentClip = AudioClip.Create("_Silent", 2, 1, (int)sampleRate, false);
        silentClip.SetData(new float[] { 0f, 0f }, 0);
        audioSource.clip   = silentClip;
        audioSource.loop   = true;
        audioSource.volume = 1f;
        audioSource.Play();

        RecalculateAudioParameters();
    }

    void Update()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!FootstepDriven && Input.GetKeyDown(KeyCode.Space)) TriggerFootstep();
#endif
    }

    // ════════════════════════════════════════════════════════
    //  Public API — called by SnowDesignerUI
    // ════════════════════════════════════════════════════════

    public void SetTemperature(float v)  { temperature  = v; needsParamUpdate = true; }
    public void SetDensity(float v)      { density      = v; needsParamUpdate = true; }
    public void SetMoisture(float v)     { moisture     = v; needsParamUpdate = true; }
    public void SetCrystalSize(float v)  { crystalSize  = v; needsParamUpdate = true; }
    public void SetCompaction(float v)   { compaction   = v; needsParamUpdate = true; }

    public bool FootstepDriven { get; set; }
    private int stepCommand;
    public void TriggerFootstep() => System.Threading.Interlocked.Exchange(ref stepCommand, 1);
    public void StopFootstep() => System.Threading.Interlocked.Exchange(ref stepCommand, -1);

    private void BeginStep()
    {
        frictionLpFilter.Reset();
        fluffHpFilter.Reset();
        fluffLpFilter.Reset();
        grainLpFilter.Reset();
        grainHpFilter.Reset();
        iceHpFilter.Reset();
        iceLpFilter.Reset();
        squelchLpFilter.Reset();

        pink0 = pink1 = pink2 = 0f;
        clusterCurrent = 0.4f;
        clusterTarget  = 0.85f;
        clusterCounter = 0;
        burstEnv       = 0f;

        // If ice/hard crust, schedule an initial crack right as the boot loads (~15ms)
        crackEnv      = 0f;
        crackCooldown = Mathf.RoundToInt(sampleRate * 0.012f);

        stepTime = 0f;
    }

    // ════════════════════════════════════════════════════════
    //  Parameter Mapping: Physics → Audio
    // ════════════════════════════════════════════════════════

    private void RecalculateAudioParameters()
    {
        float nyquist = sampleRate * 0.5f;

        float tempNorm = Mathf.InverseLerp(-30f, 0f, temperature); // 0 = -30°C, 1 = 0°C
        densNorm       = Mathf.InverseLerp(50f, 550f, density);

        // ── Volume ────────────────────────────────────────────
        // Raised floor (0.18 → 0.32) so fresh snow is clearly audible & textured.
        masterVolume = Mathf.Lerp(0.32f, 0.95f, Mathf.Pow(densNorm, 0.65f));

        // ── Step Duration ─────────────────────────────────────
        // Loose fresh snow sinks deeper & slower (~0.34s).
        // Hard ice/crust cracks and then grinds shards underfoot (~0.21s).
        stepDuration = Mathf.Lerp(0.34f, 0.21f, compaction * 0.7f + densNorm * 0.3f);

        // ── Fresh / Fluffy Snow Porous Air ────────────────────
        // High porosity (low density & low compaction) → soft airy "poof"
        float porosity = 1f - (densNorm * 0.6f + compaction * 0.4f);
        fluffGain      = Mathf.Clamp01(Mathf.InverseLerp(0.35f, 0.90f, porosity)) * (1f - moisture * 2f);
        fluffGain      = Mathf.Max(0f, fluffGain);

        // ── Friction Rustle ───────────────────────────────────
        // For hard ice (compaction > 0.65), keep enough friction (0.42) for shard grinding
        // while letting discrete cracks stand out.
        frictionScale  = Mathf.Lerp(1.0f, 0.42f, Mathf.InverseLerp(0.60f, 1.0f, compaction));
        frictionCutoff = Mathf.Lerp(1100f, 340f, tempNorm) * Mathf.Lerp(0.85f, 1.35f, densNorm);

        // ── Moisture ──────────────────────────────────────────
        squelchGain   = Mathf.Clamp01(Mathf.InverseLerp(0.08f, 0.30f, moisture));
        grainAmount   = Mathf.Clamp01(1f - moisture / 0.24f);
        squelchCutoff = Mathf.Lerp(150f, 380f, squelchGain);

        // ── Granular Crystal Micro-Fractures ──────────────────
        // Keep fresh snow granular! Even at low density, delicate crystals snap.
        grainCutoff     = Mathf.Lerp(2800f, 600f, tempNorm);
        squeakAmount    = Mathf.Clamp01(Mathf.InverseLerp(-14f, -28f, temperature));
        clusterInterval = Mathf.RoundToInt(sampleRate * Mathf.Lerp(0.007f, 0.025f, crystalSize));

        // Higher minimum grain density on loose snow, plus extra shard crushing on hard ice
        float iceShardBoost = 1f + Mathf.InverseLerp(0.60f, 1.0f, compaction) * 0.65f;
        grainDensity    = Mathf.Lerp(0.026f, 0.008f, crystalSize) * (0.65f + 0.35f * densNorm) * iceShardBoost;
        burstDecay      = Mathf.Lerp(0.980f, 0.993f, crystalSize);

        // ── Discrete Ice Cracks (Compaction > 0.65) ───────────
        // Models a brittle sintered slab / ice crust snapping into distinct shards.
        iceCrackGain  = Mathf.Clamp01(Mathf.InverseLerp(0.60f, 0.95f, compaction)) * grainAmount;
        iceCrackProb  = Mathf.Lerp(0.0002f, 0.0014f, iceCrackGain); // Sparse, discrete events
        iceCrackDecay = 0.972f; // Crisp snap with slight shard tail (not overly dry)

        // ── Filters (gentle non-resonant shaping) ─────────────
        float Clamp(float fc) => Mathf.Clamp(fc, 30f, nyquist - 500f);

        frictionLpFilter.SetLowpass(Clamp(frictionCutoff), sampleRate);

        // Fluffy air band: soft 900–2600 Hz airy cushion
        fluffHpFilter.SetHighpass(900f, sampleRate);
        fluffLpFilter.SetLowpass(2600f, sampleRate);

        grainLpFilter.SetLowpass(Clamp(grainCutoff), sampleRate);
        grainHpFilter.SetHighpass(220f, sampleRate);

        // Ice crack band: crisp 700–5200 Hz brittle snap
        iceHpFilter.SetHighpass(700f, sampleRate);
        iceLpFilter.SetLowpass(Clamp(5200f), sampleRate);

        squelchLpFilter.SetLowpass(Clamp(squelchCutoff), sampleRate);
    }

    // ════════════════════════════════════════════════════════
    //  OnAudioFilterRead — AUDIO THREAD
    // ════════════════════════════════════════════════════════

    void OnAudioFilterRead(float[] data, int channels)
    {
        int command = System.Threading.Interlocked.Exchange(ref stepCommand, 0);
        if (command < 0) stepTime = 9999f;
        if (command > 0) BeginStep();
        if (needsParamUpdate)
        {
            RecalculateAudioParameters();
            needsParamUpdate = false;
        }

        if (stepTime >= stepDuration) return;

        float dt         = 1f / sampleRate;
        int   numSamples = data.Length / channels;

        for (int i = 0; i < numSamples; i++)
        {
            if (stepTime >= stepDuration)
            {
                stepTime = 9999f;
                break;
            }

            float progress = stepTime / stepDuration; // 0 → 1

            // ── 1. Natural Footstep Arch Envelope ─────────────
            // Ice/hard crust rises faster (sharper load), fresh snow rises gently.
            float risePortion = Mathf.Lerp(0.28f, 0.08f, compaction);
            float rise = Mathf.Clamp01(progress / risePortion);
            rise = rise * rise * (3f - 2f * rise);

            float fall = Mathf.Clamp01((1f - progress) / (1f - risePortion));
            fall = fall * fall;
            float stepEnv = rise * fall;

            // ── 2. Irregular Compression Cluster Modulation ───
            clusterCounter++;
            if (clusterCounter >= clusterInterval)
            {
                clusterCounter = 0;
                clusterTarget = 0.20f + (float)rng.NextDouble() * 0.80f;
            }
            clusterCurrent += (clusterTarget - clusterCurrent) * 0.018f;

            // ── 3. Noise Sources ──────────────────────────────
            float white1 = (float)(rng.NextDouble() * 2.0 - 1.0);
            float white2 = (float)(rng.NextDouble() * 2.0 - 1.0);
            float white3 = (float)(rng.NextDouble() * 2.0 - 1.0);

            pink0 = 0.99765f * pink0 + white1 * 0.0990460f;
            pink1 = 0.96300f * pink1 + white1 * 0.2965164f;
            pink2 = 0.57000f * pink2 + white1 * 1.0526913f;
            float pink = (pink0 + pink1 + pink2 + white1 * 0.1848f) * 0.22f;

            // ── 4. Layer A: Soft Compression Friction ─────────
            float frictionSample = frictionLpFilter.Process(pink)
                                 * clusterCurrent * frictionScale * frictionMix * 1.4f;

            // ── 5. Layer B: Fluffy Porous Air (Fresh Snow) ────
            // Soft, airy breathiness when stepping into deep, loose snow.
            float fluffRaw    = fluffLpFilter.Process(fluffHpFilter.Process(white3));
            float fluffSample = fluffRaw * (0.4f + 0.6f * clusterCurrent) * fluffGain * fluffAirMix * 0.55f;

            // ── 6. Layer C: Granular Crystal Micro-Fractures ──
            if (rng.NextDouble() < grainDensity * (0.35f + 0.65f * clusterCurrent))
            {
                float snapAmp = 0.35f + (float)rng.NextDouble() * 0.65f;
                if (snapAmp > burstEnv) burstEnv = snapAmp;
            }
            burstEnv *= burstDecay;

            float rawGrain    = white2 * burstEnv;
            float shapedGrain = grainLpFilter.Process(grainHpFilter.Process(rawGrain));
            float grainSample = shapedGrain * grainAmount * grainMix * (1.6f + iceCrackGain * 0.7f);

            if (squeakAmount > 0.01f)
            {
                grainSample += shapedGrain * clusterCurrent * squeakAmount * 0.7f;
            }

            // ── 7. Layer D: Discrete Ice Cracks (Ice Break) ───
            // Triggered at spaced-out intervals (cooldown prevents blurring together)
            if (iceCrackGain > 0.01f)
            {
                if (crackCooldown > 0)
                {
                    crackCooldown--;
                }
                else if (rng.NextDouble() < iceCrackProb || (progress > 0.12f && progress < 0.14f && crackEnv < 0.01f))
                {
                    crackEnv      = 0.7f + (float)rng.NextDouble() * 0.3f;
                    // Enforce 16–40ms gap between individual ice fracture cracks
                    crackCooldown = Mathf.RoundToInt(sampleRate * (0.016f + (float)rng.NextDouble() * 0.024f));
                }
            }
            crackEnv *= iceCrackDecay;

            float crackRaw    = iceLpFilter.Process(iceHpFilter.Process(white1 * crackEnv));
            float crackSample = crackRaw * iceCrackGain * iceCrackMix * 1.9f;

            // ── 8. Layer E: Wet Squelch ───────────────────────
            float squelchSample = squelchLpFilter.Process(pink)
                                * clusterCurrent * squelchGain * squelchMix * 2.0f;

            // ── 9. Final Mix & Soft Saturation ────────────────
            // Note: crackSample uses a softer envelope multiplier so late cracks stay crisp
            float baseMix = (frictionSample + fluffSample + grainSample + squelchSample) * stepEnv;
            float iceMix  = crackSample * (0.35f + 0.65f * stepEnv);
            float rawMix  = (baseMix + iceMix) * masterVolume;

            float softClipped = rawMix / (1f + Mathf.Abs(rawMix));

            for (int c = 0; c < channels; c++)
                data[i * channels + c] += softClipped * 0.95f;

            stepTime += dt;
        }
    }
}
