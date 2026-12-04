using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

// Use exactly one enabled instance for the selected snow terrains.
public class InteractiveSnow : MonoBehaviour
{
    // Keep these numeric IDs aligned with the shader RGBA channels and audio.
    public enum SnowType { FreshSnow = 0, CompactedSnow = 1, IceBreak = 2, WetSnow = 3 }

    [Serializable]
    public class SnowRegion
    {
        public string regionName;
        public VideoClip televisionClip;
        public Texture2D snowTexture;
        public Texture2D normalMap;
        public Color tint = Color.white;
        [Min(0)] public float snowThickness = .15f;
        [Min(0)] public float footprintDepth = .07f;
        [Range(0, 1)] public float smoothness = .35f;
    }
    [Header("Existing snow system")]
    [SerializeField] private Shader _snowHeightMapUpdate;
    [SerializeField] private Texture _stepPrint;
    [SerializeField] private Material _snowMaterial;
    [SerializeField] private Transform[] _trailsPositions;
    [SerializeField, Min(.001f)] private float _drawDistance = .3f;
    [SerializeField, Min(.01f)] private float _brushSizeMeters = .35f;
    [SerializeField, Min(32)] private int _heightMapResolution = 512;
    [Header("Managed terrains (empty = all active terrains)")]
    [SerializeField] private Terrain[] _terrains;
    [SerializeField] private VideoPlayer _videoTelevision;
    [Header("Snow regions")]
    [SerializeField] private SnowRegion _freshSnow = new SnowRegion { regionName = "Fresh Snow", snowThickness = .25f, footprintDepth = .14f, smoothness = .15f, tint = Color.white };
    [SerializeField] private SnowRegion _compactedSnow = new SnowRegion { regionName = "Compacted Snow", snowThickness = .10f, footprintDepth = .025f, smoothness = .45f, tint = new Color(.95f, .97f, 1, 1) };
    [SerializeField] private SnowRegion _iceBreak = new SnowRegion { regionName = "Ice Break", snowThickness = .03f, footprintDepth = .003f, smoothness = .8f, tint = new Color(.85f, .94f, 1, 1) };
    [SerializeField] private SnowRegion _wetSnow = new SnowRegion { regionName = "Wet Snow", snowThickness = .15f, footprintDepth = .08f, smoothness = .65f, tint = new Color(.91f, .94f, .97f, 1) };
    [Header("Single snow type / button switching")]
    [SerializeField] private bool _singleSnowMode = true;
    [Tooltip("The first entry is displayed at startup. Each press advances to the next entry, and the last wraps to the first.")]
    [SerializeField] private SnowType[] _cycleOrder = { SnowType.FreshSnow, SnowType.CompactedSnow, SnowType.WetSnow, SnowType.IceBreak };
    [SerializeField] private bool _clearFootprintsOnSwitch = true;
    [Header("Global region layout")]
    [Tooltip("Default: thin to thick along world X. Enable to reverse the direction.")]
    [SerializeField] private bool _reverseOrder = false;
    [Tooltip("Full width of each smooth transition in world units. Automatically limited to one band width.")]
    [SerializeField, Min(0)] private float _transitionWidthMeters = 3f;
    [Tooltip("Maximum lateral boundary displacement in meters; capped to preserve ordered bands.")]
    [SerializeField, Min(0)] private float _boundaryVariationMeters = 2.5f;
    [SerializeField, Min(.1f)] private float _boundaryNoiseScaleMeters = 8f;
    [SerializeField] private int _boundarySeed = 42;
    [Header("Footprint edge softness")]
    [SerializeField, Range(0, .24f)] private float _brushEdgeSoftness = .10f;
    [SerializeField, Range(128, 4096)] private int _regionResolution = 1024;
    [SerializeField, Min(.01f)] private float _surfaceTileMeters = 2f;
    [Header("URP snow geometry (PC VR)")]
    [Tooltip("Maximum grid spacing in meters. Smaller = finer geometric footprints, higher GPU cost.")]
    [SerializeField, Range(.03f, .30f)] private float _meshSpacingMeters = .08f;
    [SerializeField, Range(32, 512)] private int _maxMeshSegmentsPerAxis = 512;
    [SerializeField] private bool _castSnowShadows = true;
    [Header("Footprint source (VR: leave unchecked)")]
    [SerializeField] private bool _useLegacyFootTrails = false;
    [Header("Optional physics filtering")]
    [SerializeField] private LayerMask _groundLayers = Physics.DefaultRaycastLayers;

