using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Drive the CartoonHand_L and CartoonHand_R finger joints from XR trigger, grip, and thumb input.
/// The hand animation runs without an Animator Controller or recorded clips.
/// Attach this component to either hand root. Awake locates the finger joints under wrist/hand.
/// </summary>
public class CartoonHandControllerDriver : MonoBehaviour
{
    public enum HandSide { Left, Right }

    [Header("Hand Selection")]
    [Tooltip("With Auto Detect Side From Name enabled, the object name determines the hand side when it contains _L, _R, Left, or Right.")]
    public HandSide handSide = HandSide.Left;
    public bool autoDetectSideFromName = true;

    [Header("Finger Curl")]
    [Tooltip("Local curl axis for the index, middle, ring, and little fingers. Reverse the axis if the fingers bend backward.")]
    public Vector3 fingerCurlAxis = new Vector3(1f, 0f, 0f);
    [Tooltip("Maximum curl per finger joint in degrees. Use a negative value to reverse the bend.")]
    public float maxFingerCurlAngle = 70f;

    [Tooltip("Local curl axis for the thumb.")]
    public Vector3 thumbCurlAxis = new Vector3(0f, 1f, 0f);
    [Tooltip("Maximum curl per thumb joint in degrees.")]
    public float maxThumbCurlAngle = 45f;

    [Tooltip("How quickly the fingers respond to changes in controller input.")]
    public float smoothSpeed = 20f;

    [Header("Wrist Alignment")]
    [Tooltip("Assign the XRHand_Wrist transform from OpenXRLeftHand or OpenXRRightHand to align the model with the tracked wrist.")]
    public Transform followWristTarget;
    [Tooltip("The wrist bone in the CartoonHand model. If empty, the script looks for a child named wrist.")]
    public Transform wristBone;
    [Tooltip("Position offset in the tracked wrist's local space, in meters.")]
    public Vector3 wristPositionOffset = Vector3.zero;
    [Tooltip("Rotation offset in the tracked wrist's local space, in degrees. Adjust this if the model faces the wrong way.")]
    public Vector3 wristRotationOffset = Vector3.zero;

    [Header("Finger Joints (empty arrays are populated in Awake)")]
    public Transform[] indexJoints;
    public Transform[] midJoints;
    public Transform[] ringJoints;
    public Transform[] littleJoints;
    public Transform[] thumbJoints;

    [Header("Desktop Testing (use the sliders to pose the hand without a headset)")]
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

    void ReadXRControllerInputs(out float trigger, out float grip, out float thumb)
    {
        trigger = 0f;
        grip = 0f;
        thumb = 0f;

        XRNode node = handSide == HandSide.Left ? XRNode.LeftHand : XRNode.RightHand;
        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        if (!device.isValid) return;

        device.TryGetFeatureValue(CommonUsages.trigger, out trigger);
        device.TryGetFeatureValue(CommonUsages.grip, out grip);

        bool thumbDown = false;
        if (device.TryGetFeatureValue(CommonUsages.primaryTouch, out bool pTouch) && pTouch) thumbDown = true;
        if (device.TryGetFeatureValue(CommonUsages.secondaryTouch, out bool sTouch) && sTouch) thumbDown = true;
        if (device.TryGetFeatureValue(CommonUsages.primary2DAxisTouch, out bool jTouch) && jTouch) thumbDown = true;
        if (device.TryGetFeatureValue(CommonUsages.primaryButton, out bool pBtn) && pBtn) thumbDown = true;
        if (device.TryGetFeatureValue(CommonUsages.secondaryButton, out bool sBtn) && sBtn) thumbDown = true;

        thumb = thumbDown ? 1f : 0f;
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
        // Collect up to three finger joints to skip the trailing _end node.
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
