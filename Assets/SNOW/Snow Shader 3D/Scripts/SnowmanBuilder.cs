using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Part3.Snowball
{
    /// <summary>
    /// 堆雪人区域的总控：
    ///   · 叠雪球：雪球放到底座 / 上一节上方松手 → 吸附叠好（最多 3 节）
    ///   · 装饰：装饰靠近雪球表面松手 → 贴上去
    ///   · 推倒：雪球砸中、或手快速推过雪人 → 雪人倒下，装饰掉落
    ///   · 音乐：开始堆雪人后循环播放 buildMusic；推倒时播放 knockOverMusic
    ///     （两首都先空着，把音频文件拖进来即可）
    /// </summary>
    public class SnowmanBuilder : MonoBehaviour
    {
        [Header("底座（位置 = 底座表面中心，蓝色 Z 轴 = 雪人正面朝向）")]
        public Transform basePoint;
        public int maxParts = 3;

        [Header("叠雪球的吸附范围")]
        public float snapHorizontalRadius = 0.45f;
        [Tooltip("上下两节雪球中心距离 = (两个半径之和) × 这个值，越小叠得越紧")]
        [Range(0.6f, 1f)] public float stackOverlap = 0.82f;

        [Header("装饰")]
        [Tooltip("装饰离雪球表面多近松手会贴上去（米）")]
        public float decorationAttachDistance = 0.12f;
        [Tooltip("至少几个装饰 + 3 节雪球算“完成”")]
        public int decorationsToComplete = 3;

        [Header("推倒")]
        [Tooltip("雪球砸中雪人的速度超过这个值就推倒（米/秒）")]
        public float knockOverSnowballSpeed = 4f;
        [Tooltip("手（手柄）穿过雪人的速度超过这个值就推倒（米/秒）")]
        public float handPushSpeed = 1.6f;
        public float knockImpulse = 1.5f;

        [Header("音乐（先空着，之后把音频文件拖进来）")]
        [Tooltip("堆雪人时循环播放")]
        public AudioClip buildMusic;
        [Tooltip("雪人被推倒时播放")]
        public AudioClip knockOverMusic;
        [Tooltip("buildMusic 为空时，用程序生成的原创八音盒循环代替")]
        public bool usePlaceholderMusicWhenEmpty = false;
        [Range(0f, 1f)] public float musicVolume = 0.6f;
        [Tooltip("推倒雪人时那首歌（Let It Go）的音量，单独调")]
        [Range(0f, 1f)] public float knockOverVolume = 1f;
        [Tooltip("帽子扔到地上后，帽子的歌多少秒内淡出停掉")]
        public float themeFadeOutSeconds = 1.2f;

        [Header("音效（可选，留空用程序合成的占位声）")]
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
        float m_Duck = 1f;       // 走出雪之结界时被 SnowBarrier 压低（0~1）

        // 手推检测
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
            m_Stinger.spatialBlend = 0.2f;    // 推倒的歌基本不随距离变小，走开几步也听得清
        }

        AudioSource CreateSource(string name, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake  = false;
            src.loop         = loop;
            src.volume       = musicVolume;
            src.spatialBlend = 0.5f;          // 一半 3D：靠近雪人更响，但离远了也听得到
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
        //  音乐
        // ═════════════════════════════════════════════════════════════

        AudioClip m_ThemeClip;   // 拿起圣诞帽 / 马戏帽后换成的音乐，推倒或复位后清空

        /// <summary>玩家开始堆雪人（拿起雪球或装饰）时调用。</summary>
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
        /// 拿起有专属音乐的装饰（圣诞帽 / 马戏帽）时调用：停掉堆雪人音乐，循环播放这首。
        /// 之后继续堆雪人也保持这首，直到拿起另一顶帽子、推倒或复位。
        /// </summary>
        public void PlayThemeMusic(AudioClip clip)
        {
            if (clip == null) return;
            m_ThemeClip = clip;
            NotifyBuilding();
        }

        /// <summary>
        /// 雪之结界用：玩家走出结界时把这里的音乐压低（0 = 静音，1 = 正常）。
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
        /// 帽子被扔到地上（没戴在雪人头上）时调用：这顶帽子的歌淡出停掉。
        /// 之后再拿起雪球或装饰，会回到普通的堆雪人音乐。
        /// </summary>
        public void StopThemeMusic(AudioClip clip)
        {
            if (clip == null || m_ThemeClip != clip) return;
            m_ThemeClip = null;
            if (m_Music == null || m_Music.clip != clip || !m_Music.isPlaying) return;
            StopThemeFade();
            m_ThemeFade = StartCoroutine(FadeOutMusic(themeFadeOutSeconds));
            Debug.Log("[Part3] 帽子扔到地上了，帽子的歌停掉");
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
        //  叠雪球
        // ═════════════════════════════════════════════════════════════

        Vector3 NextStackPosition(float radius)
        {
            if (m_Stack.Count == 0)
                return Base + Up * (radius * 0.9f);

            var top = m_Stack[m_Stack.Count - 1];
            return top.transform.position + Up * ((top.Radius + radius) * stackOverlap);
        }

        /// <summary>雪球松手后调用：在吸附范围内就叠上去。</summary>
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

        /// <summary>拿起已经叠好的一节：它上面的几节会掉下来。</summary>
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

        /// <summary>按当前大小重新排列（改变某一节大小之后调用）。</summary>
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
        //  装饰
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
            Debug.Log("[Part3] 雪人完成了！");
        }

        // ═════════════════════════════════════════════════════════════
        //  推倒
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

        /// <summary>推倒雪人：所有节变成可掉落，装饰掉下来，播放推倒音乐。</summary>
        public void KnockOver(Vector3 pushDirection, Vector3 point)
        {
            if (m_Stack.Count < 2 || IsKnockedOver) return;

            Vector3 dir = Vector3.ProjectOnPlane(pushDirection, Up);
            if (dir.sqrMagnitude < 1e-4f) dir = -Front;
            dir.Normalize();

            // 装饰掉下来
            foreach (var d in m_Decorations)
            {
                if (d == null || d.AttachedTo == null) continue;
                d.FallOff((dir + Random.insideUnitSphere * 0.6f) * 0.15f);
            }

            // 越上面的雪球推得越多，看起来像是“倒下”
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

            Debug.Log("[Part3] 雪人被推倒了！");
        }

        // ═════════════════════════════════════════════════════════════
        //  复位 / 桌面测试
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

        /// <summary>桌面测试：把下一个（最大的）雪球直接叠上去。</summary>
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

        /// <summary>桌面测试：按顺序把下一个装饰放到默认位置。</summary>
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
                Vector3 r = Vector3.Cross(Up, Front).normalized;   // 雪人的右手方向（从雪人看出去）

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
        /// 桌面测试：模拟“拿起某顶帽子”——换成这顶帽子的音乐，并戴到雪人头上（雪人已经叠好时）。
        /// keyword 匹配帽子物体名字，例如 "Santa"、"Top Hat"。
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

            // 先把头上别的帽子放回桌子
            foreach (var d in m_Decorations)
                if (d != null && d != hat && d.slot == DecorationSlot.Hat && d.AttachedTo != null)
                    d.ResetHome();

            if (hat.pickupMusic != null) PlayThemeMusic(hat.pickupMusic);
            else NotifyBuilding();

            if (m_Stack.Count > 0 && hat.AttachedTo == null)
                Attach(hat, m_Stack[m_Stack.Count - 1], Up);
        }

        /// <summary>桌面测试：改变最上面一节的大小（0.5 ~ 2 倍原始大小）。</summary>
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

        /// <summary>桌面测试：从玩家方向把雪人推倒。</summary>
        public void KnockOverFromViewer()
        {
            var cam = Camera.main;
            Vector3 dir = cam != null ? Base - cam.transform.position : -Front;
            Vector3 point = m_Stack.Count > 0 ? m_Stack[m_Stack.Count - 1].transform.position : Base;
            KnockOver(dir, point);
        }
    }
}
