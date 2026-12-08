using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Part3.Snowball
{
    /// <summary>
    /// 像真人一样搓雪球（挂在雪球 Prefab 上）。左右手柄就是左右手，整个过程只用 Grip 一个键，
    /// 其他都靠手的动作，每个功能只有一种做法：
    ///
    ///   · 抓雪：手伸进雪堆按住 Grip → 手里是一团松散、坑坑洼洼的雪
    ///   · 变大：两只手各抓一团，碰在一起 → 合成一团更大的雪，两只手一起握着
    ///   · 双手握：一只手拿着雪团，另一只手也按 Grip 抓住它
    ///   · 压实：两只手握着往里挤 → 变硬、变小，被挤的方向会变扁
    ///   · 搓圆：两只手握着互相拧、来回搓 → 越搓越圆、越光滑
    ///   · 扔：松开一只手，另一只手甩出去松开 Grip
    ///
    /// 搓出来的雪球决定扔出去的效果（见 SnowballProjectile）：
    ///   压得越实越圆，飞得越直、越不容易碎、声音越脆；松散的雪扔出去在空中就散；歪歪扭扭的会飘。
    /// 不同雪质手感不同：湿雪最好捏，新雪（粉雪）捏不太实，冰壳雪块大、疙疙瘩瘩。
    /// 头显里的玩法提示见 SnowballHowToPlay。
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class SnowballShaper : MonoBehaviour
    {
        [Header("显示（子物体上的雪团网格）")]
        public MeshFilter visual;
        public Renderer   visualRenderer;

        [Header("雪量（1 = 一个压实的标准雪球，直径 8 cm）")]
        public float minSnow = 0.3f;
        public float maxSnow = 20f;

        [Header("压实")]
        [Tooltip("两只手往里挤时压实得多快")]
        public float twoHandPackRate = 1.5f;
        [Tooltip("完全松散的雪占的体积是压实后的多少倍")]
        public float looseVolume = 1.9f;
        [Tooltip("两只手离雪球表面多远以内才算在挤 / 搓（米）")]
        public float squeezeReach = 0.2f;
        [Tooltip("两只手靠近速度低于这个（米/秒）不算挤，过滤手柄抖动")]
        public float squeezeDeadzone = 0.02f;
        [Tooltip("搓的速度低于这个（大约 弧度/秒）不算搓，过滤手柄抖动")]
        public float rubDeadzone = 0.6f;

        [Header("形状")]
        [Tooltip("搓圆的速度")]
        public float roundRate = 1.2f;
        [Tooltip("最扁能扁到长短轴之比多少")]
        public float maxAspect = 2.2f;

        [Header("反馈")]
        [Range(0f, 1f)] public float hapticAmplitude = 0.35f;
        [Range(0f, 1f)] public float soundVolume = 0.5f;

        [Header("手感")]
        [Tooltip("一份雪（标准雪球）的质量 kg")]
        public float massPerSnow = 0.15f;
        [Tooltip("扔出去的速度 = 手甩的速度 × 这个倍数，越大扔得越远")]
        public float baseThrowVelocityScale = 2.2f;
        [Tooltip("最大的雪球扔出去的速度是标准雪球的多少")]
        public float biggestThrowFactor = 0.75f;

        // ─────────────────────────────────────────────────────────────

        /// <summary>雪量（1 = 标准雪球）。</summary>
        public float Snow { get; private set; } = 1f;
        /// <summary>0 = 松散的一团雪，1 = 压得很实。</summary>
        public float Packing { get; private set; } = 0.2f;
        /// <summary>表面坑坑洼洼的程度 0..1。</summary>
        public float Lumpiness { get; private set; } = 0.3f;
        /// <summary>半径相对标准雪球的倍数。</summary>
        public float RadiusFactor { get; private set; } = 1f;
        /// <summary>不规则程度 0..1（扁 + 疙瘩），越大扔出去越飘。</summary>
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
        /// <summary>现在有几只手握着这团雪。</summary>
        public int HolderCount => m_Grab != null ? m_Grab.interactorsSelecting.Count : 0;
        /// <summary>场景里所有的雪团（玩法提示用）。</summary>
        public static IReadOnlyList<SnowballShaper> Active => s_Active;
        public float WorldRadius => 0.5f * transform.lossyScale.x;

        static readonly List<SnowballShaper> s_Active = new List<SnowballShaper>();
        static int s_NextId;
        int m_Id;

        XRGrabInteractable m_Grab;
        Rigidbody m_Body;
        Vector3   m_BaseScale;

        // 形状：沿雪球自身三个轴的伸缩（乘积 = 1）
        Vector3 m_Axis = Vector3.one;

        // 雪质
        float m_PackMul = 1f, m_MaxPacking = 1f, m_MinLump = 0.03f, m_NewSnowPacking = 0.2f;

        // 网格
        Mesh     m_Mesh;
        Vector3[] m_Verts;
        float[]  m_Noise, m_Fluff;
        bool     m_MeshDirty = true;
        MaterialPropertyBlock m_Block;

        // 双手
        bool       m_HasPrev;
        float      m_PrevDist;
        Vector3    m_PrevAB;
        Quaternion m_PrevRel;

        // 声音 / 震动累计
        float m_SqueezeAccum, m_RubAccum;

        // ─────────────────────────────────────────────────────────────

        void Awake()
        {
            m_Id   = ++s_NextId;
            m_Grab = GetComponent<XRGrabInteractable>();
            m_Body = GetComponent<Rigidbody>();
            m_Grab.selectMode = InteractableSelectMode.Multiple;   // 两只手可以同时握
            // 双手抱着时雪球待在两只手中间，两手一起拉近 / 推远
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

        /// <summary>刚从雪堆里抓出来：一团松散的雪，雪质决定手感。</summary>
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

        /// <summary>桌面测试用：直接给一个大小和压实程度的雪球。</summary>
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
        //  抓 / 放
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

        // ── 两只手：挤 + 搓 ────────────────────────────────────────

        bool TwoHands(IXRSelectInteractor a, IXRSelectInteractor b)
        {
            var ta = a.GetAttachTransform(m_Grab);
            var tb = b.GetAttachTransform(m_Grab);
            Vector3 ab = tb.position - ta.position;
            float dist = ab.magnitude;
            if (dist < 1e-4f) return false;

            // 都换到左手（第一只手）的坐标里看：人整个转身、两只手一起移动时不算“搓”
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

            // 挤：两只手靠近多少，就往里压多少（拉开不会把雪拉长）。
            // 只在两只手真的贴着雪球时才算（防止用射线远距离抓住后一拉一推也能压）
            float approach = m_PrevDist - dist - squeezeDeadzone * dt;
            if (approach > 0f && dist < width + squeezeReach)
            {
                Squeeze(u, Mathf.Min(0.25f, approach / width));
                changed = true;
            }

            // 搓：两只手相对转动（拧）+ 两只手掌相对错开（来回搓）。手柄本身的轻微抖动不算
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

        /// <summary>雪球沿世界方向 u 的宽度（米）。</summary>
        float WidthAlong(Vector3 u)
        {
            Vector3 l = transform.InverseTransformDirection(u).normalized;
            float h = Mathf.Sqrt(Sq(m_Axis.x * l.x) + Sq(m_Axis.y * l.y) + Sq(m_Axis.z * l.z));
            return 2f * WorldRadius * h;
        }

        void Squeeze(Vector3 worldDir, float strain)
        {
            // 压实
            float before = Packing;
            Packing = Mathf.Min(m_MaxPacking, Packing + strain * twoHandPackRate * m_PackMul * (1f - Packing));

            // 被挤的方向变扁，其他方向鼓出来一点
            Vector3 l = transform.InverseTransformDirection(worldDir).normalized;
            float k = strain * 0.5f;
            m_Axis = new Vector3(m_Axis.x * (1f - k * l.x * l.x),
                                 m_Axis.y * (1f - k * l.y * l.y),
                                 m_Axis.z * (1f - k * l.z * l.z));
            NormalizeAxis();

            // 挤的时候表面也会平一点
            Lumpiness = Mathf.Max(m_MinLump, Lumpiness * (1f - strain * 0.8f));

            m_SqueezeAccum += strain + (Packing - before);
            if (m_SqueezeAccum >= 0.06f)
            {
                m_SqueezeAccum = 0f;
                Crunch(Mathf.Lerp(0.7f, 1.1f, Packing), Mathf.Lerp(0.85f, 1.3f, Packing));   // 越实越“吱吱”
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
                Crunch(0.35f, Mathf.Lerp(1.2f, 1.5f, Packing));                 // 轻轻的沙沙声
                HapticAll(hapticAmplitude * 0.4f, 0.02f);
            }
        }

        // ── 桌面测试：没有头显时用键盘模拟双手（见 DesktopSnowballTester）────

        /// <summary>模拟两只手沿 worldDir 方向往里挤。</summary>
        public void DesktopSqueeze(Vector3 worldDir, float strain)
        {
            if (strain <= 0f || worldDir.sqrMagnitude < 1e-6f) return;
            Squeeze(worldDir.normalized, Mathf.Min(strain, 0.25f));
            ApplyShape();
        }

        /// <summary>模拟两只手搓。</summary>
        public void DesktopRub(float amount)
        {
            if (amount <= 0f) return;
            Rub(Mathf.Min(amount, 0.3f));
            ApplyShape();
        }

        /// <summary>模拟再合进来一团刚抓的松雪（头显里是两只手各抓一团、碰在一起）。</summary>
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

        // ── 合雪：两只手各拿一团，碰到一起就合成一团 ─────────────────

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

                // 大的那团把小的吸进来（一样大时按 ID，保证只合一次）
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
            manager.SelectEnter(otherHand, (IXRSelectInteractable)m_Grab);   // 现在两只手一起握着这一团

            Crunch(0.9f, 0.9f);
            HapticAll(hapticAmplitude * 1.4f, 0.08f);
            SnowPile.SendHaptic(otherHand, hapticAmplitude * 1.4f, 0.08f);
            ApplyShape();
        }

        // ─────────────────────────────────────────────────────────────
        //  套用到物体上
        // ─────────────────────────────────────────────────────────────

        void ApplyShape()
        {
            RadiusFactor = Mathf.Pow(Snow * Mathf.Lerp(looseVolume, 1f, Packing), 1f / 3f);
            Vector3 scale = m_BaseScale * RadiusFactor;

            // 拿在手里时 XRI 每帧会套用它记住的大小，所以要同时告诉它，不然下一帧会被改回去
            m_Grab.SetTargetLocalScale(scale);
            transform.localScale = scale;

            if (m_Body != null) m_Body.mass = Mathf.Max(0.02f, massPerSnow * Snow);

            float biggest = Mathf.Pow(maxSnow, 1f / 3f);
            float factor = RadiusFactor <= 1f
                ? Mathf.Lerp(1.1f, 1f, Mathf.InverseLerp(0.6f, 1f, RadiusFactor))
                : Mathf.Lerp(1f, biggestThrowFactor, Mathf.InverseLerp(1f, biggest, RadiusFactor));
            m_Grab.throwVelocityScale = baseThrowVelocityScale * factor;

            m_MeshDirty = true;

            // 压得越实越光滑、带一点冰蓝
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
        //  雪团网格：球面 + 形状伸缩 + 疙瘩 + 松散的毛边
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

            // 几个大的起伏叠在一起 = 自然的雪团疙瘩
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
        //  声音 / 震动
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
