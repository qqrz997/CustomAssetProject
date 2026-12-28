using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

public static class UpdaterUtils
{
    public static bool IsSafeRelativePath(string path) =>
        !string.IsNullOrWhiteSpace(path)
        && !path.StartsWith("/")
        && !path.StartsWith("\\")
        && !Path.IsPathRooted(path)
        && !path.Contains(":")
        && !path.Contains("\0")
        && path.Split('/').All(segment => !string.IsNullOrWhiteSpace(segment) && segment != "." && segment != "..");
    
    public static bool IsValidVersion(string value) =>
        !string.IsNullOrWhiteSpace(value)
        && Version.TryParse(value, out var parsedVersion)
        && parsedVersion >= new Version(0, 0, 0);
    
    public static string NormalizePath(string path) => 
        path.Replace('\\', '/').Trim();
    
    public static string CalculateSHA256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        using var sha256 = SHA256.Create();
        return ToHex(sha256.ComputeHash(stream));
    }

    public static string CalculateSHA256(byte[] data)
    {
        using var sha256 = SHA256.Create();
        return ToHex(sha256.ComputeHash(data));
    }

    private static string ToHex(byte[] hash)
    {
        var builder = new StringBuilder();

        foreach (var value in hash)
        {
            builder.Append(value.ToString("x2"));
        }

        return builder.ToString();
    }
    
    public static bool HashesEqual(string first, string second) => 
        string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
}
