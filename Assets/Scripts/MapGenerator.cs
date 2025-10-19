using System;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.AI;
using System.Linq;
using System.Diagnostics;
using Debug = UnityEngine.Debug;

public class MapGenerator : MonoBehaviour
{
    public enum DrawMode {NoiseMap, colorMap, Mesh}
    public DrawMode drawMode;
    
    // New terrain type enum
    public enum TerrainPreset {Flat, Mountain, Island}
    public TerrainPreset terrainPreset = TerrainPreset.Mountain;
    
    public int mapWidth;
    public int mapHeight;
    public float noiseScale;

    public int octaves;
    [Range(0, 1)]
    public float persistance;
    public float lacunarity;
    public int seed;
    public Vector2 offset;

    public float meshHeightMultiplier;
    public AnimationCurve meshHeightCurve;

    public bool autoUpdate;
    public TerrainType[] regions;
    
    // Statistics display (public for manual editing if needed)
    [Header("Terrain Statistics")]
    public float meanHeight;
    public float standardDeviation;
    public float maxHeight;
    public float minHeight;
    public Vector2Int maxHeightPosition;
    
    [Header("Performance Statistics")]
    public float lastGenerationTime;  // Time in milliseconds
    
    [Header("Manual Preset Override")]
    public bool useManualSettings = false;
    
    [Header("Terrain Modification Controls")]
    [Range(0f, 2f)]
    public float flatteningIntensity = 1f;  // For flat terrain
    [Range(0.5f, 3f)]
    public float mountainExponent = 1.5f;   // For mountain terrain
    [Range(0f, 5f)]
    public float islandFalloffPower = 2f;   // For island terrain
    [Range(0f, 1f)]
    public float terrainModificationStrength = 1f; // Overall modification strength
    
    [Header("Island Specific Controls")]
    [Range(0f, 1f)]
    public float islandBaseHeight = 0.3f;   // Minimum height for island above water
    [Range(0f, 2f)]
    public float islandHeightBoost = 1.2f;  // Multiplier for island elevation
    [Range(0f, 1f)]
    public float islandWaterLevel = 0.1f;   // Water level threshold

    public void GenerateMap()
    {
        // Start timing using System.Diagnostics.Stopwatch for high precision
        Stopwatch stopwatch = new Stopwatch();
        stopwatch.Start();
        
        // Apply terrain preset settings only if not using manual settings
        if (!useManualSettings)
        {
            ApplyTerrainPreset();
        }
        
        float[,] noiseMap = Noise.GenerateNoiseMap(mapWidth, mapHeight, seed, noiseScale, octaves, persistance, lacunarity, offset);
        
        // Apply terrain-specific modifications
        noiseMap = ApplyTerrainModifications(noiseMap);
        
        // Calculate statistics
        CalculateStatistics(noiseMap);

        Color[] colorMap = new Color[mapWidth * mapHeight];

        for (int y = 0; y < mapHeight; y++)
        {
            for (int x = 0; x < mapWidth; x++)
            {
                float currentHeight = noiseMap[x, y];
                for (int i = 0; i < regions.Length; i++)
                {
                    if (currentHeight <= regions[i].height)
                    {
                        colorMap[y * mapWidth + x] = regions[i].color;
                        break;
                    }
                }
            }
        }

        MapDisplay display = FindAnyObjectByType<MapDisplay>();
        if (drawMode == DrawMode.NoiseMap)
        {
            display.DrawTexture(TextureGenerator.TextureFromHeightMap(noiseMap));
        }
        else if (drawMode == DrawMode.colorMap)
        {
            display.DrawTexture(TextureGenerator.TextureFromColorMap(colorMap, mapHeight, mapHeight));
        }
        else if (drawMode == DrawMode.Mesh)
        {
            display.DrawMesh(MeshGenerator.GenerateTerrainMesh(noiseMap, meshHeightMultiplier, meshHeightCurve), 
                           TextureGenerator.TextureFromColorMap(colorMap, mapHeight, mapHeight));
        }
        
        // Stop timing and calculate elapsed time in milliseconds
        stopwatch.Stop();
        lastGenerationTime = (float)stopwatch.Elapsed.TotalMilliseconds;
        
        // Log generation time with 2 decimal places
        Debug.Log($"Terrain generation completed in: {lastGenerationTime:F2} ms");
        Debug.Log($"Map size: {mapWidth}x{mapHeight} ({mapWidth * mapHeight:N0} vertices)");
    }
    
    // Public method to force apply preset values
    public void ForceApplyPreset()
    {
        useManualSettings = false;
        ApplyTerrainPreset();
        useManualSettings = true;
    }
    
