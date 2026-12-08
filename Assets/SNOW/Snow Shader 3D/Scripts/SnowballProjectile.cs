using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Part3.Snowball
{
    /// <summary>
    /// 挂在雪球上。负责：
    ///   · 松手后进入“飞行”状态（扔出去的速度由 XR Grab Interactable 的 Throw On Detach 提供）
    ///   · 撞到东西时，根据对方的 SnowSurface 播放对应材质的 3D 撞击声，音量跟撞击速度走
    ///   · 速度够大就碎掉：播放雪花粒子并销毁
    ///   · 跟着手搓出来的雪球走（SnowballShaper）：
    ///       越大越响越闷、碎开的雪花越大；压得越实越不容易碎、声音越脆；
    ///       没捏实的松雪扔出去会在空中散开；歪歪扭扭的雪球飞的时候会飘
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class SnowballProjectile : MonoBehaviour
    {
        [Header("撞击")]
        [Tooltip("撞击速度超过这个值（米/秒）雪球会碎掉（压实的雪球会再硬一些，松雪更容易碎）")]
        public float breakSpeed = 2.5f;

        [Tooltip("撞击速度低于这个值不发声（比如在地上轻轻滚）")]
        public float minSoundSpeed = 0.6f;

        [Tooltip("撞击速度达到这个值时音量最大")]
        public float fullVolumeSpeed = 9f;

        [Tooltip("碎掉时生成的雪花粒子（可选）")]
        public GameObject splatPrefab;

        [Header("手搓的雪球")]
        [Tooltip("压实程度低于这个值（0~1）的雪团扔出去会在空中散开")]
        public float looseThreshold = 0.2f;

        [Tooltip("歪歪扭扭的雪球飞行时最大的侧向飘动（米/秒²）")]
        public float maxWobble = 6f;

        [Header("清理")]
        [Tooltip("扔出去后多少秒没人捡就自动消失，0 = 不消失")]
        public float lifetimeAfterRelease = 30f;

        /// <summary>当前是否处于扔出去、还没落地的状态。</summary>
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

        /// <summary>雪球半径相对标准雪球的倍数（标准 = 1）。</summary>
        float Size => m_Shaper != null ? m_Shaper.RadiusFactor : 1f;
        /// <summary>压实程度 0..1（没有 SnowballShaper 时当作压实的标准雪球）。</summary>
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
            if (m_Grab != null && m_Grab.isSelected) return;   // 另一只手还握着，没扔
            MarkThrown();
        }

        /// <summary>松手扔出去，或者用代码直接发射时调用（例如桌面测试）。</summary>
        public void MarkThrown()
        {
            IsFlying     = true;
            m_ReleasedAt = Time.time;

            // 没捏实的松雪：飞一小段就散开（越松散得越快）
            m_DisintegrateAt = -1f;
            if (m_Shaper != null && Packing < looseThreshold)
                m_DisintegrateAt = Time.time + Mathf.Lerp(0.12f, 0.45f, Packing / Mathf.Max(0.01f, looseThreshold));
        }

        void Update()
        {
            if (m_DisintegrateAt > 0f && Time.time >= m_DisintegrateAt)
            {
                m_DisintegrateAt = -1f;
                // 只有真的用力扔出去才会在空中散；轻轻放下的就让它自己掉下去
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
            // 歪歪扭扭、疙疙瘩瘩的雪球飞的时候受力不均，会往旁边飘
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
            if (m_Grab != null && m_Grab.isSelected) return;   // 还拿在手里时不触发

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
            // 大雪球更响、更闷；小雪球更轻、更脆；松雪“噗”一下比较闷，压实的雪球“啪”比较脆
            volume = Mathf.Clamp01(volume * Mathf.Sqrt(Size) * Mathf.Lerp(0.55f, 1f, packing));
            float pitchScale = Mathf.Clamp(Mathf.Pow(Size, -0.2f), 0.75f, 1.2f) * Mathf.Lerp(0.92f, 1.08f, packing);
            SnowballAudioBank.PlayImpact(type, surface, point, volume, pitchScale);

            IsFlying = false;
            m_DisintegrateAt = -1f;

            // 压得越实越硬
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
                // 大雪球碎开的雪花也大；松雪溅得更开
                splat.transform.localScale *= Size * Mathf.Lerp(1.4f, 1f, Packing);
                Destroy(splat, 3f);
            }

            Destroy(gameObject);
        }

        /// <summary>松雪在空中散开。</summary>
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
            Debug.Log("[Part3] 雪没捏实，扔出去在空中散开了（用两只手挤一挤再扔）");
            Destroy(gameObject);
        }
    }
}
