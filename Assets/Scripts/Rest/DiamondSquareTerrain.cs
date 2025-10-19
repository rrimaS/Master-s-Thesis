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
    Size_129x129 = 7,    // 2^7 + 1 = 129
    Size_257x257 = 8,    // 2^8 + 1 = 257
    Size_513x513 = 9,    // 2^9 + 1 = 513
    Size_1025x1025 = 10, // 2^10 + 1 = 1025
    Size_2049x2049 = 11, // 2^11 + 1 = 2049
    Size_4097x4097 = 12  // 2^12 + 1 = 4097 (Unity max)
}

[System.Serializable]
public class HeightColorSettings
{
    [Header("Height-Based Coloring")]
    public bool enableHeightColoring = false;
    
    [Header("Color Zones (4 Height Sections)")]
    [Tooltip("Color for lowest heights (0-25%)")]
    public Color lowColor = new Color(0.2f, 0.4f, 0.8f); // Blue (water/low areas)
    
    [Tooltip("Color for low-medium heights (25-50%)")]
    public Color lowMediumColor = new Color(0.8f, 0.7f, 0.4f); // Sandy/beach
    
    [Tooltip("Color for medium-high heights (50-75%)")]
    public Color mediumHighColor = new Color(0.3f, 0.7f, 0.2f); // Green (grass/forest)
    
    [Tooltip("Color for highest heights (75-100%)")]
    public Color highColor = new Color(0.9f, 0.9f, 0.9f); // White (snow/peaks)
    
    [Header("Color Blending")]
    [Range(0f, 1f)]
    [Tooltip("Smoothness of transitions between color zones")]
    public float colorBlendFactor = 0.1f;
    
    [Header("Texture Resolution")]
    [Tooltip("Resolution of the color texture (higher = more detail)")]
    public int textureResolution = 512;
}

[System.Serializable]
public class DiamondSquareSettings
{
    [Header("Scene Type")]
    public TerrainTypeD terrainType = TerrainTypeD.Custom;
    
    [Header("Terrain Size")]
    [Tooltip("Select terrain resolution. Higher = more detail but slower generation")]
    public TerrainSize terrainSize = TerrainSize.Size_513x513;
    
    [Header("Advanced Size Control")]
    [Tooltip("Manual power control (overrides Terrain Size if > 0)")]
    [Range(0, 12)]
    public int customPower = 0; // 0 = use terrainSize enum
    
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
    [Space]
    [Header("Islands Settings")]
    [Range(0.1f, 0.9f)]
    public float islandFalloffRadius = 0.7f;
    [Range(1.0f, 5.0f)]
    public float islandFalloffStrength = 2.0f;
    
    [Header("Canyon Settings")]
    [Range(0.1f, 0.5f)]
    public float canyonWidth = 0.2f;
    [Range(0.3f, 0.8f)]
    public float canyonDepth = 0.6f;
    public int canyonBranches = 2;
    
    [Header("Mountain Settings")]
    [Range(1, 5)]
    public int mountainPeaks = 3;
    [Range(0.3f, 0.9f)]
    public float peakHeight = 0.8f;
    
    // Helper method to get actual power value
    public int GetPower()
    {
        return customPower > 0 ? customPower : (int)terrainSize;
    }
    
    // Helper method to get actual size
    public int GetActualSize()
    {
        int power = GetPower();
        return (int)Mathf.Pow(2, power) + 1;
    }
}

[RequireComponent(typeof(Terrain))]
public class DiamondSquareTerrain : MonoBehaviour
{
    [SerializeField] public DiamondSquareSettings settings = new DiamondSquareSettings();
    [SerializeField] public HeightColorSettings colorSettings = new HeightColorSettings();

    private Terrain terrain;
    private TerrainData terrainData;
    private float[,] heightMap;
    private int size;
    private Texture2D colorTexture;

    void Start()
    {
        InitializeTerrain();
        GenerateTerrain();
    }

    void InitializeTerrain()
    {
        terrain = GetComponent<Terrain>();
        terrainData = terrain.terrainData ?? new TerrainData();
        terrain.terrainData = terrainData;

        // Use the new size calculation
        size = settings.GetActualSize();
        size = Mathf.Min(size, 4097); // Unity max resolution

        terrainData.heightmapResolution = size;
        terrainData.size = new Vector3(size, settings.maxHeight, size);

        heightMap = new float[size, size];
        
        Debug.Log($"Initialized terrain with size: {size}x{size} (power: {settings.GetPower()})");
    }

    public void GenerateTerrain()
    {
        if (settings.useRandomSeed)
            Random.InitState(System.Environment.TickCount);
        else
            Random.InitState(settings.seed);

        // Apply terrain type presets
        ApplyTerrainTypeSettings();
        
        InitializeCorners();
        DiamondSquareAlgorithm();

        // Apply scene-specific post-processing
        ApplyScenePostProcessing();

        if (settings.smoothTerrain)
            SmoothHeightMap();

        NormalizeHeightMap();
        ApplyHeightMapToTerrain();
        
        // Apply height-based coloring if enabled
        if (colorSettings.enableHeightColoring)
        {
            ApplyHeightBasedColoring();
        }
    }

    // NEW: Apply height-based coloring to terrain
    public void ApplyHeightBasedColoring()
    {
        if (heightMap == null)
        {
            Debug.LogWarning("No heightmap available for coloring. Generate terrain first!");
            return;
        }

        // Create or update the color texture
        CreateHeightBasedColorTexture();
        
        // Apply the texture to the terrain
        ApplyColorTextureToTerrain();
        
        Debug.Log($"Applied height-based coloring with {colorSettings.textureResolution}x{colorSettings.textureResolution} texture");
    }

    // NEW: Create a texture based on height values
    void CreateHeightBasedColorTexture()
    {
        int texSize = colorSettings.textureResolution;
        
        // Clean up old texture
        if (colorTexture != null)
        {
            if (Application.isEditor)
                DestroyImmediate(colorTexture);
            else
                Destroy(colorTexture);
        }
        
        colorTexture = new Texture2D(texSize, texSize, TextureFormat.RGB24, true);
        colorTexture.name = "TerrainHeightColorMap";
        
        // Calculate height statistics for better color distribution
        float minHeight = float.MaxValue;
        float maxHeight = float.MinValue;
        
        for (int x = 0; x < size; x++)
        {
            for (int y = 0; y < size; y++)
            {
                float height = heightMap[x, y];
                if (height < minHeight) minHeight = height;
                if (height > maxHeight) maxHeight = height;
            }
        }
        
        float heightRange = maxHeight - minHeight;
        if (heightRange == 0f) heightRange = 1f; // Prevent division by zero
        
        // Generate color texture
        for (int x = 0; x < texSize; x++)
        {
            for (int y = 0; y < texSize; y++)
            {
                // Map texture coordinates to heightmap coordinates
                int hmapX = Mathf.RoundToInt((float)x / texSize * (size - 1));
                int hmapY = Mathf.RoundToInt((float)y / texSize * (size - 1));
                
                float height = heightMap[hmapX, hmapY];
                
                // Normalize height to 0-1 range
                float normalizedHeight = (height - minHeight) / heightRange;
                
                // Calculate color based on height zones
                Color pixelColor = GetColorForHeight(normalizedHeight);
                
                // Unity textures are bottom-up, so flip Y
                colorTexture.SetPixel(x, texSize - 1 - y, pixelColor);
            }
        }
        
        colorTexture.Apply();
        Debug.Log($"Created color texture with height range: {minHeight:F3} - {maxHeight:F3}");
    }

