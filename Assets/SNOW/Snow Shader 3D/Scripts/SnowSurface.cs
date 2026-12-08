using UnityEngine;

namespace Part3.Snowball
{
    /// <summary>被雪球砸到的表面类型（对应 PPT 里 Snowball Impacts 的木头 / 玻璃 / 砖墙）。</summary>
    public enum SnowSurfaceType
    {
        Snow,
        Wood,
        Glass,
        Brick,
        Other
    }

    /// <summary>
    /// 挂在会被雪球砸到的物体上（墙、窗户、地面、雪堆……），告诉雪球“这是什么材质”，
    /// 雪球据此播放对应的撞击声。没有挂这个组件的物体按 Other 处理。
    /// </summary>
    [DisallowMultipleComponent]
    public class SnowSurface : MonoBehaviour
    {
        public SnowSurfaceType surfaceType = SnowSurfaceType.Other;

        [Tooltip("可选：只对这个物体生效的撞击音效。留空则使用场景里 SnowballAudioBank 的设置。")]
        public AudioClip[] overrideClips;

        [Range(0f, 2f)]
        public float volumeMultiplier = 1f;

        /// <summary>找到碰撞体（或它的父物体）上的 SnowSurface。</summary>
        public static SnowSurfaceType Resolve(Collider col, out SnowSurface surface)
        {
            surface = col != null ? col.GetComponentInParent<SnowSurface>() : null;
            return surface != null ? surface.surfaceType : SnowSurfaceType.Other;
        }
    }
}
