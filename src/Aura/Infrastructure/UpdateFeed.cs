using System.IO.Compression;

namespace Aura;

/// <summary>
/// Finds new versions on the internet. The author signs each one with a key that never leaves
/// their PC, so taking over the page of downloads is not enough to send a false version.
/// </summary>
internal sealed class UpdateFeed(HttpMessageHandler handler, string address, string publicKey)
{
    /// <summary>
    /// Folder with the last version. Changing either value leaves the installed copies without
    /// updates, because they only know these.
    /// </summary>
    private const string Address = "https://github.com/Shrpp/aura/releases/latest/download/";
    private const string PublicKey =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEce0OAVPY/9oibgOXP6EZ+QKVJjcciPvYBsfLwEBIBHVkDlMumXLZNFqSH6xduy+wEDisjDiA6NTZvlWAD6bJqQ==";

    private const string DescriptionName = "aura.json";
    private const string PackageName = "Aura.zip";

    /// <summary>Folder of the package that holds the app.</summary>
    private const string PackageFolder = "Aura/";
    private const int MaxPackageBytes = 40_000_000;
    private const int MaxUnpackedBytes = 120_000_000;

    private readonly HttpClient _http = new(handler)
    {
        Timeout = TimeSpan.FromMinutes(3),
        MaxResponseContentBufferSize = MaxPackageBytes,
    };

    /// <param name="Hash">SHA-256 of the package.</param>
    internal sealed record Release(Version Version, string Hash);

    /// <summary>The last question got an answer of the author, with or without a new version.</summary>
    internal bool HasAnswered { get; private set; }

    internal bool IsEnabled => address != "" && publicKey != "";

    internal static UpdateFeed Create() => new(new HttpClientHandler(), Address, PublicKey);

    /// <summary>What the author signs. Another version or package needs another signature.</summary>
    internal static byte[] GetSignedText(string version, string hash) =>
        Encoding.UTF8.GetBytes("Aura/update/1\n" + version + "\n" + hash);

    /// <returns>Null when there is nothing newer, or when it does not come from the author.</returns>
    internal async Task<Release> FindNewAsync(Version current)
    {
        HasAnswered = false;
        if (!IsEnabled)
            return null;
        try
        {
            var description = JsonNode.Parse(await _http.GetStringAsync(address + DescriptionName));
            string version = GetText(description, "version");
            string hash = GetText(description, "sha256");
            HasAnswered = IsSigned(version, hash, GetText(description, "signature"));
            return HasAnswered && Version.TryParse(version, out var found) && found > current
                ? new(found, hash)
                : null;
        }
        catch (Exception ex)
            when (ex
                    is HttpRequestException
                        or OperationCanceledException
                        or JsonException
                        or InvalidOperationException
            )
        {
            // Without connection, Aura asks again later.
            return null;
        }
    }

    private bool IsSigned(string version, string hash, string signature)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.VerifyData(
                GetSignedText(version, hash),
                Convert.FromBase64String(signature),
                HashAlgorithmName.SHA256
            );
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return false;
        }
    }

    /// <summary>Leaves the version ready to install, in a folder that is replaced whole.</summary>
    internal async Task DownloadAsync(Release release, string folder)
    {
        byte[] package = await _http.GetByteArrayAsync(address + PackageName);
        if (Convert.ToHexString(SHA256.HashData(package)) != release.Hash)
            throw new InvalidDataException();
        await Task.Run(() => Unpack(package, folder));
    }

    private static void Unpack(byte[] package, string folder)
    {
        using var archive = new ZipArchive(new MemoryStream(package));
        // Only files that are directly in the folder of the app. No path can lead outside.
        var files = archive
            .Entries.Where(entry =>
                entry.Name != "" && entry.FullName == PackageFolder + entry.Name
            )
            .ToList();
        if (files.Sum(entry => entry.Length) > MaxUnpackedBytes)
            throw new InvalidDataException();
        // Aura can close at any moment. Half a version must never look like one that is ready.
        string incoming = folder + "-incoming";
        if (Directory.Exists(incoming))
            Directory.Delete(incoming, true);
        Directory.CreateDirectory(incoming);
        foreach (var entry in files)
            entry.ExtractToFile(Path.Combine(incoming, entry.Name));
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
        Directory.Move(incoming, folder);
    }
}
