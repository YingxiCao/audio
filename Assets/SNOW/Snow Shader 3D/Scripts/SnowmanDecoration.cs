using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Part3.Snowball
{
    /// <summary>装饰默认放在雪人的哪个位置（桌面测试一键装饰时使用）。</summary>
    public enum DecorationSlot
    {
        EyeLeft, EyeRight, Nose, Hat,
        Button1, Button2, Button3,
        ArmLeft, ArmRight,
        Other
    }

    /// <summary>贴到雪球表面时，哪个轴朝外。</summary>
    public enum AttachAlign
    {
        OutwardForward,   // 本地 +Z 朝外：眼睛、鼻子、纽扣、树枝手臂
        OutwardUp         // 本地 +Y 朝外：帽子
    }

    /// <summary>
    /// 雪人装饰（眼睛、胡萝卜鼻子、帽子、纽扣、树枝手臂…）。
    /// 从桌子上拿起来，靠近雪球表面松手就会贴上去；再拿起来就会取下。
    /// 有专属音乐的帽子（圣诞帽 / 马戏帽）：拿起来就放它的歌；没戴到雪人头上、扔到地上（或放回桌上）以后歌就停。
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class SnowmanDecoration : MonoBehaviour
    {
        public SnowmanBuilder builder;
        public DecorationSlot slot  = DecorationSlot.Other;
        public AttachAlign    align = AttachAlign.OutwardForward;

        [Tooltip("贴上去时离雪球表面的距离（负数 = 嵌进去一点）")]
        public float surfaceOffset = -0.01f;

        [Tooltip("可选：拿起这个装饰时换成这首音乐（循环），例如圣诞帽、马戏帽")]
        public AudioClip pickupMusic;

        public SnowmanPart AttachedTo { get; private set; }
        public Rigidbody   Body       { get; private set; }
        public bool        IsHeld     => m_Grab != null && m_Grab.isSelected;

        XRGrabInteractable m_Grab;
        Transform  m_HomeParent;
        Vector3    m_HomePos;
        Quaternion m_HomeRot;
        bool       m_Landed;

        void Awake()
        {
            Body   = GetComponent<Rigidbody>();
            m_Grab = GetComponent<XRGrabInteractable>();
            m_HomeParent = transform.parent;
            m_HomePos    = transform.position;
            m_HomeRot    = transform.rotation;
            if (builder != null) builder.Register(this);
        }

        void OnEnable()
        {
            if (m_Grab == null) return;
            m_Grab.selectEntered.AddListener(OnGrabbed);
            m_Grab.selectExited.AddListener(OnReleased);
        }

        void OnDisable()
        {
            if (m_Grab == null) return;
            m_Grab.selectEntered.RemoveListener(OnGrabbed);
            m_Grab.selectExited.RemoveListener(OnReleased);
        }

        void OnGrabbed(SelectEnterEventArgs args)
        {
            if (builder != null)
            {
                if (pickupMusic != null) builder.PlayThemeMusic(pickupMusic);
                else builder.NotifyBuilding();
            }
            if (AttachedTo != null)
            {
                AttachedTo = null;
                if (builder != null) builder.OnDecorationChanged();
            }
        }

        void OnReleased(SelectExitEventArgs args)
        {
            if (IsHeld) return;

            // XRI 松手时会把父物体恢复成拿起前的（可能是雪球），先放回原来的父物体
            transform.SetParent(m_HomeParent, true);
            Body.isKinematic = false;
            Body.useGravity  = true;
            m_Landed = false;
            StartCoroutine(TryAttachAfterRelease());
        }

        IEnumerator TryAttachAfterRelease()
        {
            yield return new WaitForFixedUpdate();
            yield return null;
            if (IsHeld || builder == null) yield break;
            builder.TryAttachDecoration(this);

            // 帽子没戴上雪人：等它落到地上（或停下来）就把它的歌停掉
            if (pickupMusic != null && AttachedTo == null && !IsHeld)
                yield return StopMusicWhenLanded();
        }

        IEnumerator StopMusicWhenLanded()
        {
            float start = Time.time, still = 0f;
            while (Time.time - start < 4f)
            {
                if (IsHeld || AttachedTo != null) yield break;      // 又被拿起来，或者后来戴上了
                if (m_Landed) break;
                still = Body.linearVelocity.sqrMagnitude < 0.15f * 0.15f ? still + Time.deltaTime : 0f;
                if (still > 0.25f && Time.time - start > 0.3f) break;
                yield return null;
            }
            if (!IsHeld && AttachedTo == null && builder != null)
                builder.StopThemeMusic(pickupMusic);
        }

        void OnCollisionEnter(Collision collision)
        {
            // 落地 = 碰到不是雪人的东西（地面、桌子……）
            if (IsHeld || AttachedTo != null) return;
            if (collision.collider.GetComponentInParent<SnowmanPart>() != null) return;
            m_Landed = true;
        }

        // ─────────────────────────────────────────────────────────────

        public void AttachTo(SnowmanPart part, Vector3 position, Quaternion rotation)
        {
            StopAllCoroutines();
            if (!Body.isKinematic)
            {
                Body.linearVelocity  = Vector3.zero;
                Body.angularVelocity = Vector3.zero;
            }
            Body.isKinematic = true;
            transform.SetParent(part.transform, true);
            transform.SetPositionAndRotation(position, rotation);
            AttachedTo = part;
        }

        /// <summary>从雪人上掉下来（推倒时）。</summary>
        public void FallOff(Vector3 impulse)
        {
            AttachedTo = null;
            transform.SetParent(m_HomeParent, true);
            Body.isKinematic = false;
            Body.useGravity  = true;
            Body.AddForce(impulse, ForceMode.Impulse);
        }

        public void ResetHome()
        {
            StopAllCoroutines();
            AttachedTo = null;
            if (!Body.isKinematic)
            {
                Body.linearVelocity  = Vector3.zero;
                Body.angularVelocity = Vector3.zero;
            }
            Body.isKinematic = true;
            transform.SetParent(m_HomeParent, true);
            transform.SetPositionAndRotation(m_HomePos, m_HomeRot);
        }
    }
}