    private sealed class Tile
    {
        public Terrain terrain;
        public TerrainCollider collider;
        public Rect rect;
        public Material original, snow, update;
        public bool originalDrawHeightmap;
        public GameObject snowObject;
        public Mesh snowMesh;
        public CustomRenderTexture height;
    }
    private readonly List<Tile> _tiles = new List<Tile>();
    private readonly Dictionary<Collider, Tile> _byCollider = new Dictionary<Collider, Tile>();
    private Texture2D _regionMap;
    private Rect _world;
    private int _index;
    private int _cyclePosition;
    private int _activeRegion;
    private int _footprintsResumeFrame;
    private bool _ready;
    public bool IsReady => _ready && isActiveAndEnabled;
    public SnowType CurrentSnowType => (SnowType)_activeRegion;
    private struct FootprintStamp
    {
        public Vector3 point;
        public float yaw;
        public FootprintStamp(Vector3 point, float yaw) { this.point = point; this.yaw = yaw; }
    }
    private readonly Queue<FootprintStamp> _pendingStamps = new Queue<FootprintStamp>();
    private const int MaxPendingStamps = 64;
    private static InteractiveSnow _owner;
    private static readonly int DrawPosition = Shader.PropertyToID("_DrawPosition");
    private static readonly int DrawAngle = Shader.PropertyToID("_DrawAngle");
    private static readonly int DrawEnabled = Shader.PropertyToID("_DrawEnabled");

    private void Start()
    {
        if (_owner != null && _owner != this)
        {
            Debug.LogWarning("InteractiveSnow: only one global manager is needed. Disabling duplicate.", this);
            enabled = false; return;
        }
        if (_snowMaterial == null || _snowHeightMapUpdate == null || _stepPrint == null ||
            _freshSnow == null || _compactedSnow == null || _iceBreak == null || _wetSnow == null ||
            !_snowMaterial.HasProperty("_RegionUVTransform") || !_snowMaterial.HasProperty("_SnowTex3") || !_snowMaterial.shader.isSupported ||
            !_snowHeightMapUpdate.isSupported)
        {
            Debug.LogError("InteractiveSnow: assign material, update shader and brush, and check the URP snow shader and Console errors.", this);
            enabled = false; return;
        }
        Terrain[] candidates = _terrains != null && _terrains.Length > 0 ? _terrains : Terrain.activeTerrains;
        var seen = new HashSet<Terrain>();
        float minX = float.PositiveInfinity, minZ = float.PositiveInfinity;
        float maxX = float.NegativeInfinity, maxZ = float.NegativeInfinity, maxTile = 0;
        foreach (Terrain t in candidates)
        {
            if (t == null || !t.isActiveAndEnabled || t.terrainData == null || !seen.Add(t)) continue;
            TerrainCollider c = t.GetComponent<TerrainCollider>();
            if (c == null || !c.enabled) { Debug.LogWarning("Snow terrain needs an enabled TerrainCollider: " + t.name, t); continue; }
            if (Quaternion.Angle(t.transform.rotation, Quaternion.identity) > .01f ||
                (t.transform.lossyScale - Vector3.one).sqrMagnitude > .000001f)
            { Debug.LogWarning("Snow terrain must have identity rotation and unit world scale: " + t.name, t); continue; }
            Vector3 p = t.GetPosition(), s = t.terrainData.size;
            if (s.x <= 0 || s.z <= 0) continue;
            var tile = new Tile { terrain = t, collider = c, rect = new Rect(p.x, p.z, s.x, s.z), original = t.materialTemplate, originalDrawHeightmap = t.drawHeightmap };
            _tiles.Add(tile); _byCollider.Add(c, tile);
            minX = Mathf.Min(minX, p.x); minZ = Mathf.Min(minZ, p.z);
            maxX = Mathf.Max(maxX, p.x + s.x); maxZ = Mathf.Max(maxZ, p.z + s.z);
            maxTile = Mathf.Max(maxTile, Mathf.Max(s.x, s.z));
        }
        if (_tiles.Count == 0) { Debug.LogError("InteractiveSnow: no valid terrains.", this); enabled = false; return; }
        _owner = this;
        _world = Rect.MinMaxRect(minX, minZ, maxX, maxZ);
        _cyclePosition = 0;
        _activeRegion = (int)CycleTypeAt(_cyclePosition);
        _regionMap = CreateRegionMap();
        float pixelsPerMeter = Mathf.Max(32, _heightMapResolution) / maxTile;
        foreach (Tile tile in _tiles)
        {
            if (!InitializeTile(tile, pixelsPerMeter))
            { Debug.LogError("InteractiveSnow: failed to create a height map. See graphics settings.", this); Cleanup(); enabled = false; return; }
        }
        _ready = true;
        SelectSurfaceMedia();
        if (_singleSnowMode) Debug.Log("Snow type: " + Region(_activeRegion).regionName, this);
        if (_useLegacyFootTrails && (_trailsPositions == null || _trailsPositions.Length == 0))
            Debug.LogWarning("InteractiveSnow: assign left/right foot transforms to enable footprints.", this);
    }

