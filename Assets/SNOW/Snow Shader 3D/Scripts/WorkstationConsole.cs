using UnityEngine;
using UnityEngine.Events;
using System;

/// <summary>
/// Collect the five normalized slider values for one workstation.
/// Attach to the Workstation_XX node of the imported GLB.
/// Leave levers empty to find all five sliders by name in Awake.
/// </summary>
public class WorkstationConsole : MonoBehaviour
{
    public const int SLIDER_COUNT = 5;

    [Header("Sliders (Variables 1 to 5 in Order)")]
    public SliderControl[] levers = new SliderControl[SLIDER_COUNT];

    [Header("Variable Names (Debug Output)")]
    public string[] variableNames = { "Var1", "Var2", "Var3", "Var4", "Var5" };

    [Header("State (Read-Only at Runtime)")]
    [Range(0f, 1f)] public float var1 = 0.5f;
    [Range(0f, 1f)] public float var2 = 0.5f;
    [Range(0f, 1f)] public float var3 = 0.5f;
    [Range(0f, 1f)] public float var4 = 0.5f;
    [Range(0f, 1f)] public float var5 = 0.5f;

    [Header("Events")]
    /// <summary>Receives an array of five values ranging from 0 to 1.</summary>
    public UnityEvent<float[]> onVariablesChanged;

    [Tooltip("Fire the event only when a value changes by more than this threshold.")]
    public float eventThreshold = 0.005f;

    [Tooltip("Log the variable values to the Unity Console for debugging.")]
    public bool logChanges = false;

    readonly float[] _values = new float[SLIDER_COUNT];
    readonly float[] _last = new float[SLIDER_COUNT];
    bool _hasLast;
    bool _inited;

    void Awake() => EnsureInit();

    /// <summary>Initialize once by finding the five sliders and subscribing to their events. Tests can call this outside Awake.</summary>
    public void EnsureInit()
    {
        if (_inited) return;
        _inited = true;

        // Fill the array with the first five sliders sorted by name.
        if (levers == null || levers.Length < SLIDER_COUNT || levers[0] == null)
        {
            var found = GetComponentsInChildren<SliderControl>(true);
            if (found.Length >= SLIDER_COUNT)
            {
                Array.Sort(found, (a, b) =>
                    string.Compare(a.name, b.name, StringComparison.Ordinal));
                levers = new SliderControl[SLIDER_COUNT];
                for (int i = 0; i < SLIDER_COUNT; i++) levers[i] = found[i];
            }
            else if (found.Length > 0)
            {
                Debug.LogWarning($"[WorkstationConsole] {name}: Found {found.Length} sliders. Expected {SLIDER_COUNT}.");
            }
        }

        foreach (var l in levers)
            if (l != null) l.onValueChanged.AddListener(_ => Broadcast());

        for (int i = 0; i < SLIDER_COUNT; i++) _last[i] = -1f;
    }

    void Update()
    {
        if (levers == null) return;

        for (int i = 0; i < SLIDER_COUNT; i++)
            _values[i] = (levers.Length > i && levers[i] != null) ? levers[i].value : 0f;

        var1 = _values[0]; var2 = _values[1]; var3 = _values[2];
        var4 = _values[3]; var5 = _values[4];

        if (!_hasLast) { _hasLast = true; Array.Copy(_values, _last, SLIDER_COUNT); return; }

        float sq = 0f;
        for (int i = 0; i < SLIDER_COUNT; i++)
        {
            float d = _values[i] - _last[i];
            sq += d * d;
        }

        if (sq > eventThreshold * eventThreshold)
        {
            Array.Copy(_values, _last, SLIDER_COUNT);
            onVariablesChanged?.Invoke(GetValues());
            if (logChanges) Log();
        }
    }

    void Broadcast()
    {
        onVariablesChanged?.Invoke(GetValues());
        if (logChanges) Log();
    }

    void Log()
    {
        var parts = new string[SLIDER_COUNT];
        for (int i = 0; i < SLIDER_COUNT; i++)
        {
            string n = (variableNames != null && variableNames.Length > i) ? variableNames[i] : $"Var{i + 1}";
            parts[i] = $"{n}={_values[i]:F2}";
        }
        Debug.Log($"[{name}] " + string.Join("  ", parts));
    }

    /// <summary>Return a copy of the five current values read directly from the sliders.</summary>
    public float[] GetValues()
    {
        for (int i = 0; i < SLIDER_COUNT; i++)
        {
            if (levers != null && levers.Length > i && levers[i] != null)
                _values[i] = levers[i].value;
        }
        var copy = new float[SLIDER_COUNT];
        Array.Copy(_values, copy, SLIDER_COUNT);
        return copy;
    }

    /// <summary>Read a variable by index (0 to 4).</summary>
    public float GetValue(int index)
    {
        if (index < 0 || index >= SLIDER_COUNT) return 0f;
        return _values[index];
    }

    /// <summary>Set a value with smoothing.</summary>
    public void SetVariables(params float[] vals)
    {
        if (levers == null) return;
        for (int i = 0; i < SLIDER_COUNT && i < vals.Length; i++)
            if (levers.Length > i && levers[i] != null) levers[i].SetValue(vals[i]);
    }

    /// <summary>Set a value immediately during initialization.</summary>
    public void SetVariablesImmediate(params float[] vals)
    {
        if (levers == null) return;
        for (int i = 0; i < SLIDER_COUNT && i < vals.Length; i++)
            if (levers.Length > i && levers[i] != null) levers[i].SetValueImmediate(vals[i]);
        Broadcast();
    }
}
