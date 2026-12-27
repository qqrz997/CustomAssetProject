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

public static class UpdatePlanBuilder
{
    private const string ManifestFileName = "update-manifest.json";

    private const string RemoteManifestUrl =
        "https://raw.githubusercontent.com/qqrz997/CustomAssetProject/updater/update-manifest.json";

    private static readonly string[] ManagedDirectories =
    {
        "Assets",
        "Packages",
        "ProjectSettings"
    };

    private static readonly StringComparer PathComparer =
        StringComparer.OrdinalIgnoreCase;

    private enum PlanAction
    {
        Add,
        Update,
        Delete,
        Restore,
        Conflict,
        Keep
    }

    private class PlanItem
    {
        public string Path;
        public PlanAction Action;
        public string Reason;
    }

    private class UpdatePlan
    {
        public string LocalVersion;
        public string RemoteVersion;

        public readonly List<PlanItem> Items =
            new List<PlanItem>();

        public int Count(PlanAction action)
        {
            return Items.Count(item => item.Action == action);
        }
    }

    [MenuItem("Tools/CustomAssetProject/Build Update Plan")]
    public static async void BuildPlanFromMenu()
    {
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string localManifestPath = Path.Combine(
            projectRoot,
            ManifestFileName
        );

        if (!File.Exists(localManifestPath))
        {
            Debug.LogError(
                "Update planner: Installed manifest was not found at " +
                localManifestPath
            );
            return;
        }

        ProjectManifest localManifest;

        try
        {
            string json = File.ReadAllText(localManifestPath);
            localManifest = JsonUtility.FromJson<ProjectManifest>(json);

            ValidateManifest(localManifest, "installed");
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "Update planner: Could not read the installed manifest.\n" +
                exception
            );
            return;
        }

        ProjectManifest remoteManifest;

