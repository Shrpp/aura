namespace Aura;

/// <summary>The secret of an optional service, encrypted for the current Windows user.</summary>
internal static class ServiceSecret
{
    private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("Aura/services/1");

    internal static string GetFile(string service) => Path.Combine(DataFolder, service + ".dat");

    internal static void Save(string file, string secret) =>
        Save(file, Encoding.UTF8.GetBytes(secret));

    internal static void Save(string file, byte[] secret)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        byte[] encrypted = ProtectedData.Protect(secret, Purpose, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(file, encrypted);
    }

    /// <summary>The secret, or an empty text when there is none or it cannot be read.</summary>
    internal static string Read(string file) => Encoding.UTF8.GetString(ReadBytes(file));

    internal static byte[] ReadBytes(string file)
    {
        try
        {
            if (!File.Exists(file))
                return [];
            return ProtectedData.Unprotect(
                File.ReadAllBytes(file),
                Purpose,
                DataProtectionScope.CurrentUser
            );
        }
        catch (Exception ex)
            when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    internal static void Delete(string file)
    {
        // Deleting inside a folder that does not exist yet is an error for Windows.
        if (File.Exists(file))
            File.Delete(file);
    }
}