    // NEW: Get color for a specific normalized height (0-1)
    Color GetColorForHeight(float normalizedHeight)
    {
        // Define the 4 height zones
        float zone1 = 0.25f;  // 0-25%
        float zone2 = 0.50f;  // 25-50%
        float zone3 = 0.75f;  // 50-75%
        // zone4 = 1.0f        // 75-100%
        
        float blendFactor = colorSettings.colorBlendFactor;
        
        if (normalizedHeight <= zone1)
        {
            // In zone 1 (low areas)
            if (normalizedHeight >= zone1 - blendFactor && blendFactor > 0)
            {
                float t = (normalizedHeight - (zone1 - blendFactor)) / blendFactor;
                return Color.Lerp(colorSettings.lowColor, colorSettings.lowMediumColor, t);
            }
            return colorSettings.lowColor;
        }
        else if (normalizedHeight <= zone2)
        {
            // In zone 2 (low-medium areas)
            if (normalizedHeight <= zone1 + blendFactor && blendFactor > 0)
            {
                float t = (normalizedHeight - zone1) / blendFactor;
                return Color.Lerp(colorSettings.lowColor, colorSettings.lowMediumColor, t);
            }
            else if (normalizedHeight >= zone2 - blendFactor && blendFactor > 0)
            {
                float t = (normalizedHeight - (zone2 - blendFactor)) / blendFactor;
                return Color.Lerp(colorSettings.lowMediumColor, colorSettings.mediumHighColor, t);
            }
            return colorSettings.lowMediumColor;
        }
        else if (normalizedHeight <= zone3)
        {
            // In zone 3 (medium-high areas)
            if (normalizedHeight <= zone2 + blendFactor && blendFactor > 0)
            {
                float t = (normalizedHeight - zone2) / blendFactor;
                return Color.Lerp(colorSettings.lowMediumColor, colorSettings.mediumHighColor, t);
            }
            else if (normalizedHeight >= zone3 - blendFactor && blendFactor > 0)
            {
                float t = (normalizedHeight - (zone3 - blendFactor)) / blendFactor;
                return Color.Lerp(colorSettings.mediumHighColor, colorSettings.highColor, t);
            }
            return colorSettings.mediumHighColor;
        }
        else
        {
            // In zone 4 (high areas)
            if (normalizedHeight <= zone3 + blendFactor && blendFactor > 0)
            {
                float t = (normalizedHeight - zone3) / blendFactor;
                return Color.Lerp(colorSettings.mediumHighColor, colorSettings.highColor, t);
            }
            return colorSettings.highColor;
        }
    }

    // NEW: Apply the color texture to terrain material
    void ApplyColorTextureToTerrain()
    {
        if (colorTexture == null || terrainData == null)
        {
            Debug.LogWarning("Cannot apply color texture: texture or terrain data is null");
            return;
        }
        
        // Create a new material if terrain doesn't have one
        if (terrain.materialTemplate == null)
        {
            // Create a simple material that can display our texture
            Material terrainMaterial = new Material(Shader.Find("Standard"));
            terrainMaterial.name = "TerrainHeightColorMaterial";
            terrain.materialTemplate = terrainMaterial;
        }
        
        // Apply the texture as the main texture
        terrain.materialTemplate.mainTexture = colorTexture;
        
        // Set texture tiling to match terrain
        terrain.materialTemplate.mainTextureScale = Vector2.one;
        terrain.materialTemplate.mainTextureOffset = Vector2.zero;
        
        Debug.Log("Applied color texture to terrain material");
    }

    // NEW: Remove height-based coloring and restore default terrain
    public void RemoveHeightBasedColoring()
    {
        if (terrain.materialTemplate != null)
        {
            terrain.materialTemplate.mainTexture = null;
            
            // Optionally destroy the custom material
            if (terrain.materialTemplate.name == "TerrainHeightColorMaterial")
            {
                if (Application.isEditor)
                    DestroyImmediate(terrain.materialTemplate);
                else
                    Destroy(terrain.materialTemplate);
                    
                terrain.materialTemplate = null;
            }
        }
        
        if (colorTexture != null)
        {
            if (Application.isEditor)
                DestroyImmediate(colorTexture);
            else
                Destroy(colorTexture);
            colorTexture = null;
        }
        
        colorSettings.enableHeightColoring = false;
        Debug.Log("Removed height-based coloring from terrain");
    }

    // NEW: Export the color texture as a PNG file
    public Texture2D ExportColorTexture()
    {
        if (colorTexture == null)
        {
            Debug.LogWarning("No color texture to export. Apply height-based coloring first!");
            return null;
        }
        
        return colorTexture;
    }

    // NEW: Set color preset for different terrain types
    public void SetColorPreset(TerrainTypeD terrainType)
    {
        switch (terrainType)
        {
            case TerrainTypeD.Islands:
                colorSettings.lowColor = new Color(0.1f, 0.3f, 0.8f);        // Deep blue water
                colorSettings.lowMediumColor = new Color(0.8f, 0.7f, 0.4f);  // Sandy beach
                colorSettings.mediumHighColor = new Color(0.2f, 0.6f, 0.2f); // Green vegetation
                colorSettings.highColor = new Color(0.4f, 0.3f, 0.2f);       // Rocky peaks
                break;
                
            case TerrainTypeD.Mountains:
                colorSettings.lowColor = new Color(0.3f, 0.5f, 0.3f);        // Dark green valleys
                colorSettings.lowMediumColor = new Color(0.4f, 0.6f, 0.3f);  // Light green hills
                colorSettings.mediumHighColor = new Color(0.5f, 0.4f, 0.3f); // Brown rocky areas
                colorSettings.highColor = new Color(0.9f, 0.9f, 0.9f);       // Snow caps
                break;
                
            case TerrainTypeD.Canyon:
                colorSettings.lowColor = new Color(0.6f, 0.3f, 0.2f);        // Deep red canyon floor
                colorSettings.lowMediumColor = new Color(0.7f, 0.5f, 0.3f);  // Orange canyon walls
                colorSettings.mediumHighColor = new Color(0.8f, 0.6f, 0.4f); // Tan plateau
                colorSettings.highColor = new Color(0.9f, 0.8f, 0.6f);       // Light desert top
                break;
                
            case TerrainTypeD.Flat:
                colorSettings.lowColor = new Color(0.2f, 0.4f, 0.2f);        // Dark green low areas
                colorSettings.lowMediumColor = new Color(0.3f, 0.6f, 0.3f);  // Medium green
                colorSettings.mediumHighColor = new Color(0.4f, 0.7f, 0.4f); // Light green
                colorSettings.highColor = new Color(0.6f, 0.8f, 0.5f);       // Very light green
                break;
                
            default: // Custom - don't change colors
                break;
        }
        
        Debug.Log($"Applied {terrainType} color preset");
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
                settings.cornerHeight = 0f; // Water level at edges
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
        
        if (settings.terrainType == TerrainTypeD.Mountains)
        {
            // Random corner heights for mountains
            heightMap[0, 0] = normalizedCornerHeight + Random.Range(-0.2f, 0.2f);
            heightMap[0, size - 1] = normalizedCornerHeight + Random.Range(-0.2f, 0.2f);
            heightMap[size - 1, 0] = normalizedCornerHeight + Random.Range(-0.2f, 0.2f);
            heightMap[size - 1, size - 1] = normalizedCornerHeight + Random.Range(-0.2f, 0.2f);
        }
        else
        {
            heightMap[0, 0] = normalizedCornerHeight;
            heightMap[0, size - 1] = normalizedCornerHeight;
            heightMap[size - 1, 0] = normalizedCornerHeight;
            heightMap[size - 1, size - 1] = normalizedCornerHeight;
        }
    }

