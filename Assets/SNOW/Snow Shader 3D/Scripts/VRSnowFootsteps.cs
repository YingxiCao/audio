using System;
using UnityEngine;
using UnityEngine.Events;

// Observes movement only. Never writes to the XR rig or camera Transform.
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public class VRSnowFootsteps : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private InteractiveSnow _snowManager;
    [SerializeField] private Transform _head;
    [Tooltip("XR rig/origin root, used as the stable vertical ground-probe reference and to detect horizontal snap turns.")]
    [SerializeField] private Transform _rigRoot;

    [Header("Procedural gait (meters)")]
    [SerializeField, Min(.1f)] private float _stepLength = .75f;
    [Tooltip("Minimum time between footfalls in seconds.")]
    [SerializeField, Min(0f)] private float _minimumStepInterval = .55f;
    [SerializeField, Min(0f)] private float _stepWidth = .18f;
    [SerializeField, Min(0f)] private float _toeOutDegrees = 7f;
    [Tooltip("Adjust if the brush faces backward, e.g. 180 degrees.")]
    [SerializeField] private float _brushYawOffset = 0f;

    [Header("Ground and tracking")]
    [SerializeField, Min(.1f)] private float _maxGroundDistance = 2.5f;
    [Tooltip("Ray start height above the rig origin. Added to the ray length so looking up cannot shorten the ground probe.")]
    [SerializeField, Min(.1f)] private float _groundProbeLift = .5f;
    [SerializeField, Min(.05f)] private float _teleportThreshold = .65f;
    [SerializeField, Range(5f, 180f)] private float _snapTurnThreshold = 30f;
    [Tooltip("Optional log of accepted steps and region IDs.")]
    [SerializeField] private bool _debugSteps = false;

    [Serializable] public class SnowStepEvent : UnityEvent<int> { }
    [Header("Optional audio hook: 0 Fresh, 1 Compacted, 2 Ice, 3 Wet")]
    [SerializeField] private SnowStepEvent _onSnowStep = new SnowStepEvent();
    // For spatial audio: world hit position, region index, left foot.
    public event Action<Vector3, int, bool> FootstepQueued;

    private double _nextStepTime;
    private Vector3 _lastFrame;
    private Vector3 _lastStep;
    private float _lastRigYaw;
    private bool _hasSample;
    private bool _left = true;

    private void OnEnable() { _hasSample = false; _left = true; }
    private void Start()
    {
        if (_snowManager == null || _head == null)
        {
            Debug.LogError("VRSnowFootsteps: assign Snow Manager and the tracked Head (CenterEyeAnchor).", this);
            enabled = false;
        }
    }

    private static Vector3 Flat(Vector3 p) { return new Vector3(p.x, 0f, p.z); }

    private float RigYaw()
    {
        if (_rigRoot == null) return 0f;

        // Right remains horizontal during pure head/rig pitch, unlike forward
        // which becomes degenerate when looking straight up or down.
        Vector3 right = Flat(_rigRoot.right);
        if (right.sqrMagnitude > .0001f)
            return Mathf.Atan2(-right.z, right.x) * Mathf.Rad2Deg;

        Vector3 forward = Flat(_rigRoot.forward);
        return forward.sqrMagnitude > .0001f
            ? Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg
            : _lastRigYaw;
    }

    private void ResetSample(Vector3 p, float yaw)
    {
        _nextStepTime = AudioSettings.dspTime;
        _lastFrame = p;
        _lastStep = p;
        _lastRigYaw = yaw;
        _hasSample = true;
    }

    // Optional: invoke this from explicit teleport/recenter events if available.
    public void ResetTracking() { _hasSample = false; }

    private void LateUpdate()
    {
        if (_snowManager == null || _head == null || !_snowManager.IsReady)
        { _hasSample = false; return; }
        Vector3 head = _head.position;
        Vector3 p = Flat(head);
        float yaw = RigYaw();
        if (!_hasSample) { ResetSample(p, yaw); return; }

        bool jump = Vector3.Distance(p, _lastFrame) > Mathf.Max(.05f, _teleportThreshold);
        bool snap = _rigRoot != null && Mathf.Abs(Mathf.DeltaAngle(_lastRigYaw, yaw)) >= _snapTurnThreshold;
        if (jump || snap) { ResetSample(p, yaw); return; }
        bool moved = (p - _lastFrame).sqrMagnitude > 1e-10f;
        _lastFrame = p;
        _lastRigYaw = yaw;

        // Use net displacement since the last step instead of summing tiny
        // tracking jitters. Small in-place head oscillations do not accumulate.
        float step = Mathf.Max(.1f, _stepLength);
        Vector3 delta = p - _lastStep;
        double now = AudioSettings.dspTime;
        if (!moved || now < _nextStepTime || delta.sqrMagnitude < step * step) return;

        // Place the foot at the current location without queuing missed steps.
        Vector3 forward = delta.normalized;
        Vector3 center = p;
        _nextStepTime = now + _minimumStepInterval;
        _lastStep = center;
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        float side = _left ? -1f : 1f;
        Vector3 origin = center + right * (side * Mathf.Max(0f, _stepWidth) * .5f);
        // Keep the horizontal step location from tracked movement, but probe
        // from the rig's stable height rather than the tracked eye height.
        // Simulated head movement can change Y when looking up while moving.
        float lift = Mathf.Max(.1f, _groundProbeLift);
        float referenceY = _rigRoot != null ? _rigRoot.position.y : head.y;
        origin.y = referenceY + lift;
        float rayDistance = Mathf.Max(.1f, _maxGroundDistance) + lift;
        Vector3 brushForward = Quaternion.AngleAxis(_brushYawOffset + side * _toeOutDegrees, Vector3.up) * forward;
        if (_snowManager.TryQueueFootprint(origin, brushForward, rayDistance,
                out Vector3 hit, out int region))
        {
            if (_debugSteps) Debug.Log($"Snow step {(_left ? "L" : "R")}, region {region}, point {hit}", this);
            _onSnowStep?.Invoke(region);
            FootstepQueued?.Invoke(hit, region, _left);
        }
        else if (_debugSteps)
        {
            Debug.Log($"Snow step rejected: no valid stamp from {origin}, ray length {rayDistance:F2} m.", this);
        }
        // Maintain alternating gait even if one step is on non-snow ground.
        _left = !_left;
    }
}
