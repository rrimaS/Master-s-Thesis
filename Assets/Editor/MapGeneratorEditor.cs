// This script must be placed in an "Editor" folder in your Assets directory
using UnityEngine;
using UnityEditor;

[CustomEditor(typeof(MapGenerator))]
public class MapGeneratorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        MapGenerator mapGen = (MapGenerator)target;
        
        // Draw terrain preset selector with larger buttons
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Terrain Type Selection", EditorStyles.boldLabel);
        
        EditorGUILayout.BeginHorizontal();
        
        // Flat terrain button
        GUI.backgroundColor = mapGen.terrainPreset == MapGenerator.TerrainPreset.Flat ? Color.green : Color.white;
        if (GUILayout.Button("Flat Terrain", GUILayout.Height(30)))
        {
            mapGen.terrainPreset = MapGenerator.TerrainPreset.Flat;
            if (mapGen.autoUpdate)
            {
                mapGen.GenerateMap();
            }
        }
        
        // Mountain terrain button
        GUI.backgroundColor = mapGen.terrainPreset == MapGenerator.TerrainPreset.Mountain ? Color.green : Color.white;
        if (GUILayout.Button("Mountain Terrain", GUILayout.Height(30)))
        {
            mapGen.terrainPreset = MapGenerator.TerrainPreset.Mountain;
            if (mapGen.autoUpdate)
            {
                mapGen.GenerateMap();
            }
        }
        
        // Island terrain button
        GUI.backgroundColor = mapGen.terrainPreset == MapGenerator.TerrainPreset.Island ? Color.green : Color.white;
        if (GUILayout.Button("Island Terrain", GUILayout.Height(30)))
        {
            mapGen.terrainPreset = MapGenerator.TerrainPreset.Island;
            if (mapGen.autoUpdate)
            {
                mapGen.GenerateMap();
            }
        }
        
        EditorGUILayout.EndHorizontal();
        GUI.backgroundColor = Color.white;
        
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("", GUI.skin.horizontalSlider);
        EditorGUILayout.Space();
        
        // Draw default inspector
        DrawDefaultInspector();
        
        // Statistics display
        if (Application.isPlaying || mapGen.autoUpdate)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("", GUI.skin.horizontalSlider);
            EditorGUILayout.Space();
            
            EditorGUILayout.LabelField("Terrain Statistics", EditorStyles.boldLabel);
            
            // Get statistics through serialized properties
            SerializedProperty meanHeightProp = serializedObject.FindProperty("meanHeight");
            SerializedProperty stdDevProp = serializedObject.FindProperty("standardDeviation");
            SerializedProperty maxHeightProp = serializedObject.FindProperty("maxHeight");
            SerializedProperty minHeightProp = serializedObject.FindProperty("minHeight");
            SerializedProperty maxHeightPosProp = serializedObject.FindProperty("maxHeightPosition");
            
            if (meanHeightProp != null && stdDevProp != null && maxHeightProp != null && minHeightProp != null)
            {
                EditorGUI.BeginDisabledGroup(true);
                
                // Create a box for statistics
                EditorGUILayout.BeginVertical("box");
                
                EditorGUILayout.LabelField("Mean Height:", meanHeightProp.floatValue.ToString("F3"));
                EditorGUILayout.LabelField("Standard Deviation:", stdDevProp.floatValue.ToString("F3"));
                EditorGUILayout.LabelField("Maximum Height:", maxHeightProp.floatValue.ToString("F3"));
                EditorGUILayout.LabelField("Minimum Height:", minHeightProp.floatValue.ToString("F3"));
                EditorGUILayout.LabelField("Height Range:", (maxHeightProp.floatValue - minHeightProp.floatValue).ToString("F3"));
                
                if (maxHeightPosProp != null)
                {
                    Vector2Int pos = maxHeightPosProp.vector2IntValue;
                    EditorGUILayout.LabelField("Max Height Position:", $"({pos.x}, {pos.y})");
                }
                
                EditorGUILayout.EndVertical();
                
                // Visual height distribution bar
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Height Distribution:");
                
                float normalizedMean = meanHeightProp.floatValue;
                float normalizedStdDev = stdDevProp.floatValue;
                
                // Draw a simple visualization bar
                Rect rect = GUILayoutUtility.GetRect(18, 18, "TextField");
                EditorGUI.DrawRect(rect, Color.gray);
                
                // Draw mean indicator
                float meanPos = rect.x + (normalizedMean * rect.width);
                EditorGUI.DrawRect(new Rect(meanPos - 1, rect.y, 2, rect.height), Color.yellow);
                
                // Draw std dev range
                float stdStart = Mathf.Max(0, normalizedMean - normalizedStdDev);
                float stdEnd = Mathf.Min(1, normalizedMean + normalizedStdDev);
                Rect stdRect = new Rect(
                    rect.x + (stdStart * rect.width),
                    rect.y + rect.height * 0.25f,
                    (stdEnd - stdStart) * rect.width,
                    rect.height * 0.5f
                );
                EditorGUI.DrawRect(stdRect, new Color(0, 1, 0, 0.3f));
                
                EditorGUI.EndDisabledGroup();
            }
        }
        
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("", GUI.skin.horizontalSlider);
        EditorGUILayout.Space();
        
        // Generate button
        GUI.backgroundColor = Color.cyan;
        if (GUILayout.Button("Generate Terrain", GUILayout.Height(40)))
        {
            mapGen.GenerateMap();
        }
        GUI.backgroundColor = Color.white;
        
        // Auto-update in edit mode
        if (mapGen.autoUpdate)
        {
            mapGen.GenerateMap();
        }
    }
}