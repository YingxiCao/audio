using System.Collections.Generic;
using UnityEngine;

namespace Part3.Snowball
{
    /// <summary>
    /// 雪之结界：把第三部分整个区域围起来的一圈飘雪屏障。
    ///   · 结界边上是一圈不停飘落的雪幕 + 半透明的冰蓝光墙，地上有一圈发光的界线
    ///   · 玩家（头显 / 主相机）走出结界 → 淡入循环播放 outsideMusic（Back to December），
    ///     同时把堆雪人区的音乐淡出
    ///   · 走回结界 → 反过来：Back to December 淡出，结界里的音乐恢复
    ///   · 靠近边界时光墙会变亮，提醒玩家快到边了
    /// 只看水平距离（不管高度），圆心就是这个物体的位置。
    /// </summary>
    public class SnowBarrier : MonoBehaviour
    {
        [Header("范围（圆心 = 这个物体，水平半径，单位米）")]
        public float radius = 8f;

        [Header("离开结界时播放")]
        public AudioClip outsideMusic;
        [Range(0f, 1f)] public float outsideVolume = 0.8f;
        [Tooltip("淡入 / 淡出用多少秒")]
        public float fadeSeconds = 1.5f;
        [Tooltip("离开结界时把堆雪人区的音乐一起淡出，回来再恢复")]
        public bool duckInsideMusic = true;

        [Header("光墙显示")]
        public Renderer wallRenderer;
        public Color wallColor = new Color(0.62f, 0.82f, 1f, 0.65f);
        [Tooltip("离边界多近时光墙开始变亮（米）")]
        public float edgeGlowDistance = 1.5f;

        [Tooltip("留空 = 自动用主相机（戴头显时就是头的位置）")]
        public Transform player;

        /// <summary>玩家现在是否在结界外面。</summary>
        public bool PlayerOutside { get; private set; }

        AudioSource m_Source;
        float m_Blend;                 // 0 = 在结界里，1 = 在结界外（淡入淡出进度）
        SnowmanBuilder[] m_Builders;
        MaterialPropertyBlock m_Block;
        static readonly int s_ColorId = Shader.PropertyToID("_BaseColor");

        void Awake()
        {
            m_Source = gameObject.AddComponent<AudioSource>();
            m_Source.clip         = outsideMusic;
            m_Source.loop         = true;
            m_Source.playOnAwake  = false;
            m_Source.spatialBlend = 0f;    // 2D：在结界外哪里都一样响
            m_Source.volume       = 0f;

            // 找同一个场景里所有的堆雪人区，走出结界时把它们的音乐淡出
            var builders = new List<SnowmanBuilder>();
            foreach (var root in gameObject.scene.GetRootGameObjects())
                builders.AddRange(root.GetComponentsInChildren<SnowmanBuilder>(true));
            m_Builders = builders.ToArray();
            m_Block    = new MaterialPropertyBlock();
        }

        Transform Player
        {
            get
            {
                if (player != null) return player;
                var cam = Camera.main;
                return cam != null ? cam.transform : null;
            }
        }

        /// <summary>水平距离：玩家到结界圆心。</summary>
        public float DistanceToCenter(Vector3 worldPos)
        {
            Vector3 d = worldPos - transform.position;
            d.y = 0f;
            return d.magnitude;
        }

        void Update()
        {
            var p = Player;
            float dist = p != null ? DistanceToCenter(p.position) : 0f;
            bool outside = p != null && dist > radius;

            if (outside != PlayerOutside)
            {
                PlayerOutside = outside;
                if (outside)
                {
                    // 上一次已经完全淡出停掉了，就从头开始放；还在淡出中就接着放
                    if (outsideMusic != null && !m_Source.isPlaying)
                    {
                        m_Source.clip = outsideMusic;
                        m_Source.time = 0f;
                        m_Source.Play();
                    }
                    Debug.Log("[Part3] 离开了雪之结界 → 播放 " + (outsideMusic != null ? outsideMusic.name : "（没有设置音乐）"));
                }
                else
                {
                    Debug.Log("[Part3] 回到雪之结界里");
                }
            }

            float step = fadeSeconds > 0f ? Time.deltaTime / fadeSeconds : 1f;
            m_Blend = Mathf.MoveTowards(m_Blend, outside ? 1f : 0f, step);

            m_Source.volume = outsideVolume * m_Blend;
            if (m_Blend <= 0f && m_Source.isPlaying) m_Source.Stop();

            if (duckInsideMusic && m_Builders != null)
                foreach (var b in m_Builders)
                    if (b != null) b.SetMusicDuck(1f - m_Blend);

            UpdateWall(dist, p != null);
        }

        void UpdateWall(float dist, bool hasPlayer)
        {
            if (wallRenderer == null) return;

            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 1.3f);       // 缓慢呼吸
            float near  = hasPlayer
                ? 1f - Mathf.Clamp01(Mathf.Abs(dist - radius) / Mathf.Max(0.01f, edgeGlowDistance))
                : 0f;                                                          // 越靠近边界越亮

            var c = wallColor;
            c.a = Mathf.Clamp01(wallColor.a * pulse * (0.7f + 0.9f * near));

            wallRenderer.GetPropertyBlock(m_Block);
            m_Block.SetColor(s_ColorId, c);
            wallRenderer.SetPropertyBlock(m_Block);
        }

        void OnDisable()
        {
            if (m_Builders != null)
                foreach (var b in m_Builders)
                    if (b != null) b.SetMusicDuck(1f);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.55f, 0.8f, 1f, 0.9f);
            const int seg = 64;
            Vector3 c = transform.position;
            Vector3 prev = c + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                Vector3 next = c + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }
    }
}
