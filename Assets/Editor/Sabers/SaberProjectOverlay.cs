using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine.UIElements;

[Overlay(typeof(SceneView), "AssetProject", defaultDisplay = true, defaultDockZone = DockZone.LeftColumn,
    defaultDockPosition = DockPosition.Bottom )]
public class SaberProjectOverlay : Overlay
{
    public override VisualElement CreatePanelContent()
    {
        var root = new VisualElement {
            style = {
                flexDirection = FlexDirection.Column,
                paddingLeft = 2,
                paddingRight = 2,
                paddingTop = 2,
                paddingBottom = 2
            }
        };

        root.AddButton("Settings", ProjectSettings.OpenSettingsScreen, true, true);
        root.AddSpacer();
        root.AddButton("Saber Tools", SaberTools.OpenSaberTools, true);
        root.AddButton("Note Tools", NoteTools.OpenNoteTools, false, true);
        root.AddSpacer();
        root.AddButton("Exporter", ModelExporterWindow.ShowWindow, true);
        root.AddButton("Run Beat Saber", BeatSaberLauncher.TryStartBeatSaber, false, true);

        return root;
    }
}
