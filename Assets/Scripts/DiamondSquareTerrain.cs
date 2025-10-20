using UnityEngine;
using UnityEditor;
using UnityEngine.Profiling;

[System.Serializable]
public enum TerrainTypeD
{
    Custom,
    Flat,
    Mountains,
    Islands,
    Canyon
}

[System.Serializable]
public enum TerrainSize
{
    Size_129x129 = 7,
    Size_257x257 = 8,
    Size_513x513 = 9,
    Size_1025x1025 = 10,
    Size_2049x2049 = 11,
    Size_4097x4097 = 12
}

[System.Serializable]
public class DiamondSquareSettings
{
    [Header("Scene Type")]
    public TerrainTypeD terrainType = TerrainTypeD.Custom;

    [Header("Terrain Size")]
    public TerrainSize terrainSize = TerrainSize.Size_513x513;

    [Header("Advanced Size Control")]
    [Range(0, 12)]
    public int customPower = 0;

    [Header("Height Settings")]
    public float maxHeight = 50f;
    public float cornerHeight = 25f;

    [Header("Randomness")]
    public float initialRandomRange = 20f;
    [Range(0.1f, 1.0f)]
    public float roughness = 0.5f;

    [Header("Seeding")]
    public bool useRandomSeed = true;
    public int seed = 12345;

    [Header("Post-processing")]
    public bool smoothTerrain = false;
    [Range(1, 5)]
    public int smoothingPasses = 1;

    [Header("Scene-Specific Settings")]
    [Range(0.1f, 0.9f)] public float islandFalloffRadius = 0.7f;
    [Range(1.0f, 5.0f)] public float islandFalloffStrength = 2.0f;
    [Range(0.1f, 0.5f)] public float canyonWidth = 0.2f;
    [Range(0.3f, 0.8f)] public float canyonDepth = 0.6f;
    public int canyonBranches = 2;
    [Range(1, 5)] public int mountainPeaks = 3;
    [Range(0.3f, 0.9f)] public float peakHeight = 0.8f;

    // === NOWA SEKCJA: Kolorowanie ===
    [Header("Coloring")]
    public bool colorizeTerrain = true;

    [Tooltip("Kolory przypisane do różnych zakresów wysokości (niski → wysoki)")]
    public Color[] heightColors = new Color[4]
    {
        new Color(0.1f, 0.3f, 0.0f), // trawa
        new Color(0.5f, 0.4f, 0.2f), // skały
        new Color(0.7f, 0.7f, 0.7f), // kamień
        new Color(1.0f, 1.0f, 1.0f)  // śnieg
    };

    [Tooltip("Progi wysokości dla kolejnych warstw (0–1)")]
    public float[] heightThresholds = new float[3] { 0.25f, 0.5f, 0.75f };

    public int GetPower() => customPower > 0 ? customPower : (int)terrainSize;
    public int GetActualSize() => (int)Mathf.Pow(2, GetPower()) + 1;
}

[RequireComponent(typeof(Terrain))]
public class DiamondSquareTerrain : MonoBehaviour
{
    [SerializeField] public DiamondSquareSettings settings = new DiamondSquareSettings();

    private Terrain terrain;
    private TerrainData terrainData;
    private float[,] heightMap;
    private int size;

    // USUNIĘTO: automatyczne generowanie w Start()
    void Start() { /* nic nie robimy */ }

    public void GenerateTerrain()
    {
        InitializeTerrain();

        if (settings.useRandomSeed)
            Random.InitState(System.Environment.TickCount);
        else
            Random.InitState(settings.seed);

        ApplyTerrainTypeSettings();
        InitializeCorners();
        DiamondSquareAlgorithm();
        ApplyScenePostProcessing();

        if (settings.smoothTerrain)
            SmoothHeightMap();

        NormalizeHeightMap();
        ApplyHeightMapToTerrain();

        InitializeTerrainLayers();
        ApplyColorMap();

        Debug.Log("Terrain generation completed!");
    }

    void InitializeTerrain()
    {
        terrain = GetComponent<Terrain>();
        terrainData = terrain.terrainData ?? new TerrainData();
        terrain.terrainData = terrainData;

        size = settings.GetActualSize();
        size = Mathf.Min(size, 4097);

        terrainData.heightmapResolution = size;
        terrainData.size = new Vector3(size, settings.maxHeight, size);

        heightMap = new float[size, size];
    }

