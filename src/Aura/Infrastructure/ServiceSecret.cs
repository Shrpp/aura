namespace Aura;

/// <summary>The secret of an optional service, encrypted for the current Windows user.</summary>
internal static class ServiceSecret
{
    private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("Aura/services/1");

    internal static string GetFile(string service) => Path.Combine(DataFolder, service + ".dat");

    internal static void Save(string file, string secret)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        byte[] encrypted = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(secret),
            Purpose,
            DataProtectionScope.CurrentUser
        );
        File.WriteAllBytes(file, encrypted);
    }

    /// <summary>The secret, or an empty text when there is none or it cannot be read.</summary>
    internal static string Read(string file)
    {
        try
        {
            if (!File.Exists(file))
                return "";
            byte[] secret = ProtectedData.Unprotect(
                File.ReadAllBytes(file),
                Purpose,
                DataProtectionScope.CurrentUser
            );
            return Encoding.UTF8.GetString(secret);
        }
        catch (Exception ex)
            when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    internal static void Delete(string file)
    {
        // Deleting inside a folder that does not exist yet is an error for Windows.
        if (File.Exists(file))
            File.Delete(file);
    }
}
