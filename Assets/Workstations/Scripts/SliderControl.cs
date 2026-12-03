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
/// 条状滑条（推子）。挂在 GLB 导入后的 "Slider_XX_Y" 节点上。
///
/// 拖动方向通过「滑条世界轴在屏幕上的投影」计算，因此与相机方位无关 ——
/// 相机放哪一侧、什么角度，鼠标往哪拖滑块就往哪走，不会反向。
///
/// 行程上限会在 Awake 时从兄弟节点 SliderTrack_XX_Y 的网格尺寸自动推算，
/// 保证滑块永远不会滑出滑槽。
/// </summary>
[DisallowMultipleComponent]
public class SliderControl : MonoBehaviour, IPointableElement
{
    [Header("行程")]
    [Tooltip("从中心向前的最大位移（米）。实际值会自动限制在滑轨可容纳范围内")]
    public float slideRange = 0.12f;

    [Header("交互")]
    [Tooltip("沿滑条轴向拖动多少像素走完全程（越大越精细）")]
    public float dragPixelsForFullRange = 150f;
    public bool useMouseWheel = true;
    [Range(0f, 1f)] public float smoothing = 0.22f;
    [Tooltip("拖拽时锁定其他滑条，避免误操作")]
    public bool exclusiveDrag = true;

    [Header("VR 交互 (Meta XR Interaction SDK)")]
    [Tooltip("运行时自动挂载 GrabInteractable / HandGrabInteractable / RayInteractable")]
    public bool autoSetupVRInteractables = true;
    [Tooltip("VR 中手部移动多少米走完 0→1 全程；0 表示按滑轨实际行程 2*slideRange 1:1 跟随")]
    public float vrDragMetersForFullRange = 0f;

    [Header("状态")]
    [Range(0f, 1f)] public float value = 0.5f;

    [Header("事件")]
    public UnityEvent<float> onValueChanged;
    [Tooltip("开始拖动时触发一次（用于「拖一次响一声」）")]
    public UnityEvent onDragBegin;

    Transform _tf;
    float _baseZ;
    float _target;
    Vector3 _dragStartPointer;
    float _dragStartValue;
    bool _dragging;
    bool _vrDragging;
    int _vrPointerId;
    Vector3 _vrDragStartWorldPos;
    Plane _vrDragPlane;
    RayInteractable _rayInteractable;
    RayInteractor _activeRayInteractor;
    bool _inited;                     // 独立初始化标志（不能用 _tf != null 判断）
    static SliderControl _activeSlider;   // 用对象引用代替 GetInstanceID（Unity 6 已废弃后者）
    Camera _cam;
    BoxCollider _col;

    public event Action<PointerEvent> WhenPointerEventRaised;

    // ---------------- 输入抽象（新旧 Input System 双兼容）----------------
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

    // ---------------- 生命周期 ----------------
    void Awake() => EnsureInit();

    /// <summary>幂等初始化。可在 Awake 之外手动调用（编辑器测试用）。</summary>
    public void EnsureInit()
    {
        if (_inited) return;
        _inited = true;
        _tf = transform;
        _baseZ = _tf.localPosition.z;
        if (_cam == null) _cam = Camera.main;
        EnsureCollider();
        FitRangeToTrack();
        if (Application.isPlaying && autoSetupVRInteractables)
            EnsureVRInteractables();
        _target = Mathf.Clamp01(value);
        Apply();
    }

    /// <summary>从兄弟滑轨节点推算最大安全行程，避免滑块滑出槽</summary>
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

