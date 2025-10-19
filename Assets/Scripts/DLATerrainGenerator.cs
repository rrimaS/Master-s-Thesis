using UnityEngine;
using System.Collections.Generic;
using System.Collections;
#if UNITY_EDITOR
using UnityEditor;
#endif

[System.Serializable]
public class DLATerrainSettings
{
    [Header("DLA Parameters")]
    public int mapSize = 512;
    public int maxParticles = 5000;
    public int maxWalkSteps = 10000;
    public float stickiness = 1.0f;
    public int seedCount = 5;

    [Header("Seed Placement")]
    public bool centerStart = true;
    public int clusterRadius = 2;

    [Header("Particle Spawn")]
    [Tooltip("Jeśli włączone, cząsteczki startują z okręgu wokół środka (symetrycznie).")]
    public bool spawnOnCircle = true;
    [Range(0.2f, 0.49f)]
    public float spawnCircleRadiusFactor = 0.45f;

    [Header("Terrain Processing")]
    public int smoothingPasses = 2;
    public float[] smoothingRadii = { 4f, 16f };
    public float[] smoothingWeights = { 0.8f, 0.4f };
    public float maxBlurDistance = 80f;
    public float falloffPower = 3.0f;
    public float heightMultiplier = 0.6f;
    public float minimumHeight = 0.05f;

    [Header("Advanced Height Control")]
    public bool useCustomCurve = false;
    public AnimationCurve heightFalloffCurve;

    [Header("Edge Falloff")]
    public bool enableEdgeFalloff = true;
    [Range(0.8f, 2.0f)]
    public float edgeFalloffExponent = 1.2f;

    [Header("Unity Terrain")]
    public float terrainHeight = 100f;
    public float terrainWidth = 500f;
    public float terrainLength = 500f;
    public Material terrainMaterial;

    [Header("Height-based Coloring (4 bands)")]
    public bool enableHeightColoring = true;

    [Tooltip("Progi dla 4 pasm (rosnąco, w zakresie 0..1). Np. [0.20, 0.45, 0.75, 1.00]")]
    public Vector4 bandThresholds = new Vector4(0.20f, 0.45f, 0.75f, 1.00f);

    [Tooltip("Kolory odpowiadające pasmom: 1=sand/shore, 2=grass, 3=rock, 4=snow (dowolne).")]
    public Color band1Color = new Color(0.86f, 0.80f, 0.62f); // piasek
    public Color band2Color = new Color(0.45f, 0.65f, 0.40f); // trawa
    public Color band3Color = new Color(0.45f, 0.45f, 0.45f); // skała
    public Color band4Color = new Color(0.95f, 0.95f, 0.98f); // śnieg

    [Tooltip("Rozdzielczość splatmapy; zwykle 256–1024. Dla 1:1 z heightmapą ustaw = mapSize.")]
    public int alphamapResolution = 512;

    [Header("Export Settings")]
    public bool autoExportHeightmap = true;
    public string heightmapFileName = "DLA_Heightmap";
    public enum HeightmapFormat { PNG, RAW }
    public HeightmapFormat exportFormat = HeightmapFormat.PNG;
}

public class DLATerrainGenerator : MonoBehaviour
{
    [SerializeField] private DLATerrainSettings settings = new DLATerrainSettings();
    [SerializeField] private bool generateOnStart = false;
    [SerializeField] private bool showDebugTexture = true;

    private Terrain terrain;
    private TerrainData terrainData;
    private float[,] heightMap;
    private bool[,] occupied;
    private List<Vector2Int> seeds;
    private List<Vector2Int> occupiedPositions;
    private Texture2D debugTexture;
    private bool isGenerating = false;

    private float maxDistanceFromSeed = 0f;
    private Vector2Int primarySeed;

    private float generationProgress = 0f;
    private string currentPhase = "";
    private System.DateTime startTime;
    private int currentParticles = 0;
    private int currentSmoothingPass = 0;

    private static readonly Vector2Int[] moveOffsets = {
        new Vector2Int(1, 0), new Vector2Int(-1, 0),
        new Vector2Int(0, 1), new Vector2Int(0, -1),
        new Vector2Int(1, 1), new Vector2Int(-1, -1),
        new Vector2Int(1, -1), new Vector2Int(-1, 1)
    };

