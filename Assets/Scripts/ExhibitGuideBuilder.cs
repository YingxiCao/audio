#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEditor;
using UnityEditor.Events;
using TMPro;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;

/// <summary>
/// One-click generator for the VR intro guide panel and movable world-space interaction hints.
/// Menu: Tools -> Exhibit Guide -> Create VR Guide System in Scene
/// </summary>
public static class ExhibitGuideBuilder
{
    const float HintCloseSize = 48f;
    const float HintCloseInset = 8f;

    [MenuItem("Tools/Exhibit Guide/Create VR Guide System in Scene", priority = 10)]
    public static void CreateGuideInScene()
    {
        EnsureEventSystemWithPointableCanvasModule();

        var existing = GameObject.Find("SceneGuideSystem");
        if (existing != null)
        {
            if (!EditorUtility.DisplayDialog(
                "SceneGuideSystem Already Exists",
                "A SceneGuideSystem already exists in the current scene. Replace it?",
                "Replace", "Cancel"))
            {
                return;
            }
            Undo.DestroyObjectImmediate(existing);
        }

        var root = new GameObject("SceneGuideSystem");
        Undo.RegisterCreatedObjectUndo(root, "Create SceneGuideSystem");
        var manager = root.AddComponent<ExhibitGuideManager>();

        var audioSource = root.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        manager.audioSource = audioSource;
        manager.closeButtonClip = LoadButtonClickClip();

        Vector3 basePos = new Vector3(0f, 1.4f, 1.8f);
        Quaternion baseRot = Quaternion.identity;
        var spawn = GameObject.Find("Player Spawn - Cabin Door");
        if (spawn != null)
        {
            basePos = spawn.transform.position + spawn.transform.forward * 1.8f + Vector3.up * 1.4f;
            baseRot = Quaternion.LookRotation(spawn.transform.forward, Vector3.up);
        }

        // 1. Create the intro overview canvas with a VR-clickable close button
        var introGo = CreateIntroCanvas(root.transform, basePos, baseRot, out var titleTmp, out var bodyTmp, out var closeBtn);
        manager.introPanel = introGo;
        manager.titleText = titleTmp;
        manager.bodyText = bodyTmp;
        manager.closeButton = closeBtn;

        // 2. Create the world-space interaction hints container with two sample hint cards
        var hintsRoot = new GameObject("InteractionHints");
        hintsRoot.transform.SetParent(root.transform, false);
        manager.hintsContainer = hintsRoot;

        CreateHintCard(
            hintsRoot.transform,
            "Hint_SnowWalk",
            basePos + new Vector3(-1.3f, -0.25f, 0.5f),
            "SNOW TERRAIN",
            "Walk on the snow to hear real-time footstep crunch & see snow trails."
        );

        Vector3 wsPos = basePos + new Vector3(1.3f, -0.15f, 0.5f);
        var ws = GameObject.Find("Workstations");
        if (ws != null)
            wsPos = ws.transform.position + new Vector3(0f, 1.65f, 0.4f);

        CreateHintCard(
            hintsRoot.transform,
            "Hint_Workstation",
            wsPos,
            "SNOW SOUND DESIGNER",
            "Point ray or grab sliders to adjust Density, Moisture, Compaction, Crystal & Temp."
        );

        Selection.activeGameObject = root;
        Debug.Log("[ExhibitGuideBuilder] Created SceneGuideSystem with VR-clickable intro button and movable interaction hint cards.");
    }

    static void EnsureEventSystemWithPointableCanvasModule()
    {
        var es = Object.FindFirstObjectByType<EventSystem>();
        if (es == null)
        {
            var esGo = new GameObject("EventSystem");
            Undo.RegisterCreatedObjectUndo(esGo, "Create EventSystem");
            es = esGo.AddComponent<EventSystem>();
        }

        if (es.GetComponent<PointableCanvasModule>() == null)
        {
            Undo.AddComponent<PointableCanvasModule>(es.gameObject);
        }
    }

