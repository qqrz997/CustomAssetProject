using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

public static class UpdateInstallationAuditor
{
    private const string ManifestFileName = "update-manifest.json";

    // Directories in which locally added files are detected.
    private static readonly string[] ManagedDirectories =
    {
        "Assets",
        "Packages",
        "ProjectSettings"
    };

    public class AuditResult
    {
        public List<string> modified = new();
        public List<string> missing = new();
        public List<string> untracked = new();
        public List<string> unchanged = new();

        public int TotalFiles =>
            modified.Count +
            missing.Count +
            untracked.Count +
            unchanged.Count;
    }

    [MenuItem("Tools/CustomAssetProject/Audit Local Installation")]
    public static void AuditFromMenu()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;

        try
        {
            var result = Audit(projectRoot);
            DisplayReport(result);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);

            EditorUtility.DisplayDialog(
                "Installation Audit Failed",
                exception.Message,
                "OK");
        }
    }

    public static AuditResult Audit(string projectRoot)
    {
        string manifestPath = Path.Combine(
            projectRoot,
            ManifestFileName
        );

        if (!File.Exists(manifestPath))
        {
            throw new(
                "Could not find the installed manifest:\n" +
                manifestPath
            );
        }

        string json = File.ReadAllText(manifestPath);

        ProjectManifest manifest =
            JsonUtility.FromJson<ProjectManifest>(json);

        if (manifest == null ||
            manifest.manifestVersion != 1 ||
            manifest.files == null)
        {
            throw new(
                "The installed manifest is invalid."
            );
        }

        Dictionary<string, ManifestFile> officialFiles =
            new Dictionary<string, ManifestFile>(
                StringComparer.Ordinal
            );

        foreach (ManifestFile file in manifest.files)
        {
            if (file == null ||
                string.IsNullOrWhiteSpace(file.path) ||
                string.IsNullOrWhiteSpace(file.sha256))
            {
                throw new(
                    "The manifest contains an invalid file entry."
                );
            }

            string relativePath = NormalizePath(file.path);

            if (!IsSafeRelativePath(relativePath))
            {
                throw new(
                    "Unsafe path in manifest: " + relativePath
                );
            }

            if (officialFiles.ContainsKey(relativePath))
            {
                throw new(
                    "Duplicate path in manifest: " + relativePath
                );
            }

            officialFiles.Add(relativePath, file);
        }

        AuditResult result = new AuditResult();

        // Track every file found on disk.
        HashSet<string> discoveredFiles =
            new HashSet<string>(StringComparer.Ordinal);

        // First, inspect every officially managed file.
        foreach (KeyValuePair<string, ManifestFile> entry
            in officialFiles)
        {
            string relativePath = entry.Key;

            string fullPath = GetSafeFullPath(
                projectRoot,
                relativePath
            );

            if (!File.Exists(fullPath))
            {
                result.missing.Add(relativePath);
                continue;
            }

            discoveredFiles.Add(relativePath);

            string localHash = CalculateSHA256(fullPath);

            if (!string.Equals(
                localHash,
                entry.Value.sha256,
                StringComparison.OrdinalIgnoreCase))
            {
                result.modified.Add(relativePath);
            }
            else
            {
                result.unchanged.Add(relativePath);
            }
        }

        // Next, discover additional files in managed directories.
        foreach (string directory in ManagedDirectories)
        {
            string fullDirectory = Path.Combine(
                projectRoot,
                directory
            );

            if (!Directory.Exists(fullDirectory))
                continue;

            string[] files = Directory.GetFiles(
                fullDirectory,
                "*",
                SearchOption.AllDirectories
            );

            foreach (string fullPath in files)
            {
                string relativePath = NormalizePath(
                    fullPath.Substring(
                        projectRoot.Length + 1
                    )
                );

                if (IsExcluded(relativePath))
                    continue;

                if (!discoveredFiles.Contains(relativePath))
                {
                    result.untracked.Add(relativePath);
                }
            }
        }

        SortResults(result);

        return result;
    }

    private static string CalculateSHA256(string filePath)
    {
        using (SHA256 sha256 = SHA256.Create())
        using (FileStream stream = File.OpenRead(filePath))
        {
            byte[] hash = sha256.ComputeHash(stream);

            return BitConverter.ToString(hash)
                .Replace("-", "")
                .ToLowerInvariant();
        }
    }

    private static string GetSafeFullPath(
        string projectRoot,
        string relativePath)
    {
        string fullPath = Path.GetFullPath(
            Path.Combine(
                projectRoot,
                relativePath.Replace(
                    '/',
                    Path.DirectorySeparatorChar
                )
            )
        );

        string root = Path.GetFullPath(projectRoot)
            .TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar
            );

        string rootPrefix = root + Path.DirectorySeparatorChar;

        if (!fullPath.StartsWith(
            rootPrefix,
            StringComparison.OrdinalIgnoreCase))
        {
            throw new(
                "File path escapes the project directory: " +
                relativePath
            );
        }

        return fullPath;
    }

    private static string NormalizePath(string path)
    {
        return path.Replace('\\', '/').TrimStart('/');
    }

    private static bool IsSafeRelativePath(string path)
    {
        return !string.IsNullOrWhiteSpace(path) &&
               !Path.IsPathRooted(path) &&
               !path.Split('/').Contains("..");
    }

    private static bool IsExcluded(string path)
    {
        string[] excludedDirectories =
        {
            "Library",
            "Temp",
            "Obj",
            "Logs",
            "UserSettings"
        };

        string[] segments = path.Split('/');

        return segments.Any(segment =>
            excludedDirectories.Contains(
                segment,
                StringComparer.OrdinalIgnoreCase
            )
        );
    }

    private static void SortResults(AuditResult result)
    {
        result.modified.Sort(StringComparer.Ordinal);
        result.missing.Sort(StringComparer.Ordinal);
        result.untracked.Sort(StringComparer.Ordinal);
        result.unchanged.Sort(StringComparer.Ordinal);
    }

    private static void DisplayReport(AuditResult result)
    {
        string summary =
            "LOCAL INSTALLATION AUDIT\n\n" +
            "Unchanged: " + result.unchanged.Count + "\n" +
            "Modified: " + result.modified.Count + "\n" +
            "Missing: " + result.missing.Count + "\n" +
            "Untracked: " + result.untracked.Count + "\n\n" +
            "See the Unity Console for individual files.";

        Debug.Log("[Installation Auditor]\n" + summary);

        LogFiles("UNCHANGED", result.unchanged);
        LogFiles("MODIFIED", result.modified);
        LogFiles("MISSING", result.missing);
        LogFiles("UNTRACKED", result.untracked);

        EditorUtility.DisplayDialog(
            "Installation Audit Complete",
            summary,
            "OK"
        );
    }

    private static void LogFiles(string category, List<string> files)
    {
        if (files.Count == 0)
        {
            Debug.Log(
                "[Installation Auditor] " +
                category + ": None"
            );

            return;
        }

        string message =
            "[Installation Auditor] " +
            category + " (" + files.Count + "):\n";

        foreach (string file in files)
        {
            message += "  - " + file + "\n";
        }

        Debug.Log(message);
    }
}