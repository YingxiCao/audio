using System.Collections;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using UnityEngine;
#if UNITY_EDITOR && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Attach to the actual button cap, not the whole pillar. The existing box
// collider defines both the top poke surface and the controller ray target.
[DisallowMultipleComponent]
[ExecuteAlways]
[RequireComponent(typeof(BoxCollider))]
public sealed class SnowCycleButton : MonoBehaviour
{
    [SerializeField] private InteractiveSnow _snowManager;
    [SerializeField] private bool _previewOriginal;
    [SerializeField] private SnowSoundBinder _scoreToCheck;
    [SerializeField] private TMPro.TextMeshPro _sceneLabel;
    [Tooltip("Spatial audio source for the click at this button cap.")]
    [SerializeField] private AudioSource _pressSound;
    private SnowFootstepAudio _audio;
    [SerializeField, Min(0f)] private float _pressCooldown = .25f;
    [Tooltip("In the Unity Editor, press N to test switching without a headset.")]
    [SerializeField] private bool _allowEditorKeyboardTest = true;

    [Header("Press Animation")]
    [Tooltip("Travel along the button normal, in metres.")]
    [SerializeField, Min(0f)] private float _pressDepth = .018f;
    [SerializeField, Min(.01f)] private float _pressSeconds = .07f;
    [SerializeField, Min(.01f)] private float _returnSeconds = .15f;

    private Coroutine _animation;
    private BoxCollider _box;
    private Transform _mixerCap;
    private Vector3 _restPosition, _capRestPosition, _colliderRestCenter, _surfaceRestPosition;
    private GameObject _target;
    private PokeInteractable _poke;
    private RayInteractable _ray;
    private bool _pokeSelected;
    private bool _raySelected;
    private float _nextPressTime;

    private void Awake()
    {
        EnsureCheckCap();
        if (!Application.isPlaying) return;
        if (_snowManager == null)
            _snowManager = FindAnyObjectByType<InteractiveSnow>();
        if (_snowManager == null)
        {
            Debug.LogError("SnowCycleButton: assign the SnowManager.", this);
            enabled = false;
            return;
        }

        BoxCollider box = GetComponent<BoxCollider>();
        _box = box;
        if (_previewOriginal || _scoreToCheck != null)
        {
            _audio = _snowManager.GetComponent<SnowFootstepAudio>();
            if (!_sceneLabel) CreatePreviewLabel(box);
            // On the DJ mixer the coloured mesh is separate from the labelled hit target.
            if (TryGetComponent(out Renderer proxy) && !proxy.enabled && transform.parent)
            {
                foreach (var mesh in transform.parent.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mesh.name != "dj-mixer_5") continue;
                    if (_scoreToCheck != null)
                    {
                        break;
                    }
                    _mixerCap = mesh.transform;
                    break;
                }
            }
        }
        _target = new GameObject("Snow Button XR Interaction");
        _target.SetActive(false);
        _target.layer = gameObject.layer;
        Transform surfaceTransform = _target.transform;
        surfaceTransform.SetParent(transform, false);
        // Surface local +Z points upward, so a fingertip presses down onto it.
        surfaceTransform.localPosition = box.center + Vector3.up * (box.size.y * .5f);
        surfaceTransform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

        PlaneSurface plane = _target.AddComponent<PlaneSurface>();
        plane.InjectAllPlaneSurface(PlaneSurface.NormalFacing.Forward, false);
        BoundsClipper clip = _target.AddComponent<BoundsClipper>();
        clip.Position = Vector3.zero;
        clip.Size = new Vector3(box.size.x, box.size.z, .02f);
        ClippedPlaneSurface patch = _target.AddComponent<ClippedPlaneSurface>();
        patch.InjectAllClippedPlaneSurface(plane, new IBoundsClipper[] { clip });

        _poke = _target.AddComponent<PokeInteractable>();
        _poke.InjectAllPokeInteractable(patch);

        // A controller ray can select the same physical cap from a distance.
        ColliderSurface raySurface = _target.AddComponent<ColliderSurface>();
        raySurface.InjectAllColliderSurface(box);
        _ray = _target.AddComponent<RayInteractable>();
        _ray.InjectAllRayInteractable(raySurface);
    }

    private void EnsureCheckCap()
    {
        if (_scoreToCheck == null || transform.Find("Check Cap") != null || transform.parent == null) return;
        foreach (var mesh in transform.parent.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mesh.name != "dj-mixer_5" || mesh.sharedMesh == null ||
                !mesh.TryGetComponent(out MeshRenderer sourceRenderer)) continue;
            var cap = new GameObject("Check Cap");
            cap.transform.SetParent(mesh.transform.parent, false);
            cap.transform.localScale = mesh.transform.localScale;
            cap.transform.rotation = mesh.transform.rotation;
            cap.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            cap.AddComponent<MeshRenderer>().sharedMaterials = sourceRenderer.sharedMaterials;
            cap.transform.position += transform.position - cap.transform.TransformPoint(mesh.sharedMesh.bounds.center);
            cap.transform.SetParent(transform, true);
            break;
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        UnityEditor.EditorApplication.delayCall += RefreshCheckCap;
    }

    private void RefreshCheckCap()
    {
        if (this == null || Application.isPlaying || !gameObject.scene.IsValid()) return;
        EnsureCheckCap();
    }
