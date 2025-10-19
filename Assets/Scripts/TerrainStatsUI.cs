using UnityEngine;
using UnityEngine.UI;
using System.Collections;

public class TerrainStatsUI : MonoBehaviour
{
    [Header("UI References")]
    public Text terrainTypeText;
    public Text mapSizeText;
    public Text meanHeightText;
    public Text stdDeviationText;
    public Text maxHeightText;
    public Text minHeightText;
    public Text maxPositionText;
    public Text heightRangeText;
    public Text generationTimeText;
    
    [Header("Settings")]
    public MapGenerator mapGenerator;
    public bool showStats = true;
    public KeyCode toggleKey = KeyCode.Tab;
    
    private Canvas statsCanvas;
    
    void Start()
    {
        // Find MapGenerator if not assigned
        if (mapGenerator == null)
        {
            mapGenerator = FindObjectOfType<MapGenerator>();
        }
        
        // Get or create canvas
        statsCanvas = GetComponent<Canvas>();
        if (statsCanvas == null)
        {
            CreateStatsUI();
        }
        
        // Initial update
        UpdateStats();
    }
    
    void Update()
    {
        // Toggle stats display
        if (Input.GetKeyDown(toggleKey))
        {
            showStats = !showStats;
            if (statsCanvas != null)
            {
                statsCanvas.gameObject.SetActive(showStats);
            }
        }
        
        // Update stats on key press
        if (Input.GetKeyDown(KeyCode.G))
        {
            if (mapGenerator != null)
            {
                mapGenerator.GenerateMap();
                UpdateStats();
            }
        }
        
        // Switch terrain types with number keys
        if (Input.GetKeyDown(KeyCode.Alpha1))
        {
            SetTerrainType(MapGenerator.TerrainPreset.Flat);
        }
        else if (Input.GetKeyDown(KeyCode.Alpha2))
        {
            SetTerrainType(MapGenerator.TerrainPreset.Mountain);
        }
        else if (Input.GetKeyDown(KeyCode.Alpha3))
        {
            SetTerrainType(MapGenerator.TerrainPreset.Island);
        }
        
        // Switch map sizes with function keys
        if (Input.GetKeyDown(KeyCode.F1))
        {
            SetMapSize(MapGenerator.MapSizePreset.Small_512x512);
        }
        else if (Input.GetKeyDown(KeyCode.F2))
        {
            SetMapSize(MapGenerator.MapSizePreset.Medium_1024x1024);
        }
        else if (Input.GetKeyDown(KeyCode.F3))
        {
            SetMapSize(MapGenerator.MapSizePreset.Large_2048x2048);
        }
        else if (Input.GetKeyDown(KeyCode.F4))
        {
            SetMapSize(MapGenerator.MapSizePreset.Huge_4096x4096);
        }
        else if (Input.GetKeyDown(KeyCode.F5))
        {
            SetMapSize(MapGenerator.MapSizePreset.Custom);
        }
    }
    
    void SetTerrainType(MapGenerator.TerrainPreset preset)
    {
        if (mapGenerator != null)
        {
            mapGenerator.terrainPreset = preset;
            mapGenerator.GenerateMap();
            UpdateStats();
        }
    }
    
    void SetMapSize(MapGenerator.MapSizePreset sizePreset)
    {
        if (mapGenerator != null)
        {
            mapGenerator.SetMapSize(sizePreset);
            mapGenerator.GenerateMap();
            UpdateStats();
        }
    }
    
    public void UpdateStats()
    {
        if (mapGenerator == null) return;
        
        var stats = mapGenerator.GetStatistics();
        
        if (terrainTypeText != null)
            terrainTypeText.text = $"Terrain Type: {mapGenerator.terrainPreset}";
        
        if (mapSizeText != null)
            mapSizeText.text = $"Map Size: {mapGenerator.mapWidth}x{mapGenerator.mapHeight}";
            
        if (meanHeightText != null)
            meanHeightText.text = $"Mean Height: {stats.meanHeight:F3}";
            
        if (stdDeviationText != null)
            stdDeviationText.text = $"Std Deviation: {stats.standardDeviation:F3}";
            
        if (maxHeightText != null)
            maxHeightText.text = $"Max Height: {stats.maxHeight:F3}";
            
        if (minHeightText != null)
            minHeightText.text = $"Min Height: {stats.minHeight:F3}";
            
        if (maxPositionText != null)
            maxPositionText.text = $"Max Position: ({stats.maxHeightPosition.x}, {stats.maxHeightPosition.y})";
            
        if (heightRangeText != null)
            heightRangeText.text = $"Height Range: {(stats.maxHeight - stats.minHeight):F3}";
        
        if (generationTimeText != null)
            generationTimeText.text = $"Generation Time: {stats.generationTimeMs:F2} ms";
    }
    
