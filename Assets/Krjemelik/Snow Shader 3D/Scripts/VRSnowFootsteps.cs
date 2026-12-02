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
    [Tooltip("Optional: XR rig root, used to detect sudden snap turns/recentering.")]
    [SerializeField] private Transform _rigRoot;

    [Header("Procedural gait (meters)")]
    [SerializeField, Min(.1f)] private float _stepLength = .45f;
    [SerializeField, Min(0f)] private float _stepWidth = .18f;
    [SerializeField, Min(0f)] private float _toeOutDegrees = 7f;
    [Tooltip("Adjust if the brush faces backward, e.g. 180 degrees.")]
    [SerializeField] private float _brushYawOffset = 0f;

    [Header("Ground and tracking")]
    [SerializeField, Min(.1f)] private float _maxGroundDistance = 2.5f;
    [SerializeField, Min(.05f)] private float _teleportThreshold = .65f;
    [SerializeField, Range(5f, 180f)] private float _snapTurnThreshold = 30f;
    [Tooltip("Optional log of accepted steps and region IDs.")]
    [SerializeField] private bool _debugSteps = false;

    [Serializable] public class SnowStepEvent : UnityEvent<int> { }
    [Header("Optional audio hook: 0 Fresh, 1 Compacted, 2 Ice, 3 Wet")]
    [SerializeField] private SnowStepEvent _onSnowStep = new SnowStepEvent();
    // For spatial audio: world hit position, region index, left foot.
    public event Action<Vector3, int, bool> FootstepQueued;

    private Vector3 _lastFrame;
    private Vector3 _lastStep;
    private Quaternion _lastRigRotation;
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

    private void ResetSample(Vector3 p, Quaternion rotation)
    {
        _lastFrame = p;
        _lastStep = p;
        _lastRigRotation = rotation;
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
        Quaternion rotation = _rigRoot != null ? _rigRoot.rotation : Quaternion.identity;
        if (!_hasSample) { ResetSample(p, rotation); return; }

        bool jump = Vector3.Distance(p, _lastFrame) > Mathf.Max(.05f, _teleportThreshold);
        bool snap = _rigRoot != null && Quaternion.Angle(_lastRigRotation, rotation) >= _snapTurnThreshold;
        if (jump || snap) { ResetSample(p, rotation); return; }
        _lastFrame = p;
        _lastRigRotation = rotation;

        // Use net displacement since the last step instead of summing tiny
        // tracking jitters. Small in-place head oscillations do not accumulate.
        float step = Mathf.Max(.1f, _stepLength);
        Vector3 delta = p - _lastStep;
        if (delta.sqrMagnitude < step * step) return;

        // One gait event per frame. Keep unconsumed displacement for next frame.
        Vector3 forward = delta.normalized;
        Vector3 center = _lastStep + forward * step;
        _lastStep = center;
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        float side = _left ? -1f : 1f;
        Vector3 origin = center + right * (side * Mathf.Max(0f, _stepWidth) * .5f);
        origin.y = head.y + .10f;
        Vector3 brushForward = Quaternion.AngleAxis(_brushYawOffset + side * _toeOutDegrees, Vector3.up) * forward;
        if (_snowManager.TryQueueFootprint(origin, brushForward, _maxGroundDistance,
                out Vector3 hit, out int region))
        {
            if (_debugSteps) Debug.Log($"Snow step {(_left ? "L" : "R")}, region {region}, point {hit}", this);
            _onSnowStep?.Invoke(region);
            FootstepQueued?.Invoke(hit, region, _left);
        }
        // Maintain alternating gait even if one step is on non-snow ground.
        _left = !_left;
    }
}
