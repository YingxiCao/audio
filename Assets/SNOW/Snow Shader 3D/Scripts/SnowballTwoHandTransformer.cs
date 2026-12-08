using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace Part3.Snowball
{
    /// <summary>
    /// Keep a two-handed snowball between the hands, following their combined motion.
    /// Moving both hands carries the ball; moving one hand shifts it by half that distance.
    /// This allows the second hand to influence the pose as well as the first.
    /// SnowballShaper installs this transformer and retains standard XRI handling for one hand.
    /// </summary>
    [DisallowMultipleComponent]
    public class SnowballTwoHandTransformer : XRBaseGrabTransformer
    {
        [Tooltip("Seconds to blend to the midpoint when the second hand grabs the ball.")]
        public float blendTime = 0.12f;

        protected override RegistrationMode registrationMode => RegistrationMode.Multiple;

        Vector3    m_StartPosition;
        Quaternion m_RotationOffset = Quaternion.identity;
        float      m_StartTime;

        public override void OnGrabCountChanged(XRGrabInteractable grabInteractable, Pose targetPose, Vector3 localScale)
        {
            base.OnGrabCountChanged(grabInteractable, targetPose, localScale);
            if (grabInteractable.interactorsSelecting.Count < 2) return;

            // Record the initial offset in the two-hand frame to blend smoothly to the midpoint.
            m_StartPosition  = grabInteractable.transform.position;
            m_StartTime      = Time.time;
            m_RotationOffset = Quaternion.Inverse(HandsFrame(grabInteractable)) * grabInteractable.transform.rotation;
        }

        public override void Process(XRGrabInteractable grabInteractable, XRInteractionUpdateOrder.UpdatePhase updatePhase,
                                     ref Pose targetPose, ref Vector3 localScale)
        {
            if (updatePhase != XRInteractionUpdateOrder.UpdatePhase.Dynamic &&
                updatePhase != XRInteractionUpdateOrder.UpdatePhase.OnBeforeRender)
                return;
            if (grabInteractable.interactorsSelecting.Count < 2) return;

            Vector3 a = grabInteractable.interactorsSelecting[0].GetAttachTransform(grabInteractable).position;
            Vector3 b = grabInteractable.interactorsSelecting[1].GetAttachTransform(grabInteractable).position;
            Vector3 middle = (a + b) * 0.5f;

            float t = blendTime > 0f ? Mathf.Clamp01((Time.time - m_StartTime) / blendTime) : 1f;
            targetPose.position = Vector3.Lerp(m_StartPosition, middle, Mathf.SmoothStep(0f, 1f, t));

            if (grabInteractable.trackRotation)
                targetPose.rotation = HandsFrame(grabInteractable) * m_RotationOffset;
        }

        /// <summary>Build a hand frame using the direction between hands and their average up direction.</summary>
        static Quaternion HandsFrame(XRGrabInteractable grabInteractable)
        {
            var ta = grabInteractable.interactorsSelecting[0].GetAttachTransform(grabInteractable);
            var tb = grabInteractable.interactorsSelecting[1].GetAttachTransform(grabInteractable);

            Vector3 forward = tb.position - ta.position;
            if (forward.sqrMagnitude < 1e-6f) forward = ta.forward;
            forward.Normalize();

            Vector3 up = Vector3.Slerp(ta.up, tb.up, 0.5f);
            if (Mathf.Abs(Vector3.Dot(up, forward)) > 0.95f)
                up = Vector3.Slerp(ta.forward, tb.forward, 0.5f);
            Vector3.OrthoNormalize(ref forward, ref up);

            return Quaternion.LookRotation(forward, up);
        }
    }
}
