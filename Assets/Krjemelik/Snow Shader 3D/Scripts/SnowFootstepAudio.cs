using UnityEngine;

// Attach to a stationary object (e.g. SnowManager), not the tracked camera.
// Uses the existing VRSnowFootsteps.FootstepQueued event; no shader changes.
[DisallowMultipleComponent]
public sealed class SnowFootstepAudio : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private VRSnowFootsteps _footsteps;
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
    [Header("3D sound")]
    [SerializeField, Min(1)] private int _poolSize = 8;
    [SerializeField, Min(.01f)] private float _minDistance = 1.5f;
    [SerializeField, Min(.01f)] private float _maxDistance = 12f;
    [SerializeField] private float _heightOffset = .05f;
    [SerializeField] private bool _debugAudio;

    private GameObject _poolRoot;
    private AudioSource[] _voices;
    private double[] _started;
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
        if (_voices == null) CreatePool();
        else _poolRoot.SetActive(true);
        _subscribed = _footsteps;
        _subscribed.FootstepQueued += PlayFootstep;
    }

    private void OnDisable()
    {
        if (_subscribed != null) _subscribed.FootstepQueued -= PlayFootstep;
        _subscribed = null;
        if (_voices != null)
            foreach (AudioSource voice in _voices)
                if (voice != null) voice.Stop();
        if (_poolRoot != null) _poolRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        if (_poolRoot != null) Destroy(_poolRoot);
    }

    private void CreatePool()
    {
        _poolRoot = new GameObject(name + " - Footstep Audio Pool");
        // World-stationary root: previously played sounds do not follow the player.
        // Keep it in the same scene as the owner (including additive scenes).
        if (gameObject.scene.IsValid() && gameObject.scene.isLoaded)
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(_poolRoot, gameObject.scene);
        _poolRoot.SetActive(false);
        int count = Mathf.Clamp(_poolSize, 1, 32);
        _voices = new AudioSource[count];
        _started = new double[count];
        for (int i = 0; i < count; i++)
        {
            AudioSource voice;
            if (_sourcePrefab != null)
                voice = Instantiate(_sourcePrefab, _poolRoot.transform);
            else
            {
                var obj = new GameObject();
                obj.transform.SetParent(_poolRoot.transform, false);
                voice = obj.AddComponent<AudioSource>();
            }
            voice.gameObject.name = "Snow Step Voice " + i;
            voice.enabled = true;
            voice.gameObject.SetActive(true);
            voice.playOnAwake = false;
            voice.loop = false;
            voice.clip = null;
            voice.spatialBlend = 1f;
            voice.dopplerLevel = 0f;
            voice.rolloffMode = AudioRolloffMode.Logarithmic;
            voice.minDistance = Mathf.Max(.01f, _minDistance);
            voice.maxDistance = Mathf.Max(voice.minDistance, _maxDistance);
            // Preserve prefab spatialize, mixer output and plugin components.
            _voices[i] = voice;
        }
        _poolRoot.SetActive(true);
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

    private int GetVoice()
    {
        int oldest = 0;
        for (int i = 0; i < _voices.Length; i++)
        {
            if (!_voices[i].isPlaying) return i;
            if (_started[i] < _started[oldest]) oldest = i;
        }
        return oldest;
    }

    private static float RandomBetween(Vector2 range, float min, float max)
    {
        float a = Mathf.Clamp(Mathf.Min(range.x, range.y), min, max);
        float b = Mathf.Clamp(Mathf.Max(range.x, range.y), min, max);
        return Random.Range(a, b);
    }

    private void PlayFootstep(Vector3 point, int region, bool isLeft)
    {
        if (region < 0 || region >= 4 || _voices == null) return;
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
        if (!_poolRoot.activeSelf) _poolRoot.SetActive(true);
        int index = GetVoice();
        AudioSource voice = _voices[index];
        voice.Stop();
        voice.transform.position = point + Vector3.up * _heightOffset;
        voice.clip = clip;
        voice.pitch = RandomBetween(_pitchRange, .1f, 3f);
        voice.volume = Mathf.Clamp01(_masterVolume * Mathf.Clamp01(_regionVolumes[region]) * RandomBetween(_volumeVariation, 0f, 1f));
        voice.Play();
        _started[index] = AudioSettings.dspTime;
        _lastClip[region] = clip;
        if (_debugAudio)
            Debug.Log($"Snow audio {(isLeft ? "L" : "R")}: {RegionNames[region]} / {clip.name} at {point}", this);
    }
}