    // Sort only spatial order, never the material/texture channel assignments.
    // R/G/B/A remain Fresh/Compacted/Ice/Wet for the shader and audio API.
    private Texture2D CreateRegionMap()
    {
        if (_singleSnowMode)
        {
            // One shared texel drives every terrain. No mesh or material
            // recreation is necessary when the selected type changes.
            var singleMap = new Texture2D(1, 1, TextureFormat.RGBA32, false, true)
            {
                name = "Uniform Snow Region Map",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point
            };
            SetUniformRegion(singleMap);
            return singleMap;
        }
        SnowRegion[] regions = { _freshSnow, _compactedSnow, _iceBreak, _wetSnow };
        int[] order = { 0, 1, 2, 3 };
        Array.Sort(order, (a, b) =>
        {
            int cmp = Mathf.Max(0f, regions[a].snowThickness)
                .CompareTo(Mathf.Max(0f, regions[b].snowThickness));
            return cmp != 0 ? cmp : a.CompareTo(b);
        });
        if (_reverseOrder) Array.Reverse(order);
        Debug.Log("Snow order (world X, left to right): " +
            string.Join(" -> ", Array.ConvertAll(order, i => regions[i].regionName)), this);

        int w = Mathf.Clamp(_regionResolution, 128, Mathf.Min(4096, SystemInfo.maxTextureSize));
        int h = Mathf.Clamp(Mathf.RoundToInt(w * _world.height / _world.width), 128, Mathf.Min(4096, SystemInfo.maxTextureSize));
        var map = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
        {
            name = "Organic Ordered Global Snow Region Map",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[w * h];
        float bandWidth = _world.width / 4f;
        // Keep transitions disjoint and retain a pure core for every region.
        float blend = Mathf.Clamp(_transitionWidthMeters, 0f, bandWidth * .95f);
        float amplitude = Mathf.Min(_boundaryVariationMeters, Mathf.Max(0f, (bandWidth - blend) * .45f));
        float noiseScale = Mathf.Max(.1f, _boundaryNoiseScaleMeters);
        var rng = new System.Random(_boundarySeed);
        float[] offsets = new float[3];
        for (int i = 0; i < 3; i++) offsets[i] = 10f + (float)rng.NextDouble() * 900f;
        for (int z = 0; z < h; z++)
        {
            float worldZ = _world.yMin + (z + .5f) / h * _world.height;
            float q = worldZ / noiseScale;
            float[] boundaries = new float[3];
            for (int i = 0; i < 3; i++)
            {
                float n = .72f * Mathf.PerlinNoise(offsets[i], q + offsets[i] * .17f)
                        + .28f * Mathf.PerlinNoise(offsets[i] + 7.1f, q * 2.3f + 13.7f);
                boundaries[i] = bandWidth * (i + 1) + amplitude * Mathf.Clamp(2f * n - 1f, -1f, 1f);
            }
            for (int x = 0; x < w; x++)
            {
                float position = (x + .5f) / w * _world.width;
                float t1 = BoundaryBlend(position, boundaries[0], blend);
                float t2 = BoundaryBlend(position, boundaries[1], blend);
                float t3 = BoundaryBlend(position, boundaries[2], blend);
                Color weights = new Color(0, 0, 0, 0);
                weights[order[0]] = 1f - t1;
                weights[order[1]] = t1 - t2;
                weights[order[2]] = t2 - t3;
                weights[order[3]] = t3;
                pixels[z * w + x] = (Color32)weights;
            }
        }
        map.SetPixels32(pixels);
        map.Apply(false, false);
        return map;
    }

    private int CycleCount => _cycleOrder != null && _cycleOrder.Length > 0 ? _cycleOrder.Length : 4;

    private SnowType CycleTypeAt(int position)
    {
        if (_cycleOrder != null && _cycleOrder.Length > 0)
            return (SnowType)Mathf.Clamp((int)_cycleOrder[position % _cycleOrder.Length], 0, 3);
        // Fallback: thick to thin, preserving the original region IDs.
        switch (position % 4)
        {
            case 1: return SnowType.CompactedSnow;
            case 2: return SnowType.WetSnow;
            case 3: return SnowType.IceBreak;
            default: return SnowType.FreshSnow;
        }
    }

    private SnowRegion Region(int region)
    {
        switch (region)
        {
            case 1: return _compactedSnow;
            case 2: return _iceBreak;
            case 3: return _wetSnow;
            default: return _freshSnow;
        }
    }

    private void SetUniformRegion(Texture2D map)
    {
        Color weight = new Color(0, 0, 0, 0);
        weight[_activeRegion] = 1f;
        map.SetPixel(0, 0, weight);
        map.Apply(false, false);
    }

    // Public UnityEvent / VR button entry point. Only changes runtime data.
    public void CycleNextSnow()
    {
        if (!IsReady || !_singleSnowMode) return;
        _cyclePosition = (_cyclePosition + 1) % CycleCount;
        int next = (int)CycleTypeAt(_cyclePosition);
        if (next == _activeRegion) return;
        _activeRegion = next;
        SetUniformRegion(_regionMap);
        _pendingStamps.Clear();
        if (_clearFootprintsOnSwitch)
        {
            // CRT initialization is deferred; do not submit new stamps until
            // the new white height maps have been initialized.
            _footprintsResumeFrame = Time.frameCount + 2;
            foreach (Tile t in _tiles)
            {
                t.update.SetFloat(DrawEnabled, 0);
                t.height.Initialize();
            }
        }
        SelectSurfaceMedia();
        Debug.Log("Snow type: " + Region(_activeRegion).regionName, this);
    }

    private void SelectSurfaceMedia()
    {
        GetComponent<SnowFootstepAudio>()?.SelectSurface(_activeRegion);
        if (_videoTelevision == null) return;

        _videoTelevision.Stop();
        _videoTelevision.clip = Region(_activeRegion).televisionClip;
        _videoTelevision.isLooping = true;
        if (_videoTelevision.clip != null) _videoTelevision.Play();
    }

    private static float BoundaryBlend(float x, float boundary, float width)
    {
        if (width <= 0f) return x >= boundary ? 1f : 0f;
        float t = Mathf.Clamp01((x - boundary + width * .5f) / width);
        return t * t * (3f - 2f * t);
    }

    private bool InitializeTile(Tile t, float pixelsPerMeter)
    {
        t.snow = new Material(_snowMaterial) { name = _snowMaterial.name + " (Global Snow Tile)" };
        ApplyRegionProperties(t.snow);
        t.snow.SetVector("_RegionUVTransform", new Vector4(t.rect.width / _world.width, t.rect.height / _world.height, (t.rect.xMin - _world.xMin) / _world.width, (t.rect.yMin - _world.yMin) / _world.height));
        // Same surface texture scale and origin for every tile, independent of its size.
        float surfaceTile = Mathf.Max(.01f, _surfaceTileMeters);
        t.snow.SetFloat("_SurfaceTileMeters", surfaceTile);
        t.snow.SetVector("_SurfaceUVTransform", new Vector4(t.rect.width / surfaceTile, t.rect.height / surfaceTile, (t.rect.xMin - _world.xMin) / surfaceTile, (t.rect.yMin - _world.yMin) / surfaceTile));
        t.update = new Material(_snowHeightMapUpdate);
        t.update.SetTexture("_DrawBrush", _stepPrint);
        t.update.SetFloat(DrawEnabled, 0);
        t.update.SetVector("_TerrainSize", new Vector4(t.rect.width, t.rect.height, 0, 0));
        t.update.SetFloat("_Offset", _brushSizeMeters);
        t.update.SetFloat("_BrushEdgeSoftness", _brushEdgeSoftness);
        int max = SystemInfo.maxTextureSize;
        int w = Mathf.Clamp(Mathf.RoundToInt(t.rect.width * pixelsPerMeter), 32, max);
        int h = Mathf.Clamp(Mathf.RoundToInt(t.rect.height * pixelsPerMeter), 32, max);
        t.height = new CustomRenderTexture(w, h, RenderTextureFormat.R8, RenderTextureReadWrite.Linear)
        {
            name = "Snow Footprints " + t.terrain.name,
            material = t.update,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            useMipMap = false,
            doubleBuffered = true,
            initializationMode = CustomRenderTextureUpdateMode.OnDemand,
            initializationSource = CustomRenderTextureInitializationSource.TextureAndColor,
            initializationColor = Color.white,
            initializationTexture = Texture2D.whiteTexture,
            updateMode = CustomRenderTextureUpdateMode.OnDemand
        };
        if (!t.height.Create()) return false;
        t.height.Initialize();
        t.snow.SetTexture("_HeightMap", t.height);
        t.snow.SetTextureScale("_HeightMap", Vector2.one); t.snow.SetTextureOffset("_HeightMap", Vector2.zero);
        CreateSnowMesh(t);
        // Keep the source Terrain and TerrainCollider enabled. Hide only its visual heightmap.
        t.terrain.drawHeightmap = false;
        return true;
    }

    private void CreateSnowMesh(Tile tile)
    {
        TerrainData data = tile.terrain.terrainData;
        Vector3 size = data.size;
        int cap = Mathf.Clamp(_maxMeshSegmentsPerAxis, 32, 512);
        float spacing = Mathf.Clamp(_meshSpacingMeters, .03f, .30f);
        int nx = Mathf.Clamp(Mathf.CeilToInt(size.x / spacing), 1, cap);
        int nz = Mathf.Clamp(Mathf.CeilToInt(size.z / spacing), 1, cap);
        int row = nx + 1, count = row * (nz + 1);
        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        var tangents = new Vector4[count];
        var uv = new Vector2[count];
        var triangles = new int[nx * nz * 6];
        for (int z = 0; z <= nz; z++)
            for (int x = 0; x <= nx; x++)
            {
                int i = z * row + x;
                float u = x / (float)nx, v = z / (float)nz;
                vertices[i] = new Vector3(u * size.x, data.GetInterpolatedHeight(u, v), v * size.z);
                Vector3 n = data.GetInterpolatedNormal(u, v).normalized;
                Vector3 tangent = Vector3.ProjectOnPlane(Vector3.right, n).normalized;
                if (tangent.sqrMagnitude < .01f) tangent = Vector3.Cross(n, Vector3.forward).normalized;
                normals[i] = n;
                tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, -1f);
                uv[i] = new Vector2(u, v);
            }
        int j = 0;
        for (int z = 0; z < nz; z++)
            for (int x = 0; x < nx; x++)
            {
                int a = z * row + x, b = a + 1, c = a + row, d = c + 1;
                triangles[j++] = a; triangles[j++] = c; triangles[j++] = b;
                triangles[j++] = b; triangles[j++] = c; triangles[j++] = d;
            }
        tile.snowMesh = new Mesh
        {
            name = "URP Snow Mesh " + tile.terrain.name,
            indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
        };
        tile.snowMesh.vertices = vertices; tile.snowMesh.normals = normals;
        tile.snowMesh.tangents = tangents; tile.snowMesh.uv = uv;
        tile.snowMesh.triangles = triangles;
        tile.snowMesh.RecalculateBounds();
        // Shader displacement is invisible to CPU culling. Expand bounds above original terrain.
        Vector4 thickness = tile.snow.GetVector("_SnowThickness");
        Vector4 relief = tile.snow.GetVector("_MicroRelief");
        float extra = Mathf.Max(thickness.x, thickness.y, thickness.z, thickness.w)
            + Mathf.Max(0, relief.x, relief.y, relief.z, relief.w) + .1f;
        Bounds bounds = tile.snowMesh.bounds;
        bounds.Expand(new Vector3(0, 2 * extra, 0)); tile.snowMesh.bounds = bounds;
        tile.snowMesh.UploadMeshData(true);
        tile.snowObject = new GameObject("Runtime URP Snow Surface");
        tile.snowObject.layer = tile.terrain.gameObject.layer;
        tile.snowObject.transform.SetParent(tile.terrain.transform, false);
        tile.snowObject.AddComponent<MeshFilter>().sharedMesh = tile.snowMesh;
        MeshRenderer renderer = tile.snowObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = tile.snow;
        renderer.shadowCastingMode = _castSnowShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = true;
    }

