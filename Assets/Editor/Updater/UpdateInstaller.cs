using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

public static class UpdateInstaller
{
    private const string RemoteManifestUrl =
        "https://raw.githubusercontent.com/qqrz997/CustomAssetProject/updater/update-manifest.json";

    private const string RawFileBaseUrl =
        "https://raw.githubusercontent.com/qqrz997/CustomAssetProject/updater/";

    private const string ManifestFileName = "update-manifest.json";

    private class Manifest
    {
        public int manifestVersion;
        public string project;
        public string version;
        public string generatedAt;
        public ManifestFile[] files;
    }

    private class ManifestFile
    {
        public string path;
        public string sha256;
        public long sizeBytes;
    }

    private class DownloadItem
    {
        public string path;
        public string url;
        public string expectedHash;
    }

    [MenuItem("Tools/CustomAssetProject/Install Update")]
    public static async void InstallUpdateFromMenu()
    {
        string projectRoot =
            Directory.GetParent(Application.dataPath).FullName;

        string localManifestPath =
            Path.Combine(projectRoot, ManifestFileName);

        if (!File.Exists(localManifestPath))
        {
            Debug.LogError("Updater: Installed manifest not found.");
            return;
        }

        try
        {
            string localJson = File.ReadAllText(localManifestPath);
            Manifest localManifest =
                JsonUtility.FromJson<Manifest>(localJson);

            ValidateManifest(localManifest);

            EditorUtility.DisplayProgressBar(
                "Custom Asset Project Updater",
                "Checking for updates...",
                0.05f
            );

            string remoteJson =
                await DownloadText(RemoteManifestUrl);

            Manifest remoteManifest =
                JsonUtility.FromJson<Manifest>(remoteJson);

            ValidateManifest(remoteManifest);

            List<DownloadItem> downloads =
                BuildDownloadList(projectRoot, localManifest, remoteManifest);

            List<string> deletions =
                BuildDeletionList(projectRoot, localManifest, remoteManifest);

            if (downloads.Count == 0 && deletions.Count == 0)
            {
                Debug.Log("Updater: No file changes are required.");

                EditorUtility.ClearProgressBar();
                return;
            }

            bool confirmed = EditorUtility.DisplayDialog(
                "Install Update",
                "Installed version: " + localManifest.version +
                "\nNew version: " + remoteManifest.version +
                "\n\nFiles to download: " + downloads.Count +
                "\nFiles to delete: " + deletions.Count +
                "\n\nContinue with the update?",
                "Install",
                "Cancel"
            );

            if (!confirmed)
            {
                EditorUtility.ClearProgressBar();
                return;
            }

            // Download and verify every required file before changing the project.
            Dictionary<string, byte[]> stagedFiles =
                new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < downloads.Count; i++)
            {
                DownloadItem item = downloads[i];

                EditorUtility.DisplayProgressBar(
                    "Custom Asset Project Updater",
                    "Downloading " + item.path,
                    (float)(i + 1) / downloads.Count * 0.8f
                );

                byte[] data = await DownloadBytes(item.url);

                string actualHash = CalculateSHA256(data);

                if (!HashesEqual(actualHash, item.expectedHash))
                {
                    throw new Exception(
                        "SHA-256 verification failed for: " + item.path
                    );
                }

                stagedFiles.Add(item.path, data);
            }

            // Apply downloaded files.
            int applied = 0;

            foreach (KeyValuePair<string, byte[]> entry in stagedFiles)
            {
                string fullPath = GetFullPath(
                    projectRoot,
                    entry.Key
                );

                string directory = Path.GetDirectoryName(fullPath);

                if (!Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllBytes(fullPath, entry.Value);

                applied++;

                EditorUtility.DisplayProgressBar(
                    "Custom Asset Project Updater",
                    "Installing files...",
                    0.8f + ((float)applied /
                            Math.Max(1, stagedFiles.Count)) * 0.15f
                );
            }

            // Delete files removed from the new official manifest.
            foreach (string relativePath in deletions)
            {
                string fullPath = GetFullPath(
                    projectRoot,
                    relativePath
                );

                if (File.Exists(fullPath))
                {
                    File.Delete(fullPath);
                }
            }

            // Save the new baseline only after file operations succeed.
            File.WriteAllText(localManifestPath, remoteJson);

            AssetDatabase.Refresh();

            EditorUtility.ClearProgressBar();

            Debug.Log(
                "Updater: Update completed successfully. " +
                "Installed version " + remoteManifest.version +
                ". Downloaded " + downloads.Count +
                " files and deleted " + deletions.Count + " files."
            );

            EditorUtility.DisplayDialog(
                "Update Complete",
                "Custom Asset Project has been updated to version " +
                remoteManifest.version + ".",
                "OK"
            );
        }
        catch (Exception exception)
        {
            EditorUtility.ClearProgressBar();

            Debug.LogError(
                "Updater: Update failed.\n" + exception
            );

            EditorUtility.DisplayDialog(
                "Update Failed",
                exception.Message +
                "\n\nThe installed manifest has not been advanced.",
                "OK"
            );
        }
    }

