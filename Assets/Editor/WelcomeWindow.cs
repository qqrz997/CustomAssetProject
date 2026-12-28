using UnityEditor;
using UnityEngine;

public class WelcomeWindow : EditorWindow
{
    private bool checkingForUpdate;
    private UpdateCheckResult updateCheckResult;
    private Vector2 releaseNotesScrollPosition;
    
    public static void ShowWindow()
    {
        var window = GetWindow<WelcomeWindow>(true, "Welcome", true);
        window.minSize = new(410, 250);
        window.maxSize = new(410, 250);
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

        DrawReleaseNotes();
        DrawUpdateButton();
    }

    private void DrawReleaseNotes()
    {
        EditorGUILayout.BeginVertical("box", GUILayout.Height(87));
        releaseNotesScrollPosition = EditorGUILayout.BeginScrollView(releaseNotesScrollPosition);
        if (checkingForUpdate)
        {
            EditorGUILayout.LabelField("Checking for updates...");
        }
        else if (updateCheckResult != null)
        {
            if (updateCheckResult.updateAvailable && updateCheckResult.remoteManifest?.releaseNotes?.Length > 0)
            {
                EditorGUILayout.LabelField("Update release notes:");
                foreach (var releaseNote in updateCheckResult.remoteManifest.releaseNotes)
                    EditorGUILayout.LabelField($"• {releaseNote}", EditorStyles.wordWrappedLabel);
            }
            else if (updateCheckResult.localManifest?.releaseNotes?.Length > 0)
            {
                EditorGUILayout.LabelField("Local version release notes:");
                foreach (var releaseNote in updateCheckResult.localManifest.releaseNotes)
                    EditorGUILayout.LabelField($"• {releaseNote}", EditorStyles.wordWrappedLabel);
            }
            else
            {
                EditorGUILayout.LabelField("No release notes.");
            }
        }
        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    private void DrawUpdateButton()
    {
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
