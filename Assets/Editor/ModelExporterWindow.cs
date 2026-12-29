using System.Collections.Generic;
using AssetComponents.Components.Notes;
using Editor.Extensions;
using Editor.Models;
using AssetComponents.Components.Sabers;
using Editor.Common;
using UnityEditor;
using UnityEngine;

public class ModelExporterWindow : EditorWindow
{
    private static ProjectSettings Settings => ProjectSettings.GetOrCreateSettings();
    
    private readonly List<IExportableAsset> assets = new();
    private Vector2 scrollPosition = Vector2.zero;
    private bool isExporting;
    private bool exportClicked;

    [MenuItem("Window/BS Asset Project/Exporter", priority = 51)]
    public static void ShowWindow()
    {
        GetWindow<ModelExporterWindow>(false, "Exporter");
    }
    
    private void OnFocus()
    {
        if (isExporting) return;
        assets.Clear();
        
        foreach (var saber in FindObjectsByType<SaberDescriptor>(FindObjectsSortMode.None))
            if (saber) assets.Add(new ExportableSaber(saber));

        foreach (var note in FindObjectsByType<NoteDescriptor>(FindObjectsSortMode.None))
            if (note) assets.Add(new ExportableNote(note));
    }
    
    private void OnGUI()
    {
        var isPathValid = Settings.BeatSaberDirValid();
        if (!isPathValid)
        {
            EditorGUILayout.HelpBox("Beat Saber Path is invalid\nPlease adjust the settings", MessageType.Warning);
            GUILayout.Space(10);
            if (UITools.Button("Settings", 25, Color.HSVToRGB(0.1f, 0.15f, 1)))
                SettingsService.OpenProjectSettings("Project/BS Model Toolkit");
        }

        EditorGUI.BeginDisabledGroup(!isPathValid);
        GUILayout.Space(10);

        if (assets is not { Count: > 0 })
        {
            UITools.CenterHeader("There aren't any sabers in the scene", Color.yellow);
            if (GUILayout.Button("Create saber using Saber Tools", GUILayout.Height(25)))
                SaberTools.OpenSaberTools();
            EditorGUI.EndDisabledGroup();
            return;
        }

        scrollPosition = GUILayout.BeginScrollView(scrollPosition, false, false);
        foreach (var asset in assets)
        {
            DrawSaberExportBox(asset);
        }
        EditorGUILayout.EndScrollView();
        EditorGUI.EndDisabledGroup();
    }

    private void DrawSaberExportBox(IExportableAsset asset)
    {
        UITools.CenterHeader(asset.ObjectName, Color.white);
        GUILayout.BeginVertical("box");
        
        if (!asset.GameObject)
        {
            UITools.BoldLabel($"Couldn't find saber object. Exporter needs to refresh.", ValidationMessage.ErrorColor);
            GUILayout.EndVertical();
            return;
        }

        var isWarning = false;
        foreach (var (message, color) in asset.Validate())
        {
            isWarning = true;
            UITools.BoldLabel(message, color);
        }
            
        GUILayout.Space(5);
        GUILayout.Label($"Export \"{asset.AssetName}\" by \"{asset.Author}\"");
            
        GUILayout.Space(5);
        if (GUILayout.Button("Select"))
            Selection.activeGameObject = asset.GameObject;

        EditorGUI.BeginDisabledGroup(!asset.IsReadyForExport);
        GUI.color = !asset.IsReadyForExport ? ValidationMessage.ErrorColor
            : isWarning ? ValidationMessage.WarningColor
            : ValidationMessage.SuccessColor;
        if (GUILayout.Button("Export", GUILayout.Height(25)))
        {
            exportClicked = true;
        }
        GUI.color = Color.white;

        EditorGUI.EndDisabledGroup();
        GUILayout.EndVertical();

        if (!isExporting && exportClicked)
        {
            isExporting = true;
            exportClicked = false;
            ModelExporter.ExportAsset(asset, onComplete: () => isExporting = false);
        }
    }
}