    private static List<DownloadItem> BuildDownloadList(
        string projectRoot,
        Manifest localManifest,
        Manifest remoteManifest)
    {
        Dictionary<string, ManifestFile> oldFiles =
            BuildDictionary(localManifest);

        Dictionary<string, ManifestFile> newFiles =
            BuildDictionary(remoteManifest);

        List<DownloadItem> result =
            new List<DownloadItem>();

        foreach (KeyValuePair<string, ManifestFile> entry in newFiles)
        {
            string relativePath = entry.Key;
            ManifestFile remoteFile = entry.Value;

            string fullPath = GetFullPath(projectRoot, relativePath);

            bool exists = File.Exists(fullPath);

            bool existedBefore =
                oldFiles.TryGetValue(
                    relativePath,
                    out ManifestFile oldFile
                );

            bool shouldDownload = false;

            if (!existedBefore)
            {
                // New official file: only add if no local collision exists.
                shouldDownload = !exists;
            }
            else if (!exists)
            {
                // Restore an official file that is missing locally.
                shouldDownload = true;
            }
            else
            {
                string localHash = CalculateSHA256(fullPath);

                bool localUnmodified =
                    HashesEqual(localHash, oldFile.sha256);

                bool remoteChanged =
                    !HashesEqual(oldFile.sha256, remoteFile.sha256);

                // Update only when the local file still matches its baseline.
                shouldDownload = localUnmodified && remoteChanged;
            }

            if (shouldDownload)
            {
                result.Add(new DownloadItem
                {
                    path = relativePath,
                    url = BuildRawFileUrl(relativePath),
                    expectedHash = remoteFile.sha256
                });
            }
        }

        return result;
    }

    private static List<string> BuildDeletionList(
        string projectRoot,
        Manifest localManifest,
        Manifest remoteManifest)
    {
        Dictionary<string, ManifestFile> oldFiles =
            BuildDictionary(localManifest);

        Dictionary<string, ManifestFile> newFiles =
            BuildDictionary(remoteManifest);

        List<string> result = new List<string>();

        foreach (KeyValuePair<string, ManifestFile> entry in oldFiles)
        {
            string relativePath = entry.Key;

            if (newFiles.ContainsKey(relativePath))
            {
                continue;
            }

            string fullPath = GetFullPath(projectRoot, relativePath);

            if (!File.Exists(fullPath))
            {
                continue;
            }

            string localHash = CalculateSHA256(fullPath);

            // Delete only if the local file still matches the old baseline.
            if (HashesEqual(localHash, entry.Value.sha256))
            {
                result.Add(relativePath);
            }
        }

        return result;
    }