    void ApplyTerrainPreset()
    {
        // Only apply preset values if not using manual settings
        if (useManualSettings)
            return;
            
        switch(terrainPreset)
        {
            case TerrainPreset.Flat:
                noiseScale = 50f;
                octaves = 2;
                persistance = 0.3f;
                lacunarity = 2f;
                meshHeightMultiplier = 5f;
                
                // Setup flat terrain curve
                meshHeightCurve = new AnimationCurve();
                meshHeightCurve.AddKey(0f, 0f);
                meshHeightCurve.AddKey(0.3f, 0.05f);
                meshHeightCurve.AddKey(0.7f, 0.1f);
                meshHeightCurve.AddKey(1f, 0.15f);
                break;
                
            case TerrainPreset.Mountain:
                noiseScale = 30f;
                octaves = 5;
                persistance = 0.5f;
                lacunarity = 2.5f;
                meshHeightMultiplier = 40f;
                
                // Setup mountain terrain curve
                meshHeightCurve = new AnimationCurve();
                meshHeightCurve.AddKey(0f, 0f);
                meshHeightCurve.AddKey(0.2f, 0.1f);
                meshHeightCurve.AddKey(0.5f, 0.4f);
                meshHeightCurve.AddKey(0.8f, 0.8f);
                meshHeightCurve.AddKey(1f, 1f);
                break;
                
            case TerrainPreset.Island:
                noiseScale = 40f;
                octaves = 4;
                persistance = 0.4f;
                lacunarity = 2.2f;
                meshHeightMultiplier = 25f;
                
                // Setup island terrain curve - more dramatic elevation
                meshHeightCurve = new AnimationCurve();
                meshHeightCurve.AddKey(0f, 0f);
                meshHeightCurve.AddKey(0.05f, 0.02f);  // Ocean floor
                meshHeightCurve.AddKey(0.1f, 0.05f);   // Beach level
                meshHeightCurve.AddKey(0.3f, 0.3f);    // Coastal rise
                meshHeightCurve.AddKey(0.5f, 0.6f);    // Mid elevation
                meshHeightCurve.AddKey(0.7f, 0.8f);    // Hills
                meshHeightCurve.AddKey(1f, 1f);        // Peak
                
                // Set default island parameters
                islandBaseHeight = 0.3f;
                islandHeightBoost = 1.2f;
                islandWaterLevel = 0.1f;
                islandFalloffPower = 1.5f;
                break;
        }
    }
    
    float[,] ApplyTerrainModifications(float[,] noiseMap)
    {
        float[,] modifiedMap = new float[mapWidth, mapHeight];
        
        switch(terrainPreset)
        {
            case TerrainPreset.Flat:
                // Flatten the terrain by reducing height variations
                for (int y = 0; y < mapHeight; y++)
                {
                    for (int x = 0; x < mapWidth; x++)
                    {
                        float height = noiseMap[x, y];
                        // Compress height values towards middle with adjustable intensity
                        float flattenedHeight = 0.4f + (height * 0.2f * flatteningIntensity);
                        modifiedMap[x, y] = Mathf.Lerp(height, flattenedHeight, terrainModificationStrength);
                    }
                }
                break;
                
            case TerrainPreset.Mountain:
                // Enhance peaks and valleys
                for (int y = 0; y < mapHeight; y++)
                {
                    for (int x = 0; x < mapWidth; x++)
                    {
                        float height = noiseMap[x, y];
                        // Exaggerate heights for more dramatic mountains with adjustable exponent
                        float mountainHeight = Mathf.Pow(height, mountainExponent);
                        modifiedMap[x, y] = Mathf.Lerp(height, mountainHeight, terrainModificationStrength);
                    }
                }
                break;
                
            case TerrainPreset.Island:
                // Create island shape with falloff from center
                float halfWidth = mapWidth / 2f;
                float halfHeight = mapHeight / 2f;
                float maxDistance = Mathf.Min(halfWidth, halfHeight);
                
                for (int y = 0; y < mapHeight; y++)
                {
                    for (int x = 0; x < mapWidth; x++)
                    {
                        float height = noiseMap[x, y];
                        
                        // Calculate distance from center
                        float distX = (x - halfWidth) / halfWidth;
                        float distY = (y - halfHeight) / halfHeight;
                        float distance = Mathf.Sqrt(distX * distX + distY * distY);
                        
                        // Create island falloff with adjustable power
                        float falloff = Mathf.Max(0, 1f - distance);
                        falloff = Mathf.Pow(falloff, islandFalloffPower);
                        
                        // Add base height to keep island elevated
                        float islandHeight;
                        if (falloff > islandWaterLevel)
                        {
                            // Above water - create elevated island
                            float elevatedHeight = islandBaseHeight + (height * islandHeightBoost);
                            islandHeight = elevatedHeight * falloff;
                            
                            // Ensure minimum height for land areas
                            if (falloff > 0.3f)
                            {
                                islandHeight = Mathf.Max(islandHeight, islandBaseHeight);
                            }
                        }
                        else
                        {
                            // Below water level - create ocean floor
                            islandHeight = height * 0.05f * falloff;
                        }
                        
                        modifiedMap[x, y] = Mathf.Lerp(height, islandHeight, terrainModificationStrength);
                    }
                }
                break;
                
            default:
                return noiseMap;
        }
        
        return modifiedMap;
    }
    
public enum MapSizePreset
{
    Small_512x512,
    Medium_1024x1024,
    Large_2048x2048,
    Huge_4096x4096,
    Custom
}

public void SetMapSize(MapSizePreset preset)
{
    switch (preset)
    {
        case MapSizePreset.Small_512x512:
            mapWidth = 512;
            mapHeight = 512;
            break;
        case MapSizePreset.Medium_1024x1024:
            mapWidth = 1024;
            mapHeight = 1024;
            break;
        case MapSizePreset.Large_2048x2048:
            mapWidth = 2048;
            mapHeight = 2048;
            break;
        case MapSizePreset.Huge_4096x4096:
            mapWidth = 4096;
            mapHeight = 4096;
            break;
        case MapSizePreset.Custom:
            // Keep user-set width & height
            break;
    }
}


