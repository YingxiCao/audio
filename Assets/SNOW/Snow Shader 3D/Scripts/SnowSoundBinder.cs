using UnityEngine;
using UnityEngine.Events;
using System.Collections;

/// <summary>
/// Map the workstation's five sliders to the five physical parameters of SnowSoundSynthesizer.
///
/// Slider mappings (each input ranges from 0 to 1):
///   var1 → density     50 … 550  (kg/m³)
///   var2 → moisture    0  … 0.30
///   var3 → compaction  0  … 1
///   var4 → crystalSize 0  … 1
///   var5 → temperature -30… 0    (°C)
///
/// Footstep playback:
///   loopFootsteps plays a step every footstepInterval so adjustments can be heard continuously.
///   triggerOnDrag plays a step as soon as a slider value changes.
/// </summary>
[RequireComponent(typeof(SnowSoundSynthesizer))]
[RequireComponent(typeof(AudioSource))]
public class SnowSoundBinder : MonoBehaviour
{
    [Header("Data Source")]
    [Tooltip("Leave empty to find WorkstationConsole on the same workstation.")]
    public WorkstationConsole console;
    [SerializeField] private RectTransform scoreFill;
    [Tooltip("Normalized per-slider error tolerance treated as an exact match.")]
    [Range(0f, 0.15f)] public float scoreTolerance = 0.04f;

    [Header("Parameter Ranges (Slider Input 0 to 1)")]
    public Vector2 densityRange     = new Vector2(50f, 550f);
    public Vector2 moistureRange    = new Vector2(0f, 0.30f);
    public Vector2 compactionRange  = new Vector2(0f, 1f);
    public Vector2 crystalRange     = new Vector2(0f, 1f);
    public Vector2 temperatureRange = new Vector2(-30f, 0f);

    [Header("Playback")]
    [Tooltip("Loop snow footsteps continuously. Off by default for drag-triggered playback.")]
    public bool loopFootsteps = false;
    [Tooltip("Seconds between footsteps when looping.")]
    public float footstepInterval = 0.5f;
    [Tooltip("Deprecated. Triggering on every value change can repeatedly restart the attack and mask changes in tone.")]
    public bool triggerOnDrag = false;
    [Tooltip("Play once when a drag begins. Turn off loopFootsteps for one footstep per drag.")]
    public bool triggerOnDragBegin = true;
    [Tooltip("Randomize the initial delay so four workstations can start at different times.")]
    public bool randomizePhase = true;

    [Header("Mix")]
    [Range(0f, 2f)] public float volume = 1.0f;
    [Tooltip("0 is fully 2D and 1 is fully 3D. Use 0.85 to localize the sound at the workstation.")]
    [Range(0f, 1f)] public float spatialBlend = 0.85f;
    public float minDistance = 1.5f;
    public float maxDistance = 12f;

    [Header("Debugging")]
    public bool logParameterChanges = false;

    SnowSoundSynthesizer _synth;
    WorkstationLabels _display;
    AudioSource _src;
    float _nextStep;        // Time of the next step during looped playback.
    float _lastStepTime = -99f;   // Time of the last step, used to debounce triggers.
    bool _subscribed;
    bool _inited;

    // Indexed by InteractiveSnow.SnowType, independently of button cycle order.
    readonly SnowConsoleProfile[] profiles = {
        new FreshSnowProfile(),
        new CompactedSnowProfile(),
        new IceBreakProfile(),
        new WetSnowProfile()
    };
    int selected = -1;

    public void SelectSurface(int region)
    {
        EnsureInit();
        if (region == selected || region < 0 || region >= profiles.Length || console == null) return;
        if (selected < 0)
        {
            _synth.FootstepDriven = true;
            foreach (var lever in console.levers)
                if (lever != null) lever.UserAdjusted += AdjustProfile;
        }
        selected = region;
        StopGroundStep();
        foreach (var lever in console.levers)
            if (lever != null) lever.EndDrag();
        console.SetVariablesImmediate(profiles[region].Values);
        Apply(profiles[region].Values);
        DisplayScore(profiles[region].LastCheckedScore);
        console.GetComponent<WorkstationLabels>()?.ShowSnowType(region);
    }

    void AdjustProfile(SliderControl lever, float value)
    {
        int index = System.Array.IndexOf(console.levers, lever);
        if (index < 0 || index >= profiles[selected].Values.Length) return;
        profiles[selected].Adjust(index, value);
        Apply(profiles[selected].Values);
    }

    public void CheckScore()
    {
        if (selected < 0) return;
        SnowConsoleProfile profile = profiles[selected];
        float match = profile.ComputeScore(scoreTolerance);
        profile.LastCheckedScore = match;
        DisplayScore(match);
    }

    private void DisplayScore(float score)
    {
        if (scoreFill != null) scoreFill.anchorMax = new Vector2(score, 1f);
    }

