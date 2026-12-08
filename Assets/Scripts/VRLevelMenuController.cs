using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR;
using TMPro;

/// <summary>
/// Toggles a VR world-space level-select & restart menu when pressing the Left Controller Menu button.
/// Supports Meta XR SDK (OVRInput.Button.Start), Unity XR (CommonUsages.menuButton on LeftHand),
/// and an optional keyboard fallback key for Editor testing.
/// </summary>
public class VRLevelMenuController : MonoBehaviour
{
    [Serializable]
    public class LevelSlot
    {
        [Tooltip("Text displayed on the button.")]
        public string displayName = "Level";

        [Tooltip("Exact scene name (must be added to File > Build Settings). Leave empty to configure later.")]
        public string sceneName = "";

        public Button button;
        public TextMeshProUGUI labelText;
    }

    [Header("Panel Root")]
    [Tooltip("Root GameObject of the world-space menu canvas/panel.")]
    public GameObject panelRoot;

    [Tooltip("Whether the panel starts visible when the scene loads.")]
    public bool showOnStart = false;

    [Header("Placement In Front Of Player")]
    [Tooltip("Camera used to position the panel when opened. Auto-uses Camera.main if empty.")]
    public Camera targetCamera;
    public float distanceFromCamera = 1.4f;
    public float heightOffset = -0.05f;

    [Header("Level Switch Buttons (Configure Scene Names Here)")]
    public LevelSlot[] levelSlots = new LevelSlot[]
    {
        new LevelSlot { displayName = "Level 1", sceneName = "" },
        new LevelSlot { displayName = "Level 2", sceneName = "" },
        new LevelSlot { displayName = "Level 3", sceneName = "" },
    };

    [Header("Action Buttons")]
    public Button restartButton;
    public Button closeButton;

    [Header("Input")]
    [Tooltip("Allow pressing M on the keyboard to toggle the menu in Editor/Desktop testing.")]
    public bool allowKeyboardFallback = true;

    [Header("Transition & Animation")]
    [Tooltip("Delay in seconds before loading the scene so the button click SFX can play cleanly.")]
    public float loadSceneDelay = 0.18f;
    public bool animateToggle = true;
    public float animDuration = 0.18f;
    [Range(0.5f, 1f)]
    public float startScaleRatio = 0.85f;

    [Header("UI Audio")]
    public AudioSource audioSource;
    public AudioClip panelOpenClip;
    public AudioClip panelCloseClip;
    public AudioClip levelButtonClickClip;
    public AudioClip restartButtonClickClip;
    public AudioClip buttonHoverClip;
    [Range(0f, 1f)] public float sfxVolume = 1f;
    [Range(0f, 1f)] public float hoverVolume = 0.5f;

    bool _isOpen;
    bool _isTransitioning;
    bool _wasXrMenuPressed;
    Vector3 _baseScale = Vector3.one;
    CanvasGroup _canvasGroup;
    Coroutine _animRoutine;

    void Awake()
    {
        EnsureAudioSource();

        if (panelRoot != null)
        {
            _baseScale = panelRoot.transform.localScale;
            _canvasGroup = panelRoot.GetComponent<CanvasGroup>();
            if (_canvasGroup == null)
                _canvasGroup = panelRoot.AddComponent<CanvasGroup>();
        }
    }

    void Start()
    {
        BindButtons();
        ApplyLevelLabels();

        _isOpen = showOnStart;
        if (panelRoot != null)
        {
            panelRoot.SetActive(_isOpen);
            if (_isOpen)
                PlacePanelInFrontOfCamera();
        }
    }

    void OnValidate()
    {
        ApplyLevelLabels();
    }

    void Update()
    {
        if (WasLeftMenuPressedThisFrame())
        {
            ToggleMenu();
        }
    }

    void OnDestroy()
    {
        UnbindButtons();
    }

    /// <summary>
    /// Toggles the level menu panel open or closed.
    /// </summary>
    public void ToggleMenu()
    {
        if (_isTransitioning) return;

        if (_isOpen)
            CloseMenu();
        else
            OpenMenu();
    }

