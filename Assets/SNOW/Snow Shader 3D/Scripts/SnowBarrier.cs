using System.Collections.Generic;
using UnityEngine;

namespace Part3.Snowball
{
    /// <summary>
    /// A circular snow curtain marks the boundary of the third exhibit.
    /// Falling snow and a translucent blue wall show the boundary.
    /// Outside the boundary, loop outsideMusic (Back to December).
    /// Fade down the snowman music at the same time.
    /// On re-entry, fade out the outside track and restore the snowman music.
    /// Brighten the wall as the player approaches the edge.
    /// Measure horizontal distance from this object's position, ignoring height.
    /// </summary>
    public class SnowBarrier : MonoBehaviour
    {
        [Header("Boundary (horizontal radius in metres, centred on this object)")]
        public float radius = 8f;

        [Header("Outside music")]
        public AudioClip outsideMusic;
        [Range(0f, 1f)] public float outsideVolume = 0.8f;
        [Tooltip("Fade duration in seconds.")]
        public float fadeSeconds = 1.5f;
        [Tooltip("Fade the snowman music out on exit and restore it on re-entry.")]
        public bool duckInsideMusic = true;

        [Header("Boundary wall")]
        public Renderer wallRenderer;
        public Color wallColor = new Color(0.62f, 0.82f, 1f, 0.65f);
        [Tooltip("Distance from the edge at which the wall starts glowing, in metres.")]
        public float edgeGlowDistance = 1.5f;

        [Tooltip("Leave empty to track the main camera, including the headset pose.")]
        public Transform player;

        /// <summary>Whether the player is currently outside the boundary.</summary>
        public bool PlayerOutside { get; private set; }

        AudioSource m_Source;
        float m_Blend;                 // Fade progress from inside (0) to outside (1).
        SnowmanBuilder[] m_Builders;
        MaterialPropertyBlock m_Block;
        static readonly int s_ColorId = Shader.PropertyToID("_BaseColor");

        void Awake()
        {
            m_Source = gameObject.AddComponent<AudioSource>();
            m_Source.clip         = outsideMusic;
            m_Source.loop         = true;
            m_Source.playOnAwake  = false;
            m_Source.spatialBlend = 0f;    // Use 2D playback throughout the outside area.
            m_Source.volume       = 0f;

            // Find the snowman builders in this scene to attenuate their music outside.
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

        /// <summary>Horizontal distance from the player to the centre.</summary>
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
                    // Restart a stopped track; continue playback if it is still fading.
                    if (outsideMusic != null && !m_Source.isPlaying)
                    {
                        m_Source.clip = outsideMusic;
                        m_Source.time = 0f;
                        m_Source.Play();
                    }
                    Debug.Log("[Part3] Left the snow barrier. Outside music: " + (outsideMusic != null ? outsideMusic.name : "(unassigned)"));
                }
                else
                {
                    Debug.Log("[Part3] Returned inside the snow barrier.");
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

            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 1.3f);       // Gentle pulsing glow.
            float near  = hasPlayer
                ? 1f - Mathf.Clamp01(Mathf.Abs(dist - radius) / Mathf.Max(0.01f, edgeGlowDistance))
                : 0f;                                                          // Increase brightness near the boundary.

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
