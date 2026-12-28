using UnityEditor;

[InitializeOnLoad]
public class Welcome
{
    private const string WelcomeKey = "CustomAssetProject_DidShowWelcome";

    static Welcome()
    {
        EditorApplication.delayCall -= ShowWelcome;
        EditorApplication.delayCall += ShowWelcome;
    }

    [MenuItem("Window/BS Asset Project/Show Welcome")]
    private static void ShowWelcome()
    {
        WelcomeWindow.ShowWindow();
        if (EditorApplication.isCompiling 
            || EditorApplication.isUpdating 
            || SessionState.GetBool(WelcomeKey, false)) return;
        
        SessionState.SetBool(WelcomeKey, true);
    }
}