    static GameObject CreateIntroCanvas(
        Transform parent,
        Vector3 pos,
        Quaternion rot,
        out TextMeshProUGUI titleTmp,
        out TextMeshProUGUI bodyTmp,
        out Button closeBtn)
    {
        var go = new GameObject("IntroGuideCanvas");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = rot;
        go.transform.localScale = Vector3.one * 0.0015f;

        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(900f, 620f);

        go.AddComponent<CanvasScaler>();

        // Wire Meta XR Interaction SDK raycast support
        var col = go.AddComponent<BoxCollider>();
        col.size = new Vector3(900f, 620f, 10f);
        col.center = Vector3.zero;
        AddCanvasRayInteraction(canvas, col);

        // Background
        var bgGo = CreateUIObject("Background", go.transform);
        StretchFull(bgGo.GetComponent<RectTransform>());
        var bgImg = bgGo.AddComponent<Image>();
        bgImg.color = new Color(0.07f, 0.11f, 0.16f, 0.94f);

        // Header Accent Bar
        var barGo = CreateUIObject("HeaderBar", bgGo.transform);
        var barRt = barGo.GetComponent<RectTransform>();
        barRt.anchorMin = new Vector2(0f, 1f);
        barRt.anchorMax = new Vector2(1f, 1f);
        barRt.pivot = new Vector2(0.5f, 1f);
        barRt.sizeDelta = new Vector2(0f, 8f);
        barGo.AddComponent<Image>().color = new Color(0.32f, 0.76f, 0.96f, 1f);

        // Title
        titleTmp = CreateTMP("TitleText", bgGo.transform, "EXHIBIT 1 : SNOW ACOUSTICS", 44, FontStyles.Bold, TextAlignmentOptions.Center);
        var tRt = titleTmp.rectTransform;
        tRt.anchorMin = new Vector2(0.06f, 0.78f);
        tRt.anchorMax = new Vector2(0.94f, 0.94f);
        tRt.offsetMin = tRt.offsetMax = Vector2.zero;
        titleTmp.color = new Color(0.65f, 0.90f, 1f, 1f);

        // Body
        bodyTmp = CreateTMP(
            "BodyText",
            bgGo.transform,
            "Welcome to Exhibit 1!\n\n1. Walk on the snow terrain to hear real-time footsteps.\n2. Use the Snow Workstation sliders to design your own snow sound.",
            28,
            FontStyles.Normal,
            TextAlignmentOptions.TopLeft);
        var bRt = bodyTmp.rectTransform;
        bRt.anchorMin = new Vector2(0.08f, 0.24f);
        bRt.anchorMax = new Vector2(0.92f, 0.75f);
        bRt.offsetMin = bRt.offsetMax = Vector2.zero;
        bodyTmp.color = new Color(0.92f, 0.96f, 1f, 1f);

        // Close Button
        var btnGo = CreateUIObject("CloseButton", bgGo.transform);
        var btnRt = btnGo.GetComponent<RectTransform>();
        btnRt.anchorMin = new Vector2(0.28f, 0.06f);
        btnRt.anchorMax = new Vector2(0.72f, 0.19f);
        btnRt.offsetMin = btnRt.offsetMax = Vector2.zero;

        var btnImg = btnGo.AddComponent<Image>();
        btnImg.color = new Color(0.18f, 0.56f, 0.85f, 1f);
        closeBtn = btnGo.AddComponent<Button>();
        var colors = closeBtn.colors;
        colors.highlightedColor = new Color(0.30f, 0.70f, 0.98f, 1f);
        colors.pressedColor = new Color(0.12f, 0.42f, 0.68f, 1f);
        closeBtn.colors = colors;

        var btnText = CreateTMP("Text", btnGo.transform, "START EXPLORING", 30, FontStyles.Bold, TextAlignmentOptions.Center);
        StretchFull(btnText.rectTransform);
        btnText.color = Color.white;

        return go;
    }

    static GameObject CreateHintCard(Transform parent, string name, Vector3 pos, string title, string body)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * 0.0012f;

        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(460f, 200f);

        var card = go.AddComponent<InteractionHintCard>();
        card.hintTitle = title;
        card.hintBody = body;

        var bgGo = CreateUIObject("Background", go.transform);
        StretchFull(bgGo.GetComponent<RectTransform>());
        var background = bgGo.AddComponent<Image>();
        background.color = new Color(0.06f, 0.10f, 0.15f, 0.88f);
        background.raycastTarget = false;

        var titleTmp = CreateTMP("Title", bgGo.transform, title, 28, FontStyles.Bold, TextAlignmentOptions.Center);
        var tRt = titleTmp.rectTransform;
        tRt.anchorMin = new Vector2(0.06f, 0.66f);
        tRt.anchorMax = new Vector2(1f, 0.92f);
        tRt.offsetMin = Vector2.zero;
        tRt.offsetMax = new Vector2(-HintCloseSize - 2f * HintCloseInset, 0f);
        titleTmp.enableAutoSizing = true;
        titleTmp.fontSizeMin = 24f;
        titleTmp.fontSizeMax = 28f;
        titleTmp.textWrappingMode = TextWrappingModes.NoWrap;
        titleTmp.color = new Color(0.45f, 0.85f, 1f, 1f);
        titleTmp.raycastTarget = false;

