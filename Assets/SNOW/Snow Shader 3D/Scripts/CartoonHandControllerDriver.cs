using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;

/// <summary>
/// Drives custom rigged hand finger joints directly from XR controller inputs (Trigger / Grip / Thumb),
/// without requiring an Animator Controller or re-recording animation clips.
/// Attach to the left/right hand root; auto-discovers wrist/hand/index/mid/ring/little/thumb bones on Awake.
/// </summary>
public class CartoonHandControllerDriver : MonoBehaviour
{
    public enum HandSide { Left, Right }

    [Header("Hand Settings")]
    [Tooltip("Auto-detected from GameObject name (_L / _R) when enabled.")]
    public HandSide handSide = HandSide.Left;
    public bool autoDetectSideFromName = true;

    [Header("Curl Axes & Angles (Negate angle or axis to invert curl direction)")]
    [Tooltip("Local rotation axis for index, middle, ring, and little fingers.")]
    public Vector3 fingerCurlAxis = new Vector3(1f, 0f, 0f);
    [Tooltip("Maximum curl angle per joint in degrees.")]
    public float maxFingerCurlAngle = 70f;

    [Tooltip("Local rotation axis for the thumb.")]
    public Vector3 thumbCurlAxis = new Vector3(0f, 1f, 0f);
    [Tooltip("Maximum curl angle per thumb joint in degrees.")]
    public float maxThumbCurlAngle = 45f;

    [Tooltip("Smoothing speed for finger curl transitions.")]
    public float smoothSpeed = 20f;

    [Header("Optional Wrist Alignment Target")]
    [Tooltip("Optional target Transform to follow in LateUpdate (leave None when parented to ControllerVisuals).")]
    public Transform followWristTarget;
    [Tooltip("Local wrist bone (auto-found by name 'wrist' if left empty).")]
    public Transform wristBone;
    [Tooltip("Local position offset in meters when following wrist target.")]
    public Vector3 wristPositionOffset = Vector3.zero;
    [Tooltip("Local rotation offset in degrees when following wrist target.")]
    public Vector3 wristRotationOffset = Vector3.zero;

    [Header("Joint Chains (Auto-bound on Awake if empty)")]
    public Transform[] indexJoints;
    public Transform[] midJoints;
    public Transform[] ringJoints;
    public Transform[] littleJoints;
    public Transform[] thumbJoints;

    [Header("Editor Test Override")]
    public bool overrideWithTestValues = false;
    [Range(0f, 1f)] public float testTrigger = 0f;
    [Range(0f, 1f)] public float testGrip = 0f;
    [Range(0f, 1f)] public float testThumb = 0f;

    Quaternion[] _indexRest;
    Quaternion[] _midRest;
    Quaternion[] _ringRest;
    Quaternion[] _littleRest;
    Quaternion[] _thumbRest;

    float _curTrigger;
    float _curGrip;
    float _curThumb;

    void Reset()
    {
        DetectSide();
        AutoBindJoints();
    }

    void Awake()
    {
        DetectSide();
        AutoBindJoints();
        CacheRestRotations();
    }

    void DetectSide()
    {
        if (!autoDetectSideFromName) return;
        string n = name.ToLowerInvariant();
        if (n.Contains("_l") || n.Contains("left")) handSide = HandSide.Left;
        else if (n.Contains("_r") || n.Contains("right")) handSide = HandSide.Right;
    }

    [ContextMenu("Auto-Bind Finger Joints")]
    public void AutoBindJoints()
    {
        if (wristBone == null)
            wristBone = FindChildRecursive(transform, "wrist");

        Transform handRoot = FindChildRecursive(transform, "hand");
        if (handRoot == null) handRoot = transform;

        if (indexJoints == null || indexJoints.Length == 0)
            indexJoints = CollectFingerChain(FindDirectOrRecursive(handRoot, "index"));
        if (midJoints == null || midJoints.Length == 0)
            midJoints = CollectFingerChain(FindDirectOrRecursive(handRoot, "mid"));
        if (ringJoints == null || ringJoints.Length == 0)
            ringJoints = CollectFingerChain(FindDirectOrRecursive(handRoot, "ring"));
        if (littleJoints == null || littleJoints.Length == 0)
            littleJoints = CollectFingerChain(FindDirectOrRecursive(handRoot, "little"));
        if (thumbJoints == null || thumbJoints.Length == 0)
            thumbJoints = CollectFingerChain(FindDirectOrRecursive(handRoot, "thumb"));
    }

    void CacheRestRotations()
    {
        _indexRest = CopyLocalRotations(indexJoints);
        _midRest = CopyLocalRotations(midJoints);
        _ringRest = CopyLocalRotations(ringJoints);
        _littleRest = CopyLocalRotations(littleJoints);
        _thumbRest = CopyLocalRotations(thumbJoints);
    }