    private static Dictionary<string, ManifestFile> BuildDictionary(
        Manifest manifest)
    {
        Dictionary<string, ManifestFile> result =
            new Dictionary<string, ManifestFile>(
                StringComparer.OrdinalIgnoreCase
            );

        foreach (ManifestFile file in manifest.files)
        {
            if (file == null ||
                string.IsNullOrWhiteSpace(file.path) ||
                string.IsNullOrWhiteSpace(file.sha256))
            {
                throw new Exception(
                    "Manifest contains an invalid file entry."
                );
            }

            string path = NormalizePath(file.path);

            if (!IsSafeRelativePath(path))
            {
                throw new Exception(
                    "Manifest contains an invalid path: " + path
                );
            }

            if (result.ContainsKey(path))
            {
                throw new Exception(
                    "Manifest contains a duplicate path: " + path
                );
            }

            result.Add(path, file);
        }

        return result;
    }

    private static void ValidateManifest(Manifest manifest)
    {
        if (manifest == null ||
            manifest.manifestVersion != 1 ||
            manifest.files == null ||
            string.IsNullOrWhiteSpace(manifest.version))
        {
            throw new Exception("Manifest is invalid or unsupported.");
        }
    }

    private static async Task<string> DownloadText(string url)
    {
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            UnityWebRequestAsyncOperation operation =
                request.SendWebRequest();

            while (!operation.isDone)
            {
                await Task.Yield();
            }

            if (request.result != UnityWebRequest.Result.Success)
            {
                throw new Exception(
                    "Download failed: " + request.error
                );
            }

            return request.downloadHandler.text;
        }
    }

    private static async Task<byte[]> DownloadBytes(string url)
    {
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            UnityWebRequestAsyncOperation operation =
                request.SendWebRequest();

            while (!operation.isDone)
            {
                await Task.Yield();
            }

            if (request.result != UnityWebRequest.Result.Success)
            {
                throw new Exception(
                    "Download failed: " + url + "\n" + request.error
                );
            }

            return request.downloadHandler.data;
        }
    }

    private static string BuildRawFileUrl(string relativePath)
    {
        string[] segments = NormalizePath(relativePath).Split('/');

        for (int i = 0; i < segments.Length; i++)
        {
            segments[i] = Uri.EscapeDataString(segments[i]);
        }

        return RawFileBaseUrl + string.Join("/", segments);
    }

    private static string GetFullPath(
        string projectRoot,
        string relativePath)
    {
        if (!IsSafeRelativePath(relativePath))
        {
            throw new Exception("Invalid project path: " + relativePath);
        }

        return Path.GetFullPath(
            Path.Combine(projectRoot, relativePath)
        );
    }

    private static bool IsSafeRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) ||
            path.StartsWith("/") ||
            path.StartsWith("\\") ||
            Path.IsPathRooted(path) ||
            path.Contains(":") ||
            path.Contains("\0"))
        {
            return false;
        }

        string[] segments = path.Split('/');

        return segments.All(segment =>
            !string.IsNullOrWhiteSpace(segment) &&
            segment != "." &&
            segment != ".."
        );
    }

    private static string NormalizePath(string path)
    {
        return path.Replace('\\', '/').Trim();
    }

    private static string CalculateSHA256(string filePath)
    {
        using (FileStream stream = File.OpenRead(filePath))
        {
            using (SHA256 sha256 = SHA256.Create())
            {
                return ToHex(sha256.ComputeHash(stream));
            }
        }
    }

    private static string CalculateSHA256(byte[] data)
    {
        using (SHA256 sha256 = SHA256.Create())
        {
            return ToHex(sha256.ComputeHash(data));
        }
    }

    private static string ToHex(byte[] hash)
    {
        StringBuilder builder = new StringBuilder();

        foreach (byte value in hash)
        {
            builder.Append(value.ToString("x2"));
        }

        return builder.ToString();
    }

    private static bool HashesEqual(string first, string second)
    {
        return string.Equals(
            first,
            second,
            StringComparison.OrdinalIgnoreCase
        );
    }
}
