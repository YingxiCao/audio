using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Part3.Snowball
{
    /// <summary>
    /// 没有头显时的桌面测试工具（接上头显时自动不生效）。每个功能只有一个键，都避开了键鼠模拟器的按键：
    ///
    ///   P       在面前放一团刚抓出来的松雪（会慢慢转，方便看形状）
    ///   N       再合进来一团雪 = 变大        （头显里：两只手各抓一团碰在一起）
    ///   按住 O   两只手往里挤 = 压实          （头显里：双手握着往里挤）
    ///   按住 U   两只手搓 = 搓圆              （头显里：双手握着拧 / 来回搓）
    ///   Enter   扔出去（面前没有雪团时扔一个压实的标准雪球，用来测撞击声）
    /// </summary>
    public class DesktopSnowballTester : MonoBehaviour
    {
        public GameObject snowballPrefab;

        [Tooltip("扔出去的速度（米/秒）")]
        public float throwSpeed = 12f;

        [Tooltip("往上抬的角度，让雪球有一点抛物线")]
        public float upwardAngle = 6f;

        [Tooltip("只在没有头显（用模拟器）时生效")]
        public bool onlyWithoutHeadset = true;

        [Header("面前搓雪团（P）")]
        [Tooltip("雪团离眼睛多远（米）")]
        public float previewDistance = 0.3f;
        public float squeezePerSecond = 0.6f;
        public float rubPerSecond = 1.2f;

        [Tooltip("在 Game 窗口左上角显示按键和雪团状态")]
        public bool showOnScreenHelp = true;

        Camera         m_Camera;
        SnowballShaper m_Preview;
        float          m_Spin;
        GUIStyle       m_Style;

        bool Active => !(onlyWithoutHeadset && UnityEngine.XR.XRSettings.isDeviceActive);

        void Update()
        {
            if (!Active) return;
            if (m_Camera == null) m_Camera = Camera.main;

            if (Pressed(KeySpawn)) SpawnPreview();

            if (m_Preview != null && m_Camera != null)
            {
                FollowCamera();
                float dt = Time.deltaTime;
                if (Pressed(KeyMerge))   m_Preview.DesktopMergeHandful();
                if (Held(KeySqueeze))    m_Preview.DesktopSqueeze(m_Camera.transform.right, squeezePerSecond * dt);   // 左右两只手往中间挤
                if (Held(KeyRub))        m_Preview.DesktopRub(rubPerSecond * dt);
            }

            if (Pressed(KeyThrow))
            {
                if (m_Preview != null) ThrowPreview();
                else ThrowNew();
            }
        }

        // ── 扔 ──────────────────────────────────────────────────────

        void ThrowNew()
        {
            if (m_Camera == null || snowballPrefab == null) return;
            var t = m_Camera.transform;
            var ball = Instantiate(snowballPrefab, t.position + t.forward * 0.45f, Quaternion.identity);
            var shaper = ball.GetComponent<SnowballShaper>();
            if (shaper != null) shaper.InitForTest(1f, 0.8f);
            Launch(ball);
        }

        void ThrowPreview()
        {
            var ball = m_Preview.gameObject;
            m_Preview = null;
            foreach (var c in ball.GetComponentsInChildren<Collider>()) c.enabled = true;
            Launch(ball);
        }

        void Launch(GameObject ball)
        {
            if (m_Camera == null) return;
            var t = m_Camera.transform;
            Vector3 dir = Quaternion.AngleAxis(-upwardAngle, t.right) * t.forward;

            var rb = ball.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic    = false;
                rb.useGravity     = true;
                rb.linearVelocity = dir * throwSpeed;
            }

            var projectile = ball.GetComponent<SnowballProjectile>();
            if (projectile != null) projectile.MarkThrown();
        }

        // ── 面前搓雪团 ──────────────────────────────────────────────

        void SpawnPreview()
        {
            if (m_Camera == null || snowballPrefab == null) return;
            if (m_Preview != null) Destroy(m_Preview.gameObject);

            var ball = Instantiate(snowballPrefab);
            m_Preview = ball.GetComponent<SnowballShaper>();
            if (m_Preview == null)
            {
                Debug.LogWarning("[Part3] 雪球 Prefab 上没有 SnowballShaper");
                Destroy(ball);
                return;
            }
            m_Preview.InitFromPile(null);   // 和从 Compacted 雪堆抓出来的一样

            var rb = ball.GetComponent<Rigidbody>();
            if (rb != null) { rb.isKinematic = true; rb.useGravity = false; }
            foreach (var c in ball.GetComponentsInChildren<Collider>()) c.enabled = false;

            m_Spin = 0f;
            FollowCamera();
        }

        void FollowCamera()
        {
            if (m_Camera == null || m_Preview == null) return;
            var t = m_Camera.transform;
            m_Spin += 25f * Time.deltaTime;                               // 慢慢转，看得到被挤扁的方向
            m_Preview.transform.position = t.position + t.forward * (previewDistance + m_Preview.WorldRadius);
            m_Preview.transform.rotation = Quaternion.AngleAxis(m_Spin, Vector3.up);
        }

        void OnDisable()
        {
            if (m_Preview != null) Destroy(m_Preview.gameObject);
            m_Preview = null;
        }

        // ── 屏幕提示 ────────────────────────────────────────────────

        void OnGUI()
        {
            if (!showOnScreenHelp || !Active) return;
            if (m_Style == null)
            {
                m_Style = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true };
                m_Style.normal.textColor = Color.white;
            }

            string text = "桌面测试　P 抓一团雪　N 再合一团（变大）　按住 O 挤（压实）　按住 U 搓（搓圆）　Enter 扔";
            if (m_Preview != null)
            {
                var s = m_Preview;
                string state = s.Packing < 0.2f ? "<color=#ff9a9a>太松，扔出去会散</color>"
                             : s.Irregularity > 0.35f ? "<color=#ffe08a>歪歪扭扭，飞的时候会飘</color>"
                             : "<color=#a8ffb0>可以扔了</color>";
                text += $"\n雪量 {s.Snow:0.0}　压实 {s.Packing:0.00}　不规则 {s.Irregularity:0.00}" +
                        $"　直径 {s.WorldRadius * 200f:0} cm　{state}";
            }

            var rect = new Rect(10f, 10f, 820f, m_Preview != null ? 52f : 28f);
            GUI.Box(rect, GUIContent.none);
            GUI.Label(new Rect(rect.x + 8f, rect.y + 4f, rect.width - 16f, rect.height), text, m_Style);
        }

        // ── 按键：每个功能只有一个键 ─────────────────────────────────

#if ENABLE_INPUT_SYSTEM
        const Key KeySpawn = Key.P, KeyMerge = Key.N, KeySqueeze = Key.O, KeyRub = Key.U, KeyThrow = Key.Enter;

        static bool Pressed(Key key) { var kb = Keyboard.current; return kb != null && kb[key].wasPressedThisFrame; }
        static bool Held(Key key)    { var kb = Keyboard.current; return kb != null && kb[key].isPressed; }
#else
        const KeyCode KeySpawn = KeyCode.P, KeyMerge = KeyCode.N, KeySqueeze = KeyCode.O, KeyRub = KeyCode.U, KeyThrow = KeyCode.Return;

        static bool Pressed(KeyCode key) => Input.GetKeyDown(key);
        static bool Held(KeyCode key)    => Input.GetKey(key);
#endif
    }
}
