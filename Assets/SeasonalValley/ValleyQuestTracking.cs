using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;
#if USE_INPUT_SYSTEM_POSE_CONTROL
using ControllerPose = UnityEngine.InputSystem.XR.PoseState;
#else
using ControllerPose = UnityEngine.XR.OpenXR.Input.Pose;
#endif

// Owns one tracking space per scene so a physical play area can start at either trail entrance.
internal sealed class ValleyQuestTracking
{
    readonly CharacterController body;
    readonly Camera eyes;
    readonly Transform space;
    readonly Transform leftGlove, rightGlove;
    readonly TrackedPoseDriver poseDriver;
    readonly InputActionAsset controls;
    readonly InputAction use, ring, move, turn, headPosition, headRotation, trackingState;
    readonly InputAction speedBoost, leftHandPose, rightHandPose, leftGrip, rightGrip;
    readonly InputActionReference positionRef, rotationRef, stateRef;
    readonly List<XRInputSubsystem> subsystems = new List<XRInputSubsystem>();
    readonly Vector3 desktopEyePosition, desktopCenter;
    readonly float desktopHeight;
    XRInputSubsystem subsystem;
    bool needsAlignment = true, snapHeld;

    public ValleyQuestTracking(CharacterController controller, Camera camera, GameObject leftGlovePrefab, GameObject rightGlovePrefab)
    {
        body = controller;
        eyes = camera;
        desktopEyePosition = eyes.transform.localPosition;
        desktopCenter = body.center;
        desktopHeight = body.height;
        eyes.GetUniversalAdditionalCameraData().allowXRRendering = true;

        space = new GameObject("Room tracking space").transform;
        space.SetParent(eyes.transform.parent, false);
        eyes.transform.SetParent(space, false);
        leftGlove = CreateGlove(leftGlovePrefab);
        rightGlove = CreateGlove(rightGlovePrefab);
        var asset = Resources.Load<InputActionAsset>("ValleyQuestControls");
        if (!asset) throw new System.InvalidOperationException("ValleyQuestControls input asset is missing.");
        controls = Object.Instantiate(asset);
        var map = controls.FindActionMap("Valley", true);
        headPosition = map.FindAction("Head Position", true);
        headRotation = map.FindAction("Head Rotation", true);
        trackingState = map.FindAction("Tracking State", true);
        use = map.FindAction("Interact", true);
        ring = map.FindAction("Ring", true);
        move = map.FindAction("Move", true);
        turn = map.FindAction("Turn", true);
        speedBoost = map.FindAction("Speed Boost", true);
        leftHandPose = map.FindAction("Left Hand Pose", true);
        rightHandPose = map.FindAction("Right Hand Pose", true);
        leftGrip = map.FindAction("Left Grip", true);
        rightGrip = map.FindAction("Right Grip", true);
        positionRef = InputActionReference.Create(headPosition);
        rotationRef = InputActionReference.Create(headRotation);
        stateRef = InputActionReference.Create(trackingState);
        poseDriver = eyes.gameObject.AddComponent<TrackedPoseDriver>();
        poseDriver.enabled = false;
        poseDriver.positionInput = new InputActionProperty(positionRef);
        poseDriver.rotationInput = new InputActionProperty(rotationRef);
        poseDriver.trackingStateInput = new InputActionProperty(stateRef);
        poseDriver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
        map.Enable();
    }

    public bool InteractPressed => use.WasPressedThisFrame();
    public bool RingPressed => ring.WasPressedThisFrame();
    public float SpeedBoost => Mathf.Clamp01(speedBoost.ReadValue<float>());

    Transform CreateGlove(GameObject prefab)
    {
        if (!prefab) return null;
        var glove = Object.Instantiate(prefab, space, false);
        glove.SetActive(false);
        return glove.transform;
    }

    public void RefreshGloves()
    {
        RefreshGlove(leftGlove, false);
        RefreshGlove(rightGlove, true);
    }

    void RefreshGlove(Transform glove, bool rightHand)
    {
        if (!glove) return;
        bool tracked = TryGetHand(rightHand, out var pose, out _);
        if (tracked) glove.SetPositionAndRotation(pose.position, pose.rotation);
        if (glove.gameObject.activeSelf != tracked) glove.gameObject.SetActive(tracked);
    }

    public void HideGloves()
    {
        if (leftGlove) leftGlove.gameObject.SetActive(false);
        if (rightGlove) rightGlove.gameObject.SetActive(false);
    }

