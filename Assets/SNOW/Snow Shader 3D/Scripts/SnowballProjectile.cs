using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Part3.Snowball
{
    /// <summary>
    /// Handles thrown snowballs.
    /// XR Grab Interactable supplies the release velocity through Throw On Detach.
    /// Play a 3D impact sound for the hit SnowSurface, scaled by collision speed.
    /// Fast impacts break the snowball and spawn snow particles.
    /// SnowballShaper supplies properties for hand-shaped snow.
    /// Large balls sound lower. Packed balls resist breaking and sound brighter.
    /// Loose snow breaks up in flight; uneven balls drift sideways.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class SnowballProjectile : MonoBehaviour
    {
        [Header("Impacts")]
        [Tooltip("Break speed in metres per second. Packed snow withstands faster impacts.")]
        public float breakSpeed = 2.5f;

        [Tooltip("Ignore slower impacts to avoid repeated sounds while rolling.")]
        public float minSoundSpeed = 0.6f;

        [Tooltip("Impact speed at which playback reaches full volume.")]
        public float fullVolumeSpeed = 9f;

        [Tooltip("Optional snow particles spawned when the ball breaks.")]
        public GameObject splatPrefab;

        [Header("Hand-shaped snowballs")]
        [Tooltip("Snow below this packing threshold (0 to 1) breaks up in flight.")]
        public float looseThreshold = 0.2f;

        [Tooltip("Maximum lateral acceleration for irregular snowballs in metres per second squared.")]
        public float maxWobble = 6f;

        [Header("Cleanup")]
        [Tooltip("Seconds before an unattended thrown ball disappears. Zero disables cleanup.")]
        public float lifetimeAfterRelease = 30f;

        /// <summary>Whether the released ball is still in flight.</summary>
        public bool IsFlying { get; private set; }

        XRGrabInteractable m_Grab;
        Rigidbody          m_Body;
        SnowballShaper     m_Shaper;
        float   m_ReleasedAt = -1f;
        float   m_DisintegrateAt = -1f;
        bool    m_Broken;
        Vector2 m_WobbleSeed;

        void Awake()
        {
            m_Grab   = GetComponent<XRGrabInteractable>();
            m_Body   = GetComponent<Rigidbody>();
            m_Shaper = GetComponent<SnowballShaper>();
            m_WobbleSeed = new Vector2(Random.Range(0f, 100f), Random.Range(0f, 100f));
        }

        /// <summary>Radius relative to a standard snowball (1).</summary>
        float Size => m_Shaper != null ? m_Shaper.RadiusFactor : 1f;
        /// <summary>Packing from 0 to 1. A ball without a shaper is treated as fully packed.</summary>
        float Packing => m_Shaper != null ? m_Shaper.Packing : 1f;
        float Irregularity => m_Shaper != null ? m_Shaper.Irregularity : 0f;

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
            IsFlying         = false;
            m_ReleasedAt     = -1f;
            m_DisintegrateAt = -1f;
        }

        void OnReleased(SelectExitEventArgs args)
        {
            if (m_Grab != null && m_Grab.isSelected) return;   // The other hand still holds the ball.
            MarkThrown();
        }

        /// <summary>Mark the ball as thrown when launching it from code, including desktop tests.</summary>
        public void MarkThrown()
        {
            IsFlying     = true;
            m_ReleasedAt = Time.time;

            // Looser snow breaks up sooner in flight.
            m_DisintegrateAt = -1f;
            if (m_Shaper != null && Packing < looseThreshold)
                m_DisintegrateAt = Time.time + Mathf.Lerp(0.12f, 0.45f, Packing / Mathf.Max(0.01f, looseThreshold));
        }

        void Update()
        {
            if (m_DisintegrateAt > 0f && Time.time >= m_DisintegrateAt)
            {
                m_DisintegrateAt = -1f;
                // Only airborne throws crumble; gently released snow falls normally.
                if (IsFlying && !m_Broken && m_Body != null && m_Body.linearVelocity.magnitude > 3f)
                {
                    Disintegrate();
                    return;
                }
            }

            if (m_ReleasedAt < 0f || lifetimeAfterRelease <= 0f) return;
            if (m_Grab != null && m_Grab.isSelected) return;
            if (Time.time - m_ReleasedAt > lifetimeAfterRelease) Destroy(gameObject);
        }

        void FixedUpdate()
        {
            // Uneven snow drifts sideways as it flies.
            if (!IsFlying || m_Body == null || m_Body.isKinematic) return;
            float irregular = Irregularity;
            if (irregular < 0.02f) return;

            Vector3 v = m_Body.linearVelocity;
            float speed = v.magnitude;
            if (speed < 2f) return;

            Vector3 forward = v / speed;
            Vector3 side = Vector3.Cross(forward, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(forward, Vector3.right);
            side.Normalize();
            Vector3 up = Vector3.Cross(side, forward);

            float t  = (Time.time - m_ReleasedAt) * 3f;
            float nx = Mathf.PerlinNoise(m_WobbleSeed.x, t) * 2f - 1f;
            float ny = Mathf.PerlinNoise(m_WobbleSeed.y, t) * 2f - 1f;
            float strength = maxWobble * irregular * Mathf.Clamp01(speed / 10f);
            m_Body.AddForce((side * nx + up * ny) * strength, ForceMode.Acceleration);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (m_Broken) return;
            if (m_Grab != null && m_Grab.isSelected) return;   // Ignore impacts while the ball is held.

            float speed = collision.relativeVelocity.magnitude;
            if (speed < minSoundSpeed) return;

            var type = SnowSurface.Resolve(collision.collider, out var surface);

            Vector3 point  = transform.position;
            Vector3 normal = Vector3.up;
            if (collision.contactCount > 0)
            {
                var contact = collision.GetContact(0);
                point  = contact.point;
                normal = contact.normal;
            }

            float packing = Packing;
            float volume = Mathf.Lerp(0.15f, 1f, Mathf.InverseLerp(minSoundSpeed, fullVolumeSpeed, speed));
            // Large balls sound lower; loose snow sounds muffled and packed snow snaps.
            volume = Mathf.Clamp01(volume * Mathf.Sqrt(Size) * Mathf.Lerp(0.55f, 1f, packing));
            float pitchScale = Mathf.Clamp(Mathf.Pow(Size, -0.2f), 0.75f, 1.2f) * Mathf.Lerp(0.92f, 1.08f, packing);
            SnowballAudioBank.PlayImpact(type, surface, point, volume, pitchScale);

            IsFlying = false;
            m_DisintegrateAt = -1f;

            // Greater packing increases impact resistance.
            float effectiveBreakSpeed = m_Shaper != null ? breakSpeed * Mathf.Lerp(0.3f, 1.6f, packing) : breakSpeed;
            if (speed >= effectiveBreakSpeed)
                Break(point, normal);
        }

        void Break(Vector3 point, Vector3 normal)
        {
            m_Broken = true;

            if (splatPrefab != null)
            {
                var rotation = normal.sqrMagnitude > 0.001f ? Quaternion.LookRotation(normal) : Quaternion.identity;
                var splat = Instantiate(splatPrefab, point, rotation);
                // Loose snow breaks apart more readily and produces more particles.
                splat.transform.localScale *= Size * Mathf.Lerp(1.4f, 1f, Packing);
                Destroy(splat, 3f);
            }

            Destroy(gameObject);
        }

        /// <summary>Break loose snow apart in flight.</summary>
        void Disintegrate()
        {
            m_Broken = true;
            Vector3 pos = transform.position;
            Vector3 vel = m_Body != null ? m_Body.linearVelocity : Vector3.zero;

            if (splatPrefab != null)
            {
                var rotation = vel.sqrMagnitude > 0.01f ? Quaternion.LookRotation(-vel) : Quaternion.identity;
                var splat = Instantiate(splatPrefab, pos, rotation);
                splat.transform.localScale *= Size * 1.4f;
                Destroy(splat, 3f);
            }

            SnowballSfx.PlayAt(SnowballSfx.GetPlaceholder(SnowSurfaceType.Snow), pos,
                               0.3f * Mathf.Sqrt(Size), 1.35f, 0.4f, 12f);
            Debug.Log("[Part3] Loose snow broke apart in flight. Squeeze it with both hands before throwing.");
            Destroy(gameObject);
        }
    }
}
