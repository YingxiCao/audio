using System.Collections;
using Oculus.Interaction.Locomotion;
using UnityEngine;
using UnityEngine.XR;

public sealed class PlayerSpawnPoint : MonoBehaviour
{
    [SerializeField] private Transform rig;

    private IEnumerator Start()
    {
        var locomotor = rig != null ? rig.GetComponentInChildren<FirstPersonLocomotor>() : null;
        if (locomotor == null)
        {
            Debug.LogError("Player spawn requires an active FirstPersonLocomotor under the assigned rig.", this);
            yield break;
        }

        // Let the locomotor initialize its capsule and sample the tracked eyes first.
        yield return null;
        while (XRSettings.isDeviceActive)
        {
            var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (head.TryGetFeatureValue(CommonUsages.devicePosition, out _) &&
                head.TryGetFeatureValue(CommonUsages.deviceRotation, out _) &&
                (!head.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) || tracked))
                break;
            yield return null;
        }
        var facing = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        locomotor.HandleLocomotionEvent(new LocomotionEvent(0, new Pose(transform.position, facing),
            LocomotionEvent.TranslationType.Absolute, LocomotionEvent.RotationType.Absolute));
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, .12f);
        Gizmos.DrawRay(transform.position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f) * Vector3.forward);
    }
}