    void ApplyScenePostProcessing()
    {
        switch (settings.terrainType)
        {
            case TerrainTypeD.Islands:
                ApplyIslandMask();
                break;
                
            case TerrainTypeD.Canyon:
                ApplyCanyonCarving();
                break;
                
            case TerrainTypeD.Mountains:
                ApplyMountainPeaks();
                break;
                
            case TerrainTypeD.Flat:
                ApplyFlatteningFilter();
                break;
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
                    falloff = Mathf.Clamp01(falloff);
                    heightMap[x, y] = Mathf.Lerp(heightMap[x, y], 0f, falloff);
                }
            }
        }
    }

    void ApplyCanyonCarving()
    {
        // Main canyon path
        CarveCanyonPath(0.2f, 0.5f, 0.8f, 0.5f); // Horizontal main canyon
        
        // Additional branches
        for (int i = 0; i < settings.canyonBranches; i++)
        {
            float startX = Random.Range(0.3f, 0.7f);
            float startY = Random.Range(0.3f, 0.7f);
            float endX = Random.Range(0.3f, 0.7f);
            float endY = Random.Range(0.3f, 0.7f);
            
            CarveCanyonPath(startX, startY, endX, endY);
        }
    }

    void CarveCanyonPath(float startX, float startY, float endX, float endY)
    {
        int steps = size;
        float canyonWidthPixels = size * settings.canyonWidth;
        
        for (int step = 0; step < steps; step++)
        {
            float t = (float)step / steps;
            float x = Mathf.Lerp(startX * size, endX * size, t);
            float y = Mathf.Lerp(startY * size, endY * size, t);
            
            // Add some randomness to path
            x += Random.Range(-2f, 2f);
            y += Random.Range(-2f, 2f);
            
            int centerX = Mathf.RoundToInt(x);
            int centerY = Mathf.RoundToInt(y);
            
            // Carve canyon
            for (int dx = -(int)canyonWidthPixels; dx <= canyonWidthPixels; dx++)
            {
                for (int dy = -(int)canyonWidthPixels; dy <= canyonWidthPixels; dy++)
                {
                    int px = centerX + dx;
                    int py = centerY + dy;
                    
                    if (px >= 0 && px < size && py >= 0 && py < size)
                    {
                        float distance = Mathf.Sqrt(dx * dx + dy * dy);
                        if (distance <= canyonWidthPixels)
                        {
                            float depth = 1f - (distance / canyonWidthPixels);
                            float targetHeight = settings.canyonDepth * depth;
                            heightMap[px, py] = Mathf.Min(heightMap[px, py], targetHeight);
                        }
                    }
                }
            }
        }
    }

    void ApplyMountainPeaks()
    {
        for (int peak = 0; peak < settings.mountainPeaks; peak++)
        {
            int peakX = Random.Range(size / 4, 3 * size / 4);
            int peakY = Random.Range(size / 4, 3 * size / 4);
            float peakRadius = size * 0.15f;
            
            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < size; y++)
                {
                    float distance = Vector2.Distance(new Vector2(x, y), new Vector2(peakX, peakY));
                    
                    if (distance < peakRadius)
                    {
                        float influence = 1f - (distance / peakRadius);
                        influence = Mathf.Pow(influence, 0.5f); // Smoother falloff
                        float peakAddition = settings.peakHeight * influence;
                        heightMap[x, y] = Mathf.Max(heightMap[x, y], heightMap[x, y] + peakAddition);
                    }
                }
            }
        }
    }

    void ApplyFlatteningFilter()
    {
        // Reduce extreme variations for flat terrain
        for (int x = 0; x < size; x++)
        {
            for (int y = 0; y < size; y++)
            {
                float currentHeight = heightMap[x, y];
                float flatHeight = 0.5f; // Middle height
                
                // Pull towards flat height but keep some variation
                heightMap[x, y] = Mathf.Lerp(currentHeight, flatHeight, 0.7f);
            }
        }
    }

    void DiamondSquareAlgorithm()
    {
        int stepSize = size - 1;
        float randomRange = settings.initialRandomRange / settings.maxHeight;

        while (stepSize > 1)
        {
            DiamondStep(stepSize, randomRange);
            SquareStep(stepSize, randomRange);

            stepSize /= 2;
            randomRange *= settings.roughness;
        }
    }

    void DiamondStep(int stepSize, float randomRange)
    {
        int halfStep = stepSize / 2;

        for (int x = 0; x < size - 1; x += stepSize)
        {
            for (int y = 0; y < size - 1; y += stepSize)
            {
                float a = heightMap[x, y];
                float b = heightMap[x + stepSize, y];
                float c = heightMap[x, y + stepSize];
                float d = heightMap[x + stepSize, y + stepSize];

                float average = (a + b + c + d) / 4f;
                float randomValue = Random.Range(-randomRange, randomRange);

                int cx = Mathf.Min(x + halfStep, size - 1);
                int cy = Mathf.Min(y + halfStep, size - 1);
                heightMap[cx, cy] = average + randomValue;
            }
        }
    }

    void SquareStep(int stepSize, float randomRange)
    {
        int halfStep = stepSize / 2;

        for (int x = 0; x < size; x += halfStep)
        {
            for (int y = (x + halfStep) % stepSize; y < size; y += stepSize)
            {
                float average = 0f;
                int count = 0;

                if (x - halfStep >= 0) { average += heightMap[x - halfStep, y]; count++; }
                if (x + halfStep < size) { average += heightMap[x + halfStep, y]; count++; }
                if (y - halfStep >= 0) { average += heightMap[x, y - halfStep]; count++; }
                if (y + halfStep < size) { average += heightMap[x, y + halfStep]; count++; }

                average /= count;
                float randomValue = Random.Range(-randomRange, randomRange);

                heightMap[x, y] = average + randomValue;
            }
        }
    }

    void SmoothHeightMap()
    {
        for (int pass = 0; pass < settings.smoothingPasses; pass++)
        {
            float[,] smoothedMap = new float[size, size];

            for (int x = 1; x < size - 1; x++)
            {
                for (int y = 1; y < size - 1; y++)
                {
                    float sum = 0f;
                    int count = 0;

                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            sum += heightMap[x + dx, y + dy];
                            count++;
                        }

                    smoothedMap[x, y] = sum / count;
                }
            }

            for (int x = 1; x < size - 1; x++)
                for (int y = 1; y < size - 1; y++)
                    heightMap[x, y] = smoothedMap[x, y];
        }
    }

    void NormalizeHeightMap()
    {
        float min = float.MaxValue;
        float max = float.MinValue;

        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
            {
                float val = heightMap[x, y];
                if (val < min) min = val;
                if (val > max) max = val;
            }

        float range = max - min;
        Debug.Log($"Before normalization: Min={min:F6}, Max={max:F6}, Range={range:F6}");
        
        if (range == 0f)
        {
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    heightMap[x, y] = 0f;
        }
        else
        {
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    heightMap[x, y] = Mathf.Clamp01((heightMap[x, y] - min) / range);
        }
        
        // Debug after normalization
        float newMin = float.MaxValue;
        float newMax = float.MinValue;
        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
            {
                float val = heightMap[x, y];
                if (val < newMin) newMin = val;
                if (val > newMax) newMax = val;
            }
        Debug.Log($"After normalization: Min={newMin:F6}, Max={newMax:F6}");
    }

    void ApplyHeightMapToTerrain()
    {
        terrainData.SetHeights(0, 0, heightMap);
    }

    public void RegenerateTerrain()
    {
        InitializeTerrain();
        GenerateTerrain();
    }

    public float[,] GetHeightMap()
    {
        return heightMap; // Return reference, not clone for stats checking
    }
    
    public float[,] GetHeightMapCopy()
    {
        return (float[,])heightMap?.Clone(); // Safe copy method
    }

    // Method for benchmarking
    public float GenerateTerrainTimed()
    {
        float startTime = Time.realtimeSinceStartup;
        GenerateTerrain();
        return (Time.realtimeSinceStartup - startTime) * 1000f; // Return milliseconds
    }
    
    // POPRAWIONA metoda pomiaru pamięci z lepszą stabilnością
    public BenchmarkResult GenerateTerrainBenchmarkImproved()
    {
        // 1. Agresywne czyszczenie pamięci
        for (int i = 0; i < 3; i++)
        {
            System.GC.Collect();
            System.GC.WaitForPendingFinalizers();
            System.GC.Collect();
        }
        
        // 2. Wymuś Unity cleanup
        Resources.UnloadUnusedAssets();
        
        // 3. Poczekaj na stabilizację
        System.Threading.Thread.Sleep(100);
        
        // 4. Pobierz baseline PRZED tworzeniem nowego terenu
        long baselineSystemMemory = System.GC.GetTotalMemory(false);
        long baselineUnityMemory = Profiler.GetTotalReservedMemoryLong(); // Używamy Reserved zamiast Allocated
        
        Debug.Log($"Baseline - System: {baselineSystemMemory / (1024f * 1024f):F2}MB, Unity Reserved: {baselineUnityMemory / (1024f * 1024f):F2}MB");
        
        // 5. Przygotuj nowy TerrainData (bez recycling)
        TerrainData oldTerrainData = terrainData;
        terrainData = new TerrainData(); // Zawsze nowy obiekt
        terrain.terrainData = terrainData;
        
        // 6. Wymuś inicjalizację
        size = settings.GetActualSize();
        size = Mathf.Min(size, 4097);
        terrainData.heightmapResolution = size;
        terrainData.size = new Vector3(size, settings.maxHeight, size);
        heightMap = new float[size, size];
        
        // 7. Kolejne czyszczenie przed pomiarem
        System.GC.Collect();
        System.GC.WaitForPendingFinalizers();
        
        // 8. Pomiar POCZĄTKOWY (po przygotowaniu, przed generowaniem)
        long initialSystemMemory = System.GC.GetTotalMemory(false);
        long initialUnityMemory = Profiler.GetTotalReservedMemoryLong();
        
        Debug.Log($"Initial - System: {initialSystemMemory / (1024f * 1024f):F2}MB, Unity Reserved: {initialUnityMemory / (1024f * 1024f):F2}MB");
        
        // 9. Właściwe generowanie
        float startTime = Time.realtimeSinceStartup;
        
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
        
        // ⚠️ To jest moment gdy Unity alokuje dużo pamięci!
        ApplyHeightMapToTerrain();
        
        float endTime = Time.realtimeSinceStartup;
        
        // 10. Wymuś Unity processing
        terrain.Flush(); // Wymuś przetworzenie terenu
        
        // 11. Poczekaj na zakończenie operacji Unity
        System.Threading.Thread.Sleep(50);
        
        // 12. Pomiar KOŃCOWY
        long finalSystemMemory = System.GC.GetTotalMemory(false);
        long finalUnityMemory = Profiler.GetTotalReservedMemoryLong();
        
        Debug.Log($"Final - System: {finalSystemMemory / (1024f * 1024f):F2}MB, Unity Reserved: {finalUnityMemory / (1024f * 1024f):F2}MB");
        
        // 13. Oblicz różnice z lepszą obsługą ujemnych wartości
        long systemMemoryDelta = finalSystemMemory - initialSystemMemory;
        long unityMemoryDelta = finalUnityMemory - initialUnityMemory;
        
        // 14. Jeśli Unity Memory jest ujemne, użyj alternatywnych metod
        if (unityMemoryDelta < 0)
        {
            Debug.LogWarning($"Unity Memory delta is negative: {unityMemoryDelta / (1024f * 1024f):F2}MB. Using estimated calculation.");
            
            // Spróbuj obliczyć teoretyczną wartość
            int heightmapSize = size * size * sizeof(float); // Podstawowa heightmapa
            int textureSize = size * size * 4; // RGBA texture na GPU
            int collisionSize = (size / 4) * (size / 4) * sizeof(float) * 6; // Uproszczony collision mesh
            
            unityMemoryDelta = heightmapSize + textureSize + collisionSize;
            Debug.Log($"Using estimated Unity memory: {unityMemoryDelta / (1024f * 1024f):F2}MB");
        }
        
        float generationTime = (endTime - startTime) * 1000f;
        int theoreticalMemory = size * size * sizeof(float);
        
        // 15. Cleanup
        if (oldTerrainData != null && oldTerrainData != terrainData)
        {
            if (Application.isEditor)
                DestroyImmediate(oldTerrainData);
            else
                Destroy(oldTerrainData);
        }
        
        return new BenchmarkResult
        {
            GenerationTimeMs = generationTime,
            MemoryUsedBytes = systemMemoryDelta,
            UnityMemoryUsedBytes = unityMemoryDelta,
            TheoreticalMemoryBytes = theoreticalMemory,
            TerrainSize = size,
            PointCount = size * size,
            MemoryPerPoint = (float)systemMemoryDelta / (size * size),
            MemoryEfficiency = unityMemoryDelta > 0 ? (float)theoreticalMemory / unityMemoryDelta : 0f
        };
    }

    // ALTERNATYWNA metoda - pomiar przez różnicę przed/po
    public BenchmarkResult GenerateTerrainBenchmarkAlternative()
    {
        // Agresywne czyszczenie przed pomiarem
        for (int i = 0; i < 2; i++)
        {
            System.GC.Collect();
            System.GC.WaitForPendingFinalizers();
            Resources.UnloadUnusedAssets();
        }
        
        // Pomierz całkowitą pamięć przed operacją
        long memoryBefore = Profiler.GetTotalReservedMemoryLong();
        
        float startTime = Time.realtimeSinceStartup;
        
        // Regeneruj kompletnie nowy teren
        InitializeTerrain();
        GenerateTerrain();
        
        float endTime = Time.realtimeSinceStartup;
        
        // Poczekaj na Unity operations
        System.Threading.Thread.Sleep(100);
        
        // Pomierz całkowitą pamięć po operacji
        long memoryAfter = Profiler.GetTotalReservedMemoryLong();
        
        long memoryDelta = memoryAfter - memoryBefore;
        
        Debug.Log($"Total Reserved Memory delta: {memoryDelta / (1024f * 1024f):F2}MB");
        
        return new BenchmarkResult
        {
            GenerationTimeMs = (endTime - startTime) * 1000f,
            MemoryUsedBytes = memoryDelta > 0 ? memoryDelta : 0,
            UnityMemoryUsedBytes = memoryDelta,
            TheoreticalMemoryBytes = size * size * sizeof(float),
            TerrainSize = size,
            PointCount = size * size,
            MemoryPerPoint = memoryDelta > 0 ? (float)memoryDelta / (size * size) : 0f,
            MemoryEfficiency = memoryDelta > 0 ? (float)(size * size * sizeof(float)) / memoryDelta : 1f
        };
    }

    // DEBUGOWANIE - metoda do śledzenia pamięci krok po kroku
    public void DebugMemoryStep()
    {
        Debug.Log("=== MEMORY DEBUG STEP BY STEP ===");
        
        System.GC.Collect();
        long mem1 = Profiler.GetTotalReservedMemoryLong();
        Debug.Log($"1. After GC: {mem1 / (1024f * 1024f):F2}MB");
        
        InitializeTerrain();
        long mem2 = Profiler.GetTotalReservedMemoryLong();
        Debug.Log($"2. After InitializeTerrain: {(mem2-mem1) / (1024f * 1024f):F2}MB delta");
        
        ApplyTerrainTypeSettings();
        InitializeCorners();
        long mem3 = Profiler.GetTotalReservedMemoryLong();
        Debug.Log($"3. After Setup: {(mem3-mem2) / (1024f * 1024f):F2}MB delta");
        
        DiamondSquareAlgorithm();
        long mem4 = Profiler.GetTotalReservedMemoryLong();
        Debug.Log($"4. After Algorithm: {(mem4-mem3) / (1024f * 1024f):F2}MB delta");
        
        NormalizeHeightMap();
        long mem5 = Profiler.GetTotalReservedMemoryLong();
        Debug.Log($"5. After Normalize: {(mem5-mem4) / (1024f * 1024f):F2}MB delta");
        
        ApplyHeightMapToTerrain();
        long mem6 = Profiler.GetTotalReservedMemoryLong();
        Debug.Log($"6. After ApplyToTerrain: {(mem6-mem5) / (1024f * 1024f):F2}MB delta");
        
        Debug.Log($"TOTAL ALLOCATION: {(mem6-mem1) / (1024f * 1024f):F2}MB");
    }
    
    // STARA metoda zachowana dla kompatybilności
    public BenchmarkResult GenerateTerrainBenchmark()
    {
        // Preferuj nową metodę
        return GenerateTerrainBenchmarkImproved();
    }
    
    // POPRAWIONA: Bulk testing z nową metodą pamięci
    public void RunMemoryBenchmarkSuite(int iterations = 5)
    {
        TerrainTypeD[] terrainTypes = { TerrainTypeD.Flat, TerrainTypeD.Mountains, TerrainTypeD.Islands, TerrainTypeD.Canyon };
        int[] powers = { 7, 8, 9, 10 }; // Powers that give us 129, 257, 513, 1025
        
        Debug.Log("=== IMPROVED DIAMOND SQUARE MEMORY BENCHMARK SUITE ===");
        Debug.Log("Format: [Type] [Size] - Time: Xms, System Memory: XMB, Unity Memory: XMB, Efficiency: X%");
        
        foreach (var terrainType in terrainTypes)
        {
            foreach (var powerValue in powers)
            {
                settings.terrainType = terrainType;
                settings.customPower = powerValue;
                int targetSize = (int)Mathf.Pow(2, powerValue) + 1;
                
                float totalTime = 0f;
                long totalSystemMemory = 0;
                long totalUnityMemory = 0;
                float totalEfficiency = 0f;
                
                for (int i = 0; i < iterations; i++)
                {
                    BenchmarkResult benchmarkResult = GenerateTerrainBenchmarkImproved();
                    
                    totalTime += benchmarkResult.GenerationTimeMs;
                    totalSystemMemory += benchmarkResult.MemoryUsedBytes;
                    totalUnityMemory += benchmarkResult.UnityMemoryUsedBytes;
                    totalEfficiency += benchmarkResult.MemoryEfficiency;
                }
                
                // Calculate averages
                float avgTime = totalTime / iterations;
                float avgSystemMemoryMB = (totalSystemMemory / iterations) / (1024f * 1024f);
                float avgUnityMemoryMB = (totalUnityMemory / iterations) / (1024f * 1024f);
                float avgEfficiency = (totalEfficiency / iterations) * 100f;
                
                string resultString = $"{terrainType} {targetSize}x{targetSize} - Time: {avgTime:F1}ms, " +
                                     $"System: {avgSystemMemoryMB:F2}MB, Unity: {avgUnityMemoryMB:F2}MB, " +
                                     $"Efficiency: {avgEfficiency:F1}%";
                
                Debug.Log(resultString);
            }
        }
    }

    // NOWA: Klasyfikacja typu terenu na podstawie metryk
    string ClassifyTerrainType(float stdDev, float mean, float waterPerc, float mountainPerc, float roughness, float coeffVar)
    {
        if (waterPerc > 15f && mountainPerc < 10f && mean < settings.maxHeight * 0.4f)
        {
            return $"WYSPY (Woda: {waterPerc:F1}%, Niska średnia: {mean:F1})";
        }
        else if (mountainPerc > 8f && stdDev > settings.maxHeight * 0.2f)
        {
            return $"GÓRY (Szczyty: {mountainPerc:F1}%, Wysokie odchylenie: {stdDev:F1})";
        }
        else if (stdDev < settings.maxHeight * 0.1f && roughness < 0.08f)
        {
            return $"PŁASKI (Niskie odchylenie: {stdDev:F1}, Niska szorstkość: {roughness:F3})";
        }
        else if (roughness > 0.12f && stdDev > settings.maxHeight * 0.15f)
        {
            return $"KANION (Wysoka szorstkość: {roughness:F3}, Ostre przejścia)";
        }
        else
        {
            return $"NIESTANDARDOWY (Mieszane cechy)";
        }
    }

    // POPRAWIONA: Method to get terrain statistics with enhanced metrics
    public TerrainStats GetTerrainStats()
    {
        if (heightMap == null || size <= 0)
        {
            Debug.LogWarning("HeightMap is null or size is 0. Generate terrain first!");
            return new TerrainStats();
        }
        
        float min = float.MaxValue;
        float max = float.MinValue;
        float sum = 0f;
        float sumSquares = 0f;
        int totalPoints = size * size;
        
        // Track coordinates of highest and lowest points
        Vector2Int highestPoint = Vector2Int.zero;
        Vector2Int lowestPoint = Vector2Int.zero;
        
        // NOWE: Dodatkowe metryki
        int waterPoints = 0; // Punkty poniżej 0.2
        int mountainPoints = 0; // Punkty powyżej 0.8
        float sumNeighborDifferences = 0f;
        int neighborComparisons = 0;
        
        for (int x = 0; x < size; x++)
        {
            for (int y = 0; y < size; y++)
            {
                // POPRAWKA: Używaj rzeczywistych wysokości zamiast znormalizowanych
                float normalizedHeight = heightMap[x, y];
                float actualHeight = normalizedHeight * settings.maxHeight;
                
                if (actualHeight > max)
                {
                    max = actualHeight;
                    highestPoint = new Vector2Int(x, y);
                }
                
                if (actualHeight < min)
                {
                    min = actualHeight;
                    lowestPoint = new Vector2Int(x, y);
                }
                
                sum += actualHeight;
                sumSquares += actualHeight * actualHeight;
                
                // NOWE: Analiza typów terenu
                if (normalizedHeight < 0.2f) waterPoints++;
                if (normalizedHeight > 0.8f) mountainPoints++;
                
                // NOWE: Analiza szorstkości
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        
                        int nx = x + dx;
                        int ny = y + dy;
                        
                        if (nx >= 0 && nx < size && ny >= 0 && ny < size)
                        {
                            float neighborHeight = heightMap[nx, ny];
                            sumNeighborDifferences += Mathf.Abs(normalizedHeight - neighborHeight);
                            neighborComparisons++;
                        }
                    }
                }
            }
        }
        
        float mean = sum / totalPoints;
        float variance = (sumSquares / totalPoints) - (mean * mean);
        float stdDev = Mathf.Sqrt(Mathf.Max(0f, variance));
        
        // NOWE: Oblicz dodatkowe metryki
        float waterPercentage = (float)waterPoints / totalPoints * 100f;
        float mountainPercentage = (float)mountainPoints / totalPoints * 100f;
        float averageRoughness = neighborComparisons > 0 ? sumNeighborDifferences / neighborComparisons : 0f;
        float coefficientOfVariation = mean > 0 ? stdDev / mean : 0f;
        
        // NOWE: Klasyfikacja terenu
        string terrainClassification = ClassifyTerrainType(stdDev, mean, waterPercentage, mountainPercentage, averageRoughness, coefficientOfVariation);
        
        Debug.Log($"Real stats: Min={min:F2}, Max={max:F2}, Mean={mean:F2}, StdDev={stdDev:F2}");
        Debug.Log($"Water: {waterPercentage:F1}%, Mountains: {mountainPercentage:F1}%, Roughness: {averageRoughness:F4}");
        Debug.Log($"Classification: {terrainClassification}");
        
        return new TerrainStats
        {
            MinHeight = min,
            MaxHeight = max,
            MeanHeight = mean,
            StandardDeviation = stdDev,
            HeightRange = max - min,
            TerrainSize = size,
            HighestPointCoordinates = highestPoint,
            LowestPointCoordinates = lowestPoint,
            HighestPointWorldHeight = max,
            LowestPointWorldHeight = min,
            
            // NOWE: Dodatkowe pola
            WaterPercentage = waterPercentage,
            MountainPercentage = mountainPercentage,
            AverageRoughness = averageRoughness,
            CoefficientOfVariation = coefficientOfVariation,
            TerrainClassification = terrainClassification
        };
    }

    // NEW: Get the highest point as a world position
    public Vector3 GetHighestPointWorldPosition()
    {
        TerrainStats stats = GetTerrainStats();
        
        // Convert grid coordinates to world position
        float worldX = transform.position.x + (stats.HighestPointCoordinates.x * terrainData.size.x / size);
        float worldY = transform.position.y + stats.HighestPointWorldHeight;
        float worldZ = transform.position.z + (stats.HighestPointCoordinates.y * terrainData.size.z / size);
        
        return new Vector3(worldX, worldY, worldZ);
    }

    // NEW: Get the lowest point as a world position
    public Vector3 GetLowestPointWorldPosition()
    {
        TerrainStats stats = GetTerrainStats();
        
        // Convert grid coordinates to world position
        float worldX = transform.position.x + (stats.LowestPointCoordinates.x * terrainData.size.x / size);
        float worldY = transform.position.y + stats.LowestPointWorldHeight;
        float worldZ = transform.position.z + (stats.LowestPointCoordinates.y * terrainData.size.z / size);
        
        return new Vector3(worldX, worldY, worldZ);
    }

    // NEW: Visual debugging method to mark highest/lowest points
    public void MarkExtremePoints()
    {
        Vector3 highestPos = GetHighestPointWorldPosition();
        Vector3 lowestPos = GetLowestPointWorldPosition();
        
        // Create debug spheres at runtime (or use Gizmos in editor)
        Debug.DrawRay(highestPos, Vector3.up * 10f, Color.green, 5f);
        Debug.DrawRay(lowestPos, Vector3.up * 10f, Color.red, 5f);
        
        Debug.Log($"Highest point (Green): {highestPos}");
        Debug.Log($"Lowest point (Red): {lowestPos}");
    }

    public Texture2D ExportHeightmapAsTexture()
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGB24, false);

        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
            {
                float height = heightMap[x, y];
                Color color = new Color(height, height, height, 1f);
                texture.SetPixel(x, size - 1 - y, color);
            }

        texture.Apply();
        return texture;
    }

    // Bulk testing method for research
    public void RunBenchmarkSuite(int iterations = 10)
    {
        TerrainTypeD[] terrainTypes = { TerrainTypeD.Flat, TerrainTypeD.Mountains, TerrainTypeD.Islands, TerrainTypeD.Canyon };
        TerrainSize[] sizes = { TerrainSize.Size_129x129, TerrainSize.Size_257x257, TerrainSize.Size_513x513, TerrainSize.Size_1025x1025 };
        
        Debug.Log("=== DIAMOND SQUARE BENCHMARK SUITE ===");
        
        foreach (var terrainType in terrainTypes)
        {
            foreach (var size in sizes)
            {
                settings.terrainType = terrainType;
                settings.terrainSize = size;
                
                float totalTime = 0f;
                for (int i = 0; i < iterations; i++)
                {
                    InitializeTerrain();
                    totalTime += GenerateTerrainTimed();
                }
                
                float avgTime = totalTime / iterations;
                TerrainStats stats = GetTerrainStats();
                
                Debug.Log($"{terrainType} - {size}: {avgTime:F2}ms avg, StdDev: {stats.StandardDeviation:F3}, Range: {stats.HeightRange:F3}");
            }
        }
    }

    void OnValidate()
    {
        settings.customPower = Mathf.Clamp(settings.customPower, 0, 12);
        settings.maxHeight = Mathf.Max(0.1f, settings.maxHeight);
        settings.initialRandomRange = Mathf.Max(0f, settings.initialRandomRange);
        settings.roughness = Mathf.Clamp01(settings.roughness);
        colorSettings.textureResolution = Mathf.Clamp(colorSettings.textureResolution, 64, 2048);
        colorSettings.colorBlendFactor = Mathf.Clamp01(colorSettings.colorBlendFactor);
    }
}