    void ApplyTerrainTypeSettings()
    {
        switch (settings.terrainType)
        {
            case TerrainTypeD.Flat:
                settings.initialRandomRange = 2f;
                settings.roughness = 0.2f;
                settings.cornerHeight = settings.maxHeight * 0.5f;
                break;
            case TerrainTypeD.Mountains:
                settings.initialRandomRange = settings.maxHeight * 0.8f;
                settings.roughness = 0.8f;
                settings.cornerHeight = settings.maxHeight * 0.3f;
                break;
            case TerrainTypeD.Islands:
                settings.initialRandomRange = settings.maxHeight * 0.4f;
                settings.roughness = 0.5f;
                settings.cornerHeight = 0f;
                break;
            case TerrainTypeD.Canyon:
                settings.initialRandomRange = settings.maxHeight * 0.3f;
                settings.roughness = 0.4f;
                settings.cornerHeight = settings.maxHeight * 0.7f;
                break;
        }
    }

    void InitializeCorners()
    {
        float normalizedCornerHeight = settings.cornerHeight / settings.maxHeight;

        heightMap[0, 0] = normalizedCornerHeight;
        heightMap[0, size - 1] = normalizedCornerHeight;
        heightMap[size - 1, 0] = normalizedCornerHeight;
        heightMap[size - 1, size - 1] = normalizedCornerHeight;
    }

    void ApplyScenePostProcessing()
    {
        switch (settings.terrainType)
        {
            case TerrainTypeD.Islands: ApplyIslandMask(); break;
            case TerrainTypeD.Canyon: ApplyCanyonCarving(); break;
            case TerrainTypeD.Mountains: ApplyMountainPeaks(); break;
            case TerrainTypeD.Flat: ApplyFlatteningFilter(); break;
        }
    }

    void ApplyIslandMask()
    {
        Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
        float maxDistance = size * settings.islandFalloffRadius;

        for (int x = 0; x < size; x++)
        {
            for (int y = 0; y < size; y++)
            {
                Vector2 point = new Vector2(x, y);
                float distance = Vector2.Distance(point, center);
                if (distance > maxDistance)
                {
                    float falloff = Mathf.Pow((distance - maxDistance) / (size * 0.5f - maxDistance), settings.islandFalloffStrength);
                    heightMap[x, y] = Mathf.Lerp(heightMap[x, y], 0f, Mathf.Clamp01(falloff));
                }
            }
        }
    }

    void ApplyCanyonCarving()
    {
        int center = size / 2;
        for (int x = 0; x < size; x++)
        {
            int canyonWidth = Mathf.RoundToInt(size * settings.canyonWidth);
            for (int w = -canyonWidth; w <= canyonWidth; w++)
            {
                int y = center + w;
                if (y >= 0 && y < size)
                    heightMap[x, y] *= settings.canyonDepth;
            }
        }
    }