    void LateUpdate()
    {
        AlignToWristTarget();

        float targetTrigger = 0f;
        float targetGrip = 0f;
        float targetThumb = 0f;

        if (overrideWithTestValues)
        {
            targetTrigger = testTrigger;
            targetGrip = testGrip;
            targetThumb = testThumb;
        }
        else
        {
            ReadXRControllerInputs(out targetTrigger, out targetGrip, out targetThumb);
        }

        float t = 1f - Mathf.Exp(-smoothSpeed * Time.deltaTime);
        _curTrigger = Mathf.Lerp(_curTrigger, targetTrigger, t);
        _curGrip = Mathf.Lerp(_curGrip, targetGrip, t);
        _curThumb = Mathf.Lerp(_curThumb, targetThumb, t);

        ApplyFingerCurl(indexJoints, _indexRest, fingerCurlAxis, _curTrigger * maxFingerCurlAngle);
        ApplyFingerCurl(midJoints, _midRest, fingerCurlAxis, _curGrip * maxFingerCurlAngle);
        ApplyFingerCurl(ringJoints, _ringRest, fingerCurlAxis, _curGrip * maxFingerCurlAngle);
        ApplyFingerCurl(littleJoints, _littleRest, fingerCurlAxis, _curGrip * maxFingerCurlAngle);
        ApplyFingerCurl(thumbJoints, _thumbRest, thumbCurlAxis, _curThumb * maxThumbCurlAngle);
    }

    void AlignToWristTarget()
    {
        if (followWristTarget == null) return;

        Quaternion targetRot = followWristTarget.rotation * Quaternion.Euler(wristRotationOffset);
        Vector3 targetPos = followWristTarget.position + followWristTarget.TransformDirection(wristPositionOffset);

        if (wristBone != null && wristBone != transform)
        {
            Quaternion deltaRot = targetRot * Quaternion.Inverse(wristBone.rotation);
            transform.rotation = deltaRot * transform.rotation;
            transform.position += targetPos - wristBone.position;
        }
        else
        {
            transform.SetPositionAndRotation(targetPos, targetRot);
        }
    }

    XRController cachedController;
    AxisControl triggerAxis, gripAxis;
    ButtonControl primaryTouch, secondaryTouch, stickTouch, primaryButton, secondaryButton;

    void ReadXRControllerInputs(out float trigger, out float grip, out float thumb)
    {
        var device = handSide == HandSide.Left ? XRController.leftHand : XRController.rightHand;
        if (cachedController != device)
        {
            cachedController = device;
            triggerAxis = device?.TryGetChildControl<AxisControl>("trigger");
            gripAxis = device?.TryGetChildControl<AxisControl>("grip");
            primaryTouch = device?.TryGetChildControl<ButtonControl>("primaryTouched");
            secondaryTouch = device?.TryGetChildControl<ButtonControl>("secondaryTouched");
            stickTouch = device?.TryGetChildControl<ButtonControl>("thumbstickTouched");
            primaryButton = device?.TryGetChildControl<ButtonControl>("primaryButton");
            secondaryButton = device?.TryGetChildControl<ButtonControl>("secondaryButton");
        }
        trigger = triggerAxis?.ReadValue() ?? 0f;
        grip = gripAxis?.ReadValue() ?? 0f;
        thumb = primaryTouch?.isPressed == true || secondaryTouch?.isPressed == true ||
            stickTouch?.isPressed == true || primaryButton?.isPressed == true ||
            secondaryButton?.isPressed == true ? 1f : 0f;
    }


    static void ApplyFingerCurl(Transform[] joints, Quaternion[] restRotations, Vector3 localAxis, float anglePerJoint)
    {
        if (joints == null || restRotations == null) return;
        if (localAxis.sqrMagnitude < 1e-5f) return;

        Quaternion delta = Quaternion.AngleAxis(anglePerJoint, localAxis.normalized);
        int count = Mathf.Min(joints.Length, restRotations.Length);
        for (int i = 0; i < count; i++)
        {
            if (joints[i] != null)
                joints[i].localRotation = restRotations[i] * delta;
        }
    }

    static Transform[] CollectFingerChain(Transform root)
    {
        if (root == null) return new Transform[0];
        var list = new List<Transform>(3);
        Transform cur = root;
        // Collect up to 3 phalanx joints (ignore distal tip/end leaf nodes)
        while (cur != null && list.Count < 3)
        {
            list.Add(cur);
            cur = cur.childCount > 0 ? cur.GetChild(0) : null;
        }
        return list.ToArray();
    }

    static Quaternion[] CopyLocalRotations(Transform[] joints)
    {
        if (joints == null) return new Quaternion[0];
        var arr = new Quaternion[joints.Length];
        for (int i = 0; i < joints.Length; i++)
            arr[i] = joints[i] != null ? joints[i].localRotation : Quaternion.identity;
        return arr;
    }

    static Transform FindDirectOrRecursive(Transform parent, string targetName)
    {
        Transform direct = parent.Find(targetName);
        if (direct != null) return direct;
        return FindChildRecursive(parent, targetName);
    }

    static Transform FindChildRecursive(Transform parent, string targetName)
    {
        foreach (Transform child in parent)
        {
            if (string.Equals(child.name, targetName, System.StringComparison.OrdinalIgnoreCase))
                return child;
            Transform found = FindChildRecursive(child, targetName);
            if (found != null) return found;
        }
        return null;
    }
}
