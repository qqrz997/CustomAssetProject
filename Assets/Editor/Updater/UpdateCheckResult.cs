using System;

[Serializable]
internal class UpdateCheckResult
{
    public bool success;
    public bool updateAvailable;
    public ProjectManifest localManifest;
    public ProjectManifest remoteManifest;
}