    public bool TryPlayGroundStep(int region, Vector3 point, float gain)
    {
        SelectSurface(region);
        if (region < 0 || selected != region || !profiles[region].Edited || !isActiveAndEnabled) return false;
        // The prefab's Audio child holds only the emitter. The console stays in place.
        transform.position = point;
        _src.spatialBlend = 1f;
        _src.dopplerLevel = 0f;
        _src.volume = Mathf.Clamp01(volume * gain);
        _synth.TriggerFootstep();
        return true;
    }

    public void StopGroundStep()
    {
        if (selected >= 0 && _synth != null) _synth.StopFootstep();
    }

    void OnDestroy()
    {
        if (selected >= 0 && console != null)
            foreach (var lever in console.levers)
                if (lever != null) lever.UserAdjusted -= AdjustProfile;
    }

    void Awake()
    {
        ConfigureAudioSource();
        EnsureInit();
    }

    /// <summary>Initialize once, configure the AudioSource, find the console, and subscribe to its events. Tests can call this directly.</summary>
    public void EnsureInit()
    {
        if (_inited) return;
        _synth = GetComponent<SnowSoundSynthesizer>();
        _src = GetComponent<AudioSource>();
        if (_synth == null || _src == null)
        {
            Debug.LogWarning($"[SnowSoundBinder] {name}: SnowSoundSynthesizer or AudioSource is missing.");
            return;
        }
        _inited = true;
        ConfigureAudioSource();

        if (console == null) console = GetComponentInParent<WorkstationConsole>();

        if (console != null && !_subscribed)
        {
            _display = console.GetComponent<WorkstationLabels>();
            console.onVariablesChanged.AddListener(OnVariablesChanged);

            // Subscribe to the drag-start event on each slider.
            console.EnsureInit();
            if (console.levers != null)
            {
                foreach (var l in console.levers)
                    if (l != null) l.onDragBegin.AddListener(OnDragBegin);
            }

            _subscribed = true;
        }

        SyncAll();
    }

    void ConfigureAudioSource()
    {
        var src = GetComponent<AudioSource>();
        if (src == null) return;
        src.volume = volume;
        src.spatialBlend = spatialBlend;
        src.minDistance = minDistance;
        src.maxDistance = maxDistance;
        src.rolloffMode = AudioRolloffMode.Linear;
    }

    void OnDisable()
    {
        if (console != null && _subscribed)
        {
            console.onVariablesChanged.RemoveListener(OnVariablesChanged);
            _subscribed = false;
        }
    }

    void Start()
    {
        // SnowSoundSynthesizer.Awake sets audioSource.volume to 1.
        // Reapply the configured volume in Start after all Awake calls have finished.
        ConfigureAudioSource();

        float phase = randomizePhase ? Random.Range(0f, footstepInterval) : 0f;
        _nextStep = Time.time + phase;
        _lastStepTime = -99f;   // Allow the first drag to play a step immediately.
    }

    void Update()
    {
        if (!loopFootsteps) return;
        if (Time.time >= _nextStep)
        {
            Step();
        }
    }

    /// <summary>Play a footstep. Ignore repeated calls within 0.1 seconds so dragging does not keep restarting the attack.</summary>
    public void Step()
    {
        if (selected >= 0) return;
        if (Time.time - _lastStepTime < 0.1f) return;
        _lastStepTime = Time.time;
        _synth.TriggerFootstep();
        _nextStep = Time.time + footstepInterval;
    }

    /// <summary>Play one footstep when dragging begins.</summary>
    void OnDragBegin()
    {
        if (triggerOnDragBegin) Step();
    }

    // Update parameters on slider changes and optionally play an extra step.
    void OnVariablesChanged(float[] v)
    {
        if (selected >= 0) return;
        if (v == null || v.Length < 5) return;
        Apply(v);
        if (triggerOnDrag) Step();   // Off by default.
    }

    void Apply(float[] v)
    {
        _synth.SetDensity(Mathf.Lerp(densityRange.x, densityRange.y, Mathf.Clamp01(v[0])));
        _synth.SetMoisture(Mathf.Lerp(moistureRange.x, moistureRange.y, Mathf.Clamp01(v[1])));
        _synth.SetCompaction(Mathf.Lerp(compactionRange.x, compactionRange.y, Mathf.Clamp01(v[2])));
        _synth.SetCrystalSize(Mathf.Lerp(crystalRange.x, crystalRange.y, Mathf.Clamp01(v[3])));
        _synth.SetTemperature(Mathf.Lerp(temperatureRange.x, temperatureRange.y, Mathf.Clamp01(v[4])));
        if (_display != null) _display.ShowParameters(v, _synth);

        if (logParameterChanges)
        {
            Debug.Log($"[SnowSoundBinder] {name} → density={_synth.density:F0}  moisture={_synth.moisture:F2}  " +
                      $"compaction={_synth.compaction:F2}  crystal={_synth.crystalSize:F2}  temp={_synth.temperature:F1}°C  " +
                      $"| step={Mathf.Lerp(0.34f,0.21f, _synth.compaction*0.7f+Mathf.InverseLerp(50f,550f,_synth.density)*0.3f):F2}s");
        }
    }