    void Start()
    {
        if (generateOnStart) GenerateTerrain();
    }

    public void GenerateTerrain()
    {
        if (!isGenerating) StartCoroutine(GenerateTerrainCoroutine());
        else Debug.LogWarning("Terrain generation is already in progress!");
    }

    private IEnumerator GenerateTerrainCoroutine()
    {
        isGenerating = true;
        startTime = System.DateTime.Now;
        generationProgress = 0f;

        currentPhase = "Generating DLA Pattern";
        yield return StartCoroutine(GenerateDLAPattern());

        currentPhase = "Processing Heightmap";
        yield return StartCoroutine(ProcessHeightMap());

        currentPhase = "Creating Unity Terrain";
        generationProgress = 0.9f;
        CreateUnityTerrain();

        // NEW: Kolorowanie po utworzeniu heightów
        if (settings.enableHeightColoring)
            ApplyHeightBasedSplatmap();

        if (showDebugTexture || settings.autoExportHeightmap) CreateDebugTexture();
        if (settings.autoExportHeightmap) ExportHeightmap();

        generationProgress = 1f;
        currentPhase = "Complete";
        isGenerating = false;
    }

    private IEnumerator GenerateDLAPattern()
    {
        heightMap = new float[settings.mapSize, settings.mapSize];
        occupied = new bool[settings.mapSize, settings.mapSize];
        seeds = new List<Vector2Int>();
        occupiedPositions = new List<Vector2Int>();

        maxDistanceFromSeed = Vector2.Distance(Vector2.zero, new Vector2(settings.mapSize, settings.mapSize));

        if (settings.centerStart)
        {
            Vector2Int center = new Vector2Int(settings.mapSize / 2, settings.mapSize / 2);
            primarySeed = center;

            if (settings.seedCount == 1)
            {
                seeds.Add(center);
                occupied[center.x, center.y] = true;
                heightMap[center.x, center.y] = 1.0f;
                occupiedPositions.Add(center);
            }
            else
            {
                seeds.Add(center);
                occupied[center.x, center.y] = true;
                heightMap[center.x, center.y] = 1.0f;
                occupiedPositions.Add(center);

                int maxClusterRadius = settings.clusterRadius > 0 ? settings.clusterRadius : Mathf.Max(2, settings.mapSize / 64);
                for (int i = 1; i < settings.seedCount; i++)
                {
                    Vector2Int seed;
                    int attempts = 0;
                    do
                    {
                        int ox = Random.Range(-maxClusterRadius, maxClusterRadius + 1);
                        int oy = Random.Range(-maxClusterRadius, maxClusterRadius + 1);
                        seed = new Vector2Int(center.x + ox, center.y + oy);
                        attempts++;
                        if (attempts > 50) { seed = center; break; }
                    } while (!IsValidPosition(seed) || occupied[seed.x, seed.y]);

                    seeds.Add(seed);
                    occupied[seed.x, seed.y] = true;
                    heightMap[seed.x, seed.y] = 1.0f;
                    occupiedPositions.Add(seed);
                }
            }
        }
        else
        {
            for (int i = 0; i < settings.seedCount; i++)
            {
                Vector2Int seed = new Vector2Int(
                    Random.Range(settings.mapSize / 4, 3 * settings.mapSize / 4),
                    Random.Range(settings.mapSize / 4, 3 * settings.mapSize / 4)
                );
                seeds.Add(seed);
                occupied[seed.x, seed.y] = true;
                heightMap[seed.x, seed.y] = 1.0f;
                if (i == 0) primarySeed = seed;
                occupiedPositions.Add(seed);
            }
        }

        int particlesGenerated = 0, frameCounter = 0;
        currentParticles = 0;

        while (particlesGenerated < settings.maxParticles)
        {
            if (RunRandomWalk())
            {
                particlesGenerated++;
                currentParticles = particlesGenerated;
                generationProgress = (float)particlesGenerated / settings.maxParticles * 0.7f;
            }

            frameCounter++;
            if (frameCounter % 200 == 0) yield return null;
        }
    }

