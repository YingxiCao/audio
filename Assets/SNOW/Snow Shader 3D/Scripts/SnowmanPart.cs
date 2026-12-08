using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Part3.Snowball
{
    /// <summary>
    /// A large, medium or small snowman body section.
    /// Release it over the base or a stacked section to snap it into place.
    /// Use two hands to resize it with the XR General Grab Transformer.
    /// A thrown snowball or a hand push can topple the stack.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class SnowmanPart : MonoBehaviour
    {
        public SnowmanBuilder builder;

        public bool      IsStacked { get; private set; }
        public Rigidbody Body      { get; private set; }
        public bool      IsHeld    => m_Grab != null && m_Grab.isSelected;

        /// <summary>Current world-space radius, including scale.</summary>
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
            if (IsHeld) return;                 // One hand still holds the section.

            // A kinematic section must be allowed to fall after release.
            Body.isKinematic = false;
            Body.useGravity  = true;
            StartCoroutine(TrySnapAfterRelease());
        }

        IEnumerator TrySnapAfterRelease()
        {
            // Wait for XRI to apply throw velocity before deciding whether to make it kinematic.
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

            // Topple the snowman if a thrown snowball hits fast enough.
            if (collision.collider.GetComponentInParent<SnowballProjectile>() == null) return;
            if (collision.relativeVelocity.magnitude < builder.knockOverSnowballSpeed) return;

            Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
            Vector3 push  = transform.position - point;
            builder.KnockOver(push, point);
        }
    }
}
