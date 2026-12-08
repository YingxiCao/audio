using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Part3.Snowball
{
    /// <summary>
    /// Displays world-space instructions visible in the headset.
    /// A board beside the piles explains the grip control, shaping and throwing.
    /// A label above held snow suggests the next action.
    ///
    /// Use Tools > Part3 Snowball > Add How-To-Play Board to place the board beside the piles.
    /// Move or rotate the board in the Scene view and edit its text in the Inspector.
    /// If the scene contains piles but no board, create one at runtime.
    /// </summary>
    public class SnowballHowToPlay : MonoBehaviour
    {
        [Header("Instruction board")]
        [Tooltip("Automatically place the board to the right of the piles facing the player. Disable for manual placement.")]
        public bool autoPlace = true;
        [Tooltip("Automatic board centre height above ground in metres.")]
        public float boardHeight = 1.35f;
        [Tooltip("Automatic spacing from the rightmost pile in metres.")]
        public float sideGap = 0.85f;

        public string title = "HOW TO PLAY";
        [TextArea(6, 14)]
        public string body =
            "TRIGGER = front button under your index finger\n" +
            "\n" +
            "<color=#9FDCFF>MAKE A SNOWBALL</color>\n" +
            "1  Put your hand in the snow, hold TRIGGER\n" +
            "2  Grab it with your other hand too\n" +
            "3  Push your hands together\n" +
            "\n" +
            "<color=#9FDCFF>THROW</color>\n" +
            "1  Let go with one hand\n" +
            "2  Swing your arm, release TRIGGER";

        public float titleCharacterSize = 0.012f;
        public float bodyCharacterSize  = 0.0085f;
        public Color panelColor = new Color(0.06f, 0.11f, 0.19f);
        public Color titleColor = new Color(0.72f, 0.9f, 1f);
        public Color bodyColor  = Color.white;

        [Header("Snowball hints")]
        public bool  showBallHints = true;
        public float ballHintCharacterSize = 0.0045f;
        [Tooltip("Show the loose-snow hint below this packing threshold. Match the projectile's Loose Threshold.")]
        public float looseThreshold = 0.2f;
        [Tooltip("Show the rounding hint above this irregularity threshold.")]
        public float lumpyThreshold = 0.35f;

        static SnowballHowToPlay s_Instance;

        Font m_Font;
        readonly List<TextMesh[]> m_BallTags = new List<TextMesh[]>();   // Shadow and foreground text meshes.

        // ─────────────────────────────────────────────────────────────
        // Create a board automatically when the scene contains snow piles.
        // ─────────────────────────────────────────────────────────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            CreateIfNeeded();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => CreateIfNeeded();

        static void CreateIfNeeded()
        {
            if (s_Instance != null || SnowPile.All.Count == 0) return;
            new GameObject("How To Play (snowball)").AddComponent<SnowballHowToPlay>();
        }

        void Awake()
        {
            if (s_Instance != null && s_Instance != this) { Destroy(gameObject); return; }
            s_Instance = this;
            m_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
        }

        void Start()
        {
            if (autoPlace) PlaceNextToPiles();
            StartCoroutine(BuildBoard());
        }

        // ─────────────────────────────────────────────────────────────
        // Instruction board
        // ─────────────────────────────────────────────────────────────

        void PlaceNextToPiles()
        {
            var piles = SnowPile.All;
            var positions = new List<Vector3>(piles.Count);
            for (int i = 0; i < piles.Count; i++) positions.Add(piles[i].transform.position);

            var cam = Camera.main;
            Vector3? viewer = cam != null ? cam.transform.position : (Vector3?)null;
            if (ComputeAutoPose(positions, viewer, out var pos, out var rot))
                transform.SetPositionAndRotation(pos, rot);
        }

        /// <summary>Calculate the board pose to the right of the piles facing the player. Also used by the editor menu.</summary>
        public bool ComputeAutoPose(IReadOnlyList<Vector3> piles, Vector3? viewerPosition, out Vector3 position, out Quaternion rotation)
        {
            position = transform.position;
            rotation = transform.rotation;
            if (piles == null || piles.Count == 0) return false;

            Vector3 center = Vector3.zero;
            for (int i = 0; i < piles.Count; i++) center += piles[i];
            center /= piles.Count;

            Vector3 viewer = viewerPosition ?? center - Vector3.forward * 1.5f;

            Vector3 toPiles = center - viewer;
            toPiles.y = 0f;
            if (toPiles.sqrMagnitude < 0.01f) toPiles = Vector3.forward;
            toPiles.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, toPiles);

            float extent = 0f;
            for (int i = 0; i < piles.Count; i++)
                extent = Mathf.Max(extent, Vector3.Dot(piles[i] - center, right));

            position = center + right * (extent + 0.3f + sideGap);
            position.y = boardHeight;

            Vector3 facing = position - viewer;
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.01f) facing = toPiles;
            rotation = Quaternion.LookRotation(facing.normalized, Vector3.up);
            return true;
        }

#if UNITY_EDITOR
        /// <summary>Draw the board bounds in the Scene view for placement outside Play mode.</summary>
        void OnDrawGizmos()
        {
            if (Application.isPlaying) return;
            var old = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.45f, 0.8f, 1f, 0.9f);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(1.0f, 0.85f, 0.01f));
            Gizmos.color = new Color(0.06f, 0.11f, 0.19f, 0.35f);
            Gizmos.DrawCube(Vector3.zero, new Vector3(1.0f, 0.85f, 0.005f));
            Gizmos.matrix = old;
            UnityEditor.Handles.Label(transform.position + Vector3.up * 0.47f, title);
        }