    private void ApplyRegionProperties(Material material)
    {
        SnowRegion[] regions = { _freshSnow, _compactedSnow, _iceBreak, _wetSnow };
        Texture albedo = material.GetTexture("_MainTex"), normal = material.GetTexture("_NormalMap");
        Vector4 thickness = Vector4.zero, depth = Vector4.zero, smooth = Vector4.zero;
        for (int i = 0; i < regions.Length; i++)
        {
            SnowRegion r = regions[i];
            material.SetTexture("_SnowTex" + i, r.snowTexture != null ? r.snowTexture : (albedo != null ? albedo : Texture2D.whiteTexture));
            if (r.normalMap != null) material.SetTexture("_SnowNormal" + i, r.normalMap);
            else if (normal != null) material.SetTexture("_SnowNormal" + i, normal);
            material.SetColor("_RegionTint" + i, r.tint);
            thickness[i] = Mathf.Max(0, r.snowThickness);
            depth[i] = Mathf.Clamp(r.footprintDepth, 0, thickness[i]);
            smooth[i] = Mathf.Clamp01(r.smoothness);
        }
        material.SetTexture("_RegionMap", _regionMap);
        material.SetVector("_SnowThickness", thickness);
        material.SetVector("_FootprintDepth", depth);
        material.SetVector("_RegionSmoothness", smooth);
    }