    void CalculateStatistics(float[,] heightMap)
    {
        float sum = 0f;
        maxHeight = float.MinValue;
        minHeight = float.MaxValue;
        maxHeightPosition = Vector2Int.zero;
        
        // First pass: calculate mean, min, max
        for (int y = 0; y < mapHeight; y++)
        {
            for (int x = 0; x < mapWidth; x++)
            {
                float height = heightMap[x, y];
                sum += height;
                
                if (height > maxHeight)
                {
                    maxHeight = height;
                    maxHeightPosition = new Vector2Int(x, y);
                }
                
                if (height < minHeight)
                {
                    minHeight = height;
                }
            }
        }
        
        int totalPoints = mapWidth * mapHeight;
        meanHeight = sum / totalPoints;
        
        // Second pass: calculate standard deviation
        float sumSquaredDifferences = 0f;
        for (int y = 0; y < mapHeight; y++)
        {
            for (int x = 0; x < mapWidth; x++)
            {
                float difference = heightMap[x, y] - meanHeight;
                sumSquaredDifferences += difference * difference;
            }
        }
        
        standardDeviation = Mathf.Sqrt(sumSquaredDifferences / totalPoints);
        
        // Log statistics with generation time
        Debug.Log($"Terrain Statistics for {terrainPreset}:");
        Debug.Log($"Mean Height: {meanHeight:F3}");
        Debug.Log($"Standard Deviation: {standardDeviation:F3}");
        Debug.Log($"Max Height: {maxHeight:F3} at position ({maxHeightPosition.x}, {maxHeightPosition.y})");
        Debug.Log($"Min Height: {minHeight:F3}");
        Debug.Log($"Height Range: {(maxHeight - minHeight):F3}");
    }

    void OnValidate()
    {
        if (mapWidth < 1)
        {
            mapWidth = 1;
        }

        if (mapHeight < 1)
        {
            mapHeight = 1;
        }

        if (lacunarity < 1)
        {
            lacunarity = 1;
        }

        if (octaves < 0)
        {
            octaves = 0;
        }
    }
    
    // Method to get statistics for external use
    public TerrainStatistics GetStatistics()
    {
        return new TerrainStatistics
        {
            meanHeight = this.meanHeight,
            standardDeviation = this.standardDeviation,
            maxHeight = this.maxHeight,
            minHeight = this.minHeight,
            maxHeightPosition = this.maxHeightPosition,
            generationTimeMs = this.lastGenerationTime
        };
    }
}

[System.Serializable]
public struct TerrainType
{
    public string name;
    public float height;
    public Color color;
}

[System.Serializable]
public struct TerrainStatistics
{
    public float meanHeight;
    public float standardDeviation;
    public float maxHeight;
    public float minHeight;
    public Vector2Int maxHeightPosition;
    public float generationTimeMs;  // Added generation time in milliseconds
}