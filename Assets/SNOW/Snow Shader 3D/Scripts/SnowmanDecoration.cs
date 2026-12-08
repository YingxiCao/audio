using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Part3.Snowball
{
    /// <summary>Default placement slot when a decoration is attached automatically.</summary>
    public enum DecorationSlot
    {
        EyeLeft, EyeRight, Nose, Hat,
        Button1, Button2, Button3,
        ArmLeft, ArmRight,
        Other
    }

    /// <summary>Local axis that faces away from the snowball surface.</summary>
    public enum AttachAlign
    {
        OutwardForward,   // Local +Z faces out for eyes, nose, buttons and branch arms.
        OutwardUp         // Local +Y faces out for hats.
    }

    /// <summary>
    /// Snowman decorations include eyes, a carrot nose, hats, buttons and branch arms.
    /// Release a decoration near the surface to attach it; pick it up again to detach it.
    /// Musical hats play on pickup and fade out when dropped onto the ground or table.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class SnowmanDecoration : MonoBehaviour
    {
        public SnowmanBuilder builder;
        public DecorationSlot slot  = DecorationSlot.Other;
        public AttachAlign    align = AttachAlign.OutwardForward;

        [Tooltip("Offset from the surface when attached. Negative values embed the decoration.")]
        public float surfaceOffset = -0.01f;

        [Tooltip("Optional looping theme played when this decoration is picked up.")]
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

            // Restore the original parent after XRI releases an item previously attached to a snowball.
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

            // Wait for an unattached hat to land before stopping its theme.
            if (pickupMusic != null && AttachedTo == null && !IsHeld)
                yield return StopMusicWhenLanded();
        }

        IEnumerator StopMusicWhenLanded()
        {
            float start = Time.time, still = 0f;
            while (Time.time - start < 4f)
            {
                if (IsHeld || AttachedTo != null) yield break;      // Cancel if picked up again or attached.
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
            // Treat a collision other than the snowman as a landing on the ground, table or wall.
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

        /// <summary>Detach and fall when the snowman is knocked over.</summary>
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
