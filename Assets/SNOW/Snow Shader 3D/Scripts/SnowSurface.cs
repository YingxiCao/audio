using UnityEngine;

namespace Part3.Snowball
{
    /// <summary>Snowball impact surfaces include the wood, glass and brick examples from the exhibit.</summary>
    public enum SnowSurfaceType
    {
        Snow,
        Wood,
        Glass,
        Brick,
        Other
    }

    /// <summary>
    /// Attach to walls, windows, floors and piles to identify their impact material.
    /// The projectile uses the corresponding impact sound; unmarked objects use Other.
    /// </summary>
    [DisallowMultipleComponent]
    public class SnowSurface : MonoBehaviour
    {
        public SnowSurfaceType surfaceType = SnowSurfaceType.Other;

        [Tooltip("Optional impact clips for this object. Leave empty to use the scene's SnowballAudioBank.")]
        public AudioClip[] overrideClips;

        [Range(0f, 2f)]
        public float volumeMultiplier = 1f;

        /// <summary>Find a SnowSurface on the collider or its parent.</summary>
        public static SnowSurfaceType Resolve(Collider col, out SnowSurface surface)
        {
            surface = col != null ? col.GetComponentInParent<SnowSurface>() : null;
            return surface != null ? surface.surfaceType : SnowSurfaceType.Other;
        }
    }
}