    void CreateStatsUI()
    {
        // Create Canvas
        GameObject canvasObj = new GameObject("Stats Canvas");
        canvasObj.transform.SetParent(transform);
        statsCanvas = canvasObj.AddComponent<Canvas>();
        statsCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvasObj.AddComponent<CanvasScaler>();
        canvasObj.AddComponent<GraphicRaycaster>();
        
        // Create background panel
        GameObject panelObj = new GameObject("Stats Panel");
        panelObj.transform.SetParent(canvasObj.transform);
        RectTransform panelRect = panelObj.AddComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0, 1);
        panelRect.anchorMax = new Vector2(0, 1);
        panelRect.pivot = new Vector2(0, 1);
        panelRect.anchoredPosition = new Vector2(10, -10);
        panelRect.sizeDelta = new Vector2(320, 320);
        
        Image panelImage = panelObj.AddComponent<Image>();
        panelImage.color = new Color(0, 0, 0, 0.8f);
        
        // Create vertical layout group
        VerticalLayoutGroup layoutGroup = panelObj.AddComponent<VerticalLayoutGroup>();
        layoutGroup.padding = new RectOffset(10, 10, 10, 10);
        layoutGroup.spacing = 5;
        layoutGroup.childForceExpandWidth = true;
        layoutGroup.childForceExpandHeight = false;
        
        // Create title
        CreateTextElement("TERRAIN STATISTICS", panelObj.transform, 18, FontStyle.Bold, ref terrainTypeText);
        
        // Create separator
        GameObject separator = new GameObject("Separator");
        separator.transform.SetParent(panelObj.transform);
        RectTransform sepRect = separator.AddComponent<RectTransform>();
        sepRect.sizeDelta = new Vector2(0, 2);
        Image sepImage = separator.AddComponent<Image>();
        sepImage.color = Color.white;
        
        // Create stat texts
        CreateTextElement("Terrain Type: ", panelObj.transform, 14, FontStyle.Normal, ref terrainTypeText);
        CreateTextElement("Map Size: ", panelObj.transform, 14, FontStyle.Normal, ref mapSizeText);
        CreateTextElement("Mean Height: ", panelObj.transform, 14, FontStyle.Normal, ref meanHeightText);
        CreateTextElement("Std Deviation: ", panelObj.transform, 14, FontStyle.Normal, ref stdDeviationText);
        CreateTextElement("Max Height: ", panelObj.transform, 14, FontStyle.Normal, ref maxHeightText);
        CreateTextElement("Min Height: ", panelObj.transform, 14, FontStyle.Normal, ref minHeightText);
        CreateTextElement("Max Position: ", panelObj.transform, 14, FontStyle.Normal, ref maxPositionText);
        CreateTextElement("Height Range: ", panelObj.transform, 14, FontStyle.Normal, ref heightRangeText);
        CreateTextElement("Generation Time: ", panelObj.transform, 14, FontStyle.Normal, ref generationTimeText);
        
        // Create controls info
        GameObject controlsObj = new GameObject("Controls");
        controlsObj.transform.SetParent(panelObj.transform);
        Text controlsText = controlsObj.AddComponent<Text>();
        controlsText.text = "\nControls:\n[Tab] Toggle Stats\n[G] Generate New\n[1-3] Change Terrain Type\n[F1-F4] Map Sizes (512-4096)\n[F5] Custom Size";
        controlsText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        controlsText.fontSize = 12;
        controlsText.color = new Color(0.8f, 0.8f, 0.8f);
    }
    
    void CreateTextElement(string defaultText, Transform parent, int fontSize, FontStyle fontStyle, ref Text textRef)
    {
        GameObject textObj = new GameObject(defaultText);
        textObj.transform.SetParent(parent);
        textRef = textObj.AddComponent<Text>();
        textRef.text = defaultText;
        textRef.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        textRef.fontSize = fontSize;
        textRef.fontStyle = fontStyle;
        textRef.color = Color.white;
    }
}