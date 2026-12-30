using System.IO.Compression;

namespace Aura;

/// <summary>
/// Spotify delivers Soloist as a .zip without a setup, and does not let others hand out copies.
/// Aura never brings one: each PC takes it from Spotify when the user asks for it.
/// </summary>
internal sealed partial class SoloistReceiver
{
    private const string ProgramName = "soloist.exe";
    private const long MaxPackageBytes = 300_000_000;
    private const string PackageAddress =
        "https://soloist-builds.spotifycdn.com/soloist_release_windows_x86_64.zip";

    // The licenses must stay with the program.
    private static readonly string[] PackageFiles =
    [
        "CHANGELOG.md",
        "THIRD_PARTY_LICENSES.txt",
        ProgramName,
    ];

    private static readonly Guid DownloadsId = new("374DE290-123F-4565-9164-39C4925E467B");

    /// <summary>Spotify refused the key only because this build is too old.</summary>
    private bool _hasExpiredInSetup;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern string SHGetKnownFolderPath(in Guid folder, uint flags, IntPtr user);

    /// <summary>The user can move this folder, so only Windows knows where it is.</summary>
    internal static string DownloadsFolder => SHGetKnownFolderPath(DownloadsId, 0, IntPtr.Zero);

    /// <summary>Takes the latest Soloist from Spotify's server and installs it.</summary>
    /// <param name="report">Receives the part that is done, from 0 to 1.</param>
    internal async Task DownloadAndInstallAsync(HttpMessageHandler handler, Action<float> report)
    {
        string package = Path.GetDirectoryName(_executablePath) + "-download.zip";
        Directory.CreateDirectory(Path.GetDirectoryName(package));
        try
        {
            await DownloadAsync(handler, package, report).ConfigureAwait(false);
            Install(package);
        }
        finally
        {
            File.Delete(package);
        }
    }

    private static async Task DownloadAsync(
        HttpMessageHandler handler,
        string file,
        Action<float> report
    )
    {
        using var http = new HttpClient(handler);
        using var timer = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var response = await http.GetAsync(
                PackageAddress,
                HttpCompletionOption.ResponseHeadersRead,
                timer.Token
            )
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        long total = response.Content.Headers.ContentLength ?? 0;
        using var source = await response
            .Content.ReadAsStreamAsync(timer.Token)
            .ConfigureAwait(false);
        using var target = File.Create(file);
        var buffer = new byte[81920];
        long received = 0;
        int count;
        while ((count = await source.ReadAsync(buffer, timer.Token).ConfigureAwait(false)) > 0)
        {
            received += count;
            if (received > MaxPackageBytes)
                throw new HttpRequestException();
            target.Write(buffer, 0, count);
            if (total > 0)
                report((float)received / total);
        }
    }

    /// <summary>The latest Soloist in a folder, or null when none is newer than the installed one.</summary>
    internal string FindDownload(string folder)
    {
        if (!Directory.Exists(folder))
            return null;
        var installed = Installed ? File.GetLastWriteTime(_executablePath) : DateTime.MinValue;
        return new DirectoryInfo(folder)
            .EnumerateFiles("soloist*.zip")
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .FirstOrDefault(file => ReadBuildTime(file.FullName) > installed)
            ?.FullName;
    }

    /// <returns>Null while the browser is still writing the file, or when it is something else.</returns>
    private static DateTime? ReadBuildTime(string package)
    {
        try
        {
            using var archive = ZipFile.OpenRead(package);
            return archive.GetEntry(ProgramName)?.LastWriteTime.LocalDateTime;
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Takes the place of the installed one only after checking who signed it.</summary>
    /// <param name="file">The .zip of Spotify, or the program that was inside.</param>
    internal void Install(string file)
    {
        string folder = Path.GetDirectoryName(_executablePath);
        string incoming = folder + "-new";
        DeleteFolder(incoming);
        try
        {
            Directory.CreateDirectory(incoming);
            if (Path.GetExtension(file).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                Unpack(file, incoming);
            else
                File.Copy(file, Path.Combine(incoming, ProgramName));
            if (!CodeSignature.IsSignedBy(Path.Combine(incoming, ProgramName), Signer))
                throw new InvalidOperationException(
                    Translate(
                        "Soloist is not signed by Spotify. Download it from its official page."
                    )
                );
            Directory.CreateDirectory(folder);
            foreach (string name in PackageFiles)
                if (File.Exists(Path.Combine(incoming, name)))
                    File.Move(Path.Combine(incoming, name), Path.Combine(folder, name), true);
            _hasExpiredInSetup = false;
        }
        finally
        {
            DeleteFolder(incoming);
        }
    }

    private static void Unpack(string package, string folder)
    {
        try
        {
            using var archive = ZipFile.OpenRead(package);
            var entries = PackageFiles
                .Select(archive.GetEntry)
                .Where(entry => entry != null)
                .ToArray();
            if (
                archive.GetEntry(ProgramName) == null
                || entries.Sum(entry => entry.Length) > MaxPackageBytes
            )
                throw new InvalidDataException();
            foreach (var entry in entries)
                entry.ExtractToFile(Path.Combine(folder, entry.Name));
        }
        catch (InvalidDataException)
        {
            throw new InvalidOperationException(
                Translate("That file isn't Soloist for Windows. Choose x86_64 Windows on the page.")
            );
        }
    }

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
    }
}
