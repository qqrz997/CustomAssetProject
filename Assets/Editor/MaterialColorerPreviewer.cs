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
        EditorGUI.BeginChangeCheck();
        DrawDefaultInspector();

        if (EditorGUI.EndChangeCheck())
        {
            foreach (var obj in targets) ApplyPreview((MaterialColorer)obj);
            SceneView.RepaintAll();
        }
    }

    public static void RefreshAll()
    {
        foreach (var colorer in Resources.FindObjectsOfTypeAll<MaterialColorer>())
        {
            if (colorer != null
                && colorer.gameObject.scene.IsValid()
                && colorer.gameObject.scene.isLoaded)
                ApplyPreview(colorer);
        }
        SceneView.RepaintAll();
    }

    private static void ApplyPreview(MaterialColorer colorer)
    {
        if (colorer == null) return;
        var color = Settings.colorScheme.ColorForType(colorer.ColorSchemeType);
        colorer.SetColor(color);
    }
}