#endif

        IEnumerator BuildBoard()
        {
            var titleText = MakeText(transform, "Title", title, titleCharacterSize, titleColor, TextAnchor.UpperCenter, TextAlignment.Center);
            var bodyText  = MakeText(transform, "Body",  body,  bodyCharacterSize,  bodyColor,  TextAnchor.UpperLeft,   TextAlignment.Left);

            // Wait one frame for the text bounds.
            yield return null;

            Vector2 t = TextSize(titleText, 0.5f, 0.08f);
            Vector2 b = TextSize(bodyText,  1.1f, 0.6f);
            const float pad = 0.07f, gap = 0.05f;
            float width  = Mathf.Max(t.x, b.x) + pad * 2f;
            float height = t.y + gap + b.y + pad * 2f;

            float top = height * 0.5f - pad;
            titleText.transform.localPosition = new Vector3(0f, top, -0.004f);
            bodyText.transform.localPosition  = new Vector3(-b.x * 0.5f, top - t.y - gap, -0.004f);

            var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panel.name = "Panel";
            Destroy(panel.GetComponent<Collider>());
            panel.transform.SetParent(transform, false);
            panel.transform.localScale = new Vector3(width, height, 1f);
            var panelMat = MakeUnlitMaterial(panelColor);
            if (panelMat != null) panel.GetComponent<MeshRenderer>().sharedMaterial = panelMat;

            // Thin border
            var frame = GameObject.CreatePrimitive(PrimitiveType.Quad);
            frame.name = "Frame";
            Destroy(frame.GetComponent<Collider>());
            frame.transform.SetParent(transform, false);
            frame.transform.localPosition = new Vector3(0f, 0f, 0.002f);
            frame.transform.localScale = new Vector3(width + 0.025f, height + 0.025f, 1f);
            var frameMat = MakeUnlitMaterial(titleColor * 0.8f);
            if (frameMat != null) frame.GetComponent<MeshRenderer>().sharedMaterial = frameMat;
        }

        static Vector2 TextSize(TextMesh text, float fallbackW, float fallbackH)
        {
            var r = text.GetComponent<Renderer>();
            var size = r != null ? r.localBounds.size : Vector3.zero;
            if (size.x < 0.001f || size.y < 0.001f) return new Vector2(fallbackW, fallbackH);
            return new Vector2(size.x, size.y);
        }

        // ─────────────────────────────────────────────────────────────
        // Snowball hints
        // ─────────────────────────────────────────────────────────────

        void LateUpdate()
        {
            if (!showBallHints) return;
            var cam = Camera.main;
            int used = 0;

            var balls = SnowballShaper.Active;
            for (int i = 0; i < balls.Count; i++)
            {
                var ball = balls[i];
                if (ball == null || ball.HolderCount == 0) continue;

                var tag = BallTag(used++);
                string hint = HintFor(ball, out Color color);
                tag[0].text = hint;
                tag[1].text = hint;
                tag[1].color = color;

                var tr = tag[1].transform.parent;
                tr.position = ball.transform.position + Vector3.up * (ball.WorldRadius + 0.05f);
                if (cam != null) tr.rotation = Quaternion.LookRotation(tr.position - cam.transform.position, Vector3.up);
                tr.gameObject.SetActive(true);
            }

            for (int i = used; i < m_BallTags.Count; i++)
                m_BallTags[i][1].transform.parent.gameObject.SetActive(false);
        }

        string HintFor(SnowballShaper ball, out Color color)
        {
            bool bothHands = ball.HolderCount >= 2;
            if (ball.Packing < looseThreshold)
            {
                color = new Color(1f, 0.62f, 0.35f);
                return bothHands ? "Push your hands together" : "Grab it with both hands";
            }
            if (ball.Irregularity > lumpyThreshold)
            {
                color = new Color(1f, 0.88f, 0.4f);
                return bothHands ? "Twist your hands to round it" : "Grab it with both hands";
            }
            color = new Color(0.55f, 1f, 0.6f);
            return bothHands ? "Let go with one hand" : "Swing and release TRIGGER";
        }

        TextMesh[] BallTag(int index)
        {
            while (m_BallTags.Count <= index)
            {
                var root = new GameObject("Ball Hint").transform;
                root.SetParent(transform, false);
                var shadow = MakeText(root, "Shadow", "", ballHintCharacterSize, new Color(0f, 0f, 0f, 0.85f), TextAnchor.LowerCenter, TextAlignment.Center);
                shadow.transform.localPosition = new Vector3(0.0012f, -0.0012f, 0.001f);
                var text = MakeText(root, "Text", "", ballHintCharacterSize, Color.white, TextAnchor.LowerCenter, TextAlignment.Center);
                m_BallTags.Add(new[] { shadow, text });
            }
            return m_BallTags[index];
        }

        // ─────────────────────────────────────────────────────────────

        TextMesh MakeText(Transform parent, string name, string content, float characterSize, Color color,
                          TextAnchor anchor, TextAlignment alignment)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tm = go.AddComponent<TextMesh>();
            tm.text          = content;
            tm.fontSize      = 64;
            tm.characterSize = characterSize;
            tm.anchor        = anchor;
            tm.alignment     = alignment;
            tm.lineSpacing   = 1.1f;
            tm.color         = color;
            if (m_Font != null)
            {
                tm.font = m_Font;
                go.GetComponent<MeshRenderer>().sharedMaterial = m_Font.material;
            }
            return tm;
        }

        static Material MakeUnlitMaterial(Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) return null;
            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color"))     mat.SetColor("_Color", color);
            return mat;
        }
    }
}
