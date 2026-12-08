using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Part3.Snowball
{
    /// <summary>
    /// Controls the snowman exhibit.
    /// Release a section over the base or the previous section to snap it into the stack.
    /// Release a decoration near a section to attach it.
    /// A fast hand push or snowball impact topples the snowman and releases its decorations.
    /// Loop buildMusic while building and play knockOverMusic when toppled.
    /// Assign music clips in the Inspector.
    /// </summary>
    public class SnowmanBuilder : MonoBehaviour
    {
        [Header("Base centre and orientation (local +Z faces forward)")]
        public Transform basePoint;
        public int maxParts = 3;

        [Header("Stack snapping")]
        public float snapHorizontalRadius = 0.45f;
        [Tooltip("Centre spacing equals the sum of both radii times this factor. Smaller values increase overlap.")]
        [Range(0.6f, 1f)] public float stackOverlap = 0.82f;

        [Header("Decorations")]
        [Tooltip("Maximum attachment distance from the surface in metres.")]
        public float decorationAttachDistance = 0.12f;
        [Tooltip("Number of decorations required to complete a three-section snowman.")]
        public int decorationsToComplete = 3;

        [Header("Knockdown")]
        [Tooltip("Minimum snowball impact speed to topple the snowman in metres per second.")]
        public float knockOverSnowballSpeed = 4f;
        [Tooltip("Minimum hand push speed to topple the snowman in metres per second.")]
        public float handPushSpeed = 1.6f;
        public float knockImpulse = 1.5f;

        [Header("Music clips")]
        [Tooltip("Loop while building the snowman.")]
        public AudioClip buildMusic;
        [Tooltip("Play when the snowman falls.")]
        public AudioClip knockOverMusic;
        [Tooltip("Use a synthesized music-box loop when buildMusic is empty.")]
        public bool usePlaceholderMusicWhenEmpty = false;
        [Range(0f, 1f)] public float musicVolume = 0.6f;
        [Tooltip("Independent playback volume for the knockdown song (Let It Go).")]
        [Range(0f, 1f)] public float knockOverVolume = 1f;
        [Tooltip("Seconds to fade out a hat theme after the hat lands on the ground.")]
        public float themeFadeOutSeconds = 1.2f;

        [Header("Optional sound effects with synthesized fallbacks")]
        public AudioClip snapClip;
        public AudioClip decorateClip;
        public AudioClip completeClip;
        public AudioClip knockOverClip;

        public IReadOnlyList<SnowmanPart> Stack => m_Stack;
        public bool IsComplete   { get; private set; }
        public bool IsKnockedOver { get; private set; }

        readonly List<SnowmanPart>       m_Stack = new List<SnowmanPart>();
        readonly List<SnowmanPart>       m_Parts = new List<SnowmanPart>();
        readonly List<SnowmanDecoration> m_Decorations = new List<SnowmanDecoration>();

        AudioSource m_Music, m_Stinger;
        float m_Duck = 1f;       // SnowBarrier attenuates the music outside the boundary (0 to 1).

        // Hand push detection
        readonly List<XRBaseInteractor>              m_Hands   = new List<XRBaseInteractor>();
        readonly Dictionary<XRBaseInteractor, Vector3> m_LastPos = new Dictionary<XRBaseInteractor, Vector3>();
        float m_NextHandScan;

        Vector3 Up    => basePoint != null ? basePoint.up : Vector3.up;
        Vector3 Front => basePoint != null ? basePoint.forward : Vector3.forward;
        Vector3 Base  => basePoint != null ? basePoint.position : transform.position;

        // ═════════════════════════════════════════════════════════════

        void Awake()
        {
            m_Music   = CreateSource("Build Music", true);
            m_Stinger = CreateSource("Knock Over Music", false);
            m_Stinger.volume       = knockOverVolume;
            m_Stinger.spatialBlend = 0.2f;    // Keep the knockdown song audible as the player walks away.
        }

        AudioSource CreateSource(string name, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake  = false;
            src.loop         = loop;
            src.volume       = musicVolume;
            src.spatialBlend = 0.5f;          // Partially spatialize the music so it is louder near the snowman.
            src.dopplerLevel = 0f;
            src.rolloffMode  = AudioRolloffMode.Logarithmic;
            src.minDistance  = 2f;
            src.maxDistance  = 30f;
            return src;
        }

        public void Register(SnowmanPart part)
        {
            if (part != null && !m_Parts.Contains(part)) m_Parts.Add(part);
        }

        public void Register(SnowmanDecoration deco)
        {
            if (deco != null && !m_Decorations.Contains(deco)) m_Decorations.Add(deco);
        }

        // ═════════════════════════════════════════════════════════════
        // Music playback
        // ═════════════════════════════════════════════════════════════

        AudioClip m_ThemeClip;   // Hat theme override, cleared on knockdown or reset.

        /// <summary>Called when the player starts building or picks up a section or decoration.</summary>
        public void NotifyBuilding()
        {
            StopThemeFade();
            IsKnockedOver = false;
            if (m_Stinger.isPlaying) m_Stinger.Stop();

            var clip = m_ThemeClip != null ? m_ThemeClip
                     : buildMusic != null ? buildMusic
                     : usePlaceholderMusicWhenEmpty ? SnowmanSfx.MusicBoxLoop : null;
            if (clip == null) return;

            if (m_Music.clip != clip) { m_Music.clip = clip; m_Music.Stop(); }
            m_Music.volume = musicVolume * m_Duck;
            if (!m_Music.isPlaying) m_Music.Play();
        }

        /// <summary>
        /// Picking up a musical decoration replaces the building loop with its theme.
        /// Keep the theme until another hat is selected or the snowman falls or resets.
        /// </summary>
        public void PlayThemeMusic(AudioClip clip)
        {
            if (clip == null) return;
            m_ThemeClip = clip;
            NotifyBuilding();
        }

        /// <summary>
        /// Attenuate the music outside the barrier, from silent (0) to full volume (1).
        /// </summary>
        public void SetMusicDuck(float amount)
        {
            m_Duck = Mathf.Clamp01(amount);
            if (m_Music   != null) m_Music.volume   = musicVolume * m_Duck;
            if (m_Stinger != null) m_Stinger.volume = knockOverVolume * m_Duck;
        }

        void StopBuildMusic()
        {
            StopThemeFade();
            if (m_Music != null && m_Music.isPlaying) m_Music.Stop();
        }

        Coroutine m_ThemeFade;

        /// <summary>
        /// Fade out the hat theme when the hat lands without attaching to the snowman.
        /// Picking up another ordinary section or decoration resumes the building music.
        /// </summary>
        public void StopThemeMusic(AudioClip clip)
        {
            if (clip == null || m_ThemeClip != clip) return;
            m_ThemeClip = null;
            if (m_Music == null || m_Music.clip != clip || !m_Music.isPlaying) return;
            StopThemeFade();
            m_ThemeFade = StartCoroutine(FadeOutMusic(themeFadeOutSeconds));
            Debug.Log("[Part3] Hat landed. Stopping its theme.");
        }

        System.Collections.IEnumerator FadeOutMusic(float seconds)
        {
            float start = m_Music.volume;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                m_Music.volume = Mathf.Lerp(start, 0f, t / Mathf.Max(0.01f, seconds));
                yield return null;
            }
            m_Music.Stop();
            m_Music.volume = musicVolume * m_Duck;
            m_ThemeFade = null;
        }

        void StopThemeFade()
        {
            if (m_ThemeFade == null) return;
            StopCoroutine(m_ThemeFade);
            m_ThemeFade = null;
            if (m_Music != null) m_Music.volume = musicVolume * m_Duck;
        }

        // ═════════════════════════════════════════════════════════════
        // Stacking
        // ═════════════════════════════════════════════════════════════

        Vector3 NextStackPosition(float radius)
        {
            if (m_Stack.Count == 0)
                return Base + Up * (radius * 0.9f);

            var top = m_Stack[m_Stack.Count - 1];
            return top.transform.position + Up * ((top.Radius + radius) * stackOverlap);
        }

        /// <summary>Snap a released section into place when it is within range.</summary>
        public bool TrySnap(SnowmanPart part)
        {
            if (part == null || part.IsStacked || m_Stack.Count >= maxParts) return false;

            Vector3 target = NextStackPosition(part.Radius);
            Vector3 offset = part.transform.position - target;
            float vertical   = Vector3.Dot(offset, Up);
            float horizontal = (offset - Up * vertical).magnitude;

            if (horizontal > snapHorizontalRadius) return false;
            if (vertical < -0.35f || vertical > 0.9f) return false;

            Snap(part);
            return true;
        }

        void Snap(SnowmanPart part)
        {
            part.PlaceStacked(NextStackPosition(part.Radius));
            m_Stack.Add(part);
            IsKnockedOver = false;

            var clip = snapClip != null ? snapClip : SnowballSfx.GetPlaceholder(SnowSurfaceType.Snow);
            SnowballSfx.PlayAt(clip, part.transform.position, 0.7f, Random.Range(0.85f, 0.95f), 0.6f, 20f);

            NotifyBuilding();
            CheckComplete();
        }

        /// <summary>Remove a stacked section and let the sections above it fall.</summary>
        public void Unstack(SnowmanPart part)
        {
            int index = m_Stack.IndexOf(part);
            if (index < 0) return;

            for (int i = m_Stack.Count - 1; i >= index; i--)
            {
                var p = m_Stack[i];
                m_Stack.RemoveAt(i);
                if (p != part) p.MakeLoose();
            }
            IsComplete = false;
        }

        /// <summary>Reposition the stack after a section changes size.</summary>
        public void Relayout()
        {
            var parts = new List<SnowmanPart>(m_Stack);
            m_Stack.Clear();
            foreach (var p in parts)
            {
                p.PlaceStacked(NextStackPosition(p.Radius));
                m_Stack.Add(p);
            }
        }

        // ═════════════════════════════════════════════════════════════
        // Decorations
        // ═════════════════════════════════════════════════════════════

        public bool TryAttachDecoration(SnowmanDecoration deco)
        {
            if (deco == null) return false;

            SnowmanPart best = null;
            float bestDist = float.MaxValue;
            foreach (var part in m_Parts)
            {
                if (part == null || part.IsHeld) continue;
                float d = Vector3.Distance(deco.transform.position, part.transform.position) - part.Radius;
                if (d < bestDist) { bestDist = d; best = part; }
            }

            if (best == null || bestDist > decorationAttachDistance) return false;

            Vector3 normal = deco.transform.position - best.transform.position;
            if (normal.sqrMagnitude < 1e-6f) normal = Front;
            Attach(deco, best, normal.normalized);
            return true;
        }

        void Attach(SnowmanDecoration deco, SnowmanPart part, Vector3 normal)
        {
            Vector3 pos = part.transform.position + normal * (part.Radius + deco.surfaceOffset);

            Quaternion rot;
            if (deco.align == AttachAlign.OutwardUp)
            {
                Vector3 fwd = Vector3.ProjectOnPlane(Front, normal);
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(Vector3.forward, normal);
                rot = Quaternion.LookRotation(fwd.normalized, normal);
            }
            else
            {
                Vector3 up = Vector3.ProjectOnPlane(Up, normal);
                if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(Front, normal);
                rot = Quaternion.LookRotation(normal, up.normalized);
            }

            deco.AttachTo(part, pos, rot);

            var clip = decorateClip != null ? decorateClip : SnowmanSfx.Pop;
            SnowballSfx.PlayAt(clip, pos, 0.6f, Random.Range(0.95f, 1.1f), 0.4f, 15f);

            NotifyBuilding();
            CheckComplete();
        }

        public void OnDecorationChanged()
        {
            if (AttachedDecorationCount() < decorationsToComplete) IsComplete = false;
        }

        int AttachedDecorationCount()
        {
            int n = 0;
            foreach (var d in m_Decorations)
                if (d != null && d.AttachedTo != null) n++;
            return n;
        }

        void CheckComplete()
        {
            if (IsComplete) return;
            if (m_Stack.Count < maxParts || AttachedDecorationCount() < decorationsToComplete) return;

            IsComplete = true;
            var clip = completeClip != null ? completeClip : SnowmanSfx.Chime;
            SnowballSfx.PlayAt(clip, m_Stack[m_Stack.Count - 1].transform.position, 0.8f, 1f, 1f, 30f);
            Debug.Log("[Part3] Snowman complete!");
        }

        // ═════════════════════════════════════════════════════════════
        // Knockdown
        // ═════════════════════════════════════════════════════════════

        void Update()
        {
            DetectHandPush();
        }

        void DetectHandPush()
        {
            if (m_Stack.Count < 2 || IsKnockedOver)
            {
                m_LastPos.Clear();
                return;
            }

            if (Time.time >= m_NextHandScan)
            {
                m_NextHandScan = Time.time + 1f;
                m_Hands.Clear();
                m_Hands.AddRange(FindObjectsByType<XRBaseInteractor>());
            }

            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            foreach (var hand in m_Hands)
            {
                if (hand == null || !hand.isActiveAndEnabled) continue;

                Vector3 pos = hand.transform.position;
                if (m_LastPos.TryGetValue(hand, out var last) && !hand.hasSelection)
                {
                    Vector3 velocity = (pos - last) / dt;
                    if (velocity.magnitude >= handPushSpeed && TouchesSnowman(pos))
                    {
                        m_LastPos[hand] = pos;
                        KnockOver(velocity, pos);
                        return;
                    }
                }
                m_LastPos[hand] = pos;
            }
        }

        bool TouchesSnowman(Vector3 point)
        {
            foreach (var p in m_Stack)
                if (Vector3.Distance(point, p.transform.position) < p.Radius + 0.08f)
                    return true;
            return false;
        }

        /// <summary>Release the sections and decorations, then play the knockdown music.</summary>
        public void KnockOver(Vector3 pushDirection, Vector3 point)
        {
            if (m_Stack.Count < 2 || IsKnockedOver) return;

            Vector3 dir = Vector3.ProjectOnPlane(pushDirection, Up);
            if (dir.sqrMagnitude < 1e-4f) dir = -Front;
            dir.Normalize();

            // Release attached decorations.
            foreach (var d in m_Decorations)
            {
                if (d == null || d.AttachedTo == null) continue;
                d.FallOff((dir + Random.insideUnitSphere * 0.6f) * 0.15f);
            }

            // Push the upper sections harder to create a toppling motion.
            for (int i = 0; i < m_Stack.Count; i++)
            {
                var p = m_Stack[i];
                p.MakeLoose();
                float h = (float)(i + 1) / m_Stack.Count;
                p.Body.AddForceAtPosition(dir * knockImpulse * p.Body.mass * h,
                                          p.transform.position + Up * p.Radius * 0.5f, ForceMode.Impulse);
            }

            Vector3 soundPos = m_Stack[m_Stack.Count / 2].transform.position;
            m_Stack.Clear();
            IsComplete    = false;
            IsKnockedOver = true;

            var thud = knockOverClip != null ? knockOverClip : SnowballSfx.GetPlaceholder(SnowSurfaceType.Snow);
            SnowballSfx.PlayAt(thud, soundPos, 1f, 0.7f, 1f, 30f);

            m_ThemeClip = null;
            StopBuildMusic();
            if (knockOverMusic != null)
            {
                m_Stinger.clip   = knockOverMusic;
                m_Stinger.volume = knockOverVolume * m_Duck;
                m_Stinger.Play();
            }

            Debug.Log("[Part3] Snowman knocked over!");
        }

        // ═════════════════════════════════════════════════════════════
        // Reset and desktop tests
        // ═════════════════════════════════════════════════════════════

        public void ResetStation()
        {
            m_Stack.Clear();
            IsComplete    = false;
            IsKnockedOver = false;
            foreach (var d in m_Decorations) if (d != null) d.ResetHome();
            foreach (var p in m_Parts)       if (p != null) p.ResetHome();
            m_ThemeClip = null;
            StopBuildMusic();
            if (m_Stinger.isPlaying) m_Stinger.Stop();
        }

        /// <summary>Desktop test: snap another idle section onto the stack.</summary>
        public void AutoStackNext()
        {
            if (m_Stack.Count >= maxParts) return;
            SnowmanPart pick = null;
            foreach (var p in m_Parts)
            {
                if (p == null || p.IsStacked || p.IsHeld) continue;
                if (pick == null || p.Radius > pick.Radius) pick = p;
            }
            if (pick != null) Snap(pick);
        }

        static readonly DecorationSlot[] k_SlotOrder =
        {
            DecorationSlot.EyeLeft, DecorationSlot.EyeRight, DecorationSlot.Nose, DecorationSlot.Hat,
            DecorationSlot.Button1, DecorationSlot.Button2, DecorationSlot.Button3,
            DecorationSlot.ArmLeft, DecorationSlot.ArmRight
        };

        /// <summary>Desktop test: attach the next decoration at its default position.</summary>
        public void AutoDecorateNext()
        {
            if (m_Stack.Count == 0) return;

            foreach (var slot in k_SlotOrder)
            {
                bool filled = false;
                SnowmanDecoration free = null;
                foreach (var d in m_Decorations)
                {
                    if (d == null || d.slot != slot) continue;
                    if (d.AttachedTo != null) { filled = true; break; }
                    if (free == null && !d.IsHeld) free = d;
                }
                if (filled || free == null) continue;

                SnowmanPart head = m_Stack[m_Stack.Count - 1];
                SnowmanPart body = m_Stack.Count >= 2 ? m_Stack[m_Stack.Count - 2] : head;
                Vector3 r = Vector3.Cross(Up, Front).normalized;   // Right direction from the snowman's perspective.

                SnowmanPart part = head;
                Vector3 dir;
                switch (slot)
                {
                    case DecorationSlot.EyeLeft:  dir = Front + Up * 0.35f + r * 0.35f; break;
                    case DecorationSlot.EyeRight: dir = Front + Up * 0.35f - r * 0.35f; break;
                    case DecorationSlot.Nose:     dir = Front + Up * 0.05f; break;
                    case DecorationSlot.Hat:      dir = Up; break;
                    case DecorationSlot.Button1:  part = body; dir = Front + Up * 0.45f; break;
                    case DecorationSlot.Button2:  part = body; dir = Front + Up * 0.1f; break;
                    case DecorationSlot.Button3:  part = body; dir = Front - Up * 0.25f; break;
                    case DecorationSlot.ArmLeft:  part = body; dir = r + Up * 0.3f; break;
                    case DecorationSlot.ArmRight: part = body; dir = -r + Up * 0.3f; break;
                    default:                      dir = Front; break;
                }
                Attach(free, part, dir.normalized);
                return;
            }
        }

        /// <summary>
        /// Desktop test: select a hat, play its song and attach it if the snowman has a head.
        /// Match the hat by an object name keyword such as Santa or Top Hat.
        /// </summary>
        public void TryOnHat(string keyword)
        {
            SnowmanDecoration hat = null;
            foreach (var d in m_Decorations)
            {
                if (d == null || d.slot != DecorationSlot.Hat) continue;
                if (d.name.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) >= 0) { hat = d; break; }
            }
            if (hat == null) return;

            // Return any other hat on the head to its home position.
            foreach (var d in m_Decorations)
                if (d != null && d != hat && d.slot == DecorationSlot.Hat && d.AttachedTo != null)
                    d.ResetHome();

            if (hat.pickupMusic != null) PlayThemeMusic(hat.pickupMusic);
            else NotifyBuilding();

            if (m_Stack.Count > 0 && hat.AttachedTo == null)
                Attach(hat, m_Stack[m_Stack.Count - 1], Up);
        }

        /// <summary>Desktop test: scale the top section between 0.5 and 2 times its original size.</summary>
        public void ScaleTop(float factor)
        {
            if (m_Stack.Count == 0) return;
            var top = m_Stack[m_Stack.Count - 1];
            Vector3 s = top.transform.localScale * factor;
            float ratio = s.x / Mathf.Max(1e-4f, top.HomeScale.x);
            if (ratio < 0.5f || ratio > 2f) return;
            top.transform.localScale = s;
            Relayout();
        }

        /// <summary>Desktop test: topple the snowman away from the player.</summary>
        public void KnockOverFromViewer()
        {
            var cam = Camera.main;
            Vector3 dir = cam != null ? Base - cam.transform.position : -Front;
            Vector3 point = m_Stack.Count > 0 ? m_Stack[m_Stack.Count - 1].transform.position : Base;
            KnockOver(dir, point);
        }
    }
}
