using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

internal static class UpdateInstaller
{
    private const string RawFileBaseUrl = "https://raw.githubusercontent.com/qqrz997/CustomAssetProject/updater/";
    private const string ManifestFileName = "update-manifest.json";
    private const string RemoteManifestUrl = RawFileBaseUrl + ManifestFileName;

    [MenuItem("Tools/BS Asset Project/Install Update")]
    public static async void InstallUpdate()
    {
        var projectRoot = Directory.GetParent(Application.dataPath)?.FullName
            ?? throw new("Couldn't get project directory");

        var localManifestPath = Path.Combine(projectRoot, ManifestFileName);

        if (!File.Exists(localManifestPath))
        {
            Debug.LogError("Updater: Installed manifest not found.");
            return;
        }

        try
        {
            var localJson = await File.ReadAllTextAsync(localManifestPath);
            var localManifest = JsonUtility.FromJson<ProjectManifest>(localJson);

            localManifest.ThrowIfInvalid();

            EditorUtility.DisplayProgressBar("Custom Asset Project Updater", "Checking for updates...", 0.05f);

            var remoteJson = await DownloadText(RemoteManifestUrl);
            var remoteManifest = JsonUtility.FromJson<ProjectManifest>(remoteJson);

            remoteManifest.ThrowIfInvalid();

            var oldFiles = localManifest.BuildDictionary();
            var newFiles = remoteManifest.BuildDictionary();
            
            var downloads = BuildDownloadList(projectRoot, oldFiles, newFiles);
            var deletions = BuildDeletionList(projectRoot, oldFiles, newFiles);

            if (downloads.Count == 0 && deletions.Count == 0)
            {
                Debug.Log("Updater: No file changes are required.");
                EditorUtility.ClearProgressBar();
                return;
            }

            if (!EditorUtility.DisplayDialog(
                "Install Update",
                $"Installed version: {localManifest.version}\n" +
                $"New version: {remoteManifest.version}\n\n" +
                $"Files to download: {downloads.Count}\n" +
                $"Files to delete: {deletions.Count}\n\n" +
                "Continue with the update?",
                "Install",
                "Cancel"))
            {
                EditorUtility.ClearProgressBar();
                return;
            }

            // Download and verify every required file before changing the project
            var stagedFiles = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

            for (var i = 0; i < downloads.Count; i++)
            {
                var item = downloads[i];

                EditorUtility.DisplayProgressBar(
                    "Custom Asset Project Updater",
                    $"Downloading {item.path}",
                    (float)(i + 1) / downloads.Count * 0.8f);

                var data = await DownloadBytes(item.url);
                var actualHash = UpdaterUtils.CalculateSHA256(data);

                if (!UpdaterUtils.HashesEqual(actualHash, item.expectedHash))
                {
                    throw new(
                        $"SHA-256 verification failed for: {item.path}\n" +
                        $"Expected: {item.expectedHash}\n" +
                        $"Received: {actualHash}");
                }

                stagedFiles.Add(item.path, data);
            }

            // Apply downloaded files.
            var applied = 0;

            foreach (var entry in stagedFiles)
            {
                var fullPath = GetFullPath(projectRoot, entry.Key);
                var directory = Path.GetDirectoryName(fullPath)
                    ?? throw new($"Failed to get directory name for {fullPath}");

                if (!Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                // Back up locally modified files before overwriting them
                if (File.Exists(fullPath) && oldFiles.TryGetValue(entry.Key, out var oldFile))
                {
                    var localHash = UpdaterUtils.CalculateSHA256(fullPath);
                    if (!UpdaterUtils.HashesEqual(localHash, oldFile.sha256))
                        File.Copy(fullPath, fullPath + ".bak", true);
                }

                await File.WriteAllBytesAsync(fullPath, entry.Value);

                applied++;

                EditorUtility.DisplayProgressBar(
                    "Custom Asset Project Updater",
                    "Installing files...",
                    0.8f + (float)applied / Math.Max(1, stagedFiles.Count) * 0.15f);
            }

            // Delete files removed from the new official manifest
            foreach (var fullPath in deletions
                         .Select(relativePath => GetFullPath(projectRoot, relativePath))
                         .Where(File.Exists))
            {
                File.Delete(fullPath);
            }

            // Save the new baseline only after file operations succeed
            await File.WriteAllTextAsync(localManifestPath, remoteJson);

            AssetDatabase.Refresh();
            EditorUtility.ClearProgressBar();

            Debug.Log(
                $"Updater: Update completed successfully. Installed version {remoteManifest.version}." +
                $" Downloaded {downloads.Count} files and deleted {deletions.Count} files.");

            EditorUtility.DisplayDialog(
                "Update Complete",
                $"Custom Asset Project has been updated to version {remoteManifest.version}.",
                "OK");
        }
        catch (Exception exception)
        {
            EditorUtility.ClearProgressBar();
            Debug.LogError("Updater: Update failed.\n" + exception);
            EditorUtility.DisplayDialog(
                "Update Failed",
                $"{exception.Message}\n\nThe installed manifest has not been advanced.",
                "OK");
        }
    }

    public static async Task<UpdateCheckResult> CheckForUpdateAsync()
    {
        try
        {
            var projectRoot = Directory.GetParent(Application.dataPath)?.FullName 
                              ?? throw new("Couldn't get project directory");

            var localManifestPath = Path.Combine(projectRoot, ManifestFileName);

            if (!File.Exists(localManifestPath))
            {
                throw new("Installed manifest not found.");
            }

            var localJson = await File.ReadAllTextAsync(localManifestPath);
            var localManifest = JsonUtility.FromJson<ProjectManifest>(localJson);
            localManifest.ThrowIfInvalid();

            var remoteJson = await DownloadText(RemoteManifestUrl);
            var remoteManifest = JsonUtility.FromJson<ProjectManifest>(remoteJson);
            remoteManifest.ThrowIfInvalid();
            
            if (!Version.TryParse(localManifest.version, out var localVersion) 
                || !Version.TryParse(remoteManifest.version, out var remoteVersion))
            {
                throw new("Could not compare project versions.");
            }

            return new()
            {
                success = true,
                updateAvailable = remoteVersion > localVersion,
                localManifest = localManifest,
                remoteManifest = remoteManifest
            };
        }
        catch (Exception exception)
        {
            Debug.LogError($"Problem encountered when trying to check for updates:\n{exception}");
            return new()
            {
                success = false
            };
        }
    }
    
    private static List<DownloadItem> BuildDownloadList(string projectRoot,
        Dictionary<string, ManifestFile> oldFiles,
        Dictionary<string, ManifestFile> newFiles)
    {
        var result = new List<DownloadItem>();

        foreach (var (relativePath, remoteFile) in newFiles)
        {
            var fullPath = GetFullPath(projectRoot, relativePath);
            var exists = File.Exists(fullPath);

            var existedBefore = oldFiles.TryGetValue(relativePath, out var oldFile);

            bool shouldDownload;

            if (!existedBefore)
            {
                // New official file: only add if no local collision exists
                shouldDownload = !exists;
            }
            else if (!exists)
            {
                // Restore an official file that is missing locally
                shouldDownload = true;
            }
            else
            {
                var localHash = UpdaterUtils.CalculateSHA256(fullPath);
                var localUnmodified = UpdaterUtils.HashesEqual(localHash, oldFile.sha256);
                var remoteChanged = !UpdaterUtils.HashesEqual(oldFile.sha256, remoteFile.sha256);

                // Download if the official file changed or the local file was modified
                shouldDownload = !localUnmodified || remoteChanged;
            }

            if (shouldDownload)
            {
                result.Add(new()
                {
                    path = relativePath,
                    url = BuildRawFileUrl(relativePath),
                    expectedHash = remoteFile.sha256
                });
            }
        }

        return result;
    }

    private static List<string> BuildDeletionList(string projectRoot,
        Dictionary<string, ManifestFile> oldFiles,
        Dictionary<string, ManifestFile> newFiles)
    {
        var result = new List<string>();

        foreach (var (relativePath, value) in oldFiles)
        {
            if (newFiles.ContainsKey(relativePath))
            {
                continue;
            }

            var fullPath = GetFullPath(projectRoot, relativePath);
            if (!File.Exists(fullPath))
            {
                continue;
            }

            var localHash = UpdaterUtils.CalculateSHA256(fullPath);

            // Delete only if the local file still matches the old baseline
            if (UpdaterUtils.HashesEqual(localHash, value.sha256))
            {
                result.Add(relativePath);
            }
        }

        return result;
    }

    private static async Task<string> DownloadText(string url)
    {
        using var request = UnityWebRequest.Get(url);
        var operation = request.SendWebRequest();

        while (!operation.isDone)
        {
            await Task.Yield();
        }

        return request.result == UnityWebRequest.Result.Success ? request.downloadHandler.text
            : throw new($"Download failed: {url}\n{request.error}");
    }

    private static async Task<byte[]> DownloadBytes(string url)
    {
        using var request = UnityWebRequest.Get(url);
        var operation = request.SendWebRequest();

        while (!operation.isDone)
        {
            await Task.Yield();
        }

        return request.result == UnityWebRequest.Result.Success ? request.downloadHandler.data 
            : throw new($"Download failed: {url}\n{request.error}");
    }

    private static string BuildRawFileUrl(string relativePath)
    {
        var segments = UpdaterUtils.NormalizePath(relativePath).Split('/');

        for (var i = 0; i < segments.Length; i++)
        {
            segments[i] = Uri.EscapeDataString(segments[i]);
        }

        return $"{RawFileBaseUrl}{string.Join("/", segments)}";
    }

    private static string GetFullPath(string projectRoot, string relativePath)
    {
        return UpdaterUtils.IsSafeRelativePath(relativePath)
            ? Path.GetFullPath(Path.Combine(projectRoot, relativePath))
            : throw new("Invalid project path: " + relativePath);
    }
}
