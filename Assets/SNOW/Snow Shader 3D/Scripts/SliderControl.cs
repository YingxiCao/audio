using System;
using UnityEngine;
using UnityEngine.Events;
using Oculus.Interaction;
using Oculus.Interaction.Grab;
using Oculus.Interaction.GrabAPI;
using Oculus.Interaction.HandGrab;
using Oculus.Interaction.Surfaces;

#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Fader attached to the Slider_XX_Y node of an imported GLB.
///
/// Dragging follows the slider's world axis projected onto the screen,
/// so the handle follows the pointer from either side of the workstation.
///
/// Awake uses the mesh dimensions of the sibling SliderTrack_XX_Y
/// to keep the handle within the track.
/// </summary>
[DisallowMultipleComponent]
public class SliderControl : MonoBehaviour, IPointableElement
{
    [Header("Travel")]
    [Tooltip("Maximum displacement from the center in meters. Limited by the available track length.")]
    public float slideRange = 0.12f;

    // Endpoints are pivot positions in the imported handle's parent space.
    [SerializeField, HideInInspector] Vector3 railStart, railEnd, railNormal;
    bool HasRail => railStart != railEnd;
    Vector3 Travel => _tf.parent.TransformVector(railEnd - railStart);
    Vector3 DragAxis => HasRail ? Travel.normalized : _tf.TransformDirection(Vector3.back);

    public void SetRail(Vector3 start, Vector3 end, Vector3 normal)
    {
        railStart = start;
        railEnd = end;
        railNormal = normal;
    }

    [Header("Interaction")]
    [Tooltip("Pixels to drag along the slider axis for full travel. Higher values give finer control.")]
    public float dragPixelsForFullRange = 150f;
    public bool useMouseWheel = true;
    [Range(0f, 1f)] public float smoothing = 0.22f;
    [Tooltip("Lock other sliders while dragging to prevent accidental adjustments.")]
    public bool exclusiveDrag = true;
    [Tooltip("Spatial sound played on the first movement of each drag or scroll gesture.")]
    [SerializeField] private AudioSource _slideStartSound;

    [Header("VR Interaction (Meta XR Interaction SDK)")]
    [Tooltip("Add GrabInteractable, HandGrabInteractable, and RayInteractable at runtime.")]
    public bool autoSetupVRInteractables = true;
    [Tooltip("Hand travel in meters for the full range from 0 to 1. Set to 0 for one-to-one movement over the track length (2 * slideRange).")]
    public float vrDragMetersForFullRange = 0f;

    [Header("State")]
    [Range(0f, 1f)] public float value = 0.5f;

    [Header("Events")]
    public UnityEvent<float> onValueChanged;
    [Tooltip("Fires once when dragging begins, allowing one sound per drag.")]
    public UnityEvent onDragBegin;

    Transform _tf;
    float _baseZ;
    float _target;
    Vector3 _dragStartPointer;
    float _dragStartValue;
    bool _dragging;
    bool _vrDragging;
    bool _playSoundOnMove;
    float _wheelGestureEndsAt;
    const float WheelGestureGap = 0.25f;
    int _vrPointerId;
    Vector3 _vrDragStartWorldPos;
    Plane _vrDragPlane;
    RayInteractable _rayInteractable;
    RayInteractor _activeRayInteractor;
    bool _inited;                     // Track initialization separately from the cached transform.
    static SliderControl _activeSlider;   // Use the object reference to identify the active slider.
    Camera _cam;
    BoxCollider _col;

    public event Action<PointerEvent> WhenPointerEventRaised;

    // Input handling for both the legacy and new input systems
    static Vector3 PointerPos
    {
        get
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            if (Mouse.current != null) return Mouse.current.position.ReadValue();
            if (Touchscreen.current != null) return Touchscreen.current.primaryTouch.position.ReadValue();
            return Vector3.zero;
#else
            return Input.mousePosition;
#endif
        }
    }

    static bool PointerDown
    {
        get
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) return true;
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame) return true;
            return false;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }
    }

    static bool PointerUp
    {
        get
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            if (Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame) return true;
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasReleasedThisFrame) return true;
            return false;
#else
            return Input.GetMouseButtonUp(0);