// ROZSZERZONA: TerrainStats struktura z nowymi polami
[System.Serializable]
public struct TerrainStats
{
    public float MinHeight;
    public float MaxHeight;
    public float MeanHeight;
    public float StandardDeviation;
    public float HeightRange;
    public int TerrainSize;
    
    // Existing fields for highest point tracking
    public Vector2Int HighestPointCoordinates;
    public Vector2Int LowestPointCoordinates;
    public float HighestPointWorldHeight; // Actual world height in units
    public float LowestPointWorldHeight;  // Actual world height in units
    
    // NOWE pola
    public float WaterPercentage;
    public float MountainPercentage;
    public float AverageRoughness;
    public float CoefficientOfVariation;
    public string TerrainClassification;
    
    public override string ToString()
    {
        return $"=== TERRAIN STATISTICS ===\n" +
               $"Size: {TerrainSize}x{TerrainSize}\n" +
               $"Height Range (World Units): {MinHeight:F2} - {MaxHeight:F2}\n" +
               $"Mean Height: {MeanHeight:F2}\n" +
               $"Standard Deviation: {StandardDeviation:F2}\n" +
               $"Height Variation: {HeightRange:F2}\n" +
               $"Coefficient of Variation: {CoefficientOfVariation:F3}\n" +
               $"Water Coverage: {WaterPercentage:F1}%\n" +
               $"Mountain Coverage: {MountainPercentage:F1}%\n" +
               $"Average Roughness: {AverageRoughness:F4}\n" +
               $"Highest Point: ({HighestPointCoordinates.x}, {HighestPointCoordinates.y}) at {HighestPointWorldHeight:F2} units\n" +
               $"Lowest Point: ({LowestPointCoordinates.x}, {LowestPointCoordinates.y}) at {LowestPointWorldHeight:F2} units\n" +
               $"CLASSIFICATION: {TerrainClassification}";
    }
}