    // Public VR API: find ground under a proposed step, then enqueue one stamp.
    // The nearest non-trigger hit must be a managed TerrainCollider.
    public bool TryQueueFootprint(Vector3 rayOrigin, Vector3 worldForward,
        float maxRayDistance, out Vector3 groundPoint, out int regionIndex)
    {
        groundPoint = default; regionIndex = -1;
        if (!IsReady || Time.frameCount < _footprintsResumeFrame || _useLegacyFootTrails || _pendingStamps.Count >= MaxPendingStamps || maxRayDistance <= 0f)
            return false;
        worldForward.y = 0f;
        if (worldForward.sqrMagnitude < .000001f) return false;
        if (!Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, maxRayDistance,
                _groundLayers, QueryTriggerInteraction.Ignore) || !_byCollider.ContainsKey(hit.collider))
            return false;
        groundPoint = hit.point;
        regionIndex = GetRegionIndex(groundPoint);
        if (regionIndex < 0) return false;
        float yaw = Mathf.Atan2(worldForward.x, worldForward.z) * Mathf.Rad2Deg;
        _pendingStamps.Enqueue(new FootprintStamp(groundPoint, yaw));
        return true;
    }

    private void LateUpdate()
    {
        if (!IsReady || Time.frameCount < _footprintsResumeFrame) return;
        if (_useLegacyFootTrails)
        {
            _pendingStamps.Clear();
            if (_trailsPositions == null || _trailsPositions.Length == 0) return;
            _index %= _trailsPositions.Length;
            Transform trail = _trailsPositions[_index];
            _index = (_index + 1) % _trailsPositions.Length;
            if (trail == null) return;
            if (Physics.Raycast(trail.position, Vector3.down, out RaycastHit hit, _drawDistance,
                    _groundLayers, QueryTriggerInteraction.Ignore) && _byCollider.ContainsKey(hit.collider))
                StampAt(hit.point, trail.eulerAngles.y);
            return;
        }
        // CRT updates are deferred to the next frame. Never overwrite a tile's
        // material parameters with a second stamp during the same frame.
        if (_pendingStamps.Count > 0)
        {
            FootprintStamp stamp = _pendingStamps.Dequeue();
            StampAt(stamp.point, stamp.yaw);
        }
    }

    private void StampAt(Vector3 point, float yawDegrees)
    {
        Vector2 p = new Vector2(point.x, point.z);
        float radius = Mathf.Max(.01f, _brushSizeMeters) * .707107f;
        foreach (Tile t in _tiles)
        {
            if (p.x < t.rect.xMin - radius || p.x > t.rect.xMax + radius || p.y < t.rect.yMin - radius || p.y > t.rect.yMax + radius) continue;
            Vector2 uv = new Vector2((p.x - t.rect.xMin) / t.rect.width, (p.y - t.rect.yMin) / t.rect.height);
            t.update.SetVector(DrawPosition, new Vector4(uv.x, uv.y, 0, 0));
            t.update.SetFloat(DrawAngle, yawDegrees * Mathf.Deg2Rad);
            t.update.SetFloat("_Offset", Mathf.Max(.01f, _brushSizeMeters));
            t.update.SetFloat("_BrushEdgeSoftness", _brushEdgeSoftness);
            t.update.SetFloat(DrawEnabled, 1);
            t.height.Update();
        }
    }

    public int GetRegionIndex(Vector3 worldPosition)
    {
        if (!_ready) return -1;
        bool inside = false;
        foreach (Tile t in _tiles)
            if (worldPosition.x >= t.rect.xMin && worldPosition.x <= t.rect.xMax && worldPosition.z >= t.rect.yMin && worldPosition.z <= t.rect.yMax) { inside = true; break; }
        if (!inside) return -1;
        if (_singleSnowMode) return _activeRegion;
        Color w = _regionMap.GetPixelBilinear((worldPosition.x - _world.xMin) / _world.width, (worldPosition.z - _world.yMin) / _world.height);
        int index = 0;
        float largest = w.r;
        for (int i = 1; i < 4; i++)
            if (w[i] > largest) { largest = w[i]; index = i; }
        return index;
    }

    private void Cleanup()
    {
        _ready = false;
        _pendingStamps.Clear();
        foreach (Tile t in _tiles)
        {
            if (t.terrain != null && t.snowObject != null) t.terrain.drawHeightmap = t.originalDrawHeightmap;
            if (t.snowObject != null) Destroy(t.snowObject);
            if (t.snowMesh != null) Destroy(t.snowMesh);
            if (t.height != null) { t.height.Release(); Destroy(t.height); }
            if (t.update != null) Destroy(t.update);
            if (t.snow != null) Destroy(t.snow);
        }
        _tiles.Clear(); _byCollider.Clear();
        if (_regionMap != null) { Destroy(_regionMap); _regionMap = null; }
        if (_owner == this) _owner = null;
    }
    private void OnDestroy() { Cleanup(); }
}
