using UnityEditor;
using UnityEngine;

public class WelcomeWindow : EditorWindow
{
    public static void ShowWindow()
    {
        var window = GetWindow<WelcomeWindow>(true, "Welcome", true);
        window.minSize = new(410, 156);
        window.maxSize = new(410, 156);
        window.Show();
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
            "Check the project's repo for updates.",
            MessageType.Info
        );

        if (GUILayout.Button("Understood", GUILayout.Height(35)))
        {
            Close();
        }
    }
}