#endif

    private void CreatePreviewLabel(BoxCollider box)
    {
        var label = new GameObject("Original sample label").AddComponent<TMPro.TextMeshPro>();
        label.transform.SetParent(transform, false);
        label.transform.localPosition = box.center + Vector3.up * (box.size.y * .5f + .003f);
        // The button's forward axis points away from the operator along the rails.
        label.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        label.transform.localScale = Vector3.one * .01f;
        label.alignment = TMPro.TextAlignmentOptions.Center;
        label.rectTransform.sizeDelta = new Vector2(box.size.x, box.size.z) * 88f;
        label.enableAutoSizing = true;
        label.fontSizeMin = .1f;
        label.fontSizeMax = 18f;
        label.text = _scoreToCheck != null ? "CHECK" : "ORIGINAL\nSOUND";
    }

    private void OnEnable()
    {
        if (_target == null) return;
        _pokeSelected = _raySelected = false;
        _poke.WhenStateChanged += OnPokeStateChanged;
        _ray.WhenStateChanged += OnRayStateChanged;
        _target.SetActive(true);
    }

    private void OnDisable()
    {
        if (_animation != null)
        {
            StopCoroutine(_animation);
            RestoreButton();
        }
        if (_poke != null) _poke.WhenStateChanged -= OnPokeStateChanged;
        if (_ray != null) _ray.WhenStateChanged -= OnRayStateChanged;
        if (_target != null) _target.SetActive(false);
        _pokeSelected = _raySelected = false;
    }

    private void OnDestroy()
    {
        if (_target != null) Destroy(_target);
    }

    private void OnPokeStateChanged(InteractableStateChangeArgs args)
    {
        bool wasSelected = _pokeSelected || _raySelected;
        _pokeSelected = args.NewState == InteractableState.Select;
        if (!wasSelected && _pokeSelected) Press();
    }

    private void OnRayStateChanged(InteractableStateChangeArgs args)
    {
        bool wasSelected = _pokeSelected || _raySelected;
        _raySelected = args.NewState == InteractableState.Select;
        if (!wasSelected && _raySelected) Press();
    }

    // Also usable by an existing UnityEvent button.
    public void Press()
    {
        if (!isActiveAndEnabled || _snowManager == null || !_snowManager.IsReady ||
            Time.unscaledTime < _nextPressTime) return;
        _nextPressTime = Time.unscaledTime + _pressCooldown;
        if (_pressSound != null && _pressSound.isActiveAndEnabled) _pressSound.Play();
        if (_animation != null)
        {
            StopCoroutine(_animation);
            RestoreButton();
        }
        if (_pressDepth > 0f) _animation = StartCoroutine(AnimatePress());
        if (_scoreToCheck != null)
            _scoreToCheck.CheckScore();
        else if (_previewOriginal)
            _audio?.PreviewOriginal((int)_snowManager.CurrentSnowType, transform.position);
        else
            _snowManager.CycleNextSnow();
    }

    private IEnumerator AnimatePress()
    {
        _restPosition = transform.localPosition;
        _colliderRestCenter = _box.center;
        _surfaceRestPosition = _target.transform.localPosition;
        if (_mixerCap) _capRestPosition = _mixerCap.localPosition;

        Vector3 stroke = -transform.up * _pressDepth;
        Vector3 localStroke = transform.InverseTransformVector(stroke);
        Vector3 parentStroke = transform.parent ? transform.parent.InverseTransformVector(stroke) : stroke;
        Vector3 capStroke = _mixerCap ? _mixerCap.parent.InverseTransformVector(stroke) : Vector3.zero;
        float down = Mathf.Max(.01f, _pressSeconds);
        float back = Mathf.Max(.01f, _returnSeconds);
        float elapsed = 0f;
        while (elapsed < down + back)
        {
            float amount = elapsed < down ? Mathf.SmoothStep(0f, 1f, elapsed / down)
                : Mathf.SmoothStep(1f, 0f, (elapsed - down) / back);
            transform.localPosition = _restPosition + parentStroke * amount;
            if (_mixerCap) _mixerCap.localPosition = _capRestPosition + capStroke * amount;
            // Keep the ray target and poke plane stationary as the visible cap moves.
            _box.center = _colliderRestCenter - localStroke * amount;
            _target.transform.localPosition = _surfaceRestPosition - localStroke * amount;
            yield return null;
            elapsed += Time.unscaledDeltaTime;
        }
        RestoreButton();
    }

    private void RestoreButton()
    {
        transform.localPosition = _restPosition;
        if (_mixerCap) _mixerCap.localPosition = _capRestPosition;
        _box.center = _colliderRestCenter;
        _target.transform.localPosition = _surfaceRestPosition;
        _animation = null;
    }

#if UNITY_EDITOR && ENABLE_INPUT_SYSTEM
    private void Update()
    {
        if (!Application.isPlaying) return;
        if (_previewOriginal || _scoreToCheck != null)
        {
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Camera.main != null &&
                Physics.Raycast(Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue()), out RaycastHit hit) &&
                hit.collider.gameObject == gameObject) Press();
            return;
        }
        if (_allowEditorKeyboardTest && Keyboard.current != null &&
            Keyboard.current.nKey.wasPressedThisFrame) Press();
    }
#endif
}