    private bool RunRandomWalk()
    {
        Vector2Int particle = settings.spawnOnCircle ? GetRandomCircularPosition() : GetRandomEdgePosition();

        for (int step = 0; step < settings.maxWalkSteps; step++)
        {
            if (IsAdjacentToOccupied(particle) && Random.value <= settings.stickiness)
            {
                if (IsValidPosition(particle))
                {
                    occupied[particle.x, particle.y] = true;
                    heightMap[particle.x, particle.y] = 1.0f;
                    occupiedPositions.Add(particle);

                    Vector2Int nearest = FindNearestOccupied(particle);
                    if (nearest != Vector2Int.zero) DrawSimpleLine(particle, nearest);
                    return true;
                }
            }

            particle = particle + moveOffsets[Random.Range(0, moveOffsets.Length)];
            if (!IsValidPosition(particle) || IsOutOfWalkRadius(particle)) break;
        }
        return false;
    }

    private Vector2Int GetRandomCircularPosition()
    {
        Vector2 c = new Vector2(settings.mapSize / 2f, settings.mapSize / 2f);
        float r = Mathf.Clamp(settings.spawnCircleRadiusFactor, 0.2f, 0.49f) * settings.mapSize;
        float a = Random.Range(0f, Mathf.PI * 2f);
        int x = Mathf.RoundToInt(c.x + Mathf.Cos(a) * r);
        int y = Mathf.RoundToInt(c.y + Mathf.Sin(a) * r);
        return new Vector2Int(Mathf.Clamp(x, 0, settings.mapSize - 1), Mathf.Clamp(y, 0, settings.mapSize - 1));
    }

    private Vector2Int GetRandomEdgePosition()
    {
        int side = Random.Range(0, 4);
        switch (side)
        {
            case 0: return new Vector2Int(Random.Range(0, settings.mapSize), 0);
            case 1: return new Vector2Int(Random.Range(0, settings.mapSize), settings.mapSize - 1);
            case 2: return new Vector2Int(0, Random.Range(0, settings.mapSize));
            default: return new Vector2Int(settings.mapSize - 1, Random.Range(0, settings.mapSize));
        }
    }

