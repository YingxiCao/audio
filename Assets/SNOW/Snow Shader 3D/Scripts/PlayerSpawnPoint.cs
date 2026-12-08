using System.Collections;
using Oculus.Interaction.Locomotion;
using UnityEngine;
using UnityEngine.XR;

public sealed class PlayerSpawnPoint : MonoBehaviour
{
    [SerializeField] private Transform rig;
    [SerializeField] private Transform eyes;

    private Vector3 initialForward;

    private void Awake()
    {
        if (rig != null)
            initialForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
    }

    private IEnumerator Start()
    {
        if (rig == null || eyes == null || initialForward.sqrMagnitude < 0.0001f)
            yield break;

        var locomotor = rig.GetComponentInChildren<FirstPersonLocomotor>();
        if (locomotor == null)
            yield break;

        // A standalone headset can report an inactive display during the first frame.
        if (Application.platform == RuntimePlatform.Android || XRSettings.enabled || XRSettings.isDeviceActive)
        {
            while (true)
            {
                var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
                if (head.TryGetFeatureValue(CommonUsages.deviceRotation, out _) &&
                    (!head.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) || tracked))
                    break;
                yield return null;
            }
        }

        // Sample the camera after tracking has applied its first pose.
        yield return new WaitForEndOfFrame();
        Vector3 forward = Vector3.ProjectOnPlane(eyes.forward, Vector3.up);
        while (forward.sqrMagnitude < 0.0001f)
        {
            yield return null;
            forward = Vector3.ProjectOnPlane(eyes.forward, Vector3.up);
        }
        float yaw = Vector3.SignedAngle(forward, initialForward, Vector3.up);
        var turn = new Pose(Vector3.zero, Quaternion.AngleAxis(yaw, Vector3.up));
        locomotor.HandleLocomotionEvent(new LocomotionEvent(0, turn,
            LocomotionEvent.TranslationType.None, LocomotionEvent.RotationType.Relative));
    }
}
