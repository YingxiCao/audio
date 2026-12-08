using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Part3.Snowball
{
    /// <summary>
    /// Shapes a snowball held between the controllers using the grab action.
    /// Each action has a distinct physical gesture.
    ///
    /// Gather: grab a handful of loose, uneven snow from a pile.
    /// Merge: touch two held handfuls together to form one larger ball.
    /// Hold with both hands: grab the held ball with the other hand.
    /// Pack: move the hands together to harden and flatten the snow along the squeeze axis.
    /// Round: twist or rub the hands together to smooth the surface.
    /// Throw: release one hand, swing the other and release the ball.
    ///
    /// SnowballProjectile uses the resulting shape and packing.
    /// Packed, round snow flies straighter; loose snow crumbles and irregular snow drifts.
    /// Wet snow shapes easily; fresh snow packs less tightly and ice crust is bulky and harder to throw.
    /// SnowballHowToPlay provides instructions in the headset.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class SnowballShaper : MonoBehaviour
    {
        [Header("Snowball visuals")]
        public MeshFilter visual;
        public Renderer   visualRenderer;

        [Header("Snow amount (1 = one packed ball, 8 cm in diameter)")]
        public float minSnow = 0.3f;
        public float maxSnow = 20f;

        [Header("Packing")]
        [Tooltip("Packing rate while squeezing inward.")]
        public float twoHandPackRate = 1.5f;
        [Tooltip("Volume of fully loose snow relative to packed snow.")]
        public float looseVolume = 1.9f;
        [Tooltip("Maximum hand distance from the surface for shaping in metres.")]
        public float squeezeReach = 0.2f;
        [Tooltip("Ignore closing speeds below this value in metres per second to filter controller jitter.")]
        public float squeezeDeadzone = 0.02f;
        [Tooltip("Ignore rubbing speeds below this threshold in approximate metres per second.")]
        public float rubDeadzone = 0.6f;

        [Header("Shape")]
        [Tooltip("Rate at which rubbing rounds the snow.")]
        public float roundRate = 1.2f;
        [Tooltip("Maximum flattening along the squeeze axis.")]
        public float maxAspect = 2.2f;

        [Header("Audio")]
        [Range(0f, 1f)] public float hapticAmplitude = 0.35f;
        [Range(0f, 1f)] public float soundVolume = 0.2f;

        [Header("Handling")]
        [Tooltip("Mass of one standard snowball in kilograms.")]
        public float massPerSnow = 0.15f;
        [Tooltip("Hand velocity multiplier on release. Higher values throw farther.")]
        public float baseThrowVelocityScale = 2.2f;
        [Tooltip("Throw speed of a large snowball relative to a standard one.")]
        public float biggestThrowFactor = 0.75f;

        // ─────────────────────────────────────────────────────────────

        /// <summary>Snow amount relative to a standard ball.</summary>
        public float Snow { get; private set; } = 1f;
        /// <summary>Packing ranges from loose (0) to fully packed (1).</summary>
        public float Packing { get; private set; } = 0.2f;
        /// <summary>Surface roughness from 0 to 1.</summary>
        public float Lumpiness { get; private set; } = 0.3f;
        /// <summary>Radius relative to a standard ball.</summary>
        public float RadiusFactor { get; private set; } = 1f;
        /// <summary>Irregularity from flattening and roughness. Higher values increase drift.</summary>
        public float Irregularity
        {
            get
            {
                float mx = Mathf.Max(m_Axis.x, Mathf.Max(m_Axis.y, m_Axis.z));
                float mn = Mathf.Min(m_Axis.x, Mathf.Min(m_Axis.y, m_Axis.z));
                float flat = Mathf.InverseLerp(1f, maxAspect, mx / Mathf.Max(0.01f, mn));
                return Mathf.Clamp01(flat * 0.6f + Lumpiness * 0.8f);
            }
        }
        public SnowType SnowKind { get; private set; } = SnowType.Compacted;
        /// <summary>Number of hands currently holding the ball.</summary>
        public int HolderCount => m_Grab != null ? m_Grab.interactorsSelecting.Count : 0;
        /// <summary>Held balls used by the instruction display.</summary>
        public static IReadOnlyList<SnowballShaper> Active => s_Active;
        public float WorldRadius => 0.5f * transform.lossyScale.x;

        static readonly List<SnowballShaper> s_Active = new List<SnowballShaper>();
        static int s_NextId;
        int m_Id;

        XRGrabInteractable m_Grab;
        Rigidbody m_Body;
        Vector3   m_BaseScale;

        // Shape along three local axes, normalized to a product of one.
        Vector3 m_Axis = Vector3.one;

        // Snow properties
        float m_PackMul = 1f, m_MaxPacking = 1f, m_MinLump = 0.03f, m_NewSnowPacking = 0.2f;

        // Components
        Mesh     m_Mesh;
        Vector3[] m_Verts;
        float[]  m_Noise, m_Fluff;
        bool     m_MeshDirty = true;
        MaterialPropertyBlock m_Block;

        // Two-hand tracking
        bool       m_HasPrev;
        float      m_PrevDist;
        Vector3    m_PrevAB;
        Quaternion m_PrevRel;

        // Accumulated sound and haptic feedback
        float m_SqueezeAccum, m_RubAccum;

        // ─────────────────────────────────────────────────────────────

        void Awake()
        {
            m_Id   = ++s_NextId;
            m_Grab = GetComponent<XRGrabInteractable>();
            m_Body = GetComponent<Rigidbody>();
            m_Grab.selectMode = InteractableSelectMode.Multiple;   // Allow both hands to hold the ball.
            // Keep the ball between the hands as they move together.
            if (GetComponent<SnowballTwoHandTransformer>() == null)
                gameObject.AddComponent<SnowballTwoHandTransformer>();
            m_BaseScale = transform.localScale;
            m_Block = new MaterialPropertyBlock();
            BuildMesh(Random.Range(0, 100000));
            ApplyShape();
        }

        void OnEnable()
        {
            s_Active.Add(this);
            m_Grab.selectEntered.AddListener(OnGrabbed);
            m_Grab.selectExited.AddListener(OnReleased);
        }

        void OnDisable()
        {
            s_Active.Remove(this);
            m_Grab.selectEntered.RemoveListener(OnGrabbed);
            m_Grab.selectExited.RemoveListener(OnReleased);
        }

        void OnDestroy()
        {
            if (m_Mesh != null) Destroy(m_Mesh);
        }

        /// <summary>Initialize loose snow using the properties of the source pile.</summary>
        public void InitFromPile(SnowPile pile)
        {
            SetSnowType(pile != null ? pile.snowType : SnowType.Compacted);

            float scoop = SnowKind == SnowType.WetSnow ? 1.2f : SnowKind == SnowType.FreshPowder ? 0.9f : 1f;
            Snow      = scoop;
            Packing   = m_NewSnowPacking;
            Lumpiness = SnowKind == SnowType.IceCrust ? 0.75f : SnowKind == SnowType.FreshPowder ? 0.45f : 0.55f;
            m_Axis    = new Vector3(Random.Range(0.85f, 1.15f), Random.Range(0.8f, 1.1f), Random.Range(0.85f, 1.2f));
            NormalizeAxis();
            ApplyShape();
        }

        /// <summary>Create a ball of a specified size and packing for desktop tests.</summary>
        public void InitForTest(float radiusFactor, float packing)
        {
            SetSnowType(SnowType.Compacted);
            Packing   = Mathf.Clamp01(packing);
            Snow      = Mathf.Clamp(Mathf.Pow(radiusFactor, 3f) / Mathf.Lerp(looseVolume, 1f, Packing), minSnow, maxSnow);
            Lumpiness = Mathf.Lerp(0.6f, 0.03f, Packing);
            float wob = (1f - Packing) * 0.25f;
            m_Axis    = new Vector3(1f + Random.Range(-wob, wob), 1f + Random.Range(-wob, wob), 1f + Random.Range(-wob, wob));
            NormalizeAxis();
            ApplyShape();
        }

        void SetSnowType(SnowType t)
        {
            SnowKind = t;
            switch (t)
            {
                case SnowType.FreshPowder: m_PackMul = 0.6f; m_MaxPacking = 0.7f; m_MinLump = 0.06f; m_NewSnowPacking = 0.05f; break;
                case SnowType.WetSnow:     m_PackMul = 1.6f; m_MaxPacking = 1f;   m_MinLump = 0.02f; m_NewSnowPacking = 0.30f; break;
                case SnowType.IceCrust:    m_PackMul = 0.7f; m_MaxPacking = 1f;   m_MinLump = 0.10f; m_NewSnowPacking = 0.30f; break;
                default:                   m_PackMul = 1f;   m_MaxPacking = 1f;   m_MinLump = 0.03f; m_NewSnowPacking = 0.22f; break;
            }
        }

        // ─────────────────────────────────────────────────────────────
        // Grab and release
        // ─────────────────────────────────────────────────────────────

        void OnGrabbed(SelectEnterEventArgs args)  => m_HasPrev = false;
        void OnReleased(SelectExitEventArgs args)  => m_HasPrev = false;

        // ─────────────────────────────────────────────────────────────

        void Update()
        {
            var holders = m_Grab.interactorsSelecting;
            if (holders.Count == 0) return;

            bool changed = false;

            if (holders.Count >= 2)
                changed |= TwoHands(holders[0], holders[1]);
            else
            {
                m_HasPrev = false;
                if (TryMergeWithOtherHand(holders[0])) return;
            }

            if (changed) ApplyShape();
        }

        void LateUpdate()
        {
            if (m_MeshDirty) UpdateMesh();
        }

        // Two-hand squeezing and rubbing

        bool TwoHands(IXRSelectInteractor a, IXRSelectInteractor b)
        {
            var ta = a.GetAttachTransform(m_Grab);
            var tb = b.GetAttachTransform(m_Grab);
            Vector3 ab = tb.position - ta.position;
            float dist = ab.magnitude;
            if (dist < 1e-4f) return false;

            // Take an initial hand pose so the first frame does not register as rubbing.
            Quaternion invA = Quaternion.Inverse(ta.rotation);
            Vector3    abLocal = invA * ab;
            Quaternion rel     = invA * tb.rotation;

            if (!m_HasPrev)
            {
                m_HasPrev = true; m_PrevDist = dist; m_PrevAB = abLocal; m_PrevRel = rel;
                return false;
            }

            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            Vector3 u = ab / dist;
            float width = Mathf.Max(0.02f, WidthAlong(u));
            bool changed = false;

            // Measure closing speed to determine compression and the shape deformation.
            // Require both hands near the surface to prevent remote shaping.
            float approach = m_PrevDist - dist - squeezeDeadzone * dt;
            if (approach > 0f && dist < width + squeezeReach)
            {
                Squeeze(u, Mathf.Min(0.25f, approach / width));
                changed = true;
            }

            // Combine relative twisting and tangential sliding, allowing for controller noise.
            float turn = Quaternion.Angle(m_PrevRel, rel) * Mathf.Deg2Rad;
            Vector3 lu = abLocal / dist;
            Vector3 move = abLocal - m_PrevAB;
            Vector3 sideways = move - Vector3.Dot(move, lu) * lu;
            float rub = turn * 0.5f + sideways.magnitude / width - rubDeadzone * dt;
            if (rub > 0f && dist < width + squeezeReach)
            {
                Rub(Mathf.Min(rub, 0.3f));
                changed = true;
            }

            m_PrevDist = dist; m_PrevAB = abLocal; m_PrevRel = rel;
            return changed;
        }

        /// <summary>Ball width along world direction u in metres.</summary>
        float WidthAlong(Vector3 u)
        {
            Vector3 l = transform.InverseTransformDirection(u).normalized;
            float h = Mathf.Sqrt(Sq(m_Axis.x * l.x) + Sq(m_Axis.y * l.y) + Sq(m_Axis.z * l.z));
            return 2f * WorldRadius * h;
        }

        void Squeeze(Vector3 worldDir, float strain)
        {
            // Increase packing.
            float before = Packing;
            Packing = Mathf.Min(m_MaxPacking, Packing + strain * twoHandPackRate * m_PackMul * (1f - Packing));

            // Flatten along the squeeze axis and expand the other axes slightly.
            Vector3 l = transform.InverseTransformDirection(worldDir).normalized;
            float k = strain * 0.5f;
            m_Axis = new Vector3(m_Axis.x * (1f - k * l.x * l.x),
                                 m_Axis.y * (1f - k * l.y * l.y),
                                 m_Axis.z * (1f - k * l.z * l.z));
            NormalizeAxis();

            // Compression also smooths surface irregularities.
            Lumpiness = Mathf.Max(m_MinLump, Lumpiness * (1f - strain * 0.8f));

            m_SqueezeAccum += strain + (Packing - before);
            if (m_SqueezeAccum >= 0.06f)
            {
                m_SqueezeAccum = 0f;
                Crunch(Mathf.Lerp(0.7f, 1.1f, Packing), Mathf.Lerp(0.85f, 1.3f, Packing));   // Packed snow squeaks more sharply.
                HapticAll(hapticAmplitude, 0.04f);
            }
        }

        void Rub(float amount)
        {
            float t = Mathf.Clamp01(amount * roundRate);
            m_Axis = Vector3.Lerp(m_Axis, Vector3.one, t);
            NormalizeAxis();
            Lumpiness = Mathf.MoveTowards(Lumpiness, m_MinLump, amount * 0.5f);
            Packing = Mathf.Min(m_MaxPacking, Packing + amount * 0.15f * m_PackMul * (1f - Packing));

            m_RubAccum += amount;
            if (m_RubAccum >= 0.2f)
            {
                m_RubAccum = 0f;
                Crunch(0.35f, Mathf.Lerp(1.2f, 1.5f, Packing));                 // Soft rubbing sound.
                HapticAll(hapticAmplitude * 0.4f, 0.02f);
            }
        }

        // Keyboard simulation for DesktopSnowballTester.

        /// <summary>Simulate squeezing along worldDir with both hands.</summary>
        public void DesktopSqueeze(Vector3 worldDir, float strain)
        {
            if (strain <= 0f || worldDir.sqrMagnitude < 1e-6f) return;
            Squeeze(worldDir.normalized, Mathf.Min(strain, 0.25f));
            ApplyShape();
        }

        /// <summary>Simulate rubbing with both hands.</summary>
        public void DesktopRub(float amount)
        {
            if (amount <= 0f) return;
            Rub(Mathf.Min(amount, 0.3f));
            ApplyShape();
        }

        /// <summary>Simulate merging another freshly gathered handful.</summary>
        public void DesktopMergeHandful()
        {
            float add = Mathf.Min(1f, maxSnow - Snow);
            if (add <= 0f) return;
            float total = Snow + add;
            Packing   = (Packing * Snow + m_NewSnowPacking * add) / total;
            Lumpiness = Mathf.Clamp01(Mathf.Max(Lumpiness, 0.55f) + 0.1f);
            Snow      = total;
            Crunch(0.9f, 0.9f);
            ApplyShape();
        }

        // Merge two held snowballs on contact.

        bool TryMergeWithOtherHand(IXRSelectInteractor myHand)
        {
            for (int i = 0; i < s_Active.Count; i++)
            {
                var other = s_Active[i];
                if (other == null || other == this) continue;
                var otherHolders = other.m_Grab.interactorsSelecting;
                if (otherHolders.Count != 1 || otherHolders[0] == myHand) continue;

                float touch = (WorldRadius + other.WorldRadius) * 0.85f;
                if ((other.transform.position - transform.position).sqrMagnitude > touch * touch) continue;

                // The larger ball absorbs the smaller one. Break ties by ID to merge only once.
                if (other.Snow > Snow || (Mathf.Approximately(other.Snow, Snow) && other.m_Id > m_Id))
                    continue;

                Absorb(other, otherHolders[0]);
                return true;
            }
            return false;
        }

        void Absorb(SnowballShaper other, IXRSelectInteractor otherHand)
        {
            var manager = m_Grab.interactionManager;
            if (manager == null) return;

            float total = Snow + other.Snow;
            Packing   = (Packing * Snow + other.Packing * other.Snow) / total;
            Lumpiness = Mathf.Clamp01(Mathf.Max(Lumpiness, other.Lumpiness) + 0.1f);
            m_Axis    = Vector3.Lerp(m_Axis, other.m_Axis, other.Snow / total);
            NormalizeAxis();
            Snow = Mathf.Min(maxSnow, total);

            manager.SelectExit(otherHand, other.m_Grab);
            Destroy(other.gameObject);
            manager.SelectEnter(otherHand, (IXRSelectInteractable)m_Grab);   // Transfer the other hand to the merged ball.

            Crunch(0.9f, 0.9f);
            HapticAll(hapticAmplitude * 1.4f, 0.08f);
            SnowPile.SendHaptic(otherHand, hapticAmplitude * 1.4f, 0.08f);
            ApplyShape();
        }

        // ─────────────────────────────────────────────────────────────
        // Apply changes to the object.
        // ─────────────────────────────────────────────────────────────

        void ApplyShape()
        {
            RadiusFactor = Mathf.Pow(Snow * Mathf.Lerp(looseVolume, 1f, Packing), 1f / 3f);
            Vector3 scale = m_BaseScale * RadiusFactor;

            // Update the XRI target scale as well so it persists on the next frame.
            m_Grab.SetTargetLocalScale(scale);
            transform.localScale = scale;

            if (m_Body != null) m_Body.mass = Mathf.Max(0.02f, massPerSnow * Snow);

            float biggest = Mathf.Pow(maxSnow, 1f / 3f);
            float factor = RadiusFactor <= 1f
                ? Mathf.Lerp(1.1f, 1f, Mathf.InverseLerp(0.6f, 1f, RadiusFactor))
                : Mathf.Lerp(1f, biggestThrowFactor, Mathf.InverseLerp(1f, biggest, RadiusFactor));
            m_Grab.throwVelocityScale = baseThrowVelocityScale * factor;

            m_MeshDirty = true;

            // Packed snow is smoother and slightly darker.
            if (visualRenderer != null)
            {
                visualRenderer.GetPropertyBlock(m_Block);
                m_Block.SetColor("_BaseColor", Color.Lerp(new Color(1f, 1f, 1f), new Color(0.86f, 0.92f, 0.99f), Packing));
                m_Block.SetFloat("_Smoothness", Mathf.Lerp(0.05f, 0.55f, Packing));
                visualRenderer.SetPropertyBlock(m_Block);
            }
        }

        void NormalizeAxis()
        {
            m_Axis = new Vector3(Mathf.Max(0.2f, m_Axis.x), Mathf.Max(0.2f, m_Axis.y), Mathf.Max(0.2f, m_Axis.z));
            for (int i = 0; i < 4; i++)
            {
                float mx = Mathf.Max(m_Axis.x, Mathf.Max(m_Axis.y, m_Axis.z));
                float mn = Mathf.Min(m_Axis.x, Mathf.Min(m_Axis.y, m_Axis.z));
                if (mx / mn <= maxAspect) break;
                m_Axis = Vector3.Lerp(m_Axis, Vector3.one, 0.15f);
            }
            float vol = m_Axis.x * m_Axis.y * m_Axis.z;
            m_Axis /= Mathf.Pow(vol, 1f / 3f);
        }

        // ─────────────────────────────────────────────────────────────
        // Mesh deformation combines shape noise, flattening, packing and loose surface detail.
        // ─────────────────────────────────────────────────────────────

        static Vector3[] s_Dirs;
        static int[]     s_Tris;

        void BuildMesh(int seed)
        {
            if (visual == null) return;
            if (s_Dirs == null) BuildIcosphere(3, out s_Dirs, out s_Tris);

            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            Vector3 RandDir() => new Vector3(R() * 2f - 1f, R() * 2f - 1f, R() * 2f - 1f).normalized;

            // Coarse deformation and fine grain give the handful a natural outline.
            var k = new[] { RandDir(), RandDir(), RandDir(), RandDir() };
            var f = new[] { 2.2f + R() * 1.5f, 3.1f + R() * 1.5f, 4.5f + R() * 2f, 6.5f + R() * 2f };
            var p = new[] { R() * 6.3f, R() * 6.3f, R() * 6.3f, R() * 6.3f };
            var w = new[] { 0.45f, 0.3f, 0.17f, 0.08f };

            int n = s_Dirs.Length;
            m_Noise = new float[n];
            m_Fluff = new float[n];
            m_Verts = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float s = 0f;
                for (int j = 0; j < 4; j++) s += w[j] * Mathf.Sin(Vector3.Dot(s_Dirs[i], k[j]) * f[j] + p[j]);
                m_Noise[i] = s;
                m_Fluff[i] = R() * 2f - 1f;
            }

            m_Mesh = new Mesh { name = "Snowball (shaped)" };
            m_Mesh.MarkDynamic();
            m_Mesh.vertices  = s_Dirs;
            m_Mesh.triangles = s_Tris;
            visual.sharedMesh = m_Mesh;
            UpdateMesh();
        }

        void UpdateMesh()
        {
            m_MeshDirty = false;
            if (m_Mesh == null || m_Verts == null) return;

            float lump  = Lumpiness * 0.24f;
            float fluff = (1f - Packing) * 0.06f;
            for (int i = 0; i < m_Verts.Length; i++)
            {
                float r = 0.5f * (1f + lump * m_Noise[i] + fluff * m_Fluff[i]);
                Vector3 d = s_Dirs[i] * r;
                m_Verts[i] = new Vector3(d.x * m_Axis.x, d.y * m_Axis.y, d.z * m_Axis.z);
            }
            m_Mesh.vertices = m_Verts;
            m_Mesh.RecalculateNormals();
            m_Mesh.RecalculateBounds();
        }

        static void BuildIcosphere(int subdivisions, out Vector3[] verts, out int[] tris)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new List<Vector3>
            {
                new Vector3(-1,  t, 0), new Vector3( 1,  t, 0), new Vector3(-1, -t, 0), new Vector3( 1, -t, 0),
                new Vector3( 0, -1, t), new Vector3( 0,  1, t), new Vector3( 0, -1,-t), new Vector3( 0,  1,-t),
                new Vector3( t,  0,-1), new Vector3( t,  0, 1), new Vector3(-t,  0,-1), new Vector3(-t,  0, 1),
            };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var f = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
            };
            for (int s = 0; s < subdivisions; s++)
            {
                var cache = new Dictionary<long, int>();
                var nf = new List<int>(f.Count * 4);
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (cache.TryGetValue(key, out int idx)) return idx;
                    v.Add(((v[a] + v[b]) * 0.5f).normalized);
                    cache[key] = v.Count - 1;
                    return v.Count - 1;
                }
                for (int i = 0; i < f.Count; i += 3)
                {
                    int a = f[i], b = f[i + 1], c = f[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nf.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                f = nf;
            }
            verts = v.ToArray();
            tris  = f.ToArray();
        }

        // ─────────────────────────────────────────────────────────────
        // Audio and haptics
        // ─────────────────────────────────────────────────────────────

        void Crunch(float loudness, float pitch)
        {
            SnowballSfx.PlayAt(SnowballSfx.GetPlaceholder(SnowSurfaceType.Snow), transform.position,
                               Mathf.Clamp01(soundVolume * loudness),
                               pitch * (1f + Random.Range(-0.06f, 0.06f)), 0.3f, 8f);
        }

        void HapticAll(float amplitude, float duration)
        {
            var holders = m_Grab.interactorsSelecting;
            for (int i = 0; i < holders.Count; i++)
                SnowPile.SendHaptic(holders[i], amplitude, duration);
        }

        static float Sq(float x) => x * x;
    }
}