        var bodyTmp = CreateTMP("Body", bgGo.transform, body, 21, FontStyles.Normal, TextAlignmentOptions.Center);
        var bRt = bodyTmp.rectTransform;
        bRt.anchorMin = new Vector2(0.08f, 0.08f);
        bRt.anchorMax = new Vector2(0.92f, 0.64f);
        bRt.offsetMin = bRt.offsetMax = Vector2.zero;
        bodyTmp.color = Color.white;
        bodyTmp.raycastTarget = false;

        card.titleText = titleTmp;
        card.bodyText = bodyTmp;
        card.ApplyText();
        CreateHintCloseButton(canvas, bgGo.transform, card);

        return go;
    }

    static void CreateHintCloseButton(Canvas cardCanvas, Transform background, InteractionHintCard card)
    {
        var go = CreateUIObject("CloseButton", background);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.one * HintCloseSize;
        rt.anchoredPosition = -Vector2.one * (HintCloseInset + HintCloseSize * 0.5f);

        var image = go.AddComponent<Image>();
        var button = go.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.normalColor = new Color(0.14f, 0.30f, 0.39f);
        colors.highlightedColor = new Color(0.21f, 0.48f, 0.61f);
        colors.pressedColor = new Color(0.12f, 0.36f, 0.48f);
        colors.selectedColor = colors.highlightedColor;
        button.colors = colors;
        var guide = card.GetComponentInParent<ExhibitGuideManager>();
        UnityEventTools.AddObjectPersistentListener(button.onClick, guide.CloseHint, card);

        var label = CreateTMP("Text", go.transform, "\u00D7", 36, FontStyles.Bold, TextAlignmentOptions.Center);
        StretchFull(label.rectTransform);
        label.raycastTarget = false;

        var hitArea = go.AddComponent<BoxCollider>();
        hitArea.isTrigger = true;
        hitArea.size = new Vector3(HintCloseSize, HintCloseSize, 2f);
        var pointable = AddCanvasRayInteraction(cardCanvas, hitArea);

        var plane = go.AddComponent<PlaneSurface>();
        plane.InjectAllPlaneSurface(PlaneSurface.NormalFacing.Backward, false);
        var bounds = go.AddComponent<BoundsClipper>();
        bounds.Size = hitArea.size;
        var patch = go.AddComponent<ClippedPlaneSurface>();
        patch.InjectAllClippedPlaneSurface(plane, new IBoundsClipper[] { bounds });

        var poke = go.AddComponent<PokeInteractable>();
        poke.InjectAllPokeInteractable(patch);
        poke.InjectOptionalPointableElement(pointable);
        poke.EnterHoverNormal = 0.03f;
        poke.ExitHoverNormal = 0.05f;
    }

    static GameObject CreateUIObject(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    static TextMeshProUGUI CreateTMP(string name, Transform parent, string text, float size, FontStyles style, TextAlignmentOptions align)
    {
        var go = CreateUIObject(name, parent);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = style;
        tmp.alignment = align;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        return tmp;
    }

    static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static PointableCanvas AddCanvasRayInteraction(Canvas canvas, BoxCollider hitArea)
    {
        canvas.gameObject.AddComponent<GraphicRaycaster>();
        var pointable = canvas.gameObject.AddComponent<PointableCanvas>();
        pointable.InjectAllPointableCanvas(canvas);
        var surface = hitArea.gameObject.AddComponent<ColliderSurface>();
        surface.InjectAllColliderSurface(hitArea);
        var ray = hitArea.gameObject.AddComponent<RayInteractable>();
        ray.InjectAllRayInteractable(surface);
        ray.InjectOptionalPointableElement(pointable);
        return pointable;
    }

    static AudioClip LoadButtonClickClip()
    {
        const string defaultPath = "Assets/Free UI Click Sound Effects Pack/AUDIO/Button/SFX_UI_Button_Organic_Plastic_Thin_Generic_5.wav";
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(defaultPath);
        if (clip != null) return clip;

        string[] guids = AssetDatabase.FindAssets("SFX_UI_Button_Organic_Plastic_Thin_Generic_5 t:AudioClip");
        if (guids.Length > 0)
            return AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guids[0]));

        return null;
    }
}
#endif
