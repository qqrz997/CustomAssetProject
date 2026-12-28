using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

[Serializable]
internal class ProjectManifest
{
    public string version;
    public string[] releaseNotes ;
    public ManifestFile[] files;

    public void ThrowIfInvalid()
    {
        if (!UpdaterUtils.IsValidVersion(version))
            throw new($"Manifest version is invalid: {version ?? "NULL"}");
        if (files == null)
            throw new("Manifest does not specify any files.");
    }
    
    public Dictionary<string, ManifestFile> BuildDictionary()
    {
        var result = new Dictionary<string, ManifestFile>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            if (file == null || string.IsNullOrWhiteSpace(file.path) || string.IsNullOrWhiteSpace(file.sha256))
                throw new("Manifest contains an invalid file entry.");

            var path = UpdaterUtils.NormalizePath(file.path);
            
            if (!UpdaterUtils.IsSafeRelativePath(path))
                throw new($"Manifest contains an invalid path: {path}");

            if (!result.TryAdd(path, file))
                throw new($"Manifest contains a duplicate path: {path}");
        }

        return result;
    }
}