        try
        {
            remoteManifest = await DownloadRemoteManifest();

            ValidateManifest(remoteManifest, "remote");
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "Update planner: Could not retrieve the remote manifest.\n" +
                exception.Message
            );
            return;
        }

        try
        {
            UpdatePlan plan = BuildPlan(
                projectRoot,
                localManifest,
                remoteManifest
            );

            DisplayPlan(plan);
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "Update planner: Failed to build the update plan.\n" +
                exception
            );
        }
    }

    private static async Task<ProjectManifest> DownloadRemoteManifest()
    {
        using (UnityWebRequest request =
               UnityWebRequest.Get(RemoteManifestUrl))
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
                    "HTTP request failed: " + request.error
                );
            }

            ProjectManifest manifest =
                JsonUtility.FromJson<ProjectManifest>(
                    request.downloadHandler.text
                );

            return manifest;
        }
    }

    private static void ValidateManifest(
        ProjectManifest manifest,
        string description)
    {
        if (manifest == null)
        {
            throw new Exception(
                "The " + description + " manifest is empty or invalid."
            );
        }

        if (manifest.manifestVersion != 1)
        {
            throw new Exception(
                "Unsupported " + description + " manifest format version: " +
                manifest.manifestVersion
            );
        }

        if (manifest.files == null)
        {
            throw new Exception(
                "The " + description + " manifest has no files list."
            );
        }

        if (string.IsNullOrWhiteSpace(manifest.version))
        {
            throw new Exception(
                "The " + description + " manifest has no project version."
            );
        }
    }

    private static UpdatePlan BuildPlan(
        string projectRoot,
        ProjectManifest localManifest,
        ProjectManifest remoteManifest)
    {
        Dictionary<string, ManifestFile> oldFiles =
            BuildFileDictionary(localManifest);

        Dictionary<string, ManifestFile> newFiles =
            BuildFileDictionary(remoteManifest);

        UpdatePlan plan = new UpdatePlan
        {
            LocalVersion = localManifest.version,
            RemoteVersion = remoteManifest.version
        };

        // Check every file in the new official manifest.
        foreach (KeyValuePair<string, ManifestFile> entry in newFiles)
        {
            string relativePath = entry.Key;
            ManifestFile remoteFile = entry.Value;

            string fullPath = GetSafeFullPath(
                projectRoot,
                relativePath
            );

            bool exists = File.Exists(fullPath);

            string currentHash = exists
                ? CalculateSHA256(fullPath)
                : null;

            bool existedInOldManifest =
                oldFiles.TryGetValue(
                    relativePath,
                    out ManifestFile oldFile
                );

            if (!existedInOldManifest)
            {
                if (!exists)
                {
                    AddItem(
                        plan,
                        relativePath,
                        PlanAction.Add,
                        "New official file."
                    );
                }
                else
                {
                    AddItem(
                        plan,
                        relativePath,
                        PlanAction.Conflict,
                        "A local file already exists at the path of a new official file."
                    );
                }

                continue;
            }

            bool remoteChanged =
                !HashesEqual(oldFile.sha256, remoteFile.sha256);

            if (!exists)
            {
                AddItem(
                    plan,
                    relativePath,
                    PlanAction.Restore,
                    remoteChanged
                        ? "The official file is missing locally and has changed remotely."
                        : "The official file is missing locally."
                );

                continue;
            }

            bool localMatchesBaseline =
                HashesEqual(currentHash, oldFile.sha256);

            if (!remoteChanged)
            {
                if (localMatchesBaseline)
                {
                    AddItem(
                        plan,
                        relativePath,
                        PlanAction.Keep,
                        "The official file is unchanged."
                    );
                }
                else
                {
                    AddItem(
                        plan,
                        relativePath,
                        PlanAction.Conflict,
                        "The official file has local modifications."
                    );
                }

                continue;
            }

            if (localMatchesBaseline)
            {
                AddItem(
                    plan,
                    relativePath,
                    PlanAction.Update,
                    "The remote official file changed; the local file still matches the installed baseline."
                );
            }
            else
            {
                AddItem(
                    plan,
                    relativePath,
                    PlanAction.Conflict,
                    "Both the remote official file and the local file changed."
                );
            }
        }

        // Check files that existed in the old manifest but were removed remotely.
        foreach (KeyValuePair<string, ManifestFile> entry in oldFiles)
        {
            string relativePath = entry.Key;

            if (newFiles.ContainsKey(relativePath))
            {
                continue;
            }

            string fullPath = GetSafeFullPath(
                projectRoot,
                relativePath
            );

            if (!File.Exists(fullPath))
            {
                AddItem(
                    plan,
                    relativePath,
                    PlanAction.Keep,
                    "The official file was removed remotely and is already absent locally."
                );

                continue;
            }

            string currentHash = CalculateSHA256(fullPath);

            if (HashesEqual(currentHash, entry.Value.sha256))
            {
                AddItem(
                    plan,
                    relativePath,
                    PlanAction.Delete,
                    "The official file was removed remotely and the local file is unchanged."
                );
            }
            else
            {
                AddItem(
                    plan,
                    relativePath,
                    PlanAction.Conflict,
                    "The official file was removed remotely, but the local copy has modifications."
                );
            }
        }

        // Find user-added files. These are preserved, not overwritten or deleted.
        List<string> diskFiles = GetManagedDiskFiles(projectRoot);

        foreach (string relativePath in diskFiles)
        {
            if (oldFiles.ContainsKey(relativePath) ||
                newFiles.ContainsKey(relativePath))
            {
                continue;
            }

            AddItem(
                plan,
                relativePath,
                PlanAction.Keep,
                "Local file is not listed in either official manifest; preserve it."
            );
        }

        plan.Items.Sort((a, b) =>
        {
            int actionComparison = a.Action.CompareTo(b.Action);

            return actionComparison != 0
                ? actionComparison
                : PathComparer.Compare(a.Path, b.Path);
        });

        return plan;
    }

    private static Dictionary<string, ManifestFile> BuildFileDictionary(
        ProjectManifest manifest)
    {
        Dictionary<string, ManifestFile> result =
            new Dictionary<string, ManifestFile>(PathComparer);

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
                    "Manifest contains an unsafe path: " + path
                );
            }

            if (result.ContainsKey(path))
            {
                throw new Exception(
                    "Manifest contains a duplicate file path: " + path
                );
            }

            result.Add(path, file);
        }

        return result;
    }

    private static List<string> GetManagedDiskFiles(string projectRoot)
    {
        List<string> result = new List<string>();

        foreach (string directory in ManagedDirectories)
        {
            string fullDirectory = Path.Combine(
                projectRoot,
                directory
            );

            if (!Directory.Exists(fullDirectory))
            {
                continue;
            }

            string[] files = Directory.GetFiles(
                fullDirectory,
                "*",
                SearchOption.AllDirectories
            );

            foreach (string file in files)
            {
                string relativePath = NormalizePath(
                    file.Substring(projectRoot.Length + 1)
                );

                if (IsSafeRelativePath(relativePath))
                {
                    result.Add(relativePath);
                }
            }
        }

        return result;
    }

    private static string GetSafeFullPath(
        string projectRoot,
        string relativePath)
    {
        if (!IsSafeRelativePath(relativePath))
        {
            throw new Exception(
                "Unsafe relative path: " + relativePath
            );
        }

        string root = Path.GetFullPath(projectRoot);
        string fullPath = Path.GetFullPath(
            Path.Combine(root, relativePath)
        );

        string rootWithSeparator =
            root.TrimEnd(Path.DirectorySeparatorChar) +
            Path.DirectorySeparatorChar;

        if (!fullPath.StartsWith(
                rootWithSeparator,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new Exception(
                "Path resolves outside the project: " + relativePath
            );
        }

        return fullPath;
    }

    private static bool IsSafeRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        if (path.StartsWith("/") ||
            path.StartsWith("\\") ||
            Path.IsPathRooted(path) ||
            path.Contains(":") ||
            path.Contains("\0"))
        {
            return false;
        }

        string[] segments = path.Split('/');

        foreach (string segment in segments)
        {
            if (string.IsNullOrWhiteSpace(segment) ||
                segment == "." ||
                segment == "..")
            {
                return false;
            }
        }

        return true;
    }

    private static string NormalizePath(string path)
    {
        return path.Replace('\\', '/').Trim();
    }

    private static string CalculateSHA256(string filePath)
    {
        using (SHA256 sha256 = SHA256.Create())
        using (FileStream stream = File.OpenRead(filePath))
        {
            byte[] hash = sha256.ComputeHash(stream);

            StringBuilder builder = new StringBuilder();

            foreach (byte value in hash)
            {
                builder.Append(value.ToString("x2"));
            }

            return builder.ToString();
        }
    }

    private static bool HashesEqual(string first, string second)
    {
        return string.Equals(
            first,
            second,
            StringComparison.OrdinalIgnoreCase
        );
    }

    private static void AddItem(
        UpdatePlan plan,
        string path,
        PlanAction action,
        string reason)
    {
        plan.Items.Add(new PlanItem
        {
            Path = path,
            Action = action,
            Reason = reason
        });
    }

    private static void DisplayPlan(UpdatePlan plan)
    {
        StringBuilder report = new StringBuilder();

        report.AppendLine("CUSTOM ASSET PROJECT — UPDATE PLAN");
        report.AppendLine("-----------------------------------");
        report.AppendLine("Installed version: " + plan.LocalVersion);
        report.AppendLine("Remote version:    " + plan.RemoteVersion);
        report.AppendLine();

        report.AppendLine("SUMMARY");
        report.AppendLine("Add:      " + plan.Count(PlanAction.Add));
        report.AppendLine("Update:   " + plan.Count(PlanAction.Update));
        report.AppendLine("Delete:   " + plan.Count(PlanAction.Delete));
        report.AppendLine("Restore:  " + plan.Count(PlanAction.Restore));
        report.AppendLine("Conflict: " + plan.Count(PlanAction.Conflict));
        report.AppendLine("Keep:     " + plan.Count(PlanAction.Keep));
        report.AppendLine();

        foreach (PlanAction action in Enum.GetValues(typeof(PlanAction)))
        {
            List<PlanItem> items = plan.Items
                .Where(item => item.Action == action)
                .ToList();

            if (items.Count == 0)
            {
                continue;
            }

            report.AppendLine("[" + action.ToString().ToUpperInvariant() + "]");

            foreach (PlanItem item in items)
            {
                report.AppendLine("  " + item.Path);
                report.AppendLine("    " + item.Reason);
            }

            report.AppendLine();
        }

        report.AppendLine(
            "This is a read-only plan. No project files were changed."
        );

        Debug.Log(report.ToString());

        EditorUtility.DisplayDialog(
            "Update Plan Complete",
            "Installed: " + plan.LocalVersion +
            "\nRemote: " + plan.RemoteVersion +
            "\n\nAdd: " + plan.Count(PlanAction.Add) +
            "\nUpdate: " + plan.Count(PlanAction.Update) +
            "\nDelete: " + plan.Count(PlanAction.Delete) +
            "\nRestore: " + plan.Count(PlanAction.Restore) +
            "\nConflict: " + plan.Count(PlanAction.Conflict) +
            "\nKeep: " + plan.Count(PlanAction.Keep) +
            "\n\nFull report is available in the Unity Console.",
            "OK"
        );
    }
}
