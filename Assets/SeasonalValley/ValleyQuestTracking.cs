using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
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
    readonly LineRenderer leftRay, rightRay;
    readonly Material rayMaterial;
    const float MaxRayDistance = 10f;
    readonly TrackedPoseDriver poseDriver;
    readonly InputActionAsset controls;
    readonly InputAction use, ring, move, turn, headPosition, headRotation, trackingState;
    readonly InputAction speedBoost, leftHandPose, rightHandPose, leftGrip, rightGrip;
    readonly InputAction leftTrigger, rightTrigger;
    readonly InputAction leftAimPos, leftAimRot, rightAimPos, rightAimRot;
    readonly InputActionReference positionRef, rotationRef, stateRef;
    readonly RaycastHit[] rayHits = new RaycastHit[16];
    GameObject leftHovered, rightHovered, leftPressed, rightPressed;
    PointerEventData leftPointer, rightPointer;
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
        rayMaterial = CreateRayMaterial();
        leftRay = CreateHandRay(leftGlove);
        rightRay = CreateHandRay(rightGlove);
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

        leftTrigger = new InputAction("Left Trigger", InputActionType.Button, "<XRController>{LeftHand}/trigger");
        rightTrigger = new InputAction("Right Trigger", InputActionType.Button, "<XRController>{RightHand}/trigger");
        leftAimPos = new InputAction("Left Aim Pos", InputActionType.Value, "<XRController>{LeftHand}/pointerPosition");
        leftAimRot = new InputAction("Left Aim Rot", InputActionType.Value, "<XRController>{LeftHand}/pointerRotation");
        rightAimPos = new InputAction("Right Aim Pos", InputActionType.Value, "<XRController>{RightHand}/pointerPosition");
        rightAimRot = new InputAction("Right Aim Rot", InputActionType.Value, "<XRController>{RightHand}/pointerRotation");
        leftTrigger.Enable();
        rightTrigger.Enable();
        leftAimPos.Enable();
        leftAimRot.Enable();
        rightAimPos.Enable();
        rightAimRot.Enable();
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

    static Material CreateRayMaterial()
    {
        var shader = Shader.Find("Sprites/Default");
        if (!shader) shader = Shader.Find("Universal Render Pipeline/Unlit");
        return shader ? new Material(shader) : null;
    }

    LineRenderer CreateHandRay(Transform glove)
    {
        if (!glove) return null;
        var rayObj = new GameObject("Hand Ray");
        rayObj.transform.SetParent(glove, false);
        var line = rayObj.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = 2;
        line.startWidth = 0.008f;
        line.endWidth = 0.002f;
        line.numCapVertices = 4;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        if (rayMaterial) line.sharedMaterial = rayMaterial;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.75f, 0.92f, 1f), 1f) },
            new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0.15f, 1f) }
        );
        line.colorGradient = gradient;
        return line;
    }

    public void RefreshGloves(bool processUI = true)
    {
        RefreshGlove(leftGlove, leftRay, false, processUI, leftTrigger, leftAimPos, leftAimRot, ref leftHovered, ref leftPressed, ref leftPointer);
        RefreshGlove(rightGlove, rightRay, true, processUI, rightTrigger, rightAimPos, rightAimRot, ref rightHovered, ref rightPressed, ref rightPointer);
    }

    void RefreshGlove(Transform glove, LineRenderer ray, bool rightHand, bool processUI,
        InputAction triggerAction, InputAction aimPosAction, InputAction aimRotAction,
        ref GameObject hovered, ref GameObject pressed, ref PointerEventData pointer)
    {
        if (!glove) return;
        bool tracked = TryGetHand(rightHand, out var pose, out _);
        if (tracked)
        {
            glove.SetPositionAndRotation(pose.position, pose.rotation);
            if (ray)
            {
                Vector3 origin = pose.position;
                Vector3 direction = pose.rotation * Vector3.forward;
                if (aimPosAction != null && aimRotAction != null && aimRotAction.activeControl != null)
                {
                    Quaternion localAimRot = aimRotAction.ReadValue<Quaternion>();
                    if (localAimRot.x != 0f || localAimRot.y != 0f || localAimRot.z != 0f || localAimRot.w != 0f)
                    {
                        origin = space.TransformPoint(aimPosAction.ReadValue<Vector3>());
                        direction = (space.rotation * localAimRot) * Vector3.forward;
                    }
                }
                float bestDist = MaxRayDistance;

                int hitCount = Physics.RaycastNonAlloc(origin, direction, rayHits, MaxRayDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hitCount; i++)
                {
                    var col = rayHits[i].collider;
                    if (!col || col == body || col.GetComponentInParent<Canvas>() != null) continue;
                    if (rayHits[i].distance < bestDist) bestDist = rayHits[i].distance;
                }

                GameObject uiTarget = RaycastWorldCanvases(origin, direction, ref bestDist);
                ray.SetPosition(0, origin);
                ray.SetPosition(1, origin + direction * bestDist);

                if (processUI)
                    UpdateUIInteraction(uiTarget, triggerAction, ref hovered, ref pressed, ref pointer);
            }
        }
        else if (processUI)
        {
            ClearUIInteraction(ref hovered, ref pressed, ref pointer);
        }
        if (glove.gameObject.activeSelf != tracked) glove.gameObject.SetActive(tracked);
    }

    static GameObject RaycastWorldCanvases(Vector3 origin, Vector3 direction, ref float bestDist)
    {
        var ray = new Ray(origin, direction);
        var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
        GameObject bestTarget = null;

        for (int c = 0; c < canvases.Length; c++)
        {
            var canvas = canvases[c];
            if (!canvas || !canvas.isActiveAndEnabled || canvas.renderMode != RenderMode.WorldSpace) continue;

            var group = canvas.GetComponent<CanvasGroup>();
            if (group && !group.blocksRaycasts) continue;

            var plane = new Plane(canvas.transform.forward, canvas.transform.position);
            if (!plane.Raycast(ray, out float enter) || enter <= 0f || enter >= bestDist) continue;

            Vector3 worldPoint = ray.GetPoint(enter);
            var canvasRect = canvas.transform as RectTransform;
            if (canvasRect)
            {
                Vector3 localCanvasPt = canvasRect.InverseTransformPoint(worldPoint);
                if (!canvasRect.rect.Contains(localCanvasPt)) continue;
            }

            bestDist = enter;
            var graphics = canvas.GetComponentsInChildren<Graphic>(false);
            int bestDepth = int.MinValue;
            Graphic bestGraphic = null;

            for (int g = 0; g < graphics.Length; g++)
            {
                var graphic = graphics[g];
                if (!graphic || !graphic.raycastTarget || !graphic.isActiveAndEnabled) continue;
                Vector3 localPt = graphic.rectTransform.InverseTransformPoint(worldPoint);
                if (!graphic.rectTransform.rect.Contains(localPt)) continue;
                if (graphic.depth >= bestDepth)
                {
                    bestDepth = graphic.depth;
                    bestGraphic = graphic;
                }
            }

            if (bestGraphic)
            {
                bestTarget = ExecuteEvents.GetEventHandler<IPointerClickHandler>(bestGraphic.gameObject);
                if (!bestTarget) bestTarget = ExecuteEvents.GetEventHandler<IPointerEnterHandler>(bestGraphic.gameObject);
                if (!bestTarget) bestTarget = bestGraphic.gameObject;
            }
        }

        return bestTarget;
    }

    void UpdateUIInteraction(GameObject uiTarget, InputAction triggerAction,
        ref GameObject hovered, ref GameObject pressed, ref PointerEventData pointer)
    {
        var eventSystem = EventSystem.current;
        if (!eventSystem)
        {
            var esObj = new GameObject("EventSystem");
            esObj.transform.SetParent(space, false);
            eventSystem = esObj.AddComponent<EventSystem>();
        }
        if (pointer == null) pointer = new PointerEventData(eventSystem);

        if (hovered != uiTarget)
        {
            if (hovered) ExecuteEvents.Execute(hovered, pointer, ExecuteEvents.pointerExitHandler);
            hovered = uiTarget;
            if (hovered) ExecuteEvents.Execute(hovered, pointer, ExecuteEvents.pointerEnterHandler);
        }

        if (triggerAction != null && triggerAction.WasPressedThisFrame() && hovered)
        {
            pressed = hovered;
            ExecuteEvents.Execute(pressed, pointer, ExecuteEvents.pointerDownHandler);
        }

        if (triggerAction != null && triggerAction.WasReleasedThisFrame() && pressed)
        {
            ExecuteEvents.Execute(pressed, pointer, ExecuteEvents.pointerUpHandler);
            if (pressed == hovered)
                ExecuteEvents.Execute(pressed, pointer, ExecuteEvents.pointerClickHandler);
            pressed = null;
        }
    }

    static void ClearUIInteraction(ref GameObject hovered, ref GameObject pressed, ref PointerEventData pointer)
    {
        if (pointer != null)
        {
            if (pressed) ExecuteEvents.Execute(pressed, pointer, ExecuteEvents.pointerUpHandler);
            if (hovered) ExecuteEvents.Execute(hovered, pointer, ExecuteEvents.pointerExitHandler);
        }
        hovered = null;
        pressed = null;
    }

    public void HideGloves()
    {
        ClearUIInteraction(ref leftHovered, ref leftPressed, ref leftPointer);
        ClearUIInteraction(ref rightHovered, ref rightPressed, ref rightPointer);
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
        leftTrigger?.Disable();
        rightTrigger?.Disable();
        leftAimPos?.Disable();
        leftAimRot?.Disable();
        rightAimPos?.Disable();
        rightAimRot?.Disable();
        leftTrigger?.Dispose();
        rightTrigger?.Dispose();
        leftAimPos?.Dispose();
        leftAimRot?.Dispose();
        rightAimPos?.Dispose();
        rightAimRot?.Dispose();
        Object.Destroy(positionRef);
        Object.Destroy(rotationRef);
        Object.Destroy(stateRef);
        Object.Destroy(controls);
        if (rayMaterial) Object.Destroy(rayMaterial);
    }
}