    private bool IsAdjacentToOccupied(Vector2Int pos)
    {
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                int x = pos.x + dx, y = pos.y + dy;
                if (IsValidPosition(new Vector2Int(x, y)) && occupied[x, y]) return true;
            }
        return false;
    }

    private bool IsValidPosition(Vector2Int pos) =>
        pos.x >= 0 && pos.x < settings.mapSize && pos.y >= 0 && pos.y < settings.mapSize;

    private bool IsOutOfWalkRadius(Vector2Int pos)
    {
        Vector2 center = new Vector2(settings.mapSize / 2f, settings.mapSize / 2f);
        float distanceFromCenter = Vector2.Distance(pos, center);
        return distanceFromCenter > settings.mapSize * 0.6f;
    }

    private Vector2Int FindNearestOccupied(Vector2Int pos)
    {
        float minD = float.MaxValue; Vector2Int nearest = Vector2Int.zero;
        foreach (var p in occupiedPositions)
        {
            float d = (pos - p).sqrMagnitude;
            if (d < minD && d > 0) { minD = d; nearest = p; }
        }
        return nearest;
    }

    private void DrawSimpleLine(Vector2Int start, Vector2Int end)
    {
        Vector2 s = start, t = end;
        float d = Vector2.Distance(start, end);
        if (d <= 1) return;
        for (float k = 0; k <= 1; k += 1f / d)
        {
            Vector2 p = Vector2.Lerp(s, t, k) + new Vector2(Random.Range(-0.2f, 0.2f), Random.Range(-0.2f, 0.2f));
            Vector2Int ip = new Vector2Int(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y));
            if (IsValidPosition(ip)) heightMap[ip.x, ip.y] = 1.0f;
        }
    }

    private IEnumerator ProcessHeightMap()
    {
        currentPhase = "Creating Distance Field";
        yield return StartCoroutine(CreateDistanceFieldHeightmap());

        if (settings.smoothingPasses > 0)
        {
            currentPhase = "Final Smoothing";
            yield return StartCoroutine(ApplyFinalSmoothing());
        }

        NormalizeHeightMap();
    }

    private IEnumerator CreateDistanceFieldHeightmap()
    {
        List<Vector2Int> pts = new List<Vector2Int>();
        for (int x = 0; x < settings.mapSize; x++)
            for (int y = 0; y < settings.mapSize; y++)
                if (heightMap[x, y] > 0.05f) pts.Add(new Vector2Int(x, y));

        float[,] newMap = new float[settings.mapSize, settings.mapSize];
        int processed = 0, total = settings.mapSize * settings.mapSize;

        for (int x = 0; x < settings.mapSize; x++)
        {
            for (int y = 0; y < settings.mapSize; y++)
            {
                float minD = float.MaxValue;
                foreach (var p in pts)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(p.x, p.y));
                    if (d < minD) minD = d;
                }
                newMap[x, y] = CalculateSmoothHeight(minD);

                processed++;
                if (processed % 1000 == 0)
                {
                    generationProgress = 0.7f + (float)processed / total * 0.15f;
                    yield return null;
                }
            }
        }
        heightMap = newMap;
    }

    private float CalculateSmoothHeight(float distance)
    {
        if (distance <= 0) return 1.0f;
        float n = Mathf.Clamp01(distance / settings.maxBlurDistance);

        float h;
        if (settings.useCustomCurve && settings.heightFalloffCurve != null && settings.heightFalloffCurve.keys.Length > 0)
        {
            h = settings.heightFalloffCurve.Evaluate(n);
        }
        else
        {
            float powerFalloff = Mathf.Pow(1f - n, settings.falloffPower);
            float expFalloff = Mathf.Exp(-n * 5f);
            h = expFalloff * powerFalloff;
            h *= settings.heightMultiplier;
            h = Mathf.Max(h, settings.minimumHeight * (1f - n));
        }
        return Mathf.Clamp01(h);
    }

    private IEnumerator ApplyFinalSmoothing()
    {
        float[,] finalMap = new float[settings.mapSize, settings.mapSize];

        for (int pass = 0; pass < settings.smoothingPasses; pass++)
        {
            currentSmoothingPass = pass + 1;
            generationProgress = 0.85f + (float)pass / settings.smoothingPasses * 0.05f;

            float r = settings.smoothingRadii[Mathf.Min(pass, settings.smoothingRadii.Length - 1)];
            float[,] smoothed = ApplyGaussianSmoothing(heightMap, r);
            float w = settings.smoothingWeights[Mathf.Min(pass, settings.smoothingWeights.Length - 1)];

            for (int x = 0; x < settings.mapSize; x++)
                for (int y = 0; y < settings.mapSize; y++)
                    finalMap[x, y] += smoothed[x, y] * w;

            yield return null;
        }
        heightMap = finalMap;
    }

    private void NormalizeHeightMap()
    {
        float maxH = 0f;
        for (int x = 0; x < settings.mapSize; x++)
            for (int y = 0; y < settings.mapSize; y++)
                if (heightMap[x, y] > maxH) maxH = heightMap[x, y];

        for (int x = 0; x < settings.mapSize; x++)
        {
            for (int y = 0; y < settings.mapSize; y++)
            {
                if (maxH > 0)
                {
                    float nh = heightMap[x, y] / maxH;
                    float contrast = Mathf.Pow(nh, 1.5f);

                    Vector2 c = new Vector2(settings.mapSize / 2f, settings.mapSize / 2f);
                    Vector2 p = new Vector2(x, y);
                    float d = Vector2.Distance(p, c);
                    float dmax = Vector2.Distance(Vector2.zero, c);
                    float centerFade = 1f - Mathf.Pow(d / dmax, 2f);

                    heightMap[x, y] = contrast * Mathf.Lerp(0.1f, 1f, centerFade);
                }
            }
        }

        // Miękki spadek ku brzegom
        if (settings.enableEdgeFalloff)
        {
            for (int x = 0; x < settings.mapSize; x++)
            {
                for (int y = 0; y < settings.mapSize; y++)
                {
                    float ex = Mathf.Min(x, settings.mapSize - 1 - x) / (float)settings.mapSize;
                    float ey = Mathf.Min(y, settings.mapSize - 1 - y) / (float)settings.mapSize;
                    float edge = Mathf.Min(ex, ey);
                    float fade = Mathf.SmoothStep(0f, 1f, Mathf.Pow(edge * 2f, settings.edgeFalloffExponent));
                    heightMap[x, y] *= Mathf.Clamp01(fade);
                }
            }
        }
    }

    private float[,] ApplyGaussianSmoothing(float[,] input, float radius)
    {
        int size = settings.mapSize;
        float[,] temp = new float[size, size];
        float[,] output = new float[size, size];
        int kr = Mathf.CeilToInt(radius * 3);

        float[] kernel = new float[kr * 2 + 1];
        float sigma2 = radius * radius;
        float sum = 0f;

        for (int i = -kr; i <= kr; i++)
        {
            float w = Mathf.Exp(-(i * i) / (2f * sigma2));
            kernel[i + kr] = w; sum += w;
        }
        for (int i = 0; i < kernel.Length; i++) kernel[i] /= sum;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float v = 0f;
                for (int k = -kr; k <= kr; k++)
                    v += input[Mathf.Clamp(x + k, 0, size - 1), y] * kernel[k + kr];
                temp[x, y] = v;
            }
        }

        for (int x = 0; x < size; x++)
        {
            for (int y = 0; y < size; y++)
            {
                float v = 0f;
                for (int k = -kr; k <= kr; k++)
                    v += temp[x, Mathf.Clamp(y + k, 0, size - 1)] * kernel[k + kr];
                output[x, y] = v;
            }
        }
        return output;
    }

    private void CreateUnityTerrain()
    {
        terrain = GetComponent<Terrain>();
        if (terrain == null) terrain = gameObject.AddComponent<Terrain>();

        terrainData = new TerrainData();
        terrainData.heightmapResolution = settings.mapSize + 1;
        terrainData.alphamapResolution = Mathf.Max(16, settings.alphamapResolution);
        terrainData.size = new Vector3(settings.terrainWidth, settings.terrainHeight, settings.terrainLength);

        float[,] unityHeights = new float[settings.mapSize + 1, settings.mapSize + 1];
        for (int x = 0; x < settings.mapSize + 1; x++)
            for (int y = 0; y < settings.mapSize + 1; y++)
            {
                int sx = Mathf.Clamp(x, 0, settings.mapSize - 1);
                int sy = Mathf.Clamp(y, 0, settings.mapSize - 1);
                unityHeights[y, x] = heightMap[sx, sy]; // Unity [y,x]
            }

        terrainData.SetHeights(0, 0, unityHeights);

        if (settings.terrainMaterial != null)
            terrain.materialTemplate = settings.terrainMaterial;

        terrain.terrainData = terrainData;

        TerrainCollider col = GetComponent<TerrainCollider>();
        if (col == null) col = gameObject.AddComponent<TerrainCollider>();
        col.terrainData = terrainData;
    }

    // ========= NEW: Height-based splatmap with 4 bands =========
    private void ApplyHeightBasedSplatmap()
    {
        // Create 4 TerrainLayers with solid-color textures (you can replace diffuseTexture later in Inspector)
        var layers = new TerrainLayer[4];
        Color[] colors = { settings.band1Color, settings.band2Color, settings.band3Color, settings.band4Color };

        for (int i = 0; i < 4; i++)
        {
            var layer = new TerrainLayer();
            layer.diffuseTexture = CreateSolidColorTexture(colors[i]);
            layer.tileSize = new Vector2(10, 10);
            layer.metallic = 0.1f;        // brak metaliczności
            layer.smoothness = 0f;   // prawie całkowicie matowe

#if UNITY_EDITOR
            layer.name = "Band" + (i + 1);
#endif
            layers[i] = layer;
        }

        terrainData.terrainLayers = layers;

        int aw = terrainData.alphamapWidth;
        int ah = terrainData.alphamapHeight;
        int nl = layers.Length;

        float[,,] splat = new float[ah, aw, nl];

        // thresholds (must be increasing)
        float t0 = Mathf.Clamp01(settings.bandThresholds.x);
        float t1 = Mathf.Clamp01(settings.bandThresholds.y);
        float t2 = Mathf.Clamp01(settings.bandThresholds.z);
        float t3 = Mathf.Clamp01(settings.bandThresholds.w);

        // Map heightMap (mapSize) to alphamap (aw x ah)
        for (int y = 0; y < ah; y++)
        {
            for (int x = 0; x < aw; x++)
            {
                // sample corresponding height
                int hx = Mathf.RoundToInt((x / (float)(aw - 1)) * (settings.mapSize - 1));
                int hy = Mathf.RoundToInt((y / (float)(ah - 1)) * (settings.mapSize - 1));
                float h = Mathf.Clamp01(heightMap[hx, hy]);

                // hard bands: pick exactly one layer
                int band = 0;
                if (h <= t0) band = 0;
                else if (h <= t1) band = 1;
                else if (h <= t2) band = 2;
                else /* h <= t3 */ band = 3;

                for (int l = 0; l < nl; l++) splat[y, x, l] = (l == band) ? 1f : 0f;
            }
        }

        terrainData.SetAlphamaps(0, 0, splat);
    }

    private Texture2D CreateSolidColorTexture(Color c)
    {
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.SetPixels(new[] { c, c, c, c });
        tex.Apply();
        return tex;
    }
    // ============================================================

    public void ExportHeightmap()
    {
        if (heightMap == null)
        {
            Debug.LogError("No heightmap to export! Generate terrain first.");
            return;
        }

        string timestamp = System.DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string fileName = settings.heightmapFileName + "_" + timestamp;

        switch (settings.exportFormat)
        {
            case DLATerrainSettings.HeightmapFormat.PNG: ExportHeightmapAsPNG(fileName); break;
            case DLATerrainSettings.HeightmapFormat.RAW: ExportHeightmapAsRAW(fileName); break;
        }
    }

    private void ExportHeightmapAsPNG(string fileName)
    {
        Texture2D exportTexture = new Texture2D(settings.mapSize, settings.mapSize, TextureFormat.RGB24, false);
        for (int x = 0; x < settings.mapSize; x++)
            for (int y = 0; y < settings.mapSize; y++)
            {
                float h = heightMap[x, y];
                exportTexture.SetPixel(x, y, new Color(h, h, h, 1f));
            }
        exportTexture.Apply();

        byte[] pngData = exportTexture.EncodeToPNG();
#if UNITY_EDITOR
        string path = Application.dataPath + "/" + fileName + ".png";
        System.IO.File.WriteAllBytes(path, pngData);
        AssetDatabase.Refresh();
        Debug.Log("Heightmap exported as PNG: " + path);
#else
        string path = Application.persistentDataPath + "/" + fileName + ".png";
        System.IO.File.WriteAllBytes(path, pngData);
        Debug.Log("Heightmap exported as PNG: " + path);
#endif
        DestroyImmediate(exportTexture);
    }

    private void ExportHeightmapAsRAW(string fileName)
    {
        byte[] rawData = new byte[settings.mapSize * settings.mapSize * 2];
        int index = 0;

        for (int y = settings.mapSize - 1; y >= 0; y--)
            for (int x = 0; x < settings.mapSize; x++)
            {
                ushort v = (ushort)(heightMap[x, y] * 65535f);
                rawData[index++] = (byte)(v & 0xFF);
                rawData[index++] = (byte)((v >> 8) & 0xFF);
            }

#if UNITY_EDITOR
        string path = Application.dataPath + "/" + fileName + ".raw";
        System.IO.File.WriteAllBytes(path, rawData);
        AssetDatabase.Refresh();
        Debug.Log("Heightmap exported as RAW: " + path);
        Debug.Log("RAW Format: " + settings.mapSize + "x" + settings.mapSize + ", 16-bit, Little-Endian");
#else
        string path = Application.persistentDataPath + "/" + fileName + ".raw";
        System.IO.File.WriteAllBytes(path, rawData);
        Debug.Log("Heightmap exported as RAW: " + path);
        Debug.Log("RAW Format: " + settings.mapSize + "x" + settings.mapSize + ", 16-bit, Little-Endian");
#endif
    }

    private void CreateDebugTexture()
    {
        if (debugTexture != null) DestroyImmediate(debugTexture);
        debugTexture = new Texture2D(settings.mapSize, settings.mapSize);
        for (int x = 0; x < settings.mapSize; x++)
            for (int y = 0; y < settings.mapSize; y++)
            {
                float h = heightMap[x, y];
                debugTexture.SetPixel(x, y, new Color(h, h, h, 1f));
            }
        debugTexture.Apply();
    }

    void OnGUI()
    {
        if (showDebugTexture && debugTexture != null)
        {
            GUI.DrawTexture(new Rect(10, 10, 200, 200), debugTexture);
            GUI.Label(new Rect(10, 220, 200, 20), "DLA Heightmap Preview");
        }

        if (isGenerating) DrawProgressBar();
    }

    private void DrawProgressBar()
    {
        GUI.Box(new Rect(10, 250, 300, 80), "");
        GUI.Label(new Rect(20, 260, 280, 20), "Generating DLA Terrain...", EditorStyles.boldLabel);
        GUI.Label(new Rect(20, 280, 280, 20), "Phase: " + currentPhase);
        GUI.Box(new Rect(20, 300, 260, 20), "");
        GUI.Box(new Rect(20, 300, 260 * generationProgress, 20), "", GUI.skin.button);
        GUI.Label(new Rect(280, 300, 40, 20), Mathf.RoundToInt(generationProgress * 100) + "%");

        if (currentPhase == "Generating DLA Pattern")
            GUI.Label(new Rect(20, 320, 280, 20), "Particles: " + currentParticles + " / " + settings.maxParticles);
        else if (currentPhase == "Processing Heightmap")
            GUI.Label(new Rect(20, 320, 280, 20), "Smoothing Pass: " + currentSmoothingPass + " / " + settings.smoothingPasses);

        if (startTime != default(System.DateTime))
        {
            System.TimeSpan elapsed = System.DateTime.Now - startTime;
            GUI.Label(new Rect(200, 260, 100, 20), "Elapsed: " + elapsed.Minutes + "m " + elapsed.Seconds + "s");
        }
    }

    // Public API for editor
    public bool IsGenerating() => isGenerating;
    public float[,] GetHeightMap() => heightMap;
    public int GetMapSize() => settings.mapSize;
    public bool HasTerrain() => terrain != null && terrainData != null;
    public float GetGenerationProgress() => generationProgress;
    public string GetCurrentPhase() => currentPhase;
    public string GetProgressDetails()
    {
        if (currentPhase == "Generating DLA Pattern")
            return "Particles: " + currentParticles + " / " + settings.maxParticles;
        if (currentPhase == "Processing Heightmap")
            return "Smoothing Pass: " + currentSmoothingPass + " / " + settings.smoothingPasses;
        return "";
    }
}

