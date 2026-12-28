using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

public class UpdateManifestGenerator : EditorWindow
{
    private const string ManifestFileName = "update-manifest.json";

    private SerializedObject serializedObject;
    private string version = "1.0.0";
    [SerializeField] private List<string> releaseNotes = new();
    private SerializedProperty releaseNotesProperty;

    [MenuItem("Tools/BS Asset Project/Generate Update Manifest")]
    public static void OpenWindow()
    {
        GetWindow<UpdateManifestGenerator>("Manifest Generator");
    }

    private void OnEnable()
    {
        serializedObject = new(this);
        releaseNotesProperty = serializedObject.FindProperty(nameof(releaseNotes));
    }

    private void OnGUI()
    {
        serializedObject.Update();
        
        version = EditorGUILayout.TextField("Project Version", version);

        UITools.List(releaseNotes);
        
        GUILayout.Space(5);

        if (GUILayout.Button("Generate Manifest", GUILayout.Height(35)))
        {
            GenerateManifest();
        }
        
        serializedObject.ApplyModifiedProperties();
    }

    private void GenerateManifest()
    {
        if (!UpdaterUtils.IsValidVersion(version))
        {
            EditorUtility.DisplayDialog(
                "Invalid Version",
                "Please enter a valid version number, e.g. 1.0.0.",
                "OK");
            return;
        }

        var projectRoot = Directory.GetParent(Application.dataPath)?.FullName
                          ?? throw new("Couldn't get project directory");
        
        var outputPath = Path.Combine(projectRoot, ManifestFileName);

        if (File.Exists(outputPath))
        {
            if (!EditorUtility.DisplayDialog(
                "Overwrite Manifest?",
                "An existing manifest was found. Replace it?",
                "Overwrite",
                "Cancel"))
            {
                return;
            }
        }

        try
        {
            // Get all files tracked by Git
            var gitOutput = RunGit(projectRoot, "ls-files -z");
            var trackedFiles = gitOutput.Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
            var files = new List<ManifestFile>();

            foreach (var relativePath in trackedFiles)
            {
                // The manifest must not contain itself
                if (relativePath == ManifestFileName) continue;
                if (IsExcluded(relativePath)) continue;

                var fullPath = Path.GetFullPath(
                    Path.Combine(projectRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));

                // Prevent paths escaping the project directory
                var rootPrefix = Path
                    .GetFullPath(projectRoot)
                    .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

                if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    throw new("Invalid file path: " + relativePath);
                }

                // A tracked file should exist
                if (!File.Exists(fullPath))
                {
                    throw new("Tracked file is missing: " + relativePath);
                }

                // Read the committed version directly from Git
                var committedBytes = RunGitBytes(
                    projectRoot,
                    $"cat-file blob {QuoteGitArgument($"HEAD:{relativePath}")}");

                files.Add(new()
                {
                    path = relativePath.Replace('\\', '/'),
                    sha256 = CalculateSHA256(committedBytes),
                    sizeBytes = committedBytes.Length
                });
            }

            // Ensure deterministic ordering
            files = files.OrderBy(f => f.path, StringComparer.Ordinal).ToList();

            var manifest = new ProjectManifest
            {
                version = version,
                releaseNotes = releaseNotes.ToArray(),
                files = files.ToArray()
            };

            var json = JsonUtility.ToJson(manifest);

            File.WriteAllText(outputPath, json, new UTF8Encoding(false));

            EditorUtility.DisplayDialog(
                "Manifest Generated",
                "Successfully generated update manifest.\n\n" +
                $"Version: {version}\nFiles included: {files.Count}\n\n" +
                $"Location:\n{outputPath}",
                "OK");

            Debug.Log($"[UpdateManifestGenerator] Generated manifest with {files.Count} files.");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            EditorUtility.DisplayDialog("Manifest Generation Failed", exception.Message, "OK");
        }
    }

    private static string CalculateSHA256(byte[] data)
    {
        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(data);

        return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
    }
    
    
    private static byte[] RunGitBytes(string workingDirectory, string arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            Arguments = "-C " + QuoteGitArgument(workingDirectory) +
                        " " + arguments,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = Process.Start(startInfo);
        if (process == null) throw new("Could not start Git.");

        using var memoryStream = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(memoryStream);

        var error = process.StandardError.ReadToEnd();

        process.WaitForExit();

        return process.ExitCode == 0 ? memoryStream.ToArray() : throw new("Git returned an error:\n" + error);
    }

    private static string QuoteGitArgument(string value) => 
        $"\"{value.Replace("\\", @"\\").Replace("\"", "\\\"")}\"";

    private static string RunGit(string workingDirectory, string arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            Arguments = $"-C \"{workingDirectory.Replace("\"", "\\\"")}\" {arguments}",
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8
        };

        using var process = Process.Start(startInfo);
        if (process == null) throw new("Could not start Git.");

        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();

        process.WaitForExit();

        return process.ExitCode == 0 ? output : throw new("Git returned an error:\n" + error);
    }

    private static bool IsExcluded(string path)
    {
        string[] excludedDirectories =
        {
            "Library",
            "Temp",
            "Obj",
            "Logs",
            "UserSettings",
            "Build",
            "Builds"
        };

        var firstDirectory = path.Split('/')[0];

        return excludedDirectories.Contains(firstDirectory, StringComparer.OrdinalIgnoreCase);
    }
}