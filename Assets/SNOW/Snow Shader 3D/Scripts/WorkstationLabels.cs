using UnityEngine;
using TMPro;

/// <summary>
/// Controls the workstation's variable labels at runtime.
///
/// Attach to Workstation_XX to create and maintain these child labels:
///   - Legend: the five variable names on the display
///   - Num1 through Num5: the number in front of each slider
///
/// Examples of updating label text, font, and appearance at runtime:
///   var labels = ws.GetComponent&lt;WorkstationLabels&gt;();
///   labels.SetVariableName(0, "Density"); // Rename the first variable.
///   labels.SetVariableNames(new[]{"Density","Moisture","Compaction","Crystal Structure","Temperature"});
///   labels.SetFont(myFontAsset); // Apply a different font.
///   labels.SetVisible(legend: true, numbers: false);
///   labels.SetLegendColor(Color.white);
///
/// ExecuteAlways previews the labels in Edit Mode.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class WorkstationLabels : MonoBehaviour
{
    [Header("Variable Names (Indices 0 to 4 for Sliders 1 to 5)")]
    public string[] variableNames = { "DENSITY", "MOISTURE", "COMPACT", "CRYSTAL", "TEMP" };

    [Header("Font Asset (Defaults to LiberationSans SDF)")]
    public TMP_FontAsset fontAsset;

    [Header("Direction Hint (Last Line of Legend)")]
    [Tooltip("Append a line to the legend showing which drag direction increases or decreases the value.")]
    public bool showDirectionHint = true;
    [Tooltip("Slide up to increase the value and down to decrease it.")]
    public string directionHintText = "UP = MAX      DOWN = MIN";
    public Color directionHintColor = new Color(0.28f, 0.02f, 0.02f, 1f);

    [Header("Display Legend")]
    public bool showLegend = true;
    public float legendScale = 0.092f;
    public float legendFontSize = 10f;
    public Color legendColor = new Color(0.02f, 0.12f, 0.16f, 1f);

    [Header("Workstation Slider Numbers")]
    public bool showNumbers = true;
    public float numberScale = 0.12f;
    public float numberFontSize = 10f;
    public Color numberColor = new Color(1f, 0.84f, 0.16f, 1f);

    [Header("Snow Pile Labels")]
    [Tooltip("Display the name above the snow pile in front of each workstation.")]
    public bool showSnowLabel = true;
    [Tooltip("Entries correspond to workstations 01 through 04 in order.")]
    public string[] snowPileNames = { "FRESH SNOW", "COMPACTED SNOW", "ICE BREAK", "WET SNOW" };
    public float snowLabelFontSize = 10f;
    public float snowLabelScale = 0.085f;
    public Color snowLabelColor = new Color(1f, 0.90f, 0.25f, 1f);
    [Tooltip("Additional label height above the top of the snow pile.")]
    public float snowLabelGap = 0.13f;

    [Header("Layout")]
    [Tooltip("Local position of the legend relative to the workstation origin.")]
    public Vector3 legendLocalPosition = new Vector3(0f, 1.415f, -0.285f);
    [Tooltip("Forward offset of each number along the Z axis from its slider.")]
    public float numberForwardOffset = 0.20f;
    [Tooltip("Height of the slider numbers above the work surface.")]
    public float numberHeight = 0.955f;

    const string kLegendName = "Legend";
    const string kNumberPrefix = "NumLabel_";
    static readonly string[] kDefaultNames = { "DENSITY", "MOISTURE", "COMPACT", "CRYSTAL", "TEMP" };

    [System.Serializable]
    private struct SnowDescription
    {
        public InteractiveSnow.SnowType snowType;
        [TextArea(3, 8)] public string text;
    }

    [SerializeField] private TextMeshPro descriptionText;
    [SerializeField] private TextMeshPro parameterText;
    [SerializeField] private SnowDescription[] snowDescriptions;
    private int displayedRegion = -1;
    TextMeshPro _legend;
    readonly float[] _progress = new float[WorkstationConsole.SLIDER_COUNT];
    SnowSoundSynthesizer _displayedSynth;

    public void ShowParameters(float[] normalized, SnowSoundSynthesizer synth)
    {
        System.Array.Copy(normalized, _progress, _progress.Length);
        _displayedSynth = synth;
        RefreshLegendText();
    }
    TextMeshPro _snowLabel;
    readonly TextMeshPro[] _numbers = new TextMeshPro[5];
    [SerializeField] TextMeshPro[] _railNames = new TextMeshPro[WorkstationConsole.SLIDER_COUNT];
    bool _built;

    // Lifecycle

    void OnEnable()
    {
        EnsureBuilt();
        ApplyAll();
    }

    string ParameterName(int i) =>
        variableNames != null && i < variableNames.Length && !string.IsNullOrEmpty(variableNames[i])
            ? variableNames[i] : kDefaultNames[i];

    void OnValidate()
    {
        if (variableNames != null && variableNames.Length != 5)
        {
            var fixedNames = new string[5];
            for (int i = 0; i < 5; i++)
                fixedNames[i] = (variableNames != null && i < variableNames.Length && !string.IsNullOrEmpty(variableNames[i]))
                    ? variableNames[i]
                    : kDefaultNames[i];
            variableNames = fixedNames;
        }

        EnsureBuilt();
        ApplyAll();
    }

    // Public API

    /// <summary>Rename one variable by index (0 to 4).</summary>
    public void SetVariableName(int index, string name)
    {
        if (index < 0 || index >= 5) return;
        if (variableNames == null || variableNames.Length != 5) ResetNamesToDefault();
        variableNames[index] = name;
        if (_railNames[index]) _railNames[index].text = ParameterName(index);
        RefreshLegendText();
    }

    /// <summary>Set all five variable names.</summary>
    public void SetVariableNames(string[] names)
    {
        if (names == null) return;
        ResetNamesToDefault();
        for (int i = 0; i < 5 && i < names.Length; i++)
        {
            variableNames[i] = names[i];
        }
        for (int i = 0; i < _railNames.Length; i++)
            if (_railNames[i]) _railNames[i].text = ParameterName(i);
        RefreshLegendText();
    }

    /// <summary>Return a copy of the five current variable names.</summary>
    public string[] GetVariableNames()
    {
        var copy = new string[5];
        for (int i = 0; i < 5; i++)
            copy[i] = (variableNames != null && i < variableNames.Length) ? variableNames[i] : kDefaultNames[i];
        return copy;
    }

    /// <summary>Apply a different font asset and rebuild the text meshes.</summary>
    public void SetFont(TMP_FontAsset font)
    {
        fontAsset = font;
        ApplyFont();
    }

    /// <summary>Get the current font.</summary>
    public TMP_FontAsset GetFont() => fontAsset != null ? fontAsset : LoadDefaultFont();

    /// <summary>Show or hide the legend and slider numbers.</summary>
    public void SetVisible(bool legend, bool numbers)
    {
        showLegend = legend;
        showNumbers = numbers;
        ApplyVisibility();
    }

    public void SetLegendColor(Color c)
    {
        legendColor = c;
        if (_legend != null) { _legend.color = c; _legend.ForceMeshUpdate(); }
    }

    public void SetNumberColor(Color c)
    {
        numberColor = c;
        foreach (var n in _numbers)
            if (n != null) { n.color = c; n.ForceMeshUpdate(); }
    }

    /// <summary>Set the legend font size and scale.</summary>
    public void SetLegendStyle(float fontSize, float scale)
    {
        legendFontSize = fontSize;
        legendScale = scale;
        if (_legend != null && _legend != parameterText)
        {
            _legend.fontSize = fontSize;
            _legend.transform.localScale = new Vector3(-scale, scale, scale);
            _legend.ForceMeshUpdate();
        }
    }

    /// <summary>Set the font size and scale of the slider numbers.</summary>
    public void SetNumberStyle(float fontSize, float scale)
    {
        numberFontSize = fontSize;
        numberScale = scale;
        foreach (var n in _numbers)
        {
            if (n == null) continue;
            n.fontSize = fontSize;
            n.transform.localScale = new Vector3(-scale, scale, scale);
            n.ForceMeshUpdate();
        }
    }

    /// <summary>Rebuild all text objects after changing layout parameters.</summary>
    public void Rebuild()
    {
        DestroyChildren();
        _built = false;
        EnsureBuilt();
        ApplyAll();
    }

    /// <summary>Refresh the legend text after renaming a variable without rebuilding the objects.</summary>
    public void RefreshLegendText()
    {
        if (_legend == null) return;
        _legend.text = ComposeLegendText();
        _legend.ForceMeshUpdate();
    }

    // Implementation

    void ResetNamesToDefault()
    {
        variableNames = new string[5];
        for (int i = 0; i < 5; i++) variableNames[i] = kDefaultNames[i];
    }

    string ComposeLegendText()
    {
        var sb = new System.Text.StringBuilder();
        bool live = _displayedSynth != null;
        if (live) sb.Append(parameterText == null ? "<size=72%><mspace=0.59em>" : "<mspace=0.59em>");
        for (int i = 0; i < 5; i++)
        {
            string n = ParameterName(i);
            if (i > 0) sb.Append('\n');
            sb.Append(i + 1).Append(" ").Append(n);
            if (live)
            {
                int filled = Mathf.RoundToInt(Mathf.Clamp01(_progress[i]) * 10f);
                sb.Append(' ', Mathf.Max(1, 9 - n.Length));
                sb.Append('[').Append('#', filled).Append('-', 10 - filled).Append("] ");
                int valueStart = sb.Length;
                switch (i)
                {
                    case 0: sb.AppendFormat("{0:0} kg/m³", _displayedSynth.density); break;
                    case 1: sb.AppendFormat("{0:0.0}%", 100f * _displayedSynth.moisture); break;
                    case 2: sb.AppendFormat("{0:0.00}", _displayedSynth.compaction); break;
                    case 3: sb.AppendFormat("{0:0.00}", _displayedSynth.crystalSize); break;
                    case 4: sb.AppendFormat("{0:0.0} °C", _displayedSynth.temperature); break;
                }
                sb.Append('\u00A0', Mathf.Max(0, 9 - (sb.Length - valueStart)));
            }
        }
        if (live) sb.Append(parameterText == null ? "</mspace></size>" : "</mspace>");

        // Put the direction hint on the last line and distinguish it with TMP rich text.
        if (showDirectionHint && !string.IsNullOrEmpty(directionHintText))
        {
            sb.Append("\n<b><color=#")
              .Append(ColorUtility.ToHtmlStringRGB(directionHintColor))
              .Append('>')
              .Append(directionHintText)
              .Append("</color></b>");
        }
        return sb.ToString();
    }

    static TMP_FontAsset LoadDefaultFont()
    {
        var f = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
#if UNITY_EDITOR
        if (f == null)
            f = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
#endif
        return f;
    }

    void EnsureBuilt()
    {
        if (_built) return;
        if (fontAsset == null) fontAsset = LoadDefaultFont();
        if (fontAsset == null) return;   // Skip label creation until a font is available.

        // Legend
        var legendT = parameterText != null ? parameterText.transform : transform.Find(kLegendName);
        if (legendT == null)
        {
            _legend = CreateText(kLegendName, legendLocalPosition, ComposeLegendText(),
                                 legendScale, legendFontSize, legendColor,
                                 TextAlignmentOptions.Center);
        }
        else
        {
            _legend = legendT.GetComponent<TextMeshPro>();
        }

        // Numbers
        var console = GetComponent<WorkstationConsole>();
        if (console == null) console = GetComponentInParent<WorkstationConsole>();
        if (console != null) console.EnsureInit();

        for (int i = 0; i < 5; i++)
        {
            string objName = kNumberPrefix + (i + 1);
            var t = transform.Find(objName);
            if (t != null)
            {
                _numbers[i] = t.GetComponent<TextMeshPro>();
                continue;
            }

            Vector3 pos = new Vector3(0f, numberHeight, 0f);
            if (console != null && console.levers != null && console.levers.Length > i && console.levers[i] != null)
            {
                var sp = console.levers[i].transform.localPosition;
                pos = new Vector3(sp.x, numberHeight, sp.z + numberForwardOffset);
            }

            _numbers[i] = CreateText(objName, pos, (i + 1).ToString(),
                                     numberScale, numberFontSize, numberColor,
                                     TextAlignmentOptions.Center);
        }

        EnsureSnowLabel();

        _built = true;
    }

    /// <summary>Position the name label above the mesh bounds of SnowPile_XX.</summary>
    void EnsureSnowLabel()
    {
        if (!showSnowLabel) return;

        string idxStr = name.StartsWith("Workstation_") ? name.Substring("Workstation_".Length) : "";
        var pileT = transform.Find("SnowPile_" + idxStr);
        if (pileT == null) return;

        float topY = 0.30f;
        var mf = pileT.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null)
            topY = mf.sharedMesh.bounds.max.y;

        int idx = 0;
        int.TryParse(idxStr, out idx);
        string labelText = (idx >= 1 && idx <= snowPileNames.Length) ? snowPileNames[idx - 1] : "SNOW";

        var pos = pileT.localPosition + new Vector3(0f, topY + snowLabelGap, 0f);
        _snowLabel = transform.Find("SnowLabel")?.GetComponent<TextMeshPro>();
        if (_snowLabel != null) return;
        _snowLabel = CreateText("SnowLabel", pos, labelText,
                                snowLabelScale, snowLabelFontSize, snowLabelColor,
                                TextAlignmentOptions.Center);
    }

    public void ShowSnowType(int region)
    {
        displayedRegion = region;
        EnsureBuilt();
        RefreshDescription();
        if (_snowLabel != null && region >= 0 && region < snowPileNames.Length)
            _snowLabel.text = snowPileNames[region];
    }

    TextMeshPro CreateText(string objName, Vector3 localPos, string text,
                           float scale, float fontSize, Color color, TextAlignmentOptions align)
    {
        var go = new GameObject(objName);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.identity;
        // Flip the X scale so the text faces the camera.
        go.transform.localScale = new Vector3(-scale, scale, scale);

        var tmp = go.AddComponent<TextMeshPro>();
        tmp.font = fontAsset;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.alignment = align;
        tmp.color = color;
        tmp.richText = true;   // The direction hint uses TMP size and color tags.

#if UNITY_EDITOR
        // In Edit Mode, AddComponent does not call Awake, where TMP normally initializes.
        go.SendMessage("Awake", SendMessageOptions.DontRequireReceiver);
#endif
        tmp.ForceMeshUpdate();

        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
        return tmp;
    }

    void RefreshDescription()
    {
        if (descriptionText == null) return;
        int region = displayedRegion < 0 ? (int)InteractiveSnow.SnowType.FreshSnow : displayedRegion;
        string content = string.Empty;
        if (snowDescriptions != null)
        {
            foreach (var entry in snowDescriptions)
            {
                if ((int)entry.snowType != region) continue;
                content = entry.text;
                break;
            }
        }
        descriptionText.text = content;
    }

    void ApplyAll()
    {
        RefreshDescription();
        ApplyFont();
        RefreshLegendText();
        ApplyVisibility();
        ApplyStyles();
    }

    void ApplyFont()
    {
        if (fontAsset == null) return;
        if (_legend != null) _legend.font = fontAsset;
        foreach (var n in _numbers)
            if (n != null) n.font = fontAsset;
        if (_legend != null) _legend.ForceMeshUpdate();
        foreach (var n in _numbers)
            if (n != null) n.ForceMeshUpdate();
    }

    void ApplyVisibility()
    {
        if (descriptionText != null) descriptionText.gameObject.SetActive(showLegend);
        if (_legend != null) _legend.gameObject.SetActive(showLegend);
        foreach (var n in _numbers)
            if (n != null) n.gameObject.SetActive(showNumbers);
        if (_snowLabel != null) _snowLabel.gameObject.SetActive(showSnowLabel);
    }

    void ApplyStyles()
    {
        if (_legend != null)
        {
            if (_legend != parameterText)
            {
                _legend.fontSize = legendFontSize;
                _legend.transform.localScale = new Vector3(-legendScale, legendScale, legendScale);
            }
            _legend.color = legendColor;
            _legend.ForceMeshUpdate();
        }
        foreach (var n in _numbers)
        {
            if (n == null) continue;
            n.fontSize = numberFontSize;
            n.color = numberColor;
            n.transform.localScale = new Vector3(-numberScale, numberScale, numberScale);
            n.ForceMeshUpdate();
        }
        if (_snowLabel != null)
        {
            _snowLabel.fontSize = snowLabelFontSize;
            _snowLabel.color = snowLabelColor;
            _snowLabel.transform.localScale = new Vector3(-snowLabelScale, snowLabelScale, snowLabelScale);
            _snowLabel.ForceMeshUpdate();
        }
    }

    void DestroyChildren()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var c = transform.GetChild(i);
            if (c.name == kLegendName || c.name.StartsWith(kNumberPrefix) || c.name == "SnowLabel")
            {
#if UNITY_EDITOR
                if (!Application.isPlaying) DestroyImmediate(c.gameObject);
                else Destroy(c.gameObject);
#else
                Destroy(c.gameObject);
#endif
            }
        }
        _legend = null;
        _snowLabel = null;
        for (int i = 0; i < 5; i++) _numbers[i] = null;
    }
}
