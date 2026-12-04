using UnityEngine;
using UnityEngine.Events;
using System;

/// <summary>
/// 一个工作台：把 5 条滑条的 0~1 值汇总成 5 个变量。
/// 挂在 GLB 导入后的 "Workstation_XX" 节点上。
/// levers 数组留空即可 —— Awake 会按名字自动找齐 5 条 Slider。
/// </summary>
public class WorkstationConsole : MonoBehaviour
{
    public const int SLIDER_COUNT = 5;

    [Header("五条滑条（按顺序对应变量 1~5）")]
    public SliderControl[] levers = new SliderControl[SLIDER_COUNT];

    [Header("变量名（仅用于调试输出）")]
    public string[] variableNames = { "Var1", "Var2", "Var3", "Var4", "Var5" };

    [Header("状态（运行时只读）")]
    [Range(0f, 1f)] public float var1 = 0.5f;
    [Range(0f, 1f)] public float var2 = 0.5f;
    [Range(0f, 1f)] public float var3 = 0.5f;
    [Range(0f, 1f)] public float var4 = 0.5f;
    [Range(0f, 1f)] public float var5 = 0.5f;

    [Header("事件")]
    /// <summary>参数：长度为 5 的变量数组（0~1）</summary>
    public UnityEvent<float[]> onVariablesChanged;

    [Tooltip("变化超过该阈值才触发事件，避免每帧都发")]
    public float eventThreshold = 0.005f;

    [Tooltip("在 Console 打印变量值（调试用）")]
    public bool logChanges = false;

    readonly float[] _values = new float[SLIDER_COUNT];
    readonly float[] _last = new float[SLIDER_COUNT];
    bool _hasLast;
    bool _inited;

    void Awake() => EnsureInit();

    /// <summary>幂等初始化：自动找齐 5 条滑条并订阅事件。可在 Awake 之外手动调用（测试用）。</summary>
    public void EnsureInit()
    {
        if (_inited) return;
        _inited = true;

        // 自动补齐：按名字排序取前 5 条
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
                Debug.LogWarning($"[WorkstationConsole] {name}: 只找到 {found.Length} 条滑条，需要 {SLIDER_COUNT} 条");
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

    /// <summary>返回当前 5 个变量的副本（直接从滑条实时读取，保证是最新值）</summary>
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

    /// <summary>读取指定序号的变量（0~4）</summary>
    public float GetValue(int index)
    {
        if (index < 0 || index >= SLIDER_COUNT) return 0f;
        return _values[index];
    }

    /// <summary>外部设定（带平滑）</summary>
    public void SetVariables(params float[] vals)
    {
        if (levers == null) return;
        for (int i = 0; i < SLIDER_COUNT && i < vals.Length; i++)
            if (levers.Length > i && levers[i] != null) levers[i].SetValue(vals[i]);
    }

    /// <summary>外部设定（立即生效，用于初始化）</summary>
    public void SetVariablesImmediate(params float[] vals)
    {
        if (levers == null) return;
        for (int i = 0; i < SLIDER_COUNT && i < vals.Length; i++)
            if (levers.Length > i && levers[i] != null) levers[i].SetValueImmediate(vals[i]);
        Broadcast();
    }
}
