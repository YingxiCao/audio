using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;
#if ENABLE_INPUT_SYSTEM && (UNITY_EDITOR || UNITY_STANDALONE)
using Oculus.Interaction;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Reusable VR intro guide and world-space interaction hint manager for each Exhibit scene.
/// - Displays an intro overview panel when entering the scene; players can dismiss it via the close button.
/// - Manages fixed-position world-space interaction hint cards that can be freely moved in the Scene view.
/// </summary>
public class ExhibitGuideManager : MonoBehaviour
{
    [Header("Intro Panel")]
    [Tooltip("Root GameObject of the intro guide panel (with Canvas).")]
    public GameObject introPanel;
    public TextMeshProUGUI titleText;
    public TextMeshProUGUI bodyText;
    public Button closeButton;

    [Header("Intro Content (Editable per Scene)")]
    public string exhibitTitle = "EXHIBIT 1 : SNOW ACOUSTICS";
    [TextArea(4, 10)]
    public string exhibitDescription =
        "Welcome to Exhibit 1!\n\n" +
        "1. Walk around on the snow terrain to hear real-time footstep acoustics.\n" +
        "2. Use the Snow Workstation sliders to design your own snow sound (density, moisture, compaction, crystal size, temperature).";

    [Header("Intro Placement")]
    [Tooltip("If enabled, places the intro panel in front of the main camera on Start.")]
    public bool placeInFrontOfCameraOnStart = false;
    public float distanceFromCamera = 1.8f;
    public float heightOffset = -0.05f;

    [Header("World-Space Interaction Hints")]
    [Tooltip("Parent container holding all movable interaction hint cards.")]
    public GameObject hintsContainer;
    [Tooltip("false = show hints immediately on start; true = show hints after closing the intro panel.")]
    public bool showHintsAfterIntroClosed = false;

    [Header("Show / Close Animation")]
    public bool animateIntro = true;
    [Tooltip("Duration of the opening animation in seconds.")]
    public float openAnimDuration = 0.45f;
    [Tooltip("Duration of the closing animation in seconds.")]
    public float closeAnimDuration = 0.22f;
    [Range(0.5f, 1f)]
    public float startScaleRatio = 0.80f;
    [Tooltip("Vertical slide-up offset in meters during the opening animation.")]
    public float slideUpOffset = 0.08f;

    [Header("Audio")]
    public AudioSource audioSource;
    public AudioClip closeButtonClip;
    [Range(0f, 1f)] public float clickVolume = 1f;

    [Header("Events")]
    public UnityEvent onIntroClosed;

    Vector3 _introBaseScale;
    Vector3 _introBasePos;
    CanvasGroup _introCanvasGroup;
    Coroutine _animRoutine;
    bool _closing;

    void Awake()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
                audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        if (introPanel != null)
        {
            _introBaseScale = introPanel.transform.localScale;
            _introBasePos = introPanel.transform.position;
            _introCanvasGroup = introPanel.GetComponent<CanvasGroup>();
            if (_introCanvasGroup == null)
                _introCanvasGroup = introPanel.AddComponent<CanvasGroup>();
        }
    }

    void Start()
    {
        if (titleText != null && !string.IsNullOrEmpty(exhibitTitle))
            titleText.text = exhibitTitle;

        if (bodyText != null && !string.IsNullOrEmpty(exhibitDescription))
            bodyText.text = exhibitDescription;

        if (closeButton != null)
            closeButton.onClick.AddListener(CloseIntro);

        if (hintsContainer != null)
            hintsContainer.SetActive(!showHintsAfterIntroClosed);

        if (introPanel != null)
            ShowIntro();
    }

    void OnDestroy()
    {
        if (closeButton != null)
            closeButton.onClick.RemoveListener(CloseIntro);
    }

#if ENABLE_INPUT_SYSTEM && (UNITY_EDITOR || UNITY_STANDALONE)
    Button _mouseDownHint;

    // The Meta canvas module sends XR pointer events. Route desktop clicks on the hint buttons as well.
    void Update()
    {
        var mouse = Mouse.current;
        if (mouse == null || hintsContainer == null || !hintsContainer.activeInHierarchy ||
            !(EventSystem.current?.currentInputModule is PointableCanvasModule))
        {
            _mouseDownHint = null;
            return;
        }

        bool down = mouse.leftButton.wasPressedThisFrame;
        bool up = mouse.leftButton.wasReleasedThisFrame;
        if (!down && !up) return;

        Button hovered = null;
        var cam = Camera.main;
        if (cam != null && Physics.Raycast(cam.ScreenPointToRay(mouse.position.ReadValue()), out var hit,
                cam.farClipPlane, cam.cullingMask & Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide) &&
            hit.collider.transform.IsChildOf(hintsContainer.transform) &&
            hit.collider.TryGetComponent(out Button button) && button.isActiveAndEnabled && button.IsInteractable())
            hovered = button;

        if (down) _mouseDownHint = hovered;
        if (up)
        {
            if (hovered != null && hovered == _mouseDownHint) hovered.onClick.Invoke();
            _mouseDownHint = null;
        }
    }
