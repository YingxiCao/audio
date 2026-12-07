using UnityEngine;

// Attach to a stationary object (e.g. SnowManager), not the tracked camera.
// Uses the existing VRSnowFootsteps.FootstepQueued event; no shader changes.
[DisallowMultipleComponent]
public sealed class SnowFootstepAudio : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private VRSnowFootsteps _footsteps;
    [SerializeField] private SnowSoundBinder _workstation;

    public void SelectSurface(int region)
    {
        StopStep();
        if (_workstation != null) _workstation.SelectSurface(region);
    }
    [Tooltip("Optional AudioSource prefab with Steam Audio Source and Spatialize enabled. Leave empty for standard Unity 3D audio.")]
    [SerializeField] private AudioSource _sourcePrefab;

    [Header("Footstep clips (one clip per step)")]
    [SerializeField] private AudioClip[] _freshSnow;
    [SerializeField] private AudioClip[] _compactedSnow;
    [SerializeField] private AudioClip[] _iceBreak;
    [SerializeField] private AudioClip[] _wetSnow;

    [Header("Volume and variation")]
    [SerializeField, Range(0f, 1f)] private float _masterVolume = .8f;
    [SerializeField] private Vector2 _volumeVariation = new Vector2(.9f, 1f);
    [SerializeField] private Vector2 _pitchRange = new Vector2(.95f, 1.05f);
    [Tooltip("X = Fresh, Y = Compacted, Z = Ice, W = Wet.")]
    [SerializeField] private Vector4 _regionVolumes = Vector4.one;
    [Header("Playback (one footstep at a time)")]
    [Tooltip("Maximum real-time duration of a single footstep, even if the assigned recording is longer.")]
    [SerializeField, Min(.05f)] private float _maxStepDuration = .45f;
    [Tooltip("Start time within long recordings. Use 0 for individual footstep clips.")]
    [SerializeField, Min(0f)] private float _clipStartSeconds = 0f;
    [Tooltip("Fade out the end of the footstep to avoid a hard cut at the duration limit.")]
    [SerializeField, Min(0f)] private float _fadeOutSeconds = .035f;
    [Header("3D sound")]
    [SerializeField, Min(.01f)] private float _minDistance = 1.5f;
    [SerializeField, Min(.01f)] private float _maxDistance = 12f;
    [SerializeField] private float _heightOffset = .05f;
    [SerializeField] private bool _debugAudio;

    private GameObject _audioRoot;
    private AudioSource _voice;
    private double _endTime;
    private float _stepVolume;
    private bool _stepPlaying;
    private readonly AudioClip[] _lastClip = new AudioClip[4];
    private readonly bool[] _warned = new bool[4];
    private VRSnowFootsteps _subscribed;
    private static readonly string[] RegionNames = { "Fresh Snow", "Compacted Snow", "Ice Break", "Wet Snow" };

    private void OnEnable()
    {
        if (_footsteps == null) _footsteps = GetComponent<VRSnowFootsteps>();
        if (_footsteps == null)
        {
            Debug.LogError("SnowFootstepAudio: assign the VRSnowFootsteps component.", this);
            enabled = false;
            return;
        }
        if (_voice == null) CreateVoice();
        else _audioRoot.SetActive(true);
        _subscribed = _footsteps;
        _subscribed.FootstepQueued += PlayFootstep;
    }

    private void OnDisable()
    {
        if (_subscribed != null) _subscribed.FootstepQueued -= PlayFootstep;
        _subscribed = null;
        StopStep();
        if (_audioRoot != null) _audioRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        if (_audioRoot != null) Destroy(_audioRoot);
    }

    private void CreateVoice()
    {
        _audioRoot = new GameObject(name + " - Footstep Audio");
        // Keep the source in world space, rather than following the headset.
        if (gameObject.scene.IsValid() && gameObject.scene.isLoaded)
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(_audioRoot, gameObject.scene);
        _audioRoot.SetActive(false);
        if (_sourcePrefab != null)
            _voice = Instantiate(_sourcePrefab, _audioRoot.transform);
        else
        {
            var obj = new GameObject();
            obj.transform.SetParent(_audioRoot.transform, false);
            _voice = obj.AddComponent<AudioSource>();
        }
        _voice.gameObject.name = "Snow Step Voice";
        _voice.enabled = true;
        _voice.gameObject.SetActive(true);
        _voice.playOnAwake = false;
        _voice.loop = false;
        _voice.clip = null;
        _voice.spatialBlend = 1f;
        _voice.dopplerLevel = 0f;
        _voice.rolloffMode = AudioRolloffMode.Logarithmic;
        _voice.minDistance = Mathf.Max(.01f, _minDistance);
        _voice.maxDistance = Mathf.Max(_voice.minDistance, _maxDistance);
        // Preserve prefab spatialize, mixer output and plugin components.
        _audioRoot.SetActive(true);
    }

    private AudioClip[] GetClips(int region)
    {
        switch (region)
        {
            case 0: return _freshSnow;
            case 1: return _compactedSnow;
            case 2: return _iceBreak;
            case 3: return _wetSnow;
            default: return null;
        }
    }

    private AudioClip PickClip(int region)
    {
        AudioClip[] clips = GetClips(region);
        if (clips == null) return null;
        AudioClip fallback = null;
        AudioClip selected = null;
        int count = 0;
        foreach (AudioClip clip in clips)
        {
            if (clip == null) continue;
            fallback = clip;
            if (clip == _lastClip[region]) continue;
            // Uniform reservoir sampling among eligible slots; no allocation.
            count++;
            if (Random.Range(0, count) == 0) selected = clip;
        }
        return selected != null ? selected : fallback;
    }

    private void StopStep()
    {
        if (_workstation != null)
        {
            _workstation.StopGroundStep();
            _workstation.StopPreview();
        }
        if (_voice != null)
        {
            _voice.Stop();
            _voice.loop = false;
        }
        _stepPlaying = false;
    }

    // Called by the snow-mode switch so an old surface's sound cannot linger.
    public void StopCurrentStep() => StopStep();

    public void PreviewOriginal(int region, Vector3 buttonPosition)
    {
        if (!isActiveAndEnabled || region < 0 || region >= 4) return;
        StopStep();
        if (_workstation != null)
        {
            _workstation.PreviewAnswer(region, buttonPosition);
            return;
        }
        if (_voice == null) return;
        AudioClip clip = PickClip(region);
        if (clip == null) return;
        _voice.transform.position = buttonPosition;
        _voice.clip = clip;
        _voice.pitch = 1f;
        _voice.time = 0f;
        _voice.loop = clip.length < 3f;
        _stepVolume = Mathf.Clamp01(_masterVolume * _regionVolumes[region]);
        _voice.volume = _stepVolume;
        double start = AudioSettings.dspTime + .05;
        _endTime = start + 3.0;
        _voice.PlayScheduled(start);
        _voice.SetScheduledEndTime(_endTime);
        _stepPlaying = true;
    }

    private void Update()
    {
        if (!_stepPlaying || _voice == null) return;
        double remaining = _endTime - AudioSettings.dspTime;
        if (remaining <= 0.0)
        {
            StopStep();
            return;
        }
        if (_fadeOutSeconds > 0f)
            _voice.volume = _stepVolume * Mathf.Clamp01((float)(remaining / _fadeOutSeconds));
    }

    private static float RandomBetween(Vector2 range, float min, float max)
    {
        float a = Mathf.Clamp(Mathf.Min(range.x, range.y), min, max);
        float b = Mathf.Clamp(Mathf.Max(range.x, range.y), min, max);
        return Random.Range(a, b);
    }

    private void PlayFootstep(Vector3 point, int region, bool isLeft)
    {
        if (_stepPlaying && AudioSettings.dspTime < _endTime) return;
        if (region < 0 || region >= 4 || _voice == null) return;
        // Never let a previous footstep continue under the new one, including
        // when crossing into a region that has not been assigned a clip yet.
        StopStep();
        Vector3 position = point + Vector3.up * _heightOffset;
        _stepVolume = Mathf.Clamp01(_masterVolume * Mathf.Clamp01(_regionVolumes[region]) * RandomBetween(_volumeVariation, 0f, 1f));
        if (_workstation != null && _workstation.TryPlayGroundStep(region, position, _stepVolume)) return;
        AudioClip clip = PickClip(region);
        if (clip == null)
        {
            if (!_warned[region])
            {
                Debug.LogWarning("SnowFootstepAudio: no clips for " + RegionNames[region], this);
                _warned[region] = true;
            }
            return;
        }
        _warned[region] = false;
        if (!_audioRoot.activeSelf) _audioRoot.SetActive(true);
        _voice.transform.position = position;
        _voice.clip = clip;
        _voice.pitch = RandomBetween(_pitchRange, .1f, 3f);
        _voice.volume = _stepVolume;
        float start = Mathf.Clamp(_clipStartSeconds, 0f, Mathf.Max(0f, clip.length - .05f));
        _voice.time = start;
        float duration = Mathf.Min(Mathf.Max(.05f, _maxStepDuration), (clip.length - start) / _voice.pitch);
        _endTime = AudioSettings.dspTime + duration;
        _stepPlaying = true;
        _voice.Play();
        _lastClip[region] = clip;
        if (_debugAudio)
            Debug.Log($"Snow audio {(isLeft ? "L" : "R")}: {RegionNames[region]} / {clip.name} at {point}", this);
    }
}