    void ApplyMountainPeaks()
    {
        for (int peak = 0; peak < settings.mountainPeaks; peak++)
        {
            int px = Random.Range(size / 4, 3 * size / 4);
            int py = Random.Range(size / 4, 3 * size / 4);
            float radius = size * 0.15f;

            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < size; y++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(px, py));
                    if (dist < radius)
                    {
                        float influence = 1f - (dist / radius);
                        heightMap[x, y] += settings.peakHeight * influence;
                    }
                }
            }
        }
    }

    void ApplyFlatteningFilter()
    {
        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
                heightMap[x, y] = Mathf.Lerp(heightMap[x, y], 0.5f, 0.7f);
    }

    void DiamondSquareAlgorithm()
    {
        int step = size - 1;
        float rand = settings.initialRandomRange / settings.maxHeight;
        while (step > 1)
        {
            DiamondStep(step, rand);
            SquareStep(step, rand);
            step /= 2;
            rand *= settings.roughness;
        }
    }

    void DiamondStep(int step, float rand)
    {
        int half = step / 2;
        for (int x = 0; x < size - 1; x += step)
        {
            for (int y = 0; y < size - 1; y += step)
            {
                float avg = (heightMap[x, y] + heightMap[x + step, y] + heightMap[x, y + step] + heightMap[x + step, y + step]) / 4f;
                heightMap[x + half, y + half] = avg + Random.Range(-rand, rand);
            }
        }
    }

    void SquareStep(int step, float rand)
    {
        int half = step / 2;
        for (int x = 0; x < size; x += half)
        {
            for (int y = (x + half) % step; y < size; y += step)
            {
                float avg = 0f; int count = 0;
                if (x - half >= 0) { avg += heightMap[x - half, y]; count++; }
                if (x + half < size) { avg += heightMap[x + half, y]; count++; }
                if (y - half >= 0) { avg += heightMap[x, y - half]; count++; }
                if (y + half < size) { avg += heightMap[x, y + half]; count++; }
                heightMap[x, y] = avg / count + Random.Range(-rand, rand);
            }
        }
    }

    void SmoothHeightMap()
    {
        for (int pass = 0; pass < settings.smoothingPasses; pass++)
        {
            float[,] temp = new float[size, size];
            for (int x = 1; x < size - 1; x++)
                for (int y = 1; y < size - 1; y++)
                {
                    float sum = 0f;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            sum += heightMap[x + dx, y + dy];
                    temp[x, y] = sum / 9f;
                }
            heightMap = temp;
        }
    }

    void NormalizeHeightMap()
    {
        float min = float.MaxValue, max = float.MinValue;
        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
            {
                if (heightMap[x, y] < min) min = heightMap[x, y];
                if (heightMap[x, y] > max) max = heightMap[x, y];
            }
        float range = max - min;
        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
                heightMap[x, y] = (heightMap[x, y] - min) / range;
    }

    void ApplyHeightMapToTerrain() => terrainData.SetHeights(0, 0, heightMap);

    void InitializeTerrainLayers()
    {
        if (!settings.colorizeTerrain) return;

        TerrainLayer[] layers = new TerrainLayer[settings.heightColors.Length];
        for (int i = 0; i < layers.Length; i++)
        {
            layers[i] = new TerrainLayer();
            Texture2D tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, settings.heightColors[i]);
            tex.Apply();
            layers[i].diffuseTexture = tex;
            layers[i].tileSize = new Vector2(10, 10);
        }
        terrainData.terrainLayers = layers;
    }

    void ApplyColorMap()
    {
        if (!settings.colorizeTerrain) return;

        int res = terrainData.alphamapResolution;
        float[,,] map = new float[res, res, settings.heightColors.Length];

        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                float nx = (float)x / (res - 1);
                float ny = (float)y / (res - 1);
                float h = terrainData.GetInterpolatedHeight(nx, ny) / settings.maxHeight;

                float[] w = new float[settings.heightColors.Length];
                if (h < settings.heightThresholds[0]) w[0] = 1;
                else if (h < settings.heightThresholds[1]) w[1] = 1;
                else if (h < settings.heightThresholds[2]) w[2] = 1;
                else w[3] = 1;

                for (int i = 0; i < w.Length; i++)
                    map[y, x, i] = w[i];
            }
        }

        terrainData.SetAlphamaps(0, 0, map);
    }

    void OnValidate()
    {
        settings.customPower = Mathf.Clamp(settings.customPower, 0, 12);
        settings.maxHeight = Mathf.Max(0.1f, settings.maxHeight);
        settings.roughness = Mathf.Clamp01(settings.roughness);
    }
}

// === EDYTOR UNITY: Dodaje przycisk do inspektora ===
#if UNITY_EDITOR
[CustomEditor(typeof(DiamondSquareTerrain))]
public class DiamondSquareTerrainEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        DiamondSquareTerrain terrainGen = (DiamondSquareTerrain)target;

        EditorGUILayout.Space(10);
        EditorGUILayout.BeginVertical("box");
        EditorGUILayout.LabelField("Manual Terrain Generation", EditorStyles.boldLabel);

        if (GUILayout.Button("Generate Terrain"))
        {
            terrainGen.GenerateTerrain();
        }

        EditorGUILayout.EndVertical();
    }
}
#endif