    public bool TryGetHand(bool rightHand, out Pose worldPose, out float grip)
    {
        worldPose = Pose.identity;
        grip = 0;
        if (!poseDriver.enabled || needsAlignment) return false;
        const InputTrackingState required = InputTrackingState.Position | InputTrackingState.Rotation;
        if (((InputTrackingState)trackingState.ReadValue<int>() & required) != required) return false;
        var sample = (rightHand ? rightHandPose : leftHandPose).ReadValue<ControllerPose>();
        if (!sample.isTracked || (sample.trackingState & required) != required) return false;
        worldPose = new Pose(space.TransformPoint(sample.position), space.rotation * sample.rotation);
        grip = Mathf.Clamp01((rightHand ? rightGrip : leftGrip).ReadValue<float>());
        return true;
    }

    public bool Read(out Vector2 stick, out Vector3 roomMotion)
    {
        stick = Vector2.zero;
        roomMotion = Vector3.zero;
        if (InputSystem.GetDevice<XRHMD>() == null)
        {
            if (poseDriver.enabled) ReturnToDesktop();
            return false;
        }

        poseDriver.enabled = true;
        UpdateOrigin();
        const InputTrackingState required = InputTrackingState.Position | InputTrackingState.Rotation;
        if (((InputTrackingState)trackingState.ReadValue<int>() & required) != required) return true;
        var raw = headPosition.ReadValue<Vector3>();
        var orientation = headRotation.ReadValue<Quaternion>();
        // Floor and Stage already include the user's calibrated eye height, even when crouching.
        bool relativeToDevice = subsystem != null && subsystem.GetTrackingOriginMode() == TrackingOriginModeFlags.Device;
        var offset = space.localPosition;
        offset.y = relativeToDevice ? desktopEyePosition.y : 0;
        if (needsAlignment)
        {
            var forward = Vector3.ProjectOnPlane(orientation * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude > 0.001f)
                space.localRotation = Quaternion.Inverse(Quaternion.LookRotation(forward));
            var initial = space.localRotation * raw;
            offset.x = -initial.x;
            offset.z = -initial.z;
            needsAlignment = false;
        }
        space.localPosition = offset;
        // The driver also samples again immediately before rendering.
        eyes.transform.SetLocalPositionAndRotation(raw, orientation);
        float height = Mathf.Clamp(raw.y + offset.y + 0.10f, body.radius * 2 + 0.02f, 2.65f);
        if (Mathf.Abs(body.height - height) > 0.025f)
        {
            body.height = height;
            body.center = Vector3.up * (height * 0.5f + 0.01f);
        }

        // Recenter before rotating. The capsule only translates through Move, even
        // when a physical step and a snap turn arrive in the same input sample.
        roomMotion = Vector3.ProjectOnPlane(eyes.transform.position - body.transform.position, Vector3.up);
        space.position -= roomMotion;
        float turnX = turn.ReadValue<Vector2>().x;
        if (!snapHeld && Mathf.Abs(turnX) >= 0.72f)
        {
            body.transform.Rotate(Vector3.up, Mathf.Sign(turnX) * 30, Space.World);
            snapHeld = true;
        }
        if (Mathf.Abs(turnX) < 0.35f) snapHeld = false;
        stick = move.ReadValue<Vector2>();
        return true;
    }

    void UpdateOrigin()
    {
        if (subsystem != null && subsystem.running) return;
        if (subsystem != null) subsystem.trackingOriginUpdated -= OriginChanged;
        subsystem = null;
        SubsystemManager.GetSubsystems(subsystems);
        foreach (var candidate in subsystems)
        {
            if (!candidate.running) continue;
            subsystem = candidate;
            subsystem.trackingOriginUpdated += OriginChanged;
            if ((subsystem.GetSupportedTrackingOriginModes() & TrackingOriginModeFlags.Floor) != 0 &&
                subsystem.GetTrackingOriginMode() != TrackingOriginModeFlags.Floor)
                subsystem.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
            break;
        }
    }

    void OriginChanged(XRInputSubsystem changed) { needsAlignment = true; }

    void ReturnToDesktop()
    {
        poseDriver.enabled = false;
        space.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        eyes.transform.SetLocalPositionAndRotation(desktopEyePosition, Quaternion.identity);
        body.height = desktopHeight;
        body.center = desktopCenter;
        needsAlignment = true;
        snapHeld = false;
    }

    public void Dispose()
    {
        if (subsystem != null) subsystem.trackingOriginUpdated -= OriginChanged;
        if (poseDriver) poseDriver.enabled = false;
        controls.Disable();
        Object.Destroy(positionRef);
        Object.Destroy(rotationRef);
        Object.Destroy(stateRef);
        Object.Destroy(controls);
    }
}
