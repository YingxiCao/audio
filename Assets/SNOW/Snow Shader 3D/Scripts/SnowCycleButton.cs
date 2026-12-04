using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using UnityEngine;
#if UNITY_EDITOR && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Attach to the actual button cap, not the whole pillar. The existing box
// collider defines both the top poke surface and the controller ray target.
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public sealed class SnowCycleButton : MonoBehaviour
{
    [SerializeField] private InteractiveSnow _snowManager;
    [SerializeField] private bool _previewOriginal;
    private SnowFootstepAudio _audio;
    [SerializeField, Min(0f)] private float _pressCooldown = .25f;
    [Tooltip("In the Unity Editor, press N to test switching without a headset.")]
    [SerializeField] private bool _allowEditorKeyboardTest = true;

    private GameObject _target;
    private PokeInteractable _poke;
    private RayInteractable _ray;
    private bool _pokeSelected;
    private bool _raySelected;
    private float _nextPressTime;

    private void Awake()
    {
        if (_snowManager == null)
            _snowManager = FindAnyObjectByType<InteractiveSnow>();
        if (_snowManager == null)
        {
            Debug.LogError("SnowCycleButton: assign the SnowManager.", this);
            enabled = false;
            return;
        }

        BoxCollider box = GetComponent<BoxCollider>();
        if (_previewOriginal)
        {
            _audio = _snowManager.GetComponent<SnowFootstepAudio>();
            var label = new GameObject("Original sample label").AddComponent<TMPro.TextMeshPro>();
            label.transform.SetParent(transform, false);
            label.transform.localPosition = box.center + Vector3.up * (box.size.y * .5f + .003f);
            label.transform.localRotation = Quaternion.Euler(90f, 180f, 0f);
            label.transform.localScale = Vector3.one * .01f;
            label.alignment = TMPro.TextAlignmentOptions.Center;
            label.fontSize = 18f;
            label.text = "ORIGINAL\nSOUND";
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
        if (_snowManager == null || !_snowManager.IsReady ||
            Time.unscaledTime < _nextPressTime) return;
        _nextPressTime = Time.unscaledTime + _pressCooldown;
        if (_previewOriginal)
            _audio?.PreviewOriginal((int)_snowManager.CurrentSnowType, transform.position);
        else
            _snowManager.CycleNextSnow();
    }

#if UNITY_EDITOR && ENABLE_INPUT_SYSTEM
    private void Update()
    {
        if (_previewOriginal)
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