    /// <summary>
    /// Opens the menu panel in front of the player and plays the open sound.
    /// </summary>
    public void OpenMenu()
    {
        if (panelRoot == null || _isOpen || _isTransitioning) return;

        _isOpen = true;
        PlacePanelInFrontOfCamera();
        panelRoot.SetActive(true);
        PlaySfx(panelOpenClip, sfxVolume);

        if (animateToggle)
        {
            if (_animRoutine != null) StopCoroutine(_animRoutine);
            _animRoutine = StartCoroutine(AnimatePanel(opening: true));
        }
        else
        {
            panelRoot.transform.localScale = _baseScale;
            if (_canvasGroup != null) _canvasGroup.alpha = 1f;
        }
    }

    /// <summary>
    /// Closes the menu panel and plays the close sound.
    /// </summary>
    public void CloseMenu()
    {
        if (panelRoot == null || !_isOpen || _isTransitioning) return;

        _isOpen = false;
        PlaySfx(panelCloseClip, sfxVolume);

        if (animateToggle)
        {
            if (_animRoutine != null) StopCoroutine(_animRoutine);
            _animRoutine = StartCoroutine(AnimatePanel(opening: false));
        }
        else
        {
            panelRoot.SetActive(false);
        }
    }

    /// <summary>
    /// Loads a configured level slot by index.
    /// </summary>
    public void LoadLevelByIndex(int index)
    {
        if (_isTransitioning) return;
        if (levelSlots == null || index < 0 || index >= levelSlots.Length) return;

        string targetScene = levelSlots[index].sceneName?.Trim();
        if (string.IsNullOrEmpty(targetScene))
        {
            Debug.LogWarning($"[VRLevelMenuController] Level slot {index + 1} ('{levelSlots[index].displayName}') has an empty sceneName. Please fill in the scene name in the Inspector.");
            PlaySfx(panelCloseClip, sfxVolume);
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(targetScene))
        {
            Debug.LogWarning($"[VRLevelMenuController] Scene '{targetScene}' cannot be loaded. Check the spelling and make sure it is added to File > Build Settings.");
            PlaySfx(panelCloseClip, sfxVolume);
            return;
        }

        StartCoroutine(LoadSceneAfterSfx(targetScene, levelButtonClickClip));
    }

    /// <summary>
    /// Reloads the currently active scene.
    /// </summary>
    public void RestartCurrentLevel()
    {
        if (_isTransitioning) return;

        string activeScene = SceneManager.GetActiveScene().name;
        if (string.IsNullOrEmpty(activeScene))
        {
            Debug.LogWarning("[VRLevelMenuController] Active scene has no name and cannot be reloaded by name.");
            return;
        }

        StartCoroutine(LoadSceneAfterSfx(activeScene, restartButtonClickClip));
    }

    bool WasLeftMenuPressedThisFrame()
    {
        // 1. Meta XR SDK (Left Touch Controller Menu button = OVRInput.Button.Start)
        if (OVRInput.GetDown(OVRInput.Button.Start))
            return true;

        // 2. Unity XR InputDevices fallback (OpenXR LeftHand menuButton)
        bool xrMenuNow = false;
        UnityEngine.XR.InputDevice leftHand = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (leftHand.isValid)
            leftHand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.menuButton, out xrMenuNow);

        bool xrPressedThisFrame = xrMenuNow && !_wasXrMenuPressed;
        _wasXrMenuPressed = xrMenuNow;
        if (xrPressedThisFrame)
            return true;

        // 3. Keyboard fallback for Editor/Desktop testing
        if (allowKeyboardFallback)
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.mKey.wasPressedThisFrame)
                return true;
#else
            if (Input.GetKeyDown(KeyCode.M))
                return true;
