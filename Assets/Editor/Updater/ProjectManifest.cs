using System;

[Serializable]
internal class ProjectManifest
{
    public int manifestVersion;
    public string project;
    public string version;
    public string generatedAt;
    public ManifestFile[] files;
}