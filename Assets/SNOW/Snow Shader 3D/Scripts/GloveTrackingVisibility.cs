using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;

namespace Part3.Snowball
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TrackedPoseDriver))]
    public sealed class GloveTrackingVisibility : MonoBehaviour
    {
        [SerializeField] Transform glove;
        InputAction trackingState;

        void OnEnable()
        {
            trackingState = GetComponent<TrackedPoseDriver>().trackingStateInput.action;
            UpdateVisibility();
        }

        void LateUpdate() => UpdateVisibility();

        void UpdateVisibility()
        {
            const InputTrackingState required = InputTrackingState.Position | InputTrackingState.Rotation;
            var state = trackingState != null ? (InputTrackingState)trackingState.ReadValue<int>() : InputTrackingState.None;
            bool tracked = (state & required) == required;
            if (glove && glove.gameObject.activeSelf != tracked)
                glove.gameObject.SetActive(tracked);
        }
    }
}
