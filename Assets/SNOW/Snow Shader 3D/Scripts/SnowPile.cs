using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Part3.Snowball
{
    /// <summary>Four snow types corresponding to Exhibit 1.</summary>
    public enum SnowType
    {
        FreshPowder,   // Fresh powder: light, loose handfuls that crumble easily.
        Compacted,     // Compacted snow: a standard ball with a firm squeak.
        WetSnow,       // Wet snow: large, heavy handfuls that pack easily.
        IceCrust       // Ice crust: hard and heavy, producing the largest handfuls.
    }

    /// <summary>
    /// Attach to a snow pile with an XR Simple Interactable.
    /// Grab near the pile to hear the snow crunch, feel haptic feedback and pick up loose snow.
    /// Merge or shape it with both hands using the grab action, then release to throw.
    /// SnowSoundSynthesizer generates the crunch using the pile's snow properties.
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class SnowPile : MonoBehaviour
    {
        [Header("Snow type")]
        public SnowType snowType = SnowType.Compacted;

        [Header("Snowball")]
        [Tooltip("Snowball prefab with XR Grab Interactable and SnowballProjectile.")]
        public XRGrabInteractable snowballPrefab;

        [Tooltip("Maximum number of live balls before older ones are recycled.")]
        public int maxSnowballs = 15;

        [Tooltip("Minimum interval between spawns in seconds.")]
        public float cooldown = 0.25f;

        [Header("Close-range gathering")]
        public bool  requireHandNearby = true;
        [Tooltip("Maximum hand distance from the surface in metres. Prevents gathering snow with a distant ray.")]
        public float maxHandDistance = 0.45f;

        [Header("Audio")]
        [Tooltip("Procedural snow synthesizer. If unassigned, use recordings or the fallback sound.")]
        public SnowSoundSynthesizer crunchSynth;

        [Tooltip("Optional recordings that override synthesized snow.")]
        public AudioClip[] makeClips;

        [Header("Controller haptics")]
        [Range(0f, 1f)] public float hapticAmplitude = 0.5f;
        public float hapticDuration = 0.12f;

        static readonly List<SnowPile> s_All = new List<SnowPile>();
        /// <summary>Active snow piles used to position the instruction board.</summary>
        public static IReadOnlyList<SnowPile> All => s_All;

        XRSimpleInteractable m_Pile;
        Collider[] m_Colliders;
        float m_LastMadeTime = -10f;
        readonly List<GameObject> m_Made = new List<GameObject>();

        void Awake()
        {
            m_Pile = GetComponent<XRSimpleInteractable>();
            m_Colliders = GetComponentsInChildren<Collider>();
            ApplySnowTypeToSynth();
        }

        void OnEnable()
        {
            s_All.Add(this);
            m_Pile.selectEntered.AddListener(OnPileGrabbed);
        }

        void OnDisable()
        {
            s_All.Remove(this);
            m_Pile.selectEntered.RemoveListener(OnPileGrabbed);
        }

        /// <summary>Find a pile within radius metres of point, or return null. Used when adding snow to a held ball.</summary>
        public static SnowPile FindTouching(Vector3 point, float radius)
        {
            SnowPile best = null;
            float bestDist = radius;
            for (int i = 0; i < s_All.Count; i++)
            {
                var pile = s_All[i];
                if (pile == null || !pile.HasColliders) continue;
                float d = pile.DistanceToPile(point);
                if (d <= bestDist) { best = pile; bestDist = d; }
            }
            return best;
        }

        void OnPileGrabbed(SelectEnterEventArgs args)
        {
            // Defer the selection change to avoid nested select events.
            StartCoroutine(MakeSnowballNextFrame(args.interactorObject, args.manager));
        }

        IEnumerator MakeSnowballNextFrame(IXRSelectInteractor interactor, XRInteractionManager manager)
        {
            yield return null;

            if (manager == null) manager = m_Pile.interactionManager;
            if (interactor == null || manager == null) yield break;

            // Spawn at most one ball per hand per frame.
            if (m_Pile.interactorsSelecting.Contains(interactor))
                manager.SelectExit(interactor, m_Pile);

            if (snowballPrefab == null)
            {
                Debug.LogWarning("[SnowPile] No snowball prefab assigned.", this);
                yield break;
            }

            if (Time.time - m_LastMadeTime < cooldown) yield break;
            if (interactor.hasSelection) yield break;             // The hand already holds an object.

            Vector3 hand = interactor.GetAttachTransform(m_Pile).position;
            // Require proximity in VR but allow distant selection during desktop simulation.
            bool headsetActive = UnityEngine.XR.XRSettings.isDeviceActive;
            if (requireHandNearby && headsetActive && DistanceToPile(hand) > maxHandDistance) yield break;

            m_LastMadeTime = Time.time;
            CleanupOldSnowballs();

            // Start with loose snow whose size and handling depend on the pile.
            var ball = Instantiate(snowballPrefab, hand, Quaternion.identity);
            var shaper = ball.GetComponent<SnowballShaper>();
            if (shaper != null) shaper.InitFromPile(this);
            else ball.transform.localScale = snowballPrefab.transform.localScale * SizeFactor(snowType);

            var projectile = ball.GetComponent<SnowballProjectile>();
            if (projectile != null) projectile.breakSpeed *= HardnessFactor(snowType);

            // Prevent freshly spawned snowballs from colliding with their source pile.
            var pileCols = GetComponentsInChildren<Collider>();
            foreach (var bc in ball.GetComponentsInChildren<Collider>())
                foreach (var pc in pileCols)
                    Physics.IgnoreCollision(bc, pc, true);

            m_Made.Add(ball.gameObject);

            // Deliver the ball to the hand.
            manager.SelectEnter(interactor, ball);

            PlayMakeSound(hand);
            SendHaptic(interactor, hapticAmplitude, hapticDuration);
        }

        // ─────────────────────────────────────────────────────────────

        bool HasColliders => m_Colliders != null && m_Colliders.Length > 0;

        /// <summary>Distance to the pile surface in metres.</summary>
        public float DistanceToPile(Vector3 point)
        {
            if (m_Colliders == null) m_Colliders = GetComponentsInChildren<Collider>();
            float best = float.MaxValue;
            foreach (var c in m_Colliders)
            {
                if (c == null || !c.enabled) continue;
                best = Mathf.Min(best, Vector3.Distance(c.ClosestPoint(point), point));
            }
            return best == float.MaxValue ? 0f : best;
        }

        void CleanupOldSnowballs()
        {
            m_Made.RemoveAll(go => go == null);
            while (m_Made.Count >= Mathf.Max(1, maxSnowballs))
            {
                var oldest = m_Made[0];
                m_Made.RemoveAt(0);
                var grab = oldest != null ? oldest.GetComponent<XRGrabInteractable>() : null;
                if (grab != null && grab.isSelected) continue;   // Keep any ball that is still held.
                if (oldest != null) Destroy(oldest);
            }
        }

        /// <summary>Play the sound of gathering snow or adding snow to a ball.</summary>
        public void PlayMakeSound(Vector3 position)
        {
            if (makeClips != null && makeClips.Length > 0)
            {
                SnowballSfx.PlayAt(makeClips[Random.Range(0, makeClips.Length)], position, 0.9f,
                                   1f + Random.Range(-0.06f, 0.06f), 0.4f, 15f);
                return;
            }

            if (crunchSynth != null)
            {
                crunchSynth.TriggerFootstep();
                return;
            }

            SnowballSfx.PlayAt(SnowballSfx.GetPlaceholder(SnowSurfaceType.Snow), position, 0.8f, 1f, 0.4f, 15f);
        }

        /// <summary>Map the four snow types to the synthesizer's five physical parameters.</summary>
        public void ApplySnowTypeToSynth()
        {
            if (crunchSynth == null) return;

            switch (snowType)
            {
                case SnowType.FreshPowder:
                    crunchSynth.SetDensity(100f);  crunchSynth.SetMoisture(0.02f);
                    crunchSynth.SetCompaction(0.1f); crunchSynth.SetCrystalSize(0.2f);
                    crunchSynth.SetTemperature(-15f);
                    break;
                case SnowType.Compacted:
                    crunchSynth.SetDensity(400f);  crunchSynth.SetMoisture(0.03f);
                    crunchSynth.SetCompaction(0.55f); crunchSynth.SetCrystalSize(0.4f);
                    crunchSynth.SetTemperature(-20f);
                    break;
                case SnowType.WetSnow:
                    crunchSynth.SetDensity(450f);  crunchSynth.SetMoisture(0.25f);
                    crunchSynth.SetCompaction(0.4f); crunchSynth.SetCrystalSize(0.6f);
                    crunchSynth.SetTemperature(-1f);
                    break;
                case SnowType.IceCrust:
                    crunchSynth.SetDensity(500f);  crunchSynth.SetMoisture(0.02f);
                    crunchSynth.SetCompaction(0.9f); crunchSynth.SetCrystalSize(0.5f);
                    crunchSynth.SetTemperature(-18f);
                    break;
            }
        }

        static float SizeFactor(SnowType t)
        {
            switch (t)
            {
                case SnowType.FreshPowder: return 0.85f;
                case SnowType.WetSnow:     return 1.15f;
                case SnowType.IceCrust:    return 0.95f;
                default:                   return 1f;
            }
        }

        static float HardnessFactor(SnowType t)
        {
            switch (t)
            {
                case SnowType.FreshPowder: return 0.6f;   // A loose handful.
                case SnowType.IceCrust:    return 1.8f;   // Hard, bulky ice.
                default:                   return 1f;
            }
        }

        /// <summary>
        /// Send haptic feedback using the first available SendHapticImpulse(float, float) method.
        /// Reflection avoids a compile-time dependency on a particular XRI version.
        /// </summary>
        internal static void SendHaptic(IXRSelectInteractor interactor, float amplitude, float duration)
        {
            if (interactor == null || amplitude <= 0f || duration <= 0f) return;

            var args = new object[] { amplitude, duration };
            var signature = new[] { typeof(float), typeof(float) };

            foreach (var mb in interactor.transform.GetComponentsInParent<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                var method = mb.GetType().GetMethod("SendHapticImpulse",
                    BindingFlags.Public | BindingFlags.Instance, null, signature, null);
                if (method == null) continue;
                try { method.Invoke(mb, args); return; }
                catch { /* Ignore incompatible signatures and try the next method. */ }
            }
        }
    }
}
