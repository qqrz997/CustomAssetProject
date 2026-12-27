using System;
using UnityEditor;
using UnityEngine;

public class WelcomeWindow : EditorWindow
{
    private bool checkingForUpdate;
    private UpdateCheckResult updateCheckResult;
    
    public static void ShowWindow()
    {
        var window = GetWindow<WelcomeWindow>(true, "Welcome", true);
        window.minSize = new(410, 156);
        window.maxSize = new(410, 156);
        window.Show();
    }

    private void OnEnable() => CheckForUpdates();

    private async void CheckForUpdates()
    {
        checkingForUpdate = true;
        updateCheckResult = null;
        Repaint();

        updateCheckResult = await UpdateInstaller.CheckForUpdateAsync();

        checkingForUpdate = false;
        Repaint();
    }

    private void OnGUI()
    {
        GUILayout.Space(5);
        GUILayout.Label(
            "<color=#FAA>Beat</color> <color=#AFF>Saber</color> Custom Asset Project",
            new GUIStyle(EditorStyles.boldLabel) {
                fontSize = 20,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            }
        );
        GUILayout.Space(5);
        
        EditorGUILayout.HelpBox(
            "To access tools go to Window (Alt + W) > BS Asset Project.\n\n" +
            "This version of the project is a work in progress.\n" +
            "Support for all types of custom assets is not complete.\n\n" +
            "The project will automatically check for updates.",
            MessageType.Info
        );
        
        using (new EditorGUI.DisabledScope(checkingForUpdate))
        {
            var buttonLabel = (checkingForUpdate, updateCheckResult) switch
            {
                (true, _) => "Checking for updates...",
                (_, {success: true, updateAvailable: true}) => "<color=#BBF>Update detected, click to start update",
                (_, {success: false}) => "<color=#F88>Failed to check for update",
                _ => "<color=#BFB>Project is fully up-to-date"
            };

            if (GUILayout.Button(buttonLabel, new GUIStyle(GUI.skin.button) { richText = true }, GUILayout.Height(35)))
            {
                if (updateCheckResult is { success: true, updateAvailable: true })
                {
                    UpdateInstaller.InstallUpdate();
                }
                else
                {
                    Close();
                }
            }
        }
    }
}