#if UNITY_EDITOR
[CustomEditor(typeof(DLATerrainGenerator))]
public class DLATerrainGeneratorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        DLATerrainGenerator g = (DLATerrainGenerator)target;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Terrain Generation", EditorStyles.boldLabel);
        GUI.enabled = !g.IsGenerating();
        if (GUILayout.Button("Generate DLA Terrain", GUILayout.Height(30))) g.GenerateTerrain();
        GUI.enabled = true;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Export", EditorStyles.boldLabel);
        if (GUILayout.Button("Export Heightmap")) g.ExportHeightmap();

        if (g.IsGenerating())
        {
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("Terrain generation in progress...", MessageType.Info);
            float p = g.GetGenerationProgress();
            EditorGUILayout.LabelField("Phase: " + g.GetCurrentPhase());
            EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), p, Mathf.RoundToInt(p * 100) + "%");
            string details = g.GetProgressDetails();
            if (!string.IsNullOrEmpty(details)) EditorGUILayout.LabelField(details);
            Repaint();
        }

        if (g.GetHeightMap() != null)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Current Terrain Info", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Map Size: " + g.GetMapSize() + "x" + g.GetMapSize());
            EditorGUILayout.LabelField("Has Terrain: " + g.HasTerrain());
        }
    }
}
#endif
