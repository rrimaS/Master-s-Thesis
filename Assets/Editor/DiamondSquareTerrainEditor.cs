using UnityEngine;
using UnityEditor;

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
