using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Part3.Snowball
{
    /// <summary>四种雪（对应 PPT Exhibit 1）。</summary>
    public enum SnowType
    {
        FreshPowder,   // 新雪：松软，捏出来的雪球小、容易碎
        Compacted,     // 压实雪：会吱吱响，标准雪球
        WetSnow,       // 湿雪：最好捏，雪球大，声音闷
        IceCrust       // 冰壳：硬，带冰裂声，雪球不容易碎
    }

    /// <summary>
    /// 造雪球：挂在雪堆上（需要 XR Simple Interactable）。
    /// 玩家把手伸到雪堆上按抓取键（grip）→ 播放捏雪声 + 手柄震动 → 手里出现一团松散的雪，
    /// 之后像真人一样用两只手挤、搓成雪球（见 SnowballShaper），松手就扔出去。整个过程只用 Grip。
    /// 捏雪声使用组员写的 SnowSoundSynthesizer，按这堆雪的类型设置物理参数。
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class SnowPile : MonoBehaviour
    {
        [Header("雪的类型")]
        public SnowType snowType = SnowType.Compacted;

        [Header("雪球")]
        [Tooltip("雪球 Prefab（需要 XR Grab Interactable + SnowballProjectile）")]
        public XRGrabInteractable snowballPrefab;

        [Tooltip("场景里最多同时存在多少个从这堆雪捏出来的雪球")]
        public int maxSnowballs = 15;

        [Tooltip("两次捏雪球之间的最短间隔（秒）")]
        public float cooldown = 0.25f;

        [Header("只允许近距离捏雪")]
        public bool  requireHandNearby = true;
        [Tooltip("手离雪堆表面超过这个距离（米）就不生成雪球（防止远距离射线抓取）")]
        public float maxHandDistance = 0.45f;

        [Header("声音")]
        [Tooltip("组员的程序化雪声合成器；为空则用 makeClips 或占位声")]
        public SnowSoundSynthesizer crunchSynth;

        [Tooltip("可选：用录音代替合成器")]
        public AudioClip[] makeClips;

        [Header("手柄震动")]
        [Range(0f, 1f)] public float hapticAmplitude = 0.5f;
        public float hapticDuration = 0.12f;

        static readonly List<SnowPile> s_All = new List<SnowPile>();
        /// <summary>场景里所有的雪堆（玩法提示牌用来找位置）。</summary>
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

        /// <summary>离 point 在 radius（米）以内的雪堆，没有就返回 null。用来判断手里的雪团有没有碰到雪堆。</summary>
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
            // 在 select 事件里直接切换选择会嵌套调用，所以推迟到下一帧
            StartCoroutine(MakeSnowballNextFrame(args.interactorObject, args.manager));
        }

        IEnumerator MakeSnowballNextFrame(IXRSelectInteractor interactor, XRInteractionManager manager)
        {
            yield return null;

            if (manager == null) manager = m_Pile.interactionManager;
            if (interactor == null || manager == null) yield break;

            // 先让手“放开”雪堆
            if (m_Pile.interactorsSelecting.Contains(interactor))
                manager.SelectExit(interactor, m_Pile);

            if (snowballPrefab == null)
            {
                Debug.LogWarning("[SnowPile] 没有设置 snowballPrefab", this);
                yield break;
            }

            if (Time.time - m_LastMadeTime < cooldown) yield break;
            if (interactor.hasSelection) yield break;             // 手里已经有东西

            Vector3 hand = interactor.GetAttachTransform(m_Pile).position;
            // 戴头显时只允许手伸到雪堆上捏；用键鼠模拟器测试时允许用射线远距离抓，方便测试
            bool headsetActive = UnityEngine.XR.XRSettings.isDeviceActive;
            if (requireHandNearby && headsetActive && DistanceToPile(hand) > maxHandDistance) yield break;

            m_LastMadeTime = Time.time;
            CleanupOldSnowballs();

            // 抓出来的是一团松散的雪（大小、手感跟雪的类型有关），之后用手挤、搓成雪球
            var ball = Instantiate(snowballPrefab, hand, Quaternion.identity);
            var shaper = ball.GetComponent<SnowballShaper>();
            if (shaper != null) shaper.InitFromPile(this);
            else ball.transform.localScale = snowballPrefab.transform.localScale * SizeFactor(snowType);

            var projectile = ball.GetComponent<SnowballProjectile>();
            if (projectile != null) projectile.breakSpeed *= HardnessFactor(snowType);

            // 刚捏出来的雪球不要和雪堆本身相撞
            var pileCols = GetComponentsInChildren<Collider>();
            foreach (var bc in ball.GetComponentsInChildren<Collider>())
                foreach (var pc in pileCols)
                    Physics.IgnoreCollision(bc, pc, true);

            m_Made.Add(ball.gameObject);

            // 把雪球放进手里
            manager.SelectEnter(interactor, ball);

            PlayMakeSound(hand);
            SendHaptic(interactor, hapticAmplitude, hapticDuration);
        }

        // ─────────────────────────────────────────────────────────────

        bool HasColliders => m_Colliders != null && m_Colliders.Length > 0;

        /// <summary>点到雪堆表面的距离（米）。</summary>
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
                if (grab != null && grab.isSelected) continue;   // 别删掉手里拿着的
                if (oldest != null) Destroy(oldest);
            }
        }

        /// <summary>捏雪 / 往雪团上加雪的声音。</summary>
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

        /// <summary>把这堆雪的类型映射到组员合成器的五个物理参数。</summary>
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
                case SnowType.FreshPowder: return 0.6f;   // 一碰就散
                case SnowType.IceCrust:    return 1.8f;   // 硬，不容易碎
                default:                   return 1f;
            }
        }

        /// <summary>
        /// 手柄震动。用反射调用控制器上的 SendHapticImpulse(float, float)，
        /// 这样不依赖 XRI 某个具体版本的类名，换版本也不会编译报错。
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
                catch { /* 忽略，继续找下一个 */ }
            }
        }
    }
}
