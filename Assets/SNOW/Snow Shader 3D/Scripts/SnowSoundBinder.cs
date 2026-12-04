using UnityEngine;
using UnityEngine.Events;
using System.Collections;

/// <summary>
/// 把 WorkstationConsole 的 5 个滑条值桥接到 SnowSoundSynthesizer 的 5 个物理参数。
///
/// 滑条 → 参数映射（滑条均为 0~1）：
///   var1 → density     50 … 550  (kg/m³)
///   var2 → moisture    0  … 0.30
///   var3 → compaction  0  … 1
///   var4 → crystalSize 0  … 1
///   var5 → temperature -30… 0    (°C)
///
/// 发声策略：
///   loopFootsteps = true  → 每隔 footstepInterval 自动踩一步，推拉时能持续听到音色变化
///   triggerOnDrag = true  → 滑条一变就立即补一步，操作手感即时
/// </summary>
[RequireComponent(typeof(SnowSoundSynthesizer))]
[RequireComponent(typeof(AudioSource))]
public class SnowSoundBinder : MonoBehaviour
{
    [Header("数据源")]
    [Tooltip("留空会自动找同一工作台下的 WorkstationConsole")]
    public WorkstationConsole console;

    [Header("参数范围（滑条 0~1 映射到这里）")]
    public Vector2 densityRange     = new Vector2(50f, 550f);
    public Vector2 moistureRange    = new Vector2(0f, 0.30f);
    public Vector2 compactionRange  = new Vector2(0f, 1f);
    public Vector2 crystalRange     = new Vector2(0f, 1f);
    public Vector2 temperatureRange = new Vector2(-30f, 0f);

    [Header("发声")]
    [Tooltip("持续循环踩雪。默认关闭 —— 只在拖动滑条时响")]
    public bool loopFootsteps = false;
    [Tooltip("循环模式下两次脚步之间的秒数")]
    public float footstepInterval = 0.5f;
    [Tooltip("【已废弃】每次数值变化都触发。会导致脚步永远被重置在起音段，听起来音色不变")]
    public bool triggerOnDrag = false;
    [Tooltip("开始拖动某条滑条时响一次（推荐，配合 loopFootsteps=false 就是「拖一次响一声」）")]
    public bool triggerOnDragBegin = true;
    [Tooltip("启动时随机错开相位，避免 4 台同时响")]
    public bool randomizePhase = true;

    [Header("混音")]
    [Range(0f, 2f)] public float volume = 1.0f;
    [Tooltip("0=2D, 1=完全3D。建议 0.85 让声音跟着工作台定位")]
    [Range(0f, 1f)] public float spatialBlend = 0.85f;
    public float minDistance = 1.5f;
    public float maxDistance = 12f;

    [Header("调试")]
    public bool logParameterChanges = false;