                // 两端各留 4mm 余量
                maxOffset = Mathf.Max(0.01f, trackLen * 0.5f - knobDepth * 0.5f - 0.004f);
            }
        }

        if (slideRange > maxOffset)
        {
            Debug.Log($"[SliderControl] {name}: slideRange {slideRange:F3} 超出滑轨可容纳范围，已限制为 {maxOffset:F3}");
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

    /// <summary>滑条世界轴（local +Z）在屏幕上的投影方向</summary>
    void ScreenAxis(out float screenX, out float screenY)
    {
        Vector3 axis = _tf.TransformDirection(Vector3.forward);
        screenX = Vector3.Dot(axis, _cam.transform.right);
        screenY = Vector3.Dot(axis, _cam.transform.up);
    }

    void HandleInput()
    {
        if (_vrDragging) return;
        if (_cam == null) _cam = Camera.main;
        if (_cam == null) return;

        Vector3 ptr = PointerPos;

        // 按下：拾取
        if (PointerDown)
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
                        _dragStartValue = _target;
                        onDragBegin?.Invoke();       // 拖动开始：只触发一次
                        onValueChanged?.Invoke(_target);
                    }
                }
            }
        }

        if (_dragging)
        {
            if (PointerUp)
            {
                _dragging = false;
                if (_activeSlider == this) _activeSlider = null;
            }
            else
            {
                // 鼠标位移
                float mx = ptr.x - _dragStartPointer.x;
                float my = ptr.y - _dragStartPointer.y;

                // 滑条轴在屏幕上的方向（单位向量）
                ScreenAxis(out float sx, out float sy);

                // 位移在轴向投影上的分量（像素）
                float along = mx * sx + my * sy;

                // 像素 → 值：拖动 dragPixelsForFullRange 像素 = 走完 0→1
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
                    SetUserTarget(_target + w * 0.05f);
            }
        }
    }

    // ---------------- VR 交互 (Meta XR Interaction SDK) ----------------

    /// <summary>
    /// 自动为滑块挂载 Meta XR Interaction SDK 所需组件（手柄抓取、裸手抓取、射线点选），
    /// 并把本脚本作为 IPointableElement 绑定上去。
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
        Vector3 axis = _tf.TransformDirection(Vector3.forward);
        float alongMeters = Vector3.Dot(worldPos - _vrDragStartWorldPos, axis);
        float fullMeters = vrDragMetersForFullRange > 0f
            ? vrDragMetersForFullRange
            : Mathf.Max(0.01f, 2f * slideRange);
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

                    _vrDragPlane = new Plane(_tf.up, startPos);
                    if (_activeRayInteractor != null && _vrDragPlane.Raycast(_activeRayInteractor.Ray, out float enter) && enter > 0f && enter < 20f)
                        startPos = _activeRayInteractor.Ray.GetPoint(enter);

                    _vrDragStartWorldPos = startPos;
                    _dragStartValue = _target;
                    onDragBegin?.Invoke();
                    onValueChanged?.Invoke(_target);
                }
                break;

            case PointerEventType.Move:
                // 射线交互由 UpdateVRRayDrag() 通过固定平面实时求交，避免离开小碰撞盒后 Pose 归零跳变
                if (_vrDragging && evt.Identifier == _vrPointerId && _activeRayInteractor == null)
                {
                    if (evt.Pose.position != Vector3.zero || evt.Pose.rotation != Quaternion.identity)
                        UpdateTargetFromWorldPos(evt.Pose.position);
                }
                break;

            case PointerEventType.Unselect:
            case PointerEventType.Cancel:
                if (_vrDragging && evt.Identifier == _vrPointerId)
                {
                    _vrDragging = false;
                    _activeRayInteractor = null;
                    if (_activeSlider == this) _activeSlider = null;
                }
                break;
        }

        WhenPointerEventRaised?.Invoke(evt);
    }

    void Apply()
    {
        var p = _tf.localPosition;
        // 双重钳制：value 已 0~1，再保证位移不超过 slideRange
        float offset = Mathf.Clamp(Mathf.Lerp(-slideRange, slideRange, Mathf.Clamp01(value)), -slideRange, slideRange);
        p.z = _baseZ + offset;
        _tf.localPosition = p;
    }

    public void SetValue(float v) => _target = Mathf.Clamp01(v);

    public event Action<SliderControl, float> UserAdjusted;

    void SetUserTarget(float v)
    {
        float next = Mathf.Clamp01(v);
        if (Mathf.Approximately(next, _target)) return;
        _target = next;
        UserAdjusted?.Invoke(this, next);
    }

    public void EndDrag()
    {
        _dragging = _vrDragging = false;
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
        // 注意：不要在这里给 _tf 赋值，也不要调 Apply()。
        // OnValidate 会在脚本编译时先于 Awake 执行，如果在这里初始化 _tf，
        // 会让 EnsureInit 的守卫误判为「已初始化」，从而跳过 _baseZ 的读取。
        // 防止 Inspector 里手改出过大行程
        slideRange = Mathf.Clamp(slideRange, 0.01f, 0.14f);
        dragPixelsForFullRange = Mathf.Clamp(dragPixelsForFullRange, 30f, 600f);

        // 注意：这里绝对不要调用 Apply()。
        // _baseZ 只有在 Awake / EnsureInit 里才会从当前 localPosition 读取，
        // 编辑模式下 OnValidate 会在脚本重编译、场景加载时被调用，
        // 此时 _baseZ 仍是 0，Apply() 会把滑块从 z=0.18 推到 z=0 并写进场景，
        // 表现为「滑块整体脱离滑轨、并且点不到」。
    }
}
