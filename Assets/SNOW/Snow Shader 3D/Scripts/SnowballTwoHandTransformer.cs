using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace Part3.Snowball
{
    /// <summary>
    /// 双手抱雪球：两只手都握着时，雪球待在两只手中间，跟着两只手一起移动、转动。
    /// 两只手一起往身前拉 = 拉近，往外推 = 推远；只动一只手，雪球也会跟着移一半。
    /// （XRI 默认的双手抓取只跟着第一只手走，另一只手怎么动雪球都不动。）
    /// 只有一只手时还是用 XRI 默认的抓取方式。SnowballShaper 会自动加上这个组件。
    /// </summary>
    [DisallowMultipleComponent]
    public class SnowballTwoHandTransformer : XRBaseGrabTransformer
    {
        [Tooltip("第二只手刚抓上时，雪球移到两手中间用的时间（秒），免得一下跳过去")]
        public float blendTime = 0.12f;

        protected override RegistrationMode registrationMode => RegistrationMode.Multiple;

        Vector3    m_StartPosition;
        Quaternion m_RotationOffset = Quaternion.identity;
        float      m_StartTime;

        public override void OnGrabCountChanged(XRGrabInteractable grabInteractable, Pose targetPose, Vector3 localScale)
        {
            base.OnGrabCountChanged(grabInteractable, targetPose, localScale);
            if (grabInteractable.interactorsSelecting.Count < 2) return;

            // 记下第二只手抓上那一刻雪球的位置和相对两只手的朝向，之后从这里平滑地移到两手中间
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

        /// <summary>由两只手确定的坐标系：前方 = 第一只手指向第二只手，上方 = 两只手的平均上方。</summary>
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