    SnowSoundSynthesizer _synth;
    WorkstationLabels _display;
    AudioSource _src;
    float _nextStep;        // 循环模式的下次触发时间
    float _lastStepTime = -99f;   // 上次实际触发时间（防抖）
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
        console.GetComponent<WorkstationLabels>()?.ShowSnowType(region);
    }

    void AdjustProfile(SliderControl lever, float value)
    {
        int index = System.Array.IndexOf(console.levers, lever);
        if (index < 0 || index >= profiles[selected].Values.Length) return;
        profiles[selected].Adjust(index, value);
        Apply(profiles[selected].Values);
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

    /// <summary>幂等初始化：取组件、配 AudioSource、找到 console 并订阅。可手动调用（测试用）。</summary>
    public void EnsureInit()
    {
        if (_inited) return;
        _synth = GetComponent<SnowSoundSynthesizer>();
        _src = GetComponent<AudioSource>();
        if (_synth == null || _src == null)
        {
            Debug.LogWarning($"[SnowSoundBinder] {name}: 缺少 SnowSoundSynthesizer 或 AudioSource");
            return;
        }
        _inited = true;
        ConfigureAudioSource();

        if (console == null) console = GetComponentInParent<WorkstationConsole>();

        if (console != null && !_subscribed)
        {
            _display = console.GetComponent<WorkstationLabels>();
            console.onVariablesChanged.AddListener(OnVariablesChanged);

            // 订阅每条滑条的「拖动开始」事件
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
        // SnowSoundSynthesizer.Awake 会把 audioSource.volume 强制成 1f，
        // 这里在 Start（晚于所有 Awake）再覆盖一次，保证我们的音量生效。
        ConfigureAudioSource();

        float phase = randomizePhase ? Random.Range(0f, footstepInterval) : 0f;
        _nextStep = Time.time + phase;
        _lastStepTime = -99f;   // 允许第一次拖动立刻发声
    }

    void Update()
    {
        if (!loopFootsteps) return;
        if (Time.time >= _nextStep)
        {
            Step();
        }
    }

    /// <summary>触发一次脚步。0.1s 内重复调用会被忽略，避免拖动时把脚步不断重置在起音段。</summary>
    public void Step()
    {
        if (selected >= 0) return;
        if (Time.time - _lastStepTime < 0.1f) return;
        _lastStepTime = Time.time;
        _synth.TriggerFootstep();
        _nextStep = Time.time + footstepInterval;
    }

    /// <summary>拖动开始 → 响一次</summary>
    void OnDragBegin()
    {
        if (triggerOnDragBegin) Step();
    }

    // 滑条变化时：更新参数，可选立即补一步
    void OnVariablesChanged(float[] v)
    {
        if (selected >= 0) return;
        if (v == null || v.Length < 5) return;
        Apply(v);
        if (triggerOnDrag) Step();   // 默认 false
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

    /// <summary>从 console 读当前值并同步一次（不补脚步）</summary>
    public void SyncAll()
    {
        if (_synth == null || console == null) return;
        var v = console.GetValues();
        if (v != null && v.Length >= 5) Apply(v);
    }

    /// <summary>手动踩一步（可绑到按钮）</summary>
    public void StepOnce() => Step();

    /// <summary>开关循环发声</summary>
    public void SetLooping(bool on) => loopFootsteps = on;

    // ────────────────────────────────────────────────────────────
    //  音色对比演示：在 Play 模式下右键组件 → 「演示：循环 5 个预设」
    //  会依次播放 5 种雪况，每种响一声，方便直接听差异。
    // ────────────────────────────────────────────────────────────

    [ContextMenu("演示：循环 5 个预设（对比音色）")]
    void DemoPresetsMenu()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[SnowSoundBinder] 演示需要先按 Play");
            return;
        }
        StopAllCoroutines();
        StartCoroutine(DemoPresetsRoutine());
    }

    IEnumerator DemoPresetsRoutine()
    {
        string[] names = { "新雪(疏松)", "压实雪", "湿雪(发黏)", "冰壳(脆裂)", "极寒干粉" };
        float[][] vals =
        {
            new[] { 0.20f, 0.10f, 0.08f, 0.30f, 0.75f },
            new[] { 0.75f, 0.25f, 0.55f, 0.50f, 0.40f },
            new[] { 0.70f, 0.90f, 0.45f, 0.55f, 0.15f },
            new[] { 0.90f, 0.35f, 0.95f, 0.80f, 0.20f },
            new[] { 0.15f, 0.02f, 0.10f, 0.15f, 0.98f },
        };

        Debug.Log("[SnowSoundBinder] 开始循环演示 5 种雪况…");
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
        Debug.Log("[SnowSoundBinder] 演示结束");
    }


    // ────────────────────────────────────────────────────────────
    //  测试用预设：在 Inspector 里右键 SnowSoundBinder 组件即可选择
    //  （Play 模式下也能用，方便对比不同雪况的声音）
    // ────────────────────────────────────────────────────────────

    void ApplyPreset(string label, float density, float moisture, float compaction, float crystal, float temp)
    {
        if (console == null) { Debug.LogWarning("[SnowSoundBinder] console 未就绪"); return; }
        console.SetVariablesImmediate(density, moisture, compaction, crystal, temp);
        // 立刻响一声，方便直接听该预设的音色
        _lastStepTime = -99f;
        Step();
        Debug.Log($"[SnowSoundBinder] 预设 → {label}  (滑条 {density:F2}/{moisture:F2}/{compaction:F2}/{crystal:F2}/{temp:F2})");
    }

    [ContextMenu("预设 1：新雪（疏松·干燥·蓬松）")]
    void PresetFreshSnow() => ApplyPreset("新雪", 0.20f, 0.10f, 0.08f, 0.30f, 0.75f);

    [ContextMenu("预设 2：压实雪（踩实的雪道）")]
    void PresetCompactedSnow() => ApplyPreset("压实雪", 0.75f, 0.25f, 0.55f, 0.50f, 0.40f);

    [ContextMenu("预设 3：湿雪（接近融点·发黏）")]
    void PresetWetSnow() => ApplyPreset("湿雪", 0.70f, 0.90f, 0.45f, 0.55f, 0.15f);

    [ContextMenu("预设 4：冰壳（脆裂·咔嚓）")]
    void PresetIceCrust() => ApplyPreset("冰壳", 0.90f, 0.35f, 0.95f, 0.80f, 0.20f);

    [ContextMenu("预设 5：极寒干粉（最清脆）")]
    void PresetColdPowder() => ApplyPreset("极寒干粉", 0.15f, 0.02f, 0.10f, 0.15f, 0.98f);

    [ContextMenu("测试：踩一步")]
    void MenuStepOnce() => Step();
}