#endif
        }

        return false;
    }

    void PlacePanelInFrontOfCamera()
    {
        if (panelRoot == null) return;

        Camera cam = targetCamera != null ? targetCamera : Camera.main;
        if (cam == null) return;

        Vector3 forward = cam.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f)
            forward = Vector3.forward;
        forward.Normalize();

        Vector3 targetPos = cam.transform.position + forward * distanceFromCamera + Vector3.up * heightOffset;
        Quaternion targetRot = Quaternion.LookRotation(forward, Vector3.up);

        panelRoot.transform.SetPositionAndRotation(targetPos, targetRot);
    }

    IEnumerator AnimatePanel(bool opening)
    {
        float duration = Mathf.Max(0.01f, animDuration);
        float elapsed = 0f;

        Vector3 fromScale = opening ? _baseScale * startScaleRatio : _baseScale;
        Vector3 toScale = opening ? _baseScale : _baseScale * startScaleRatio;
        float fromAlpha = opening ? 0f : 1f;
        float toAlpha = opening ? 1f : 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = 1f - Mathf.Pow(1f - t, 3f);

            panelRoot.transform.localScale = Vector3.LerpUnclamped(fromScale, toScale, eased);
            if (_canvasGroup != null)
                _canvasGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, eased);

            yield return null;
        }

        panelRoot.transform.localScale = toScale;
        if (_canvasGroup != null)
            _canvasGroup.alpha = toAlpha;

        if (!opening)
            panelRoot.SetActive(false);

        _animRoutine = null;
    }

    IEnumerator LoadSceneAfterSfx(string sceneName, AudioClip clickClip)
    {
        _isTransitioning = true;
        PlaySfx(clickClip, sfxVolume);

        if (loadSceneDelay > 0f)
            yield return new WaitForSecondsRealtime(loadSceneDelay);

        SceneManager.LoadScene(sceneName);
    }

    void BindButtons()
    {
        if (levelSlots != null)
        {
            for (int i = 0; i < levelSlots.Length; i++)
            {
                int capturedIndex = i;
                Button btn = levelSlots[i].button;
                if (btn == null) continue;

                btn.onClick.AddListener(() => LoadLevelByIndex(capturedIndex));
                RegisterHoverSound(btn);
            }
        }

        if (restartButton != null)
        {
            restartButton.onClick.AddListener(RestartCurrentLevel);
            RegisterHoverSound(restartButton);
        }

        if (closeButton != null)
        {
            closeButton.onClick.AddListener(CloseMenu);
            RegisterHoverSound(closeButton);
        }
    }

    void UnbindButtons()
    {
        if (levelSlots != null)
        {
            for (int i = 0; i < levelSlots.Length; i++)
            {
                if (levelSlots[i].button != null)
                    levelSlots[i].button.onClick.RemoveAllListeners();
            }
        }

        if (restartButton != null)
            restartButton.onClick.RemoveListener(RestartCurrentLevel);

        if (closeButton != null)
            closeButton.onClick.RemoveListener(CloseMenu);
    }

    void ApplyLevelLabels()
    {
        if (levelSlots == null) return;
        for (int i = 0; i < levelSlots.Length; i++)
        {
            var slot = levelSlots[i];
            if (slot != null && slot.labelText != null && !string.IsNullOrEmpty(slot.displayName))
                slot.labelText.text = slot.displayName;
        }
    }

    void RegisterHoverSound(Button button)
    {
        if (button == null || buttonHoverClip == null) return;

        var trigger = button.GetComponent<EventTrigger>();
        if (trigger == null)
            trigger = button.gameObject.AddComponent<EventTrigger>();

        // Avoid duplicate PointerEnter entries if Start runs more than once
        for (int i = 0; i < trigger.triggers.Count; i++)
        {
            if (trigger.triggers[i].eventID == EventTriggerType.PointerEnter)
                return;
        }

        var entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        entry.callback.AddListener(_ => PlaySfx(buttonHoverClip, hoverVolume));
        trigger.triggers.Add(entry);
    }

    void EnsureAudioSource()
    {
        if (audioSource != null) return;

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();

        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
    }

    void PlaySfx(AudioClip clip, float volume)
    {
        if (clip == null) return;
        EnsureAudioSource();
        audioSource.PlayOneShot(clip, volume);
    }
}