#endif

    void PlayCloseSound()
    {
        if (closeButtonClip != null && audioSource != null)
            audioSource.PlayOneShot(closeButtonClip, clickVolume);
    }

    public void CloseHint(InteractionHintCard hint)
    {
        if (hint == null || !hint.gameObject.activeInHierarchy) return;

        PlayCloseSound();
        hint.gameObject.SetActive(false);
    }

    public void CloseIntro()
    {
        if (_closing || introPanel == null || !introPanel.activeSelf) return;

        PlayCloseSound();

        if (!animateIntro)
        {
            FinishClose();
            return;
        }

        if (_animRoutine != null) StopCoroutine(_animRoutine);
        _animRoutine = StartCoroutine(AnimateCloseRoutine());
    }

    public void ShowIntro()
    {
        if (introPanel == null) return;
        _closing = false;
        introPanel.SetActive(true);

        if (placeInFrontOfCameraOnStart)
            PlaceIntroInFrontOfCamera();

        _introBasePos = introPanel.transform.position;

        if (hintsContainer != null && showHintsAfterIntroClosed)
            hintsContainer.SetActive(false);

        if (animateIntro)
        {
            if (_animRoutine != null) StopCoroutine(_animRoutine);
            _animRoutine = StartCoroutine(AnimateOpenRoutine());
        }
        else
        {
            introPanel.transform.localScale = _introBaseScale;
            if (_introCanvasGroup != null) _introCanvasGroup.alpha = 1f;
        }
    }

    void FinishClose()
    {
        _closing = false;
        if (introPanel != null)
            introPanel.SetActive(false);

        if (hintsContainer != null)
            hintsContainer.SetActive(true);

        onIntroClosed?.Invoke();
    }

    IEnumerator AnimateOpenRoutine()
    {
        Transform tf = introPanel.transform;
        float dur = Mathf.Max(0.05f, openAnimDuration);
        float elapsed = 0f;

        if (_introCanvasGroup != null)
        {
            _introCanvasGroup.alpha = 0f;
            _introCanvasGroup.interactable = false;
        }

        while (elapsed < dur)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / dur);

            float s = EaseOutBack(t);
            float fade = 1f - Mathf.Pow(1f - t, 3f);

            tf.localScale = _introBaseScale * Mathf.LerpUnclamped(startScaleRatio, 1f, s);
            tf.position = _introBasePos + Vector3.up * (slideUpOffset * (1f - fade));
            if (_introCanvasGroup != null) _introCanvasGroup.alpha = fade;

            yield return null;
        }

        tf.localScale = _introBaseScale;
        tf.position = _introBasePos;
        if (_introCanvasGroup != null)
        {
            _introCanvasGroup.alpha = 1f;
            _introCanvasGroup.interactable = true;
        }
        _animRoutine = null;
    }

    IEnumerator AnimateCloseRoutine()
    {
        _closing = true;
        Transform tf = introPanel.transform;
        float dur = Mathf.Max(0.05f, closeAnimDuration);
        float elapsed = 0f;

        if (_introCanvasGroup != null)
            _introCanvasGroup.interactable = false;

        while (elapsed < dur)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / dur);
            float ease = t * t;

            tf.localScale = _introBaseScale * Mathf.Lerp(1f, startScaleRatio, ease);
            if (_introCanvasGroup != null) _introCanvasGroup.alpha = 1f - ease;

            yield return null;
        }

        tf.localScale = _introBaseScale;
        if (_introCanvasGroup != null) _introCanvasGroup.alpha = 0f;
        _animRoutine = null;
        FinishClose();
    }

    static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float x = t - 1f;
        return 1f + c3 * x * x * x + c1 * x * x;
    }

    void PlaceIntroInFrontOfCamera()
    {
        Camera cam = Camera.main;
        if (cam == null || introPanel == null) return;

        Vector3 flatForward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        if (flatForward.sqrMagnitude < 1e-4f) flatForward = cam.transform.forward;

        Vector3 targetPos = cam.transform.position + flatForward * distanceFromCamera;
        targetPos.y += heightOffset;

        introPanel.transform.position = targetPos;
        introPanel.transform.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
    }
}
