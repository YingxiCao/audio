using System;
using System.Collections.Generic;
using UnityEngine;

namespace Part3.Snowball
{
    /// <summary>
    /// Maps impact surfaces to sounds. Add one bank to the scene.
    /// Assign recordings to the Clips list for each material.
    /// Materials without recordings can use synthesized impact sounds.
    /// </summary>
    public class SnowballAudioBank : MonoBehaviour
    {
        [Serializable]
        public class SurfaceClips
        {
            public SnowSurfaceType surface;
            public AudioClip[] clips;
            [Range(0f, 2f)] public float volume = 1f;
        }

        [Tooltip("Randomly choose one impact clip for this material.")]
        public List<SurfaceClips> impactClips = new List<SurfaceClips>();

        [Tooltip("Use synthesized sounds for materials without clips.")]
        public bool usePlaceholderWhenEmpty = true;

        [Header("Random pitch variation per impact")]
        [Range(0f, 0.3f)] public float pitchVariation = 0.08f;

        [Header("3D audio range")]
        public float minDistance = 0.8f;
        public float maxDistance = 40f;

        static SnowballAudioBank s_Instance;

        public static SnowballAudioBank Instance
        {
            get
            {
                if (s_Instance == null) s_Instance = FindAnyObjectByType<SnowballAudioBank>();
                return s_Instance;
            }
        }

        void OnEnable()  { if (s_Instance == null) s_Instance = this; }
        void OnDisable() { if (s_Instance == this) s_Instance = null; }

        /// <summary>Play an impact at the contact point, with synthesized fallback available without a bank.</summary>
        public static void PlayImpact(SnowSurfaceType type, SnowSurface surface, Vector3 position, float volume01, float pitchScale = 1f)
        {
            var bank = Instance;

            AudioClip clip = null;
            float vol = volume01;

            // Try the surface-specific override first.
            if (surface != null)
            {
                vol *= surface.volumeMultiplier;
                clip = PickRandom(surface.overrideClips);
            }

            // Look up the material in the audio bank.
            if (clip == null && bank != null)
            {
                var set = bank.Find(type);
                if (set != null)
                {
                    clip = PickRandom(set.clips);
                    vol *= set.volume;
                }
            }

            // Use the synthesized fallback.
            if (clip == null && (bank == null || bank.usePlaceholderWhenEmpty))
                clip = SnowballSfx.GetPlaceholder(type);

            float pv    = bank != null ? bank.pitchVariation : 0.08f;
            float minD  = bank != null ? bank.minDistance : 0.8f;
            float maxD  = bank != null ? bank.maxDistance : 40f;
            float pitch = (1f + UnityEngine.Random.Range(-pv, pv)) * pitchScale;

            SnowballSfx.PlayAt(clip, position, vol, pitch, minD, maxD);
        }

        SurfaceClips Find(SnowSurfaceType type)
        {
            foreach (var s in impactClips)
                if (s != null && s.surface == type && s.clips != null && s.clips.Length > 0)
                    return s;
            return null;
        }

        static AudioClip PickRandom(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0) return null;
            return clips[UnityEngine.Random.Range(0, clips.Length)];
        }
    }
}
