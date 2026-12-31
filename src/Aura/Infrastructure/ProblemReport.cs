namespace Aura;

/// <summary>
/// Prepares an email for the maintainer. Aura never sends it: it opens in the email app of the
/// person, who reads it and sends it.
/// </summary>
internal static class ProblemReport
{
    internal const int MaxTextLength = 1500;

    internal const string Recipient = "me@shrpp.dev";

    /// <summary>Windows may refuse to open longer addresses.</summary>
    private const int MaxAddressLength = 2000;
    private const int MaxTitleLength = 70;
    private const int MaxErrors = 5;

    private static readonly List<string> _errors = [];

    internal static IReadOnlyList<string> Errors => _errors;

    /// <summary>
    /// Remembers what failed until Aura closes. The message stays out, because it can name a song,
    /// a playlist or a device.
    /// </summary>
    internal static void Note(Exception ex)
    {
        if (ex is OperationCanceledException)
            return;
        string entry = $"{DateTime.UtcNow:HH:mm} UTC {Describe(ex)}";
        if (_errors.Count > 0 && _errors[^1] == entry)
            return;
        _errors.Add(entry);
        if (_errors.Count > MaxErrors)
            _errors.RemoveAt(0);
    }

    internal static string Describe(Exception ex)
    {
        string status = ex is HttpRequestException { StatusCode: { } code } ? $" {(int)code}" : "";
        return ex.GetType().Name + status + FindPlace(ex);
    }

    /// <summary>The method of Aura where it failed. An async one is inside a class with its name.</summary>
    private static string FindPlace(Exception ex)
    {
        foreach (var frame in new StackTrace(ex).GetFrames())
        {
            var method = frame.GetMethod();
            string type = method?.DeclaringType?.FullName ?? "";
            if (!type.StartsWith(nameof(Aura) + "."))
                continue;
            var name = Regex.Match(type + "." + method.Name, @"<(\w+)>");
            return " in " + (name.Success ? name.Groups[1].Value : method.Name);
        }
        return "";
    }

    /// <returns>The address that opens the email, and whether the report fits in it.</returns>
    internal static (string Address, bool Fits) CreateEmail(string report)
    {
        string title = report.Split('\n')[0].Trim();
        if (title.Length > MaxTitleLength)
            title = title[..MaxTitleLength].TrimEnd() + "…";
        string basic = $"mailto:{Recipient}?subject=" + Uri.EscapeDataString("Aura: " + title);
        string full = basic + "&body=" + Uri.EscapeDataString(report);
        return full.Length <= MaxAddressLength ? (full, true) : (basic, false);
    }
}
