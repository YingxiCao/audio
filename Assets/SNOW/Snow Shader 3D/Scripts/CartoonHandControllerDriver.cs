using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// 直接通过 XR 手柄输入（Trigger / Grip / Thumb）驱动 CartoonHand_L / CartoonHand_R 骨骼弯曲，
/// 无需 Animator Controller 或重录动画。
/// 挂在 CartoonHand_L 或 CartoonHand_R 根节点上即可，Awake 时会自动查找 wrist/hand 下的五指骨骼。
/// </summary>
public class CartoonHandControllerDriver : MonoBehaviour
{
    public enum HandSide { Left, Right }

    [Header("手部设置")]
    [Tooltip("留空会尝试根据物体名字是否包含 _L / _R 自动判断")]
    public HandSide handSide = HandSide.Left;
    public bool autoDetectSideFromName = true;

    [Header("弯曲轴向与角度（如果手指往反方向弯，把角度或轴向改成负数即可）")]
    [Tooltip("食指/中指/无名指/小指的局部旋转轴")]
    public Vector3 fingerCurlAxis = new Vector3(1f, 0f, 0f);
    [Tooltip("每节指骨最大弯曲角度（度）")]
    public float maxFingerCurlAngle = 70f;

    [Tooltip("大拇指的局部旋转轴")]
    public Vector3 thumbCurlAxis = new Vector3(0f, 1f, 0f);
    [Tooltip("大拇指每节最大弯曲角度（度）")]
    public float maxThumbCurlAngle = 45f;

    [Tooltip("手指平滑过渡速度")]
    public float smoothSpeed = 20f;

    [Header("手腕自动对齐（拖入原手模的 XRHand_Wrist）")]
    [Tooltip("将场景里 OpenXRLeftHand/XRHand_Wrist 或 OpenXRRightHand/XRHand_Wrist 拖到这里，运行时会自动吸附对齐")]
    public Transform followWristTarget;
    [Tooltip("CartoonHand 自身的 wrist 骨骼（留空会自动查找名为 wrist 的子物体）")]
    public Transform wristBone;
    [Tooltip("对齐后的局部位置微调（米）")]
    public Vector3 wristPositionOffset = Vector3.zero;
    [Tooltip("对齐后的局部旋转补偿（度），例如若手心朝向差90度可在这里微调")]
    public Vector3 wristRotationOffset = Vector3.zero;

    [Header("骨骼链（留空会在 Awake 自动从 CartoonHand_Rig/wrist/hand 查找）")]
    public Transform[] indexJoints;
    public Transform[] midJoints;
    public Transform[] ringJoints;
    public Transform[] littleJoints;
    public Transform[] thumbJoints;

    [Header("PC 调试（勾选后可在不戴头显时用滑条测试弯曲方向）")]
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

    [ContextMenu("自动绑定五指骨骼")]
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
        // 最多收集 3 节指骨（忽略末端 _end 空节点）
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