    /// <summary>Read and apply the current console values without triggering another step.</summary>
    public void SyncAll()
    {
        if (_synth == null || console == null) return;
        var v = console.GetValues();
        if (v != null && v.Length >= 5) Apply(v);
    }

    /// <summary>Play one step manually. This can be bound to a button.</summary>
    public void StepOnce() => Step();

    /// <summary>Toggle looped playback.</summary>
    public void SetLooping(bool on) => loopFootsteps = on;

    // ────────────────────────────────────────────────────────────
    // In Play Mode, open the component context menu and select the five-preset demo.
    // It plays one step for each snow condition for comparison.
    // ────────────────────────────────────────────────────────────

    [ContextMenu("Demo - Cycle Through Five Presets")]
    void DemoPresetsMenu()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[SnowSoundBinder] Enter Play Mode to run the demo.");
            return;
        }
        StopAllCoroutines();
        StartCoroutine(DemoPresetsRoutine());
    }

    IEnumerator DemoPresetsRoutine()
    {
        string[] names = { "Fresh Snow (Loose)", "Compacted Snow", "Wet Snow (Sticky)", "Ice Break (Brittle Crust)", "Cold Dry Powder" };
        float[][] vals =
        {
            new[] { 0.20f, 0.10f, 0.08f, 0.30f, 0.75f },
            new[] { 0.75f, 0.25f, 0.55f, 0.50f, 0.40f },
            new[] { 0.70f, 0.90f, 0.45f, 0.55f, 0.15f },
            new[] { 0.90f, 0.35f, 0.95f, 0.80f, 0.20f },
            new[] { 0.15f, 0.02f, 0.10f, 0.15f, 0.98f },
        };

        Debug.Log("[SnowSoundBinder] Starting the five-preset snow demo.");
        for (int i = 0; i < names.Length; i++)
        {
            var v = vals[i];
            if (console != null) console.SetVariablesImmediate(v[0], v[1], v[2], v[3], v[4]);
            SyncAll();
            _lastStepTime = -99f;
            Step();
            Debug.Log($"[SnowSoundBinder] [{i + 1}/5] {names[i]}  " +
                      $"density={_synth.density:F0}  compaction={_synth.compaction:F2}  " +
                      $"moisture={_synth.moisture:F2}  temp={_synth.temperature:F1}℃");
            yield return new WaitForSeconds(1.8f);
        }
        Debug.Log("[SnowSoundBinder] Demo complete.");
    }


    // ────────────────────────────────────────────────────────────
    // Test presets are available from the SnowSoundBinder context menu in the Inspector.
    // Use them in Play Mode to compare the sounds of different snow conditions.
    // ────────────────────────────────────────────────────────────

    void ApplyPreset(string label, float density, float moisture, float compaction, float crystal, float temp)
    {
        if (console == null) { Debug.LogWarning("[SnowSoundBinder] Console is not ready."); return; }
        console.SetVariablesImmediate(density, moisture, compaction, crystal, temp);
        // Play one step immediately to preview the preset.
        _lastStepTime = -99f;
        Step();
        Debug.Log($"[SnowSoundBinder] Preset: {label} (sliders: {density:F2}/{moisture:F2}/{compaction:F2}/{crystal:F2}/{temp:F2})");
    }

    [ContextMenu("Preset 1 - Fresh Snow (Loose, Dry, Fluffy)")]
    void PresetFreshSnow() => ApplyPreset("Fresh Snow", 0.20f, 0.10f, 0.08f, 0.30f, 0.75f);

    [ContextMenu("Preset 2 - Compacted Snow (Packed Trail)")]
    void PresetCompactedSnow() => ApplyPreset("Compacted Snow", 0.75f, 0.25f, 0.55f, 0.50f, 0.40f);

    [ContextMenu("Preset 3 - Wet Snow (Sticky, Near Melting)")]
    void PresetWetSnow() => ApplyPreset("Wet Snow", 0.70f, 0.90f, 0.45f, 0.55f, 0.15f);

    [ContextMenu("Preset 4 - Ice Break (Brittle Crust)")]
    void PresetIceCrust() => ApplyPreset("Ice Break", 0.90f, 0.35f, 0.95f, 0.80f, 0.20f);

    [ContextMenu("Preset 5 - Cold Dry Powder (Crispest)")]
    void PresetColdPowder() => ApplyPreset("Cold Dry Powder", 0.15f, 0.02f, 0.10f, 0.15f, 0.98f);

    [ContextMenu("Test - Play One Footstep")]
    void MenuStepOnce() => Step();
}
