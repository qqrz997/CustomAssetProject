using AssetComponents.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[CustomEditor(typeof(MaterialColorer))]
[CanEditMultipleObjects]
[InitializeOnLoad]
public class MaterialColorerPreviewer : UnityEditor.Editor
{
    static MaterialColorerPreviewer()
    {
        EditorApplication.delayCall += RefreshAll;
        EditorSceneManager.sceneOpened += (_, _) => RefreshAll();
    }

    private static ProjectSettings Settings => ProjectSettings.GetOrCreateSettings();

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space();

        if (GUILayout.Button("Clear Preview"))
        {
            foreach (var obj in targets) ClearPreview((MaterialColorer)obj);
            SceneView.RepaintAll();
        }
    }

    public static void RefreshAll()
    {
        foreach (var colorer in Resources.FindObjectsOfTypeAll<MaterialColorer>())
        {
            if (colorer.gameObject.scene.IsValid() && colorer.gameObject.scene.isLoaded)
            {
                var color = Settings.colorScheme.ColorForType(colorer.ColorSchemeType);
                colorer.SetColor(color);
            }
        }
    }

    private static void ClearPreview(MaterialColorer colorer)
    {
        var renderer = colorer.GetComponent<MeshRenderer>();
        for (int i = 0; i < renderer.sharedMaterials.Length; i++)
            renderer.SetPropertyBlock(null, i);
        RefreshAll();
    }
}
