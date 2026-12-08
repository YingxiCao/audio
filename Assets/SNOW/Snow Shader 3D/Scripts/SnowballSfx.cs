using System.Collections.Generic;
using UnityEngine;

namespace Part3.Snowball
{
    /// <summary>
    /// 1) 播放 3D 单次音效（声音从撞击点发出，玩家能听出方向）。
    /// 2) 在还没有导入真实录音时，用程序合成“占位”撞击声，保证一打开就有声音。
    ///    之后把 freesound 下载的音效拖进 SnowballAudioBank 就会自动替换。
    /// </summary>
    public static class SnowballSfx
    {
        const int VariantsPerSurface = 3;
        static readonly Dictionary<SnowSurfaceType, AudioClip[]> s_Cache = new Dictionary<SnowSurfaceType, AudioClip[]>();

        // ─────────────────────────────────────────────────────────────
        //  播放
        // ─────────────────────────────────────────────────────────────

        public static void PlayAt(AudioClip clip, Vector3 position, float volume, float pitch = 1f,
                                  float minDistance = 0.8f, float maxDistance = 40f)
        {
            if (clip == null || volume <= 0f) return;

            var go = new GameObject("SnowballSfx_" + clip.name);
            go.transform.position = position;

            var src = go.AddComponent<AudioSource>();
            src.playOnAwake  = false;
            src.clip         = clip;
            src.volume       = Mathf.Clamp01(volume);
            src.pitch        = pitch;
            src.spatialBlend = 1f;                       // 完全 3D
            src.dopplerLevel = 0f;
            src.rolloffMode  = AudioRolloffMode.Logarithmic;
            src.minDistance  = minDistance;
            src.maxDistance  = maxDistance;
            src.Play();

            Object.Destroy(go, clip.length / Mathf.Max(0.1f, pitch) + 0.2f);
        }

        // ─────────────────────────────────────────────────────────────
        //  占位音效（程序合成）
        // ─────────────────────────────────────────────────────────────

        public static AudioClip GetPlaceholder(SnowSurfaceType type)
        {
            if (!s_Cache.TryGetValue(type, out var clips) || clips == null || clips[0] == null)
            {
                clips = new AudioClip[VariantsPerSurface];
                for (int i = 0; i < clips.Length; i++)
                    clips[i] = Synthesize(type, i);
                s_Cache[type] = clips;
            }
            return clips[Random.Range(0, clips.Length)];
        }

        static AudioClip Synthesize(SnowSurfaceType type, int variant)
        {
            int sr = AudioSettings.outputSampleRate;
            if (sr <= 0) sr = 48000;

            float duration;
            switch (type)
            {
                case SnowSurfaceType.Glass: duration = 0.7f;  break;
                case SnowSurfaceType.Wood:  duration = 0.4f;  break;
                default:                    duration = 0.35f; break;
            }

            int n = Mathf.CeilToInt(duration * sr);
            var data = new float[n];
            var rng = new System.Random(((int)type + 1) * 7919 + variant * 104729);
            float detune = 1f + (variant - 1) * 0.045f;

            // “雪团拍扁”的基础层：所有表面都有
            float splatCut, splatTau, splatGain;
            switch (type)
            {
                case SnowSurfaceType.Snow:  splatCut = 1100f; splatTau = 0.075f; splatGain = 1.0f; break;
                case SnowSurfaceType.Glass: splatCut = 3200f; splatTau = 0.040f; splatGain = 0.45f; break;
                case SnowSurfaceType.Brick: splatCut = 1800f; splatTau = 0.050f; splatGain = 0.7f; break;
                case SnowSurfaceType.Wood:  splatCut = 2400f; splatTau = 0.050f; splatGain = 0.6f; break;
                default:                    splatCut = 1800f; splatTau = 0.060f; splatGain = 0.8f; break;
            }

            float lpSplat = 0f, lpLow = 0f, lpGrit = 0f;
            float aSplat = OnePole(splatCut, sr);
            float aLow   = OnePole(type == SnowSurfaceType.Brick ? 550f : 350f, sr);
            float aGrit  = OnePole(2200f, sr);

            float grainEnv = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float attack = Mathf.Clamp01(t / 0.002f);

                // 雪拍扁 + 细碎颗粒
                lpSplat += aSplat * (white - lpSplat);
                if (t < 0.12f && rng.NextDouble() < 0.004) grainEnv = 1f;
                grainEnv *= 0.992f;
                float splat = (lpSplat * 1.8f + white * grainEnv * 0.35f) * Mathf.Exp(-t / splatTau) * splatGain;

                float body = 0f;
                switch (type)
                {
                    case SnowSurfaceType.Wood:
                        // 木头：低沉的“咚”，几个衰减很快的分音
                        body = 0.55f * Mathf.Sin(2f * Mathf.PI * 185f * detune * t) * Mathf.Exp(-t / 0.060f)
                             + 0.30f * Mathf.Sin(2f * Mathf.PI * 432f * detune * t) * Mathf.Exp(-t / 0.040f)
                             + 0.15f * Mathf.Sin(2f * Mathf.PI * 705f * detune * t) * Mathf.Exp(-t / 0.025f);
                        break;

                    case SnowSurfaceType.Glass:
                        // 玻璃：清脆的“叮”，高频分音拖尾更长
                        body = 0.30f * Mathf.Sin(2f * Mathf.PI * 2350f * detune * t) * Mathf.Exp(-t / 0.22f)
                             + 0.22f * Mathf.Sin(2f * Mathf.PI * 3720f * detune * t) * Mathf.Exp(-t / 0.15f)
                             + 0.15f * Mathf.Sin(2f * Mathf.PI * 5180f * detune * t) * Mathf.Exp(-t / 0.10f)
                             + 0.08f * Mathf.Sin(2f * Mathf.PI * 6900f * detune * t) * Mathf.Exp(-t / 0.06f);
                        // 开头的一下硬碰撞
                        lpGrit += aGrit * (white - lpGrit);
                        body += (white - lpGrit) * Mathf.Exp(-t / 0.004f) * 0.6f;
                        break;

                    case SnowSurfaceType.Brick:
                        // 砖墙：闷的“噗”，没有共鸣，只有低频冲击 + 一点颗粒
                        lpLow += aLow * (white - lpLow);
                        body = lpLow * 2.2f * Mathf.Exp(-t / 0.055f)
                             + 0.45f * Mathf.Sin(2f * Mathf.PI * 92f * detune * t) * Mathf.Exp(-t / 0.045f);
                        lpGrit += aGrit * (white - lpGrit);
                        body += (white - lpGrit) * Mathf.Exp(-t / 0.018f) * 0.25f;
                        break;

                    case SnowSurfaceType.Other:
                        body = 0.30f * Mathf.Sin(2f * Mathf.PI * 130f * detune * t) * Mathf.Exp(-t / 0.05f);
                        break;
                }

                data[i] = (splat + body) * attack;
            }

            Normalize(data, 0.9f);
            var clip = AudioClip.Create($"Placeholder_{type}_{variant}", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float OnePole(float cutoff, int sampleRate)
        {
            return 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / sampleRate);
        }

        static void Normalize(float[] data, float peak)
        {
            float max = 0f;
            for (int i = 0; i < data.Length; i++) max = Mathf.Max(max, Mathf.Abs(data[i]));
            if (max <= 1e-5f) return;
            float g = peak / max;
            for (int i = 0; i < data.Length; i++) data[i] *= g;
        }
    }
}
