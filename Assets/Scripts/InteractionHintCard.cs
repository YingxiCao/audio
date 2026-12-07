using System.Collections;
using UnityEngine;
using TMPro;

/// <summary>
/// World-space interaction hint card placed near an interactable object.
/// Can be freely repositioned in the Scene view and edited in the Inspector.
/// </summary>
[ExecuteAlways]
public class InteractionHintCard : MonoBehaviour
{
    [Header("Hint Content")]
    public string hintTitle = "INTERACTABLE";
    [TextArea(2, 5)]
    public string hintBody = "Use controller ray or grab to interact.";

    [Header("Orientation")]
    [Tooltip("If enabled, horizontally faces the main camera at runtime.")]
    public bool billboardToCamera = false;

    [Header("Show Animation")]
    public bool animateOnShow = true;
    public float animDuration = 0.35f;

    [Header("UI References")]
    public TextMeshProUGUI titleText;
    public TextMeshProUGUI bodyText;

    Vector3 _baseScale;
    bool _hasBaseScale;
    CanvasGroup _cg;
    Coroutine _animRoutine;

    void Awake()
    {
        _baseScale = transform.localScale;
        _hasBaseScale = true;
        if (Application.isPlaying)
        {
            _cg = GetComponent<CanvasGroup>();
            if (_cg == null) _cg = gameObject.AddComponent<CanvasGroup>();
        }
    }

    void OnEnable()
    {
        ApplyText();
        if (Application.isPlaying && animateOnShow)
        {
            if (!_hasBaseScale) { _baseScale = transform.localScale; _hasBaseScale = true; }
            if (_animRoutine != null) StopCoroutine(_animRoutine);
            _animRoutine = StartCoroutine(AnimateShowRoutine());
        }
    }

    void OnValidate() => ApplyText();

    IEnumerator AnimateShowRoutine()
    {
        float dur = Mathf.Max(0.05f, animDuration);
        float elapsed = 0f;
        if (_cg != null) _cg.alpha = 0f;

        while (elapsed < dur)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / dur);
            float ease = 1f - Mathf.Pow(1f - t, 3f);
            transform.localScale = _baseScale * Mathf.Lerp(0.82f, 1f, ease);
            if (_cg != null) _cg.alpha = ease;
            yield return null;
        }

        transform.localScale = _baseScale;
        if (_cg != null) _cg.alpha = 1f;
        _animRoutine = null;
    }

    public void ApplyText()
    {
        if (titleText != null) titleText.text = hintTitle;
        if (bodyText != null) bodyText.text = hintBody;
    }

    void LateUpdate()
    {
        if (!Application.isPlaying || !billboardToCamera) return;
        Camera cam = Camera.main;
        if (cam == null) return;

        Vector3 toCard = transform.position - cam.transform.position;
        toCard.y = 0f;
        if (toCard.sqrMagnitude > 1e-4f)
            transform.rotation = Quaternion.LookRotation(toCard.normalized, Vector3.up);
    }
}
