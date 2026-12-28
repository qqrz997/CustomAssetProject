using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using Debug = UnityEngine.Debug;

public class BeatSaberLauncher
{
    private static ProjectSettings Settings => ProjectSettings.GetOrCreateSettings();

    private static Process console;
    
    public static void TryStartBeatSaber()
    {
        try
        {
            if (console is { HasExited: false })
            {
                DisplayError("BeatSaber is already running");
                return;
            }
            
            if (string.IsNullOrEmpty(Settings.beatSaberPath))
            {
                DisplayError("Please set the Beat Saber path");
                return;
            }
            
            var beatSaberExe = new FileInfo(Path.Combine(Settings.beatSaberPath, "Beat Saber.exe"));
            if (!beatSaberExe.Exists)
            {
                DisplayError("Beat Saber.exe not found at given path.");
                return;
            }

            if (LaunchExe() == null)
            {
                DisplayError("Could not start BeatSaber, failed to create process");
            }
        }
        catch (Exception e)
        {
            Debug.LogError("Could not start BeatSaber");
            Debug.LogException(e);
            DisplayError($"Encountered a problem: {e.GetType().Name}, check console");
        }
    }

    private static Process LaunchExe()
    {
        // Start the debug console first
        console = Process.Start("cmd.exe");
        if (console is null)
        {
            throw new("Failed to start console process");
        }
        
        var beatSaber = Process.Start(new ProcessStartInfo {
            FileName = Path.Combine(Settings.beatSaberPath, "Beat Saber.exe"),
            WorkingDirectory = Settings.beatSaberPath,
            ArgumentList = { "--no-yeet", "--verbose", $"{console.Id}" ,"fpfc", "--auto_play" },
            UseShellExecute = false,
            CreateNoWindow = false,
            Environment = {
                { "SteamAppId", "620980" },
                { "SteamGameId", "620980" },
                { "SteamOverlayGameId", "620980" }
            }
        });

        if (beatSaber is not null) return beatSaber;
        
        console.Kill();
        console.Dispose();
        throw new("Failed to start Beat Saber process");
    }
    
    private static void DisplayError(string error)
    {
        EditorUtility.DisplayDialog("Launch Failed", error, "OK");
    }
}