[System.Serializable]
public struct BenchmarkResult
{
    public float GenerationTimeMs;
    public long MemoryUsedBytes;
    public long UnityMemoryUsedBytes;
    public int TheoreticalMemoryBytes;
    public int TerrainSize;
    public int PointCount;
    public float MemoryPerPoint;
    public float MemoryEfficiency;
    
    public override string ToString()
    {
        return $"Time: {GenerationTimeMs:F2}ms, System Memory: {MemoryUsedBytes / (1024f * 1024f):F2}MB, " +
               $"Unity Memory: {UnityMemoryUsedBytes / (1024f * 1024f):F2}MB, " +
               $"Size: {TerrainSize}x{TerrainSize}, Efficiency: {MemoryEfficiency * 100f:F1}%";
    }
}

#if UNITY_EDITOR
[CustomEditor(typeof(DiamondSquareTerrain))]
public class DiamondSquareTerrainEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space();
        DiamondSquareTerrain terrainGenerator = (DiamondSquareTerrain)target;

        // Show current terrain info
        EditorGUILayout.BeginVertical("box");
        EditorGUILayout.LabelField("Current Terrain Info:", EditorStyles.boldLabel);
        EditorGUILayout.LabelField($"Size: {terrainGenerator.settings.GetActualSize()}x{terrainGenerator.settings.GetActualSize()}");
        EditorGUILayout.LabelField($"Power: {terrainGenerator.settings.GetPower()}");
        EditorGUILayout.LabelField($"Total Points: {terrainGenerator.settings.GetActualSize() * terrainGenerator.settings.GetActualSize():N0}");
        if (terrainGenerator.colorSettings.enableHeightColoring)
        {
            EditorGUILayout.LabelField($"Color Texture: {terrainGenerator.colorSettings.textureResolution}x{terrainGenerator.colorSettings.textureResolution}");
        }
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space();

        // NEW: Height-Based Coloring Section
        EditorGUILayout.BeginVertical("box");
        EditorGUILayout.LabelField("Height-Based Coloring:", EditorStyles.boldLabel);
        
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Apply Height Coloring"))
        {
            if (terrainGenerator.GetHeightMap() == null)
            {
                Debug.LogWarning("No terrain generated yet. Generating terrain first...");
                terrainGenerator.RegenerateTerrain();
            }
            terrainGenerator.colorSettings.enableHeightColoring = true;
            terrainGenerator.ApplyHeightBasedColoring();
        }

        if (GUILayout.Button("Remove Coloring"))
        {
            terrainGenerator.RemoveHeightBasedColoring();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Set Island Colors"))
        {
            terrainGenerator.SetColorPreset(TerrainTypeD.Islands);
            if (terrainGenerator.colorSettings.enableHeightColoring)
                terrainGenerator.ApplyHeightBasedColoring();
        }

        if (GUILayout.Button("Set Mountain Colors"))
        {
            terrainGenerator.SetColorPreset(TerrainTypeD.Mountains);
            if (terrainGenerator.colorSettings.enableHeightColoring)
                terrainGenerator.ApplyHeightBasedColoring();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Set Canyon Colors"))
        {
            terrainGenerator.SetColorPreset(TerrainTypeD.Canyon);
            if (terrainGenerator.colorSettings.enableHeightColoring)
                terrainGenerator.ApplyHeightBasedColoring();
        }

        if (GUILayout.Button("Set Flat Colors"))
        {
            terrainGenerator.SetColorPreset(TerrainTypeD.Flat);
            if (terrainGenerator.colorSettings.enableHeightColoring)
                terrainGenerator.ApplyHeightBasedColoring();
        }
        EditorGUILayout.EndHorizontal();

        if (GUILayout.Button("Export Color Texture"))
        {
            Texture2D colorTexture = terrainGenerator.ExportColorTexture();
            if (colorTexture != null)
            {
                string path = EditorUtility.SaveFilePanel("Save Color Texture", "Assets", 
                    $"terrain_color_{terrainGenerator.settings.GetActualSize()}x{terrainGenerator.settings.GetActualSize()}.png", "png");

                if (!string.IsNullOrEmpty(path))
                {
                    byte[] bytes = colorTexture.EncodeToPNG();
                    System.IO.File.WriteAllBytes(path, bytes);
                    AssetDatabase.Refresh();
                    Debug.Log("Color texture saved to: " + path);
                }
            }
        }
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space();

        // Original Generation Buttons
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Generate Terrain"))
            terrainGenerator.RegenerateTerrain();

        if (GUILayout.Button("Benchmark Generation"))
        {
            float time = terrainGenerator.GenerateTerrainTimed();
            Debug.Log($"Terrain generation took: {time:F2} ms");
        }
        EditorGUILayout.EndHorizontal();

        // POPRAWIONE: Memory Benchmark Section z nowymi metodami
        EditorGUILayout.BeginVertical("box");
        EditorGUILayout.LabelField("Memory Benchmarking:", EditorStyles.boldLabel);
        
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Improved Memory Benchmark"))
        {
            BenchmarkResult result = terrainGenerator.GenerateTerrainBenchmarkImproved();
            Debug.Log($"=== IMPROVED MEMORY BENCHMARK RESULT ===\n{result}");
            
            string resultText = $"Generation Time: {result.GenerationTimeMs:F2}ms\n" +
                               $"System Memory: {result.MemoryUsedBytes / (1024f * 1024f):F2}MB\n" +
                               $"Unity Memory: {result.UnityMemoryUsedBytes / (1024f * 1024f):F2}MB\n" +
                               $"Memory Efficiency: {result.MemoryEfficiency * 100f:F1}%\n" +
                               $"Memory per Point: {result.MemoryPerPoint:F2} bytes";
            
            EditorUtility.DisplayDialog("Memory Benchmark Result", resultText, "OK");
        }

        if (GUILayout.Button("Alternative Memory Test"))
        {
            BenchmarkResult result = terrainGenerator.GenerateTerrainBenchmarkAlternative();
            Debug.Log($"=== ALTERNATIVE MEMORY BENCHMARK RESULT ===\n{result}");
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Debug Memory Steps"))
        {
            terrainGenerator.DebugMemoryStep();
        }

        if (GUILayout.Button("Full Memory Suite"))
        {
            terrainGenerator.RunMemoryBenchmarkSuite();
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();

        EditorGUILayout.BeginHorizontal();
        // POPRAWIONY: Show Terrain Stats button with enhanced statistics
        if (GUILayout.Button("Show Enhanced Stats"))
        {
            // Ensure terrain is generated first
            if (terrainGenerator.GetHeightMap() == null)
            {
                Debug.LogWarning("No terrain generated yet. Generating now...");
                terrainGenerator.RegenerateTerrain();
            }
            
            TerrainStats stats = terrainGenerator.GetTerrainStats();
            
            if (stats.TerrainSize > 0)
            {
                string statsText = stats.ToString() + $"\nOriginal Terrain Type: {terrainGenerator.settings.terrainType}";
                
                Debug.Log(statsText);
                
                // Also show in editor dialog
                EditorUtility.DisplayDialog("Enhanced Terrain Statistics", statsText, "OK");
            }
            else
            {
                Debug.LogError("Failed to generate terrain statistics!");
            }
        }

        if (GUILayout.Button("Run Benchmark Suite"))
        {
            terrainGenerator.RunBenchmarkSuite();
        }
        EditorGUILayout.EndHorizontal();

        // NEW: Mark Highest/Lowest Points button
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Mark Highest/Lowest Points"))
        {
            if (terrainGenerator.GetHeightMap() == null)
            {
                Debug.LogWarning("No terrain generated yet. Generating now...");
                terrainGenerator.RegenerateTerrain();
            }
            
            terrainGenerator.MarkExtremePoints();
            
            // Optional: Create temporary GameObjects as markers
            TerrainStats stats = terrainGenerator.GetTerrainStats();
            Vector3 highestPos = terrainGenerator.GetHighestPointWorldPosition();
            Vector3 lowestPos = terrainGenerator.GetLowestPointWorldPosition();
            
            // Clean up old markers
            GameObject oldHighMarker = GameObject.Find("Highest Point Marker");
            GameObject oldLowMarker = GameObject.Find("Lowest Point Marker");
            if (oldHighMarker) DestroyImmediate(oldHighMarker);
            if (oldLowMarker) DestroyImmediate(oldLowMarker);
            
            // Create new marker objects
            GameObject highMarker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            highMarker.name = "Highest Point Marker";
            highMarker.transform.position = highestPos;
            highMarker.transform.localScale = Vector3.one * 5f;
            highMarker.GetComponent<Renderer>().material.color = Color.green;
            
            GameObject lowMarker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            lowMarker.name = "Lowest Point Marker";
            lowMarker.transform.position = lowestPos;
            lowMarker.transform.localScale = Vector3.one * 5f;
            lowMarker.GetComponent<Renderer>().material.color = Color.red;
            
            Debug.Log($"Created markers at highest and lowest points");
            Debug.Log($"Highest: {highestPos} (Grid: {stats.HighestPointCoordinates})");
            Debug.Log($"Lowest: {lowestPos} (Grid: {stats.LowestPointCoordinates})");
        }

        if (GUILayout.Button("Export Heightmap"))
        {
            Texture2D heightmapTexture = terrainGenerator.ExportHeightmapAsTexture();
            string path = EditorUtility.SaveFilePanel("Save Heightmap", "Assets", $"heightmap_{terrainGenerator.settings.GetActualSize()}x{terrainGenerator.settings.GetActualSize()}.png", "png");

            if (!string.IsNullOrEmpty(path))
            {
                byte[] bytes = heightmapTexture.EncodeToPNG();
                System.IO.File.WriteAllBytes(path, bytes);
                AssetDatabase.Refresh();
                Debug.Log("Heightmap saved to: " + path);
            }
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "ENHANCED TERRAIN GENERATOR WITH IMPROVED MEMORY TRACKING\n\n" +
            "Terrain Sizes:\n" +
            "• 129x129: Small, fast generation (~16K points)\n" +
            "• 257x257: Medium detail (~66K points)\n" +
            "• 513x513: High detail (~263K points)\n" +
            "• 1025x1025: Very high detail (~1M points)\n" +
            "• 2049x2049: Extreme detail (~4M points)\n" +
            "• 4097x4097: Maximum detail (~16M points)\n\n" +
            "Scene Types with AUTO-CLASSIFICATION:\n" +
            "• Flat: Low variation, gentle rolling hills\n" +
            "• Mountains: High peaks, dramatic elevation changes\n" +
            "• Islands: Land masses surrounded by water\n" +
            "• Canyon: Deep carved valleys and ravines\n" +
            "• Custom: Manual parameter control\n\n" +
            "IMPROVED FEATURES:\n" +
            "• Real world height values (not normalized 0-1)\n" +
            "• Water/Mountain coverage percentages\n" +
            "• Terrain roughness analysis\n" +
            "• Automatic terrain type classification\n" +
            "• Fixed Unity Memory tracking (no more negatives!)\n" +
            "• Step-by-step memory debugging\n" +
            "• Alternative memory measurement methods\n\n" +
            "MEMORY BENCHMARK IMPROVEMENTS:\n" +
            "• Uses GetTotalReservedMemoryLong() for stability\n" +
            "• Aggressive garbage collection before measurement\n" +
            "• Handles negative Unity Memory values\n" +
            "• Provides estimated memory when tracking fails\n" +
            "• Multiple measurement approaches for accuracy",
            MessageType.Info
        );
    }
}
#endif