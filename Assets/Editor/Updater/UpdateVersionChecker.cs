using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

public static class UpdateVersionChecker
{
    private const string LocalManifestName = "update-manifest.json";
    private const string ExpectedProjectName = "CustomAssetProject";
    private const string RemoteManifestUrl =
        "https://raw.githubusercontent.com/qqrz997/CustomAssetProject/updater/update-manifest.json";

    private static UnityWebRequest activeRequest;
    private static bool isChecking;

    [MenuItem("Tools/CustomAssetProject/Check for Updates")]
    public static void CheckForUpdates()
    {
        if (isChecking)
        {
            Debug.LogWarning("[UpdateChecker] A check is already in progress.");
            return;
        }

        var projectRoot = Directory.GetParent(Application.dataPath).FullName;
        var localManifestPath = Path.Combine(projectRoot, LocalManifestName);

        if (!File.Exists(localManifestPath))
        {
            EditorUtility.DisplayDialog(
                "Update Check Failed",
                "Could not find the local update manifest.\n\n" +
                "Please generate one first.",
                "OK");
            return;
        }

        try
        {
            var localJson = File.ReadAllText(localManifestPath);
            var localManifest = JsonUtility.FromJson<ProjectManifest>(localJson);

            if (!ValidateManifest(localManifest))
            {
                throw new("The local manifest is invalid.");
            }

            if (!IsValidVersion(localManifest.version))
            {
                throw new("The local manifest contains an invalid version.");
            }

            StartRemoteCheck(localManifest);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);

            EditorUtility.DisplayDialog(
                "Update Check Failed",
                "Could not read the local manifest:\n\n" +
                exception.Message,
                "OK");
        }
    }

    private static void StartRemoteCheck(ProjectManifest localManifest)
    {
        isChecking = true;

        activeRequest = UnityWebRequest.Get(RemoteManifestUrl);
        activeRequest.timeout = 15;

        var operation = activeRequest.SendWebRequest();

        Debug.Log("[UpdateChecker] Checking GitHub for updates...");

        EditorApplication.update += () =>
        {
            if (!isChecking) return;
            if (!operation.isDone) return;

            EditorApplication.update -= CheckRequestCompletion;
        };

        EditorApplication.update += CheckRequestCompletion;

        void CheckRequestCompletion()
        {
            if (!isChecking || !operation.isDone) return;

            EditorApplication.update -= CheckRequestCompletion;

            try
            {
                if (activeRequest.result 
                    is UnityWebRequest.Result.ConnectionError
                    or UnityWebRequest.Result.ProtocolError)
                {
                    throw new(
                        "Could not retrieve the remote manifest.\n\n" +
                        "HTTP status: " +
                        activeRequest.responseCode + "\n" +
                        activeRequest.error);
                }

                var remoteJson = activeRequest.downloadHandler.text;
                var remoteManifest = JsonUtility.FromJson<ProjectManifest>(remoteJson);

                if (!ValidateManifest(remoteManifest))
                {
                    throw new("The remote manifest is invalid.");
                }

                if (!IsValidVersion(remoteManifest.version))
                {
                    throw new("The remote manifest contains an invalid version.");
                }

                if (remoteManifest.project != ExpectedProjectName)
                {
                    throw new("The remote manifest belongs to a different project.");
                }

                CompareVersions(localManifest, remoteManifest);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Update Check Failed", exception.Message, "OK");
            }
            finally
            {
                if (activeRequest != null)
                {
                    activeRequest.Dispose();
                    activeRequest = null;
                }

                isChecking = false;
            }
        }
    }

    private static void CompareVersions(ProjectManifest local, ProjectManifest remote)
    {
        var versionComparison = new Version(remote.version).CompareTo(new(local.version));
        var result = CompareFiles(local.files, remote.files);

        var versionStatus = versionComparison switch
        {
            > 0 => "Update available",
            0 => "Up to date",
            _ => "Local version is newer"
        };

        var summary =
            "Version comparison: " + versionStatus + "\n\n" +
            "Installed version: " + local.version + "\n" +
            "Remote version: " + remote.version + "\n\n" +

            "FILE COMPARISON\n\n" +
            "Added: " + result.added.Count + "\n" +
            "Changed: " + result.changed.Count + "\n" +
            "Removed: " + result.removed.Count + "\n" +
            "Unchanged: " + result.unchanged.Count;

        Debug.Log("[UpdateChecker] " + summary);

        LogFileList("ADDED", result.added);
        LogFileList("CHANGED", result.changed);
        LogFileList("REMOVED", result.removed);
        LogFileList("UNCHANGED", result.unchanged);

        EditorUtility.DisplayDialog(
            "Manifest Comparison",
            summary + "\n\nSee the Unity Console for individual files.",
            "OK");
    }

    private static FileComparisonResult CompareFiles(ManifestFile[] localFiles, ManifestFile[] remoteFiles)
    {
        if (localFiles == null || remoteFiles == null)
            throw new("One or both manifests have missing file lists.");

        var localDictionary = BuildFileDictionary(localFiles, "local");
        var remoteDictionary = BuildFileDictionary(remoteFiles, "remote");
        var result = new FileComparisonResult();

        // Check every file in the remote manifest
        foreach (var (path, remoteFile) in remoteDictionary)
        {
            if (!localDictionary.TryGetValue(path, out var localFile))
            {
                result.added.Add(path);
            }
            else if (!string.Equals(localFile.sha256, remoteFile.sha256, StringComparison.OrdinalIgnoreCase))
            {
                result.changed.Add(path);
            }
            else
            {
                result.unchanged.Add(path);
            }
        }

        // Check for files that no longer exist remotely
        foreach (var localPath in localDictionary.Keys.Where(p => !remoteDictionary.ContainsKey(p)))
        {
            result.removed.Add(localPath);
        }

        result.added.Sort(StringComparer.Ordinal);
        result.changed.Sort(StringComparer.Ordinal);
        result.removed.Sort(StringComparer.Ordinal);
        result.unchanged.Sort(StringComparer.Ordinal);

        return result;
    }

    private static Dictionary<string, ManifestFile> BuildFileDictionary(ManifestFile[] files, string manifestName)
    {
        var dictionary = new Dictionary<string, ManifestFile>(StringComparer.Ordinal);

        foreach (var file in files)
        {
            if (file == null || string.IsNullOrWhiteSpace(file.path) || string.IsNullOrWhiteSpace(file.sha256))
            {
                throw new("Invalid file entry in " + manifestName + " manifest.");
            }

            var path = file.path.Replace('\\', '/');

            if (path.StartsWith("/") || path.Split('/').Contains(".."))
            {
                throw new("Invalid relative path in " + manifestName + " manifest: " + path);
            }

            if (!dictionary.TryAdd(path, file))
            {
                throw new("Duplicate file entry in " + manifestName + " manifest: " + path);
            }
        }

        return dictionary;
    }

    private static void LogFileList(string category, List<string> files)
    {
        if (files.Count == 0)
        {
            Debug.Log($"[UpdateChecker] {category}: None");
            return;
        }

        Debug.Log(files.Aggregate(
            $"[UpdateChecker] {category} ({files.Count}):\n", 
            (current, file) => current + ("  - " + file + "\n")));
    }

    private static bool ValidateManifest(ProjectManifest manifest) =>
        manifest is { manifestVersion: 1 } 
        && !string.IsNullOrWhiteSpace(manifest.project) 
        && !string.IsNullOrWhiteSpace(manifest.version);

    private static bool IsValidVersion(string value) =>
        Version.TryParse(value, out var parsedVersion) && parsedVersion.Build >= -1;

    private class FileComparisonResult
    {
        public readonly List<string> added = new();
        public readonly List<string> changed = new();
        public readonly List<string> removed = new();
        public readonly List<string> unchanged = new();
    }
}