#endif
        }
    }

    static float ScrollDelta
    {
        get
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            if (Mouse.current != null) return Mouse.current.scroll.ReadValue().y / 120f;
            return 0f;
#else
            return Input.mouseScrollDelta.y;
#endif
        }
    }

    // Lifecycle
    void Awake() => EnsureInit();
    void OnDisable() => EndDrag();

    /// <summary>Initialize once. Tests can call this outside Awake.</summary>
    public void EnsureInit()
    {
        if (_inited) return;
        _inited = true;
        _tf = transform;
        _baseZ = _tf.localPosition.z;
        if (_cam == null) _cam = Camera.main;
        EnsureCollider();
        if (!HasRail) FitRangeToTrack();
        if (Application.isPlaying && autoSetupVRInteractables)
            EnsureVRInteractables();
        _target = Mathf.Clamp01(value);
        Apply();
    }

    /// <summary>Calculate safe travel from the sibling track so the handle stays in its groove.</summary>
    void FitRangeToTrack()
    {
        float maxOffset = 0.12f;

        string trackName = name.Replace("Slider_", "SliderTrack_");
        Transform track = transform.parent != null ? transform.parent.Find(trackName) : null;

        if (track != null)
        {
            var trackMf = track.GetComponent<MeshFilter>();
            if (trackMf != null && trackMf.sharedMesh != null)
            {
                float trackLen = trackMf.sharedMesh.bounds.size.z;

                float knobDepth = KNOB_DEFAULT;
                var knobMf = GetComponent<MeshFilter>();
                if (knobMf != null && knobMf.sharedMesh != null)
                    knobDepth = knobMf.sharedMesh.bounds.size.z;

                // Leave 4 mm of clearance at each end.
                maxOffset = Mathf.Max(0.01f, trackLen * 0.5f - knobDepth * 0.5f - 0.004f);
            }
        }

        if (slideRange > maxOffset)
        {
            Debug.Log($"[SliderControl] {name}: slideRange {slideRange:F3} exceeds the track length and has been limited to {maxOffset:F3}.");
            slideRange = maxOffset;
        }
    }

    const float KNOB_DEFAULT = 0.058f;

    void EnsureCollider()
    {
        _col = GetComponent<BoxCollider>();
        if (_col == null) _col = gameObject.AddComponent<BoxCollider>();

        if (_col.size == Vector3.one || _col.size == Vector3.zero)
        {
            var mf = GetComponentInChildren<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                var b = mf.sharedMesh.bounds;
                _col.center = b.center;
                _col.size = b.size + Vector3.one * 0.01f;
            }
            else
            {
                _col.center = Vector3.zero;
                _col.size = new Vector3(0.10f, 0.06f, 0.07f);
            }
        }
    }

    void Update()
    {
        UpdateVRRayDrag();
        HandleInput();
        value = Mathf.Lerp(value, _target, 1f - Mathf.Pow(smoothing, Time.deltaTime * 60f));
        Apply();
    }

    /// <summary>Project the slider's world axis (local -Z) onto the screen.</summary>
    void ScreenAxis(out float screenX, out float screenY)
    {
        Vector3 axis = DragAxis;
        screenX = Vector3.Dot(axis, _cam.transform.right);
        screenY = Vector3.Dot(axis, _cam.transform.up);
    }

    void HandleInput()
    {
        if (_vrDragging) return;
        if (_cam == null) _cam = Camera.main;
        if (_cam == null) return;

        Vector3 ptr = PointerPos;

        // Pick the slider on pointer press.
        if (PointerDown && !_dragging)
        {
            Ray r = _cam.ScreenPointToRay(ptr);
            if (Physics.Raycast(r, out RaycastHit hit, 100f))
            {
                if (hit.transform == transform || hit.transform.IsChildOf(transform))
                {
                    if (!exclusiveDrag || _activeSlider == null || _activeSlider == this)
                    {
                        _dragging = true;
                        _activeSlider = this;
                        _dragStartPointer = ptr;
                        BeginDrag();
                    }
                }
            }
        }

        if (_dragging)
        {
            if (PointerUp)
            {
                EndDrag();
            }
            else
            {
                // Pointer displacement.
                float mx = ptr.x - _dragStartPointer.x;
                float my = ptr.y - _dragStartPointer.y;

                // Unit vector along the slider axis on screen.
                ScreenAxis(out float sx, out float sy);

                // Pointer displacement along the axis, in pixels.
                float along = mx * sx + my * sy;

                // Dragging dragPixelsForFullRange pixels covers the full range from 0 to 1.
                float delta = along / Mathf.Max(20f, dragPixelsForFullRange);

                SetUserTarget(_dragStartValue + delta);
            }
        }
        else if (useMouseWheel && (!exclusiveDrag || _activeSlider == null))
        {
            Ray r = _cam.ScreenPointToRay(ptr);
            if (Physics.Raycast(r, out RaycastHit hit, 100f) &&
                (hit.transform == transform || hit.transform.IsChildOf(transform)))
            {
                float w = ScrollDelta;
                if (Mathf.Abs(w) > 0.01f)
                {
                    if (Time.unscaledTime >= _wheelGestureEndsAt) _playSoundOnMove = true;
                    _wheelGestureEndsAt = Time.unscaledTime + WheelGestureGap;
                    SetUserTarget(_target + w * 0.05f);
                }
            }
        }
    }

    // VR interaction (Meta XR Interaction SDK)

    /// <summary>
    /// Attach the Meta XR components for controller grabs, hand grabs, and ray selection,
    /// and bind this script as the IPointableElement.
    /// </summary>
    void EnsureVRInteractables()
    {
        var rb = GetComponent<Rigidbody>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        if (GetComponent<GrabInteractable>() == null)
        {
            var grab = gameObject.AddComponent<GrabInteractable>();
            grab.InjectAllGrabInteractable(rb);
            grab.InjectOptionalPointableElement(this);
        }

        if (GetComponent<HandGrabInteractable>() == null)
        {
            var handGrab = gameObject.AddComponent<HandGrabInteractable>();
            handGrab.InjectAllHandGrabInteractable(
                GrabTypeFlags.All,
                rb,
                GrabbingRule.DefaultPinchRule,
                GrabbingRule.DefaultPalmRule);
            handGrab.InjectOptionalPointableElement(this);
        }

        var surface = GetComponent<ColliderSurface>();
        if (surface == null)
        {
            surface = gameObject.AddComponent<ColliderSurface>();
            surface.InjectAllColliderSurface(_col);
        }

        _rayInteractable = GetComponent<RayInteractable>();
        if (_rayInteractable == null)
        {
            _rayInteractable = gameObject.AddComponent<RayInteractable>();
            _rayInteractable.InjectAllRayInteractable(surface);
            _rayInteractable.InjectOptionalPointableElement(this);
        }
    }

    void UpdateVRRayDrag()
    {
        if (!_vrDragging || _activeRayInteractor == null) return;

        Ray ray = _activeRayInteractor.Ray;
        if (_vrDragPlane.Raycast(ray, out float enter) && enter > 0f && enter < 20f)
        {
            Vector3 hitOnPlane = ray.GetPoint(enter);
            UpdateTargetFromWorldPos(hitOnPlane);
        }
    }

    void UpdateTargetFromWorldPos(Vector3 worldPos)
    {
        Vector3 axis = DragAxis;
        float alongMeters = Vector3.Dot(worldPos - _vrDragStartWorldPos, axis);
        float fullMeters = vrDragMetersForFullRange > 0f
            ? vrDragMetersForFullRange
            : Mathf.Max(0.001f, HasRail ? Travel.magnitude : 2f * slideRange);
        SetUserTarget(_dragStartValue + alongMeters / fullMeters);
    }

    RayInteractor FindSelectingRayInteractor(int pointerId)
    {
        if (_rayInteractable == null) return null;
        foreach (var interactor in _rayInteractable.SelectingInteractors)
        {
            if (interactor != null && interactor.Identifier == pointerId)
                return interactor;
        }
        return null;
    }

    public void ProcessPointerEvent(PointerEvent evt)
    {
        EnsureInit();

        switch (evt.Type)
        {
            case PointerEventType.Select:
                if (_vrDragging && evt.Identifier == _vrPointerId) break;
                if (!exclusiveDrag || _activeSlider == null || _activeSlider == this)
                {
                    _vrDragging = true;
                    _dragging = false;
                    _activeSlider = this;
                    _vrPointerId = evt.Identifier;
                    _activeRayInteractor = FindSelectingRayInteractor(evt.Identifier);

                    Vector3 startPos = (evt.Pose.position == Vector3.zero && evt.Pose.rotation == Quaternion.identity)
                        ? _tf.position
                        : evt.Pose.position;

                    Vector3 normal = HasRail
                        ? _tf.parent.worldToLocalMatrix.transpose.MultiplyVector(railNormal).normalized
                        : _tf.up;
                    _vrDragPlane = new Plane(normal, startPos);
                    if (_activeRayInteractor != null && _vrDragPlane.Raycast(_activeRayInteractor.Ray, out float enter) && enter > 0f && enter < 20f)
                        startPos = _activeRayInteractor.Ray.GetPoint(enter);

                    _vrDragStartWorldPos = startPos;
                    BeginDrag();
                }
                break;

            case PointerEventType.Move:
                // UpdateVRRayDrag intersects a fixed plane so the pose stays continuous when the ray leaves the small collider.
                if (_vrDragging && evt.Identifier == _vrPointerId && _activeRayInteractor == null)
                {
                    if (evt.Pose.position != Vector3.zero || evt.Pose.rotation != Quaternion.identity)
                        UpdateTargetFromWorldPos(evt.Pose.position);
                }
                break;

            case PointerEventType.Unselect:
            case PointerEventType.Cancel:
                if (_vrDragging && evt.Identifier == _vrPointerId)
                    EndDrag();
                break;
        }

        WhenPointerEventRaised?.Invoke(evt);
    }

    void Apply()
    {
        if (HasRail)
        {
            _tf.localPosition = Vector3.Lerp(railStart, railEnd, value);
            return;
        }
        var p = _tf.localPosition;
        // Clamp displacement to slideRange even though the value is already limited to 0 through 1.
        float offset = Mathf.Clamp(Mathf.Lerp(slideRange, -slideRange, Mathf.Clamp01(value)), -slideRange, slideRange);
        p.z = _baseZ + offset;
        _tf.localPosition = p;
    }

    public void SetValue(float v) => _target = Mathf.Clamp01(v);

    public event Action<SliderControl, float> UserAdjusted;

    void BeginDrag()
    {
        _dragStartValue = _target;
        _playSoundOnMove = true;
        _wheelGestureEndsAt = 0f;
        onDragBegin?.Invoke();
        onValueChanged?.Invoke(_target);
    }

    void SetUserTarget(float v)
    {
        float next = Mathf.Clamp01(v);
        if (Mathf.Approximately(next, _target)) return;
        _target = next;
        if (_playSoundOnMove)
        {
            _playSoundOnMove = false;
            if (_slideStartSound != null && _slideStartSound.isActiveAndEnabled)
                _slideStartSound.Play();
        }
        UserAdjusted?.Invoke(this, next);
    }

    public void EndDrag()
    {
        _dragging = _vrDragging = false;
        _playSoundOnMove = false;
        _wheelGestureEndsAt = 0f;
        _activeRayInteractor = null;
        if (_activeSlider == this) _activeSlider = null;
    }

    public void SetValueImmediate(float v)
    {
        EnsureInit();
        _target = Mathf.Clamp01(v);
        value = _target;
        Apply();
        onValueChanged?.Invoke(value);
    }

    void OnValidate()
    {
        // Leave _tf initialization and Apply() to the runtime initialization path.
        // OnValidate can run before Awake during compilation. Setting _tf here
        // could cause initialization to skip reading _baseZ.
        // Limit the travel distance entered in the Inspector.
        slideRange = Mathf.Clamp(slideRange, 0.01f, 0.14f);
        dragPixelsForFullRange = Mathf.Clamp(dragPixelsForFullRange, 30f, 600f);

        // Keep Apply() out of OnValidate.
        // Awake or EnsureInit captures _baseZ from the current localPosition.
        // OnValidate can run in Edit Mode during script recompilation or scene loading.
        // With _baseZ still zero, Apply() could move the handle from z=0.18 to zero and save that position,
        // leaving the handle off its track and out of reach.
    }
}
