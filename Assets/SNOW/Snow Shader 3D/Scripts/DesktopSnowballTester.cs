using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Part3.Snowball
{
    /// <summary>
    /// Desktop controls are disabled when a headset is active. Each action has a dedicated key.
    ///
    /// P: Preview a freshly gathered handful of snow as it slowly rotates.
    /// N: Merge another handful to increase its size.
    /// Hold O: Squeeze the snow to pack it.
    /// Hold U: Rub the snow to round it.
    /// Enter: Throw the preview, or launch a standard packed ball if no preview exists.
    /// </summary>
    public class DesktopSnowballTester : MonoBehaviour
    {
        public GameObject snowballPrefab;

        [Tooltip("Throw speed in metres per second.")]
        public float throwSpeed = 12f;

        [Tooltip("Upward launch angle for an arcing throw.")]
        public float upwardAngle = 6f;

        [Tooltip("Enable only without a headset, including simulator sessions.")]
        public bool onlyWithoutHeadset = true;

        [Header("Snowball preview (P)")]
        [Tooltip("Preview distance from the eyes in metres.")]
        public float previewDistance = 0.3f;
        public float squeezePerSecond = 0.6f;
        public float rubPerSecond = 1.2f;

        [Tooltip("Show controls and snowball properties in the Game view.")]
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
                if (Held(KeySqueeze))    m_Preview.DesktopSqueeze(m_Camera.transform.right, squeezePerSecond * dt);   // Squeeze along the camera's horizontal axis.
                if (Held(KeyRub))        m_Preview.DesktopRub(rubPerSecond * dt);
            }

            if (Pressed(KeyThrow))
            {
                if (m_Preview != null) ThrowPreview();
                else ThrowNew();
            }
        }

        // Throwing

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

        // Snowball preview

        void SpawnPreview()
        {
            if (m_Camera == null || snowballPrefab == null) return;
            if (m_Preview != null) Destroy(m_Preview.gameObject);

            var ball = Instantiate(snowballPrefab);
            m_Preview = ball.GetComponent<SnowballShaper>();
            if (m_Preview == null)
            {
                Debug.LogWarning("[Part3] The snowball prefab has no SnowballShaper.");
                Destroy(ball);
                return;
            }
            m_Preview.InitFromPile(null);   // Use the same initial state as the compacted snow pile.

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
            m_Spin += 25f * Time.deltaTime;                               // Rotate slowly to reveal flattened sides.
            m_Preview.transform.position = t.position + t.forward * (previewDistance + m_Preview.WorldRadius);
            m_Preview.transform.rotation = Quaternion.AngleAxis(m_Spin, Vector3.up);
        }

        void OnDisable()
        {
            if (m_Preview != null) Destroy(m_Preview.gameObject);
            m_Preview = null;
        }

        // On-screen controls

        void OnGUI()
        {
            if (!showOnScreenHelp || !Active) return;
            if (m_Style == null)
            {
                m_Style = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true };
                m_Style.normal.textColor = Color.white;
            }

            string text = "Desktop controls: P grab snow | N merge | Hold O to pack | Hold U to round | Enter to throw";
            if (m_Preview != null)
            {
                var s = m_Preview;
                string state = s.Packing < 0.2f ? "<color=#ff9a9a>Too loose: breaks apart in flight</color>"
                             : s.Irregularity > 0.35f ? "<color=#ffe08a>Uneven: drifts in flight</color>"
                             : "<color=#a8ffb0>Ready to throw</color>";
                text += $"\nSnow {s.Snow:0.0} | Packing {s.Packing:0.00} | Irregularity {s.Irregularity:0.00}" +
                        $" | Diameter {s.WorldRadius * 200f:0} cm | {state}";
            }

            var rect = new Rect(10f, 10f, 820f, m_Preview != null ? 52f : 28f);
            GUI.Box(rect, GUIContent.none);
            GUI.Label(new Rect(rect.x + 8f, rect.y + 4f, rect.width - 16f, rect.height), text, m_Style);
        }

        // Keyboard bindings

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
