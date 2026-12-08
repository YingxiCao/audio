using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Part3.Snowball
{
    /// <summary>
    /// 雪人的一节身体（大 / 中 / 小雪球）。
    ///   · 用手拿起来，放到底座或上一节雪球上方松手 → 自动叠上去
    ///   · 两只手同时抓住往外拉 / 往里推 → 改变大小（XR General Grab Transformer 的双手缩放）
    ///   · 叠好的雪人被雪球砸中或被手推 → 推倒
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class SnowmanPart : MonoBehaviour
    {
        public SnowmanBuilder builder;

        public bool      IsStacked { get; private set; }
        public Rigidbody Body      { get; private set; }
        public bool      IsHeld    => m_Grab != null && m_Grab.isSelected;

        /// <summary>当前世界空间半径（会随缩放变化）。</summary>
        public float Radius
        {
            get
            {
                var s = transform.lossyScale;
                float scale = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                return (m_Collider != null ? m_Collider.radius : 0.5f) * scale;
            }
        }

        public Vector3 HomeScale => m_HomeScale;

        XRGrabInteractable m_Grab;
        SphereCollider     m_Collider;
        Vector3    m_HomePos, m_HomeScale;
        Quaternion m_HomeRot;

        void Awake()
        {
            Body       = GetComponent<Rigidbody>();
            m_Grab     = GetComponent<XRGrabInteractable>();
            m_Collider = GetComponent<SphereCollider>();
            m_HomePos   = transform.position;
            m_HomeRot   = transform.rotation;
            m_HomeScale = transform.localScale;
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
            if (builder == null) return;
            builder.NotifyBuilding();
            if (IsStacked) builder.Unstack(this);
        }

        void OnReleased(SelectExitEventArgs args)
        {
            if (IsHeld) return;                 // 双手缩放时只松了一只手

            // 拿起前如果是静止（kinematic）的，XRI 松手时会恢复成 kinematic，这里改回能掉落
            Body.isKinematic = false;
            Body.useGravity  = true;
            StartCoroutine(TrySnapAfterRelease());
        }

        IEnumerator TrySnapAfterRelease()
        {
            // 等 XRI 把“扔出去的速度”处理完再判断，避免给 kinematic 刚体设速度
            yield return new WaitForFixedUpdate();
            yield return null;
            if (IsHeld || builder == null) yield break;
            builder.TrySnap(this);
        }

        // ─────────────────────────────────────────────────────────────

        public void PlaceStacked(Vector3 position)
        {
            if (!Body.isKinematic)
            {
                Body.linearVelocity  = Vector3.zero;
                Body.angularVelocity = Vector3.zero;
            }
            Body.isKinematic = true;
            transform.position = position;
            IsStacked = true;
        }

        public void MakeLoose()
        {
            IsStacked = false;
            Body.isKinematic = false;
            Body.useGravity  = true;
        }

        public void ResetHome()
        {
            StopAllCoroutines();
            IsStacked = false;
            if (!Body.isKinematic)
            {
                Body.linearVelocity  = Vector3.zero;
                Body.angularVelocity = Vector3.zero;
            }
            Body.isKinematic = true;
            transform.SetPositionAndRotation(m_HomePos, m_HomeRot);
            transform.localScale = m_HomeScale;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!IsStacked || builder == null) return;

            // 被扔过来的雪球砸中，速度够大就推倒雪人
            if (collision.collider.GetComponentInParent<SnowballProjectile>() == null) return;
            if (collision.relativeVelocity.magnitude < builder.knockOverSnowballSpeed) return;

            Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
            Vector3 push  = transform.position - point;
            builder.KnockOver(push, point);
        }
    }
}
