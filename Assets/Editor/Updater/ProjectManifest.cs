using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

[Serializable]
internal class ProjectManifest
{
    public int manifestVersion;
    public string project;
    public string version;
    public string generatedAt;
    public ManifestFile[] files;

    public void ThrowIfInvalid()
    {
        if (manifestVersion != 1 
            || files == null 
            || string.IsNullOrWhiteSpace(version))
        {
            throw new("Manifest is invalid or unsupported.");
        }
    }
    
    public Dictionary<string, ManifestFile> BuildDictionary()
    {
        var result = new Dictionary<string, ManifestFile>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            if (file == null || string.IsNullOrWhiteSpace(file.path) || string.IsNullOrWhiteSpace(file.sha256))
            {
                throw new("Manifest contains an invalid file entry.");
            }

            var path = UpdaterUtils.NormalizePath(file.path);
            if (!UpdaterUtils.IsSafeRelativePath(path))
            {
                throw new("Manifest contains an invalid path: " + path);
            }

            if (!result.TryAdd(path, file))
            {
                throw new("Manifest contains a duplicate path: " + path);
            }
        }

        return result;
    }
}