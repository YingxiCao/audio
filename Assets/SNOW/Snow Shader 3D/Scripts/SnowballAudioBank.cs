using System;
using System.Collections.Generic;
using UnityEngine;

namespace Part3.Snowball
{
    /// <summary>
    /// 场景里放一个：管理“雪球砸到什么材质 → 播什么声音”。
    /// 把 freesound / soundbible 下载的音效拖到对应材质的 Clips 里即可；
    /// 某个材质没有放音效时，会自动用程序合成的占位声。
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

        [Tooltip("每种材质的撞击声（每次随机选一个）")]
        public List<SurfaceClips> impactClips = new List<SurfaceClips>();

        [Tooltip("没有放音效的材质，使用程序合成的占位声")]
        public bool usePlaceholderWhenEmpty = true;

        [Header("随机变化，让每次听起来不一样")]
        [Range(0f, 0.3f)] public float pitchVariation = 0.08f;

        [Header("3D 声音距离")]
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

        /// <summary>播放撞击声。场景里没有 AudioBank 时也能工作（用占位声）。</summary>
        public static void PlayImpact(SnowSurfaceType type, SnowSurface surface, Vector3 position, float volume01, float pitchScale = 1f)
        {
            var bank = Instance;

            AudioClip clip = null;
            float vol = volume01;

            // 1) 物体自己指定的音效
            if (surface != null)
            {
                vol *= surface.volumeMultiplier;
                clip = PickRandom(surface.overrideClips);
            }

            // 2) AudioBank 里按材质找
            if (clip == null && bank != null)
            {
                var set = bank.Find(type);
                if (set != null)
                {
                    clip = PickRandom(set.clips);
                    vol *= set.volume;
                }
            }

            // 3) 占位音效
